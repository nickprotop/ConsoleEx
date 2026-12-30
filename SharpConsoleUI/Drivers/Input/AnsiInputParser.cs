// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Text;

namespace SharpConsoleUI.Drivers.Input
{
	/// <summary>
	/// Stateful byte-level ANSI input parser. Converts raw stdin bytes into InputEvent records.
	/// Handles partial sequences across read boundaries via internal pending buffer.
	/// </summary>
	/// <remarks>
	/// State machine: Ground → Escape → CsiParam/Ss3 → dispatch.
	/// Ports logic from NetConsoleDriver.MapAnsiToConsoleKeyInfo and SequenceHelper.GetMouse
	/// but operates on raw bytes instead of ConsoleKeyInfo, avoiding Console.ReadKey overhead.
	/// </remarks>
	internal class AnsiInputParser
	{
		private const int MaxPendingBytes = 256;
		private const int Utf8MaxBytes = 4;
		private const int X10MouseByteCount = 3; // button, x, y

		private enum State
		{
			Ground,
			Escape,
			CsiParam,
			Ss3,
			Utf8,
			X10Mouse, // Collecting 3 raw bytes after CSI M (legacy X10 format)
			Paste, // Accumulating bracketed-paste content between ESC[200~ and ESC[201~
			Apc // Swallowing an APC reply (ESC _ ... ESC \\, or 0x9F ... 0x9C)
		}

		private State _state = State.Ground;
		private readonly List<byte> _pending = new(MaxPendingBytes);
		private readonly StringBuilder _csiParams = new(32);
		private bool _csiIsSgr; // CSI sequence started with '<' (SGR mouse)
		private bool _csiIsPrivate;
		private int _utf8Remaining;
		private readonly byte[] _utf8Buffer = new byte[Utf8MaxBytes];
		private int _utf8Index;
		private readonly byte[] _x10MouseBuffer = new byte[X10MouseByteCount];
		private int _x10MouseIndex;
		private int _x10PressedButton; // 0 = left, 1 = middle, 2 = right
		private readonly List<byte> _pasteBytes = new();
		private bool _apcSawEscape; // the previous APC byte was ESC, so ESC \\ ends it
		private bool _apcUnconfirmed; // only ESC _ so far: a reply's introducer, or Alt+underscore
		private int _apcLength;
		/// <summary>
		/// Whether the terminal was asked to report focus (mode 1004). When set, a bare
		/// <c>ESC [ I</c> is a focus-in and a bare <c>ESC [ O</c> a focus-out; otherwise
		/// <c>ESC [ I</c> keeps its old reading as Tab.
		/// </summary>
		public bool ReportsFocus { get; init; }

		internal KittyKeyboardReporting KeyboardReporting { get; } = new();

		private static readonly byte[] PasteEnd = { 0x1b, (byte)'[', (byte)'2', (byte)'0', (byte)'1', (byte)'~' };

		/// <summary>
		/// Parses raw bytes from stdin into a list of input events.
		/// May return zero events if a partial sequence is still being accumulated.
		/// </summary>
		public List<InputEvent> Parse(ReadOnlySpan<byte> buffer, int bytesRead)
		{
			var events = new List<InputEvent>();

			for (int i = 0; i < bytesRead; i++)
			{
				byte b = buffer[i];

				switch (_state)
				{
					case State.Ground:
						ProcessGround(b, events);
						break;

					case State.Escape:
						ProcessEscape(b, events);
						break;

					case State.CsiParam:
						ProcessCsiParam(b, events);
						break;

					case State.Ss3:
						ProcessSs3(b, events);
						break;

					case State.Utf8:
						ProcessUtf8(b, events);
						break;

					case State.X10Mouse:
						ProcessX10Mouse(b, events);
						break;

					case State.Paste:
						ProcessPaste(b, events);
						break;

					case State.Apc:
						ProcessApc(b, events);
						break;
				}
			}

			return events;
		}

		/// <summary>
		/// Flushes any pending partial sequence as events.
		/// Call this on ESC timeout (50ms with no follow-up bytes) to emit a plain Escape key.
		/// </summary>
		public List<InputEvent> Flush()
		{
			var events = new List<InputEvent>();

			if (_state == State.Escape)
			{
				// Lone ESC with no follow-up → plain Escape key
				events.Add(new KeyInputEvent(new ConsoleKeyInfo('\x1b', ConsoleKey.Escape, false, false, false)));
				_state = State.Ground;
			}
			else if (_state == State.CsiParam || _state == State.Ss3)
			{
				// Incomplete sequence — emit as unknown
				events.Add(new UnknownSequenceEvent(_pending.ToArray()));
				_pending.Clear();
				_csiParams.Clear();
				_state = State.Ground;
			}
			else if (_state == State.Utf8)
			{
				// Incomplete UTF-8 — emit as unknown
				events.Add(new UnknownSequenceEvent(_utf8Buffer[.._utf8Index]));
				_utf8Index = 0;
				_utf8Remaining = 0;
				_state = State.Ground;
			}
			else if (_state == State.X10Mouse)
			{
				// Incomplete X10 mouse — emit as unknown
				events.Add(new UnknownSequenceEvent(_pending.ToArray()));
				_pending.Clear();
				_x10MouseIndex = 0;
				_state = State.Ground;
			}
			else if (_state == State.Paste)
			{
				// Unterminated paste (no ESC[201~ before the stream paused/ended) —
				// flush what we have so input isn't lost and the parser doesn't get stuck.
				events.Add(new PasteInputEvent(System.Text.Encoding.UTF8.GetString(_pasteBytes.ToArray())));
				_pasteBytes.Clear();
				_state = State.Ground;
			}
			else if (_state == State.Apc)
			{
				// Nothing followed ESC _, so it was the chord. A reply cut short is not input: drop it.
				if (_apcUnconfirmed)
					events.Add(AltUnderscore());
				_state = State.Ground;
			}

			return events;
		}

		/// <summary>
		/// Resets the parser to ground state, discarding any pending data.
		/// </summary>
		public void Reset()
		{
			_state = State.Ground;
			_pending.Clear();
			_csiParams.Clear();
			_csiIsSgr = false;
			_csiIsPrivate = false;
			_utf8Remaining = 0;
			_utf8Index = 0;
			_x10MouseIndex = 0;
			_pasteBytes.Clear();
			_apcSawEscape = false;
			_apcUnconfirmed = false;
		}

		/// <summary>
		/// Whether what has arrived could still be a complete key on its own, so that only a pause can
		/// settle it. The reader calls <see cref="Flush"/> when nothing follows in time.
		/// </summary>
		internal bool IsAwaitingFollowUp =>
			_state == State.Escape || (_state == State.Apc && _apcUnconfirmed);

		private void ProcessGround(byte b, List<InputEvent> events)
		{
			// Ctrl+Space (Ctrl+@) = NUL byte — must check before the ESC/control ranges
			// KeyChar must be '\0' to match Console.ReadKey behavior (not ' ')
			// so that isControl/isTypingKey checks work correctly downstream
			if (b == 0x00)
			{
				events.Add(new KeyInputEvent(new ConsoleKeyInfo('\0', ConsoleKey.Spacebar, false, false, true)));
				return;
			}

			if (b == 0x1B)
			{
				_state = State.Escape;
				_pending.Clear();
				_pending.Add(b);
				return;
			}

			// The 8-bit APC introducer, for a terminal that sends C1 controls directly rather than
			// as ESC pairs. Same reply, same rule: it is not typing.
			if (b == 0x9F)
			{
				BeginApc(unconfirmed: false);
				return;
			}

			// Ctrl+Letter: 0x01-0x1A (except Tab=0x09, Enter=0x0D)
			//
			// Shift is reported as absent, and here that is a fact rather than a shortcut: a control
			// byte carries no case, so Ctrl+O and Ctrl+Shift+O are the SAME byte (0x0F) on a pty.
			// Nothing in this stream distinguishes them. (The Windows driver's equivalent branch does
			// report it, because a console key record carries the modifier alongside the character --
			// see NetConsoleDriver.BuildControlCharKey and issue #95.) Recovering it on Unix needs a
			// terminal sending one of the extended forms, which DO carry it and which this parser
			// decodes: see TryModifyOtherKeys (CSI 27;mod;code~) and DispatchCsiU (CSI code;mod u).
			// Verified against a real pty: tmux sends 0x0F for both Ctrl+O and Ctrl+Shift+O, while
			// the extended forms reach the two shortcuts separately. The library does not itself
			// negotiate either protocol, so whether they arrive is up to the terminal.
			if (b >= 0x01 && b <= 0x1A)
			{
				switch (b)
				{
					case 0x09: // Tab
						events.Add(new KeyInputEvent(new ConsoleKeyInfo('\t', ConsoleKey.Tab, false, false, false)));
						return;
					case 0x0D: // Enter (CR)
						events.Add(new KeyInputEvent(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)));
						return;
					case 0x0A: // Newline (LF) — treat as Enter in raw mode
						events.Add(new KeyInputEvent(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)));
						return;
					case 0x08: // Ctrl+H / Backspace
						events.Add(new KeyInputEvent(new ConsoleKeyInfo('\b', ConsoleKey.Backspace, false, false, false)));
						return;
					default:
						// Ctrl+Letter: map 0x01→A, 0x02→B, etc.
						char baseChar = (char)(b + 'A' - 1);
						events.Add(new KeyInputEvent(new ConsoleKeyInfo(
							(char)b,
							(ConsoleKey)baseChar,
							false, false, true)));
						return;
				}
			}

			// DEL (0x7F) → Backspace
			if (b == 0x7F)
			{
				events.Add(new KeyInputEvent(new ConsoleKeyInfo('\x7f', ConsoleKey.Backspace, false, false, false)));
				return;
			}

			// Printable ASCII
			if (b >= 0x20 && b <= 0x7E)
			{
				char c = (char)b;
				var key = CharToConsoleKey(c);
				events.Add(new KeyInputEvent(new ConsoleKeyInfo(c, key, char.IsUpper(c), false, false)));
				return;
			}

			// UTF-8 multi-byte start
			if (b >= 0xC0)
			{
				_utf8Index = 0;
				_utf8Buffer[_utf8Index++] = b;

				if (b < 0xE0) _utf8Remaining = 1;       // 2-byte sequence
				else if (b < 0xF0) _utf8Remaining = 2;   // 3-byte sequence
				else _utf8Remaining = 3;                  // 4-byte sequence

				_state = State.Utf8;
				return;
			}

			// Unrecognized byte
			events.Add(new UnknownSequenceEvent(new[] { b }));
		}

		/// <summary>
		/// Swallows an APC sequence, raising nothing.
		/// </summary>
		/// <remarks>
		/// <para>
		/// APC carries a terminal's ANSWERS, not a user's input: a Kitty graphics reply, an error
		/// report, whatever a future terminal adds. None of it is typing, and a reader that cannot
		/// tell delivers it as keystrokes into whatever has the keyboard.
		/// </para>
		/// <para>
		/// Suppressing the replies at the source is not enough on its own. A graphics command can be
		/// answered even when it asked not to be, because an ERROR is reported regardless of the
		/// quiet level, so the parser has to know the shape either way.
		/// </para>
		/// <para>
		/// Ends at ST, in both spellings: ESC backslash, or the single byte 0x9C. No length cap: the
		/// payload is the terminal's, a truncated swallow would resume mid-reply and deliver the
		/// tail as keys, which is the bug this exists to stop.
		/// </para>
		/// </remarks>
		private void BeginApc(bool unconfirmed)
		{
			_state = State.Apc;
			_apcSawEscape = false;
			_apcUnconfirmed = unconfirmed;
			_apcLength = 0;
			_pending.Clear();
		}

		private static KeyInputEvent AltUnderscore() =>
			new(new ConsoleKeyInfo('_', CharToConsoleKey('_'), false, true, false));

		private void ProcessApc(byte b, List<InputEvent> events)
		{
			if (_apcUnconfirmed)
			{
				_apcUnconfirmed = false;

				// The only reply this state exists for is Kitty's, and it always opens with G. Anything
				// else means the user pressed Alt+underscore; treating that as a reply swallowed every
				// key after it, the exit key included.
				if (b != (byte)'G')
				{
					events.Add(AltUnderscore());
					_state = State.Ground;
					ProcessGround(b, events);
					return;
				}
			}

			if (_apcSawEscape)
			{
				_apcSawEscape = false;

				// ESC \ is ST and ends it. ESC anything-else is a malformed reply; treat the ESC as
				// the start of a fresh sequence rather than staying stuck here forever.
				if (b == (byte)'\\')
				{
					_state = State.Ground;
					return;
				}

				_state = State.Escape;
				_pending.Clear();
				ProcessEscape(b, events);
				return;
			}

			if (b == 0x1B)
			{
				_apcSawEscape = true;
				return;
			}

			if (b == 0x9C)   // 8-bit ST
			{
				_state = State.Ground;
				return;
			}

			// A reply is one short line of text. A control byte, or far too much payload, means its
			// terminator was lost and this is the user typing.
			if (b < 0x20 || ++_apcLength > MaxPendingBytes)
			{
				_state = State.Ground;
				ProcessGround(b, events);
			}

			// Everything else is payload, and is dropped.
		}

		private void ProcessEscape(byte b, List<InputEvent> events)
		{
			_pending.Add(b);

			if (b == '[')
			{
				// CSI sequence start
				_state = State.CsiParam;
				_csiParams.Clear();
				_csiIsSgr = false;
				_csiIsPrivate = false;
				return;
			}

			if (b == 'O')
			{
				// SS3 sequence start (F1-F4)
				_state = State.Ss3;
				return;
			}

			// APC: A REPLY, NOT TYPING. Kitty answers a graphics command with
			// ESC _ G i=<id>;OK ESC \\, and '_' is printable, so without this the reply fell into
			// the Alt+key rule below and was delivered as the keystrokes _ G i = 3 1 ; O K.
			// Seen for real: the reply typed itself into a composer and was sent to a model, and a
			// portal that closes on any key closed the moment its image finished uploading.
			if (b == '_')
			{
				BeginApc(unconfirmed: true);
				return;
			}

			// ESC + printable → Alt+key
			if (b >= 0x20 && b <= 0x7E)
			{
				char c = (char)b;
				var key = CharToConsoleKey(c);
				events.Add(new KeyInputEvent(new ConsoleKeyInfo(c, key, char.IsUpper(c), true, false)));
				_state = State.Ground;
				_pending.Clear();
				return;
			}

			// ESC + control char → emit ESC then re-process the byte
			events.Add(new KeyInputEvent(new ConsoleKeyInfo('\x1b', ConsoleKey.Escape, false, false, false)));
			_state = State.Ground;
			_pending.Clear();
			ProcessGround(b, events);
		}

		private void ProcessCsiParam(byte b, List<InputEvent> events)
		{
			// Far longer than any real sequence: stop collecting, but keep swallowing up to its end, or
			// the rest would be delivered as typing.
			if (_pending.Count > MaxPendingBytes)
			{
				if (b >= 0x40 && b <= 0x7E) AbandonCsi(events);
				return;
			}

			_pending.Add(b);

			// ? > = mark a terminal's own replies. Dropped, they turned the answer to a keyboard
			// protocol query into a keystroke.
			if (_csiParams.Length == 0 && (b == '?' || b == '>' || b == '='))
			{
				_csiIsPrivate = true;
				return;
			}

			// Check for SGR mouse prefix
			if (_csiParams.Length == 0 && b == '<')
			{
				_csiIsSgr = true;
				_csiParams.Append((char)b);
				return;
			}

			// Collect digits, semicolons, and intermediate bytes
			if ((b >= '0' && b <= '9') || b == ';' || b == ':')
			{
				_csiParams.Append((char)b);
				return;
			}

			// Final byte — dispatch
			if (b >= 0x40 && b <= 0x7E)
			{
				DispatchCsi((char)b, events);
				// DispatchCsi may set a new state (e.g. X10Mouse, Paste) — don't overwrite it
				if (_state == State.CsiParam)
				{
					_state = State.Ground;
					_pending.Clear();
					_csiParams.Clear();
				}
				return;
			}
		}

		/// <summary>Reports the sequence being collected as unknown and starts over.</summary>
		private void AbandonCsi(List<InputEvent> events)
		{
			events.Add(new UnknownSequenceEvent(_pending.ToArray()));
			_state = State.Ground;
			_pending.Clear();
			_csiParams.Clear();
		}

		/// <summary>
		/// Drops kitty's sub-parameters: <c>97:65;1:1</c> is key 97 with modifier 1, and the parts after
		/// each colon (the shifted key, the event type) only refine that.
		/// </summary>
		private static string WithoutSubParameters(string parameters) =>
			parameters.Contains(':')
				? string.Join(';', parameters.Split(';').Select(p => p.Split(':')[0]))
				: parameters;

		private void ProcessSs3(byte b, List<InputEvent> events)
		{
			_state = State.Ground;
			_pending.Clear();

			// SS3 P-S → F1-F4
			switch ((char)b)
			{
				case 'P': events.Add(MakeKey(ConsoleKey.F1, false, false, false)); break;
				case 'Q': events.Add(MakeKey(ConsoleKey.F2, false, false, false)); break;
				case 'R': events.Add(MakeKey(ConsoleKey.F3, false, false, false)); break;
				case 'S': events.Add(MakeKey(ConsoleKey.F4, false, false, false)); break;
				// SS3 A-D → arrow keys (some terminals send these)
				case 'A': events.Add(MakeKey(ConsoleKey.UpArrow, false, false, false)); break;
				case 'B': events.Add(MakeKey(ConsoleKey.DownArrow, false, false, false)); break;
				case 'C': events.Add(MakeKey(ConsoleKey.RightArrow, false, false, false)); break;
				case 'D': events.Add(MakeKey(ConsoleKey.LeftArrow, false, false, false)); break;
				case 'H': events.Add(MakeKey(ConsoleKey.Home, false, false, false)); break;
				case 'F': events.Add(MakeKey(ConsoleKey.End, false, false, false)); break;
				default:
					events.Add(new UnknownSequenceEvent(new[] { (byte)0x1B, (byte)'O', b }));
					break;
			}
		}

		private void ProcessUtf8(byte b, List<InputEvent> events)
		{
			// Continuation byte must be 0x80-0xBF
			if ((b & 0xC0) != 0x80)
			{
				// Invalid continuation — emit what we have as unknown, re-process this byte
				events.Add(new UnknownSequenceEvent(_utf8Buffer[.._utf8Index]));
				_utf8Index = 0;
				_utf8Remaining = 0;
				_state = State.Ground;
				ProcessGround(b, events);
				return;
			}

			_utf8Buffer[_utf8Index++] = b;
			_utf8Remaining--;

			if (_utf8Remaining == 0)
			{
				// Complete UTF-8 sequence — decode to char
				string decoded = Encoding.UTF8.GetString(_utf8Buffer, 0, _utf8Index);
				if (decoded.Length > 0)
				{
					// A character outside the BMP is two UTF-16 units and a key carries one, so it takes
					// two events, as Console.ReadKey delivers it. Sending only the first left half an emoji.
					foreach (char c in decoded)
						events.Add(new KeyInputEvent(new ConsoleKeyInfo(c, ConsoleKey.NoName, false, false, false)));
				}
				_utf8Index = 0;
				_state = State.Ground;
			}
		}

		private void ProcessX10Mouse(byte b, List<InputEvent> events)
		{
			if (_x10MouseIndex >= X10MouseByteCount)
			{
				events.Add(new UnknownSequenceEvent(_pending.ToArray()));
				_x10MouseIndex = 0;
				_state = State.Ground;
				_pending.Clear();
				return;
			}

			_x10MouseBuffer[_x10MouseIndex++] = b;

			if (_x10MouseIndex < X10MouseByteCount)
				return; // Need more bytes

			// All 3 bytes collected: button, x, y (each offset by 32)
			int buttonCode = _x10MouseBuffer[0] - 32;
			int x = Math.Max(0, _x10MouseBuffer[1] - 33); // 1-based + offset 32 → 0-based
			int y = Math.Max(0, _x10MouseBuffer[2] - 33);
			var pos = new Point(x, y);
			var flags = new List<MouseFlags>();

			// Modifier flags
			if ((buttonCode & 0x04) != 0) flags.Add(MouseFlags.ButtonShift);
			if ((buttonCode & 0x08) != 0) flags.Add(MouseFlags.ButtonAlt);
			if ((buttonCode & 0x10) != 0) flags.Add(MouseFlags.ButtonCtrl);

			bool motion = (buttonCode & 0x20) != 0;
			bool wheel = (buttonCode & 0x40) != 0;
			int baseButton = buttonCode & 0x03;

			if (wheel)
			{
				switch (baseButton)
				{
					case 0: flags.Add(MouseFlags.WheeledUp); break;
					case 1: flags.Add(MouseFlags.WheeledDown); break;
					case 2: flags.Add(MouseFlags.WheeledLeft); break;
					case 3: flags.Add(MouseFlags.WheeledRight); break;
				}
			}
			else if (motion)
			{
				flags.Add(MouseFlags.ReportMousePosition);
				switch (baseButton)
				{
					case 0: flags.Add(MouseFlags.Button1Pressed); flags.Add(MouseFlags.Button1Dragged); break;
					case 1: flags.Add(MouseFlags.Button2Pressed); flags.Add(MouseFlags.Button2Dragged); break;
					case 2: flags.Add(MouseFlags.Button3Pressed); flags.Add(MouseFlags.Button3Dragged); break;
				}
			}
			else if (baseButton == 3)
			{
				// X10: button 3 in non-SGR means "button released", without saying which. It is the one
				// that went down last.
				flags.Add(_x10PressedButton switch
				{
					1 => MouseFlags.Button2Released,
					2 => MouseFlags.Button3Released,
					_ => MouseFlags.Button1Released,
				});
				_x10PressedButton = 0;
			}
			else
			{
				// Button press
				_x10PressedButton = baseButton;
				switch (baseButton)
				{
					case 0: flags.Add(MouseFlags.Button1Pressed); break;
					case 1: flags.Add(MouseFlags.Button2Pressed); break;
					case 2: flags.Add(MouseFlags.Button3Pressed); break;
				}
			}

			events.Add(new MouseInputEvent(flags, pos));
			_x10MouseIndex = 0;
			_pending.Clear();
			_state = State.Ground;
		}

		private void ProcessPaste(byte b, List<InputEvent> events)
		{
			_pasteBytes.Add(b);
			if (EndsWith(_pasteBytes, PasteEnd))
			{
				int len = _pasteBytes.Count - PasteEnd.Length;
				string text = Encoding.UTF8.GetString(_pasteBytes.GetRange(0, len).ToArray());
				events.Add(new PasteInputEvent(text));
				_pasteBytes.Clear();
				_state = State.Ground;
			}
		}

		private static bool EndsWith(List<byte> buf, byte[] suffix)
		{
			if (buf.Count < suffix.Length) return false;
			for (int i = 0; i < suffix.Length; i++)
				if (buf[buf.Count - suffix.Length + i] != suffix[i]) return false;
			return true;
		}

		private bool TryDispatchTransition(char finalByte, string raw, string parameters, List<InputEvent> events)
		{
			var fields = raw.Split(';');
			string? action = fields.Length > 1 ? fields[1].Split(':').ElementAtOrDefault(1) : null;
			if (finalByte == 'u' && int.TryParse(fields[0].Split(':')[0], out int code))
			{
				// Kitty sends standalone modifiers in report-all mode. They produce no text.
				if (KittyKey.IsModifierOrLock(code)) return true;
				code = KittyKey.WithoutKeypadEnter(code);
				if (code is '\r' or ' ' && (KeyboardReporting.Enabled || action == "2"))
				{
					ParseModifiers(parameters, out _, out bool shift, out bool alt, out bool ctrl);
					var phase = action switch { "3" => KeyPhase.Up, "2" => KeyPhase.Repeat, _ => KeyPhase.Down };
					events.Add(KeyFromCodePoint(code, shift, alt, ctrl) with { Phase = phase });
					return true;
				}
			}

			// Keep ordinary presses and repeats on the existing path, but never type a release.
			return action == "3";
		}

		private void DispatchCsi(char finalByte, List<InputEvent> events)
		{
			string raw = _csiParams.ToString();
			string paramStr = WithoutSubParameters(raw);
			if (_csiIsPrivate && finalByte == 'u' && _pending.Count == raw.Length + "\x1b[?u".Length
				&& _pending[2] == '?' && KeyboardReporting.AcceptReply(raw))
				return;

			// A release can arrive after focus has moved and the reporting mode has been popped.
			if (KeyboardReporting.Supported && !_csiIsPrivate && !_csiIsSgr
				&& (finalByte == 'u' || raw.Contains(':')) && TryDispatchTransition(finalByte, raw, paramStr, events))
				return;

			// SGR mouse: ESC [ < params M/m
			if (_csiIsSgr && (finalByte == 'M' || finalByte == 'm'))
			{
				ParseSgrMouse(paramStr, finalByte == 'M', events);
				return;
			}

			// CURSOR POSITION REPORT — swallowed, never delivered.
			//
			// `ESC [ <row> ; <col> R` is the terminal ANSWERING a DSR query (ESC[6n), not a keystroke.
			// It arrives on the input stream because that is where a terminal replies, so a parser
			// that only knows CSI-R-means-F3 hands the app a function key nobody pressed — and any
			// bytes it fails to consume get painted as text. Seen live: `R;3R 6;3R [46;3R` smeared
			// across a transcript while TerminalCapabilities probed emoji widths (see its ReadDSRColumn).
			//
			// THE PARAMETERS TELL THEM APART. Real F3 is a bare `ESC [ R`; a report always carries the
			// two numbers it exists to deliver. Requiring both — and requiring them numeric — keeps
			// `ESC[R` and modified forms like `ESC[1;5R` (Ctrl+F3) working as keys.
			if (finalByte == 'R' && IsCursorPositionReport(paramStr)) return;

			if (_csiIsPrivate)
			{
				events.Add(new UnknownSequenceEvent(_pending.ToArray()));
				return;
			}

			// FOCUS REPORT — only while asked for. A focus report has no parameters, which keeps
			// Ctrl+Tab's `ESC [ 1;5 I` a key even then.
			if (ReportsFocus && paramStr.Length == 0 && (finalByte == 'I' || finalByte == 'O'))
			{
				events.Add(new FocusInputEvent(finalByte == 'I'));
				return;
			}

			// Parse modifiers from CSI sequences like "1;5A" (Ctrl+Up)
			ParseModifiers(paramStr, out string numericPart, out bool shift, out bool alt, out bool ctrl);

			switch (finalByte)
			{
				// Arrow keys
				case 'A': events.Add(MakeKey(ConsoleKey.UpArrow, shift, alt, ctrl)); break;
				case 'B': events.Add(MakeKey(ConsoleKey.DownArrow, shift, alt, ctrl)); break;
				case 'C': events.Add(MakeKey(ConsoleKey.RightArrow, shift, alt, ctrl)); break;
				case 'D': events.Add(MakeKey(ConsoleKey.LeftArrow, shift, alt, ctrl)); break;

				// Navigation
				case 'H': events.Add(MakeKey(ConsoleKey.Home, shift, alt, ctrl)); break;
				case 'F': events.Add(MakeKey(ConsoleKey.End, shift, alt, ctrl)); break;
				case 'E': events.Add(MakeKey(ConsoleKey.Clear, shift, alt, ctrl)); break;

				// Function keys (CSI format)
				case 'P': events.Add(MakeKey(ConsoleKey.F1, shift, alt, ctrl)); break;
				case 'Q': events.Add(MakeKey(ConsoleKey.F2, shift, alt, ctrl)); break;
				case 'R': events.Add(MakeKey(ConsoleKey.F3, shift, alt, ctrl)); break;
				case 'S': events.Add(MakeKey(ConsoleKey.F4, shift, alt, ctrl)); break;

				// Tab variants
				case 'I': events.Add(new KeyInputEvent(new ConsoleKeyInfo('\t', ConsoleKey.Tab, shift, alt, ctrl))); break;
				case 'Z': events.Add(new KeyInputEvent(new ConsoleKeyInfo('\t', ConsoleKey.Tab, true, alt, ctrl))); break; // Shift+Tab

				// Tilde sequences: ESC [ <number> ~
				case '~':
					if (numericPart == "200")
					{
						_pasteBytes.Clear();
						_state = State.Paste; // Parse loop must NOT overwrite this (positive-match reset only on CsiParam)
						break;
					}
					// xterm modifyOtherKeys: ESC [ 27 ; <mod> ; <code> ~ — a modified key that has
					// no control code of its own to arrive as. Three parameters, so a bare
					// `ESC [ 27 ~` is untouched and still falls through below.
					if (numericPart == "27" && TryModifyOtherKeys(paramStr, out var otherKey))
					{
						events.Add(otherKey);
						break;
					}
					DispatchTilde(numericPart, shift, alt, ctrl, events);
					break;

				// win32-input-mode: ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _ — the raw Windows console
				// key record, which is the only form that still carries ControlKeyState once
				// ENABLE_VIRTUAL_TERMINAL_INPUT has zeroed it on the legacy path (issue #95).
				case '_':
					DispatchWin32Input(paramStr, events);
					break;

				// Kitty / fixterms "CSI u": ESC [ <code> ; <mod> u, where <code> is the Unicode
				// code point of the key. The modifier section is optional, and Kitty appends the
				// event type, which is ignored here, and the text the key typed.
				case 'u':
					DispatchCsiU(paramStr, KittyKey.TypedText(raw), events, _pending);
					break;

				// Legacy X10 mouse: CSI M <button> <x> <y> (3 raw bytes follow)
				case 'M':
					if (!_csiIsSgr && string.IsNullOrEmpty(paramStr))
					{
						_x10MouseIndex = 0;
						_state = State.X10Mouse;
						// Caller checks _state != CsiParam and skips cleanup
						break;
					}
					events.Add(new UnknownSequenceEvent(_pending.ToArray()));
					break;

				default:
					events.Add(new UnknownSequenceEvent(_pending.ToArray()));
					break;
			}
		}

		private static void DispatchTilde(string numericPart, bool shift, bool alt, bool ctrl, List<InputEvent> events)
		{
			switch (numericPart)
			{
				case "1": events.Add(MakeKey(ConsoleKey.Home, shift, alt, ctrl)); break;
				case "2": events.Add(MakeKey(ConsoleKey.Insert, shift, alt, ctrl)); break;
				case "3": events.Add(MakeKey(ConsoleKey.Delete, shift, alt, ctrl)); break;
				case "4": events.Add(MakeKey(ConsoleKey.End, shift, alt, ctrl)); break;
				case "5": events.Add(MakeKey(ConsoleKey.PageUp, shift, alt, ctrl)); break;
				case "6": events.Add(MakeKey(ConsoleKey.PageDown, shift, alt, ctrl)); break;
				case "11": events.Add(MakeKey(ConsoleKey.F1, shift, alt, ctrl)); break;
				case "12": events.Add(MakeKey(ConsoleKey.F2, shift, alt, ctrl)); break;
				case "13": events.Add(MakeKey(ConsoleKey.F3, shift, alt, ctrl)); break;
				case "14": events.Add(MakeKey(ConsoleKey.F4, shift, alt, ctrl)); break;
				case "15": events.Add(MakeKey(ConsoleKey.F5, shift, alt, ctrl)); break;
				case "17": events.Add(MakeKey(ConsoleKey.F6, shift, alt, ctrl)); break;
				case "18": events.Add(MakeKey(ConsoleKey.F7, shift, alt, ctrl)); break;
				case "19": events.Add(MakeKey(ConsoleKey.F8, shift, alt, ctrl)); break;
				case "20": events.Add(MakeKey(ConsoleKey.F9, shift, alt, ctrl)); break;
				case "21": events.Add(MakeKey(ConsoleKey.F10, shift, alt, ctrl)); break;
				case "23": events.Add(MakeKey(ConsoleKey.F11, shift, alt, ctrl)); break;
				case "24": events.Add(MakeKey(ConsoleKey.F12, shift, alt, ctrl)); break;
				default:
					events.Add(new UnknownSequenceEvent(Encoding.UTF8.GetBytes($"\x1b[{numericPart}~")));
					break;
			}
		}

		/// <summary>One parser per thread, reused across calls.</summary>
		/// <remarks>
		/// <para>
		/// A parser per mouse event is three allocations on a path that fires on
		/// every motion report while a button is held. It is reused instead -
		/// but a parser carries state between calls BY DESIGN, since a sequence
		/// can span two reads, and a truncated one leaves it mid-sequence. The
		/// next decode on a poisoned instance returns nothing at all, which is
		/// an intermittent fault depending on what arrived before it.
		/// </para>
		/// <para>
		/// <see cref="Flush"/> after every decode is what makes reuse safe: it
		/// drains any partial sequence and returns the parser to Ground. The
		/// cost is one call against three allocations.
		/// </para>
		/// <para>
		/// Thread-static because the Windows input loop and anything else that
		/// decodes a sequence are not guaranteed to be the same thread, and a
		/// shared mutable parser across threads would interleave two sequences
		/// into one.
		/// </para>
		/// </remarks>
		[ThreadStatic]
		private static AnsiInputParser? _decoder;

		/// <summary>The byte buffer the decode writes into, reused with the parser.</summary>
		/// <remarks>
		/// An SGR report is short - a button code, two coordinates and a
		/// terminator - so a fixed buffer covers every well-formed one, and
		/// anything longer is not a mouse report worth decoding.
		/// </remarks>
		[ThreadStatic]
		private static byte[]? _decodeBuffer;

		/// <summary>How long an SGR mouse report can be and still be one.</summary>
		/// <remarks>
		/// <c>ESC [ &lt; 255 ; 65535 ; 65535 M</c> is 22 characters; 64 leaves
		/// room for a terminal that pads its numbers.
		/// </remarks>
		private const int MaxSgrMouseBytes = 64;

		/// <summary>
		/// Decodes one legacy X10 mouse report, for a caller holding it as characters.
		/// </summary>
		/// <param name="button">The button byte, as the terminal sent it.</param>
		/// <param name="x">The column byte.</param>
		/// <param name="y">The row byte.</param>
		/// <returns>The flags and the position, or an empty list if it is not one.</returns>
		/// <remarks>
		/// X10 is what a terminal falls back to when it does not understand SGR
		/// (1006). The Windows input loop reassembles it from Console.ReadKey as
		/// three characters after <c>ESC [ M</c>, so it cannot use the byte loop
		/// - but it can use the same decoder, which is the point.
		/// </remarks>
		internal static (List<MouseFlags> Flags, Point Position) DecodeX10Mouse(char button, char x, char y)
		{
			// The three payload bytes are written into the parser behind the
			// introducer it expects, so the decode is the one the byte loop runs.
			var parser = _decoder ??= new AnsiInputParser();
			var buffer = _decodeBuffer ??= new byte[MaxSgrMouseBytes];

			// X10 payload bytes are a value plus 32 and CAN exceed ASCII; the
			// parser reads them as raw bytes, so they are written as such.
			if (button > 0xff || x > 0xff || y > 0xff)
				return (new List<MouseFlags>(), Point.Empty);

			buffer[0] = 0x1b;
			buffer[1] = (byte)'[';
			buffer[2] = (byte)'M';
			buffer[3] = (byte)button;
			buffer[4] = (byte)x;
			buffer[5] = (byte)y;

			try
			{
				var mouse = parser.Parse(buffer.AsSpan(0, 6), 6)
					.OfType<MouseInputEvent>()
					.FirstOrDefault();

				return mouse != null
					? (mouse.Flags, mouse.Position)
					: (new List<MouseFlags>(), Point.Empty);
			}
			finally
			{
				parser.Flush();
			}
		}

		/// <summary>
		/// Decodes one SGR mouse report, for a caller holding it as characters.
		/// </summary>
		/// <param name="sequence">
		/// The sequence without its CSI introducer, as the Windows input loop
		/// collects it: <c>&lt;0;10;5M</c>.
		/// </param>
		/// <returns>The flags and the position, or an empty list if it is not one.</returns>
		/// <remarks>
		/// <para>
		/// Exists so the protocol is decoded ONCE. The Windows path reads through
		/// <c>Console.ReadKey</c> and assembles an escape sequence a character at a
		/// time, so it cannot use the byte-level loop above - but the sequence it
		/// ends up holding is pure ASCII, so the bytes are one encode away and the
		/// decoder can be shared.
		/// </para>
		/// <para>
		/// Static and allocating its own parser: an SGR report is self-contained,
		/// so there is no state to carry between calls, and a caller decoding one
		/// report should not have to own a parser to do it.
		/// </para>
		/// </remarks>
		internal static (List<MouseFlags> Flags, Point Position) DecodeSgrMouse(char[] sequence)
		{
			var parser = _decoder ??= new AnsiInputParser();
			var buffer = _decodeBuffer ??= new byte[MaxSgrMouseBytes];

			int length = 0;

			// The introducer, which the caller may or may not have kept.
			if (sequence.Length == 0 || sequence[0] != '\u001b')
			{
				buffer[length++] = 0x1b;
				buffer[length++] = (byte)'[';
			}

			foreach (char c in sequence)
			{
				// The caller's '[' when it kept one, since the introducer above
				// already wrote it.
				if (length == 2 && c == '[' && buffer[1] == (byte)'[') continue;

				if (length >= buffer.Length) return (new List<MouseFlags>(), Point.Empty);

				// SGR is ASCII. Anything outside it is not part of a mouse report,
				// and encoding it would change the bytes the parser sees.
				if (c > 0x7f) return (new List<MouseFlags>(), Point.Empty);

				buffer[length++] = (byte)c;
			}

			try
			{
				var mouse = parser.Parse(buffer.AsSpan(0, length), length)
					.OfType<MouseInputEvent>()
					.FirstOrDefault();

				return mouse != null
					? (mouse.Flags, mouse.Position)
					: (new List<MouseFlags>(), Point.Empty);
			}
			finally
			{
				// Always, including after an exception: a parser left mid-sequence
				// silently swallows whatever is decoded next on this thread.
				parser.Flush();
			}
		}

		private void ParseSgrMouse(string paramStr, bool isPress, List<InputEvent> events)
		{
			// SGR format: ESC [ < buttonCode ; x ; y M/m
			// paramStr includes the '<' prefix
			string data = paramStr.StartsWith('<') ? paramStr[1..] : paramStr;
			var parts = data.Split(';');

			if (parts.Length < 3)
			{
				events.Add(new UnknownSequenceEvent(_pending.ToArray()));
				return;
			}

			if (!int.TryParse(parts[0], out int buttonCode) ||
				!int.TryParse(parts[1], out int x) ||
				!int.TryParse(parts[2], out int y))
			{
				events.Add(new UnknownSequenceEvent(_pending.ToArray()));
				return;
			}

			// SGR coordinates are 1-based, convert to 0-based; clamp to valid range
			x = Math.Clamp(x, 1, ushort.MaxValue);
			y = Math.Clamp(y, 1, ushort.MaxValue);
			var pos = new Point(x - 1, y - 1);
			var flags = new List<MouseFlags>();

			// Modifier flags from button code
			if ((buttonCode & 0x04) != 0) flags.Add(MouseFlags.ButtonShift);
			if ((buttonCode & 0x08) != 0) flags.Add(MouseFlags.ButtonAlt);
			if ((buttonCode & 0x10) != 0) flags.Add(MouseFlags.ButtonCtrl);

			// Motion flag
			bool motion = (buttonCode & 0x20) != 0;

			// Wheel events
			bool wheel = (buttonCode & 0x40) != 0;

			// Base button (bottom 2 bits, ignoring modifier bits)
			int baseButton = buttonCode & 0x03;

			if (wheel)
			{
				switch (baseButton)
				{
					case 0: flags.Add(MouseFlags.WheeledUp); break;
					case 1: flags.Add(MouseFlags.WheeledDown); break;
					case 2: flags.Add(MouseFlags.WheeledLeft); break;
					case 3: flags.Add(MouseFlags.WheeledRight); break;
				}

				// A modifier on a vertical wheel is NOT rewritten as a horizontal
				// tilt. The old Windows decoder did that, from a hardcoded table,
				// and porting it here for parity broke the platform that was
				// right: TableControl reads ButtonShift for horizontal scroll, and
				// WheeledLeft carries ButtonCtrl by definition, so shift+wheel
				// arrived as ctrl+wheel with the shift gone.
				//
				// Real horizontal tilt is reported by the terminal as button 2
				// or 3 with the wheel bit, which the switch above handles.
			}

			else if (motion)
			{
				flags.Add(MouseFlags.ReportMousePosition);

				// The terminator still says whether the button is down. SGR only
				// ever ends a motion report with M, so a motion report saying
				// release is malformed either way - but reading it as a press
				// leaves a control believing a button is held that is not, which
				// is the worse of the two ways to be wrong.
				switch (baseButton)
				{
					case 0:
						flags.Add(isPress ? MouseFlags.Button1Pressed : MouseFlags.Button1Released);
						flags.Add(MouseFlags.Button1Dragged);
						break;
					case 1:
						flags.Add(isPress ? MouseFlags.Button2Pressed : MouseFlags.Button2Released);
						flags.Add(MouseFlags.Button2Dragged);
						break;
					case 2:
						flags.Add(isPress ? MouseFlags.Button3Pressed : MouseFlags.Button3Released);
						flags.Add(MouseFlags.Button3Dragged);
						break;

					case 3:
						// Motion with no button held. Nothing to add: the frame is
						// ReportMousePosition and only that, which is the whole
						// meaning - the mouse moved, nobody is holding anything.
						//
						// Named explicitly because its emptiness is load-bearing.
						// A reader who sees three cases and no fourth cannot tell
						// whether this one was handled or forgotten, and a control
						// that treats a bare ReportMousePosition as a drag will
						// follow the pointer with no button down. PromptControl did
						// exactly that: a selection dragged out with the mouse
						// collapsed the moment the pointer stopped moving, because
						// that is when the button-held frames give way to these.
						//
						// Contrast the press/release branch below, which DOES name
						// button 3 and answers differently for M and m: there a
						// release must be attributed to a button or it ends nothing.
						break;
				}
			}
			else
			{
				// Button press/release
				switch (baseButton)
				{
					case 0:
						flags.Add(isPress ? MouseFlags.Button1Pressed : MouseFlags.Button1Released);
						break;
					case 1:
						flags.Add(isPress ? MouseFlags.Button2Pressed : MouseFlags.Button2Released);
						break;
					case 2:
						flags.Add(isPress ? MouseFlags.Button3Pressed : MouseFlags.Button3Released);
						break;
					case 3:
						// No button named. The terminator still says which this is,
						// and it is the only thing that does: answering the same for
						// M and m reads neither.
						//
						// A release keeps naming button 1 even though the report does
						// not. Ending a drag, releasing a window capture and deriving
						// a click are all keyed on Button1Released, and there is no
						// button-agnostic release to key them on instead, so a
						// release that named nothing would end nothing - the hang
						// this case exists to avoid. The guess is confined to the
						// release, where something must be chosen.
						//
						// A press names no button, because nothing has to be chosen:
						// a press of no button starts nothing, and inventing one
						// leaves a control believing a button is held that is not.
						flags.Add(isPress
							? MouseFlags.ReportMousePosition
							: MouseFlags.Button1Released);
						break;
				}
			}

			events.Add(new MouseInputEvent(flags, pos));
		}

		/// <summary>
		/// Parses ANSI modifier codes from CSI parameter string.
		/// Format: "number;modifierCode" where modifierCode is 1-based (1=none, 2=Shift, 3=Alt, etc.)
		/// </summary>
		/// <summary>
		/// Whether a CSI-R sequence's parameters are a cursor-position report rather than a function key.
		/// </summary>
		/// <remarks>
		/// <para>Both share the final byte 'R', so only the parameters separate them:</para>
		/// <list type="bullet">
		///   <item>F3 is a bare <c>ESC [ R</c> — no parameters at all.</item>
		///   <item>Modified F3 is <c>ESC [ 1 ; &lt;mod&gt; R</c> — the xterm form, whose first parameter is
		///     always the literal 1 and whose second is a modifier code in 2..16.</item>
		///   <item>A report is <c>ESC [ &lt;row&gt; ; &lt;col&gt; R</c>, carrying the two numbers it exists to
		///     deliver.</item>
		/// </list>
		/// <para>So anything whose first parameter is not 1 is unambiguously a report, and a leading 1 is
		/// treated as a report only when the second number cannot be a modifier code. That ordering
		/// matters: a real keypress must never be swallowed, whereas a report misread as F3 is merely
		/// the bug this exists to fix, so the ambiguous corner (row 1) resolves in favour of the key.</para>
		/// </remarks>
		private static bool IsCursorPositionReport(string paramStr)
		{
			var parts = paramStr.Split(';');
			if (parts.Length != 2) return false;
			if (!int.TryParse(parts[0], out var row) || !int.TryParse(parts[1], out var col)) return false;
			if (row < 1 || col < 1) return false;

			// Row 1 collides with the modifier form; every other row is a report outright.
			return row != 1 || col > 16;
		}

		/// <summary>
		/// Decodes a win32-input-mode report, <c>CSI Vk ; Sc ; Uc ; Kd ; Cs ; Rc _</c>.
		/// </summary>
		/// <remarks>
		/// <para>
		/// This is the Windows console key record verbatim: virtual key, scan code, Unicode
		/// character, key-down flag, <c>ControlKeyState</c> and repeat count. It exists because
		/// conhost zeroes <c>ControlKeyState</c> on the legacy path once
		/// <c>ENABLE_VIRTUAL_TERMINAL_INPUT</c> is set, which is what makes Ctrl+Shift+O arrive as
		/// Ctrl+O (issue #95). Here the modifiers survive.
		/// </para>
		/// <para>
		/// Three things are deliberately dropped. Key-UP reports (<c>Kd=0</c>), because delivering
		/// them doubles every keystroke. Bare modifier presses, because they type nothing and the
		/// modifier reaches the application on the next real key. And malformed reports, which are
		/// reported as unknown rather than guessed at - the same rule that stops a cursor-position
		/// reply being delivered as F3.
		/// </para>
		/// <para>
		/// The key is named from the virtual key using THIS library's spelling, not kitty's: Ctrl+H
		/// stays <see cref="ConsoleKey.Backspace"/> rather than becoming Ctrl+'h'. A key must not
		/// change identity because the terminal chose a richer encoding - controls and adopter code
		/// test these names directly.
		/// </para>
		/// </remarks>
		private void DispatchWin32Input(string paramStr, List<InputEvent> events)
		{
			if (!TryDecodeWin32Input(paramStr, out ConsoleKeyInfo? key))
			{
				events.Add(new UnknownSequenceEvent(_pending.ToArray()));
				return;
			}

			if (key.HasValue)
				events.Add(new KeyInputEvent(key.Value));
		}

		/// <summary>
		/// Decodes the parameters of a win32-input-mode report (everything between <c>ESC [</c> and
		/// the final <c>_</c>). Shared with the Windows reader in <see cref="NetConsoleDriver"/>,
		/// which collects sequences itself rather than through this parser.
		/// </summary>
		/// <returns>
		/// False when the report is malformed. True otherwise, with <paramref name="key"/> null when
		/// the report is well-formed but is not a keystroke (key-up, bare modifier, nothing to name).
		/// </returns>
		internal static bool TryDecodeWin32Input(string paramStr, out ConsoleKeyInfo? key)
		{
			key = null;
			var parts = paramStr.Split(';');

			// All six fields are required: a short report is not this sequence.
			if (parts.Length < 6
				|| !int.TryParse(parts[0], out int vk)
				|| !int.TryParse(parts[2], out int uc)
				|| !int.TryParse(parts[3], out int keyDown)
				|| !int.TryParse(parts[4], out int controlKeyState)
				|| !int.TryParse(parts[5], out int repeatCount)
				|| repeatCount < 1)
				return false;

			if (keyDown == 0)
			{
				// Alt with numpad digits types its character when Alt is let go. Windows also pastes that
				// way what the keyboard cannot type, such as each half of an emoji.
				if (vk == AltVirtualKey && uc != 0)
					key = new ConsoleKeyInfo((char)uc, ConsoleKey.None, false, false, false);

				// Any other key-up is half of a keystroke already delivered on the way down.
				return true;
			}

			// A bare modifier press types nothing; the modifier arrives with the next real key.
			if (IsModifierVirtualKey(vk)) return true;

			bool ctrl = (controlKeyState & (LeftCtrlPressed | RightCtrlPressed)) != 0;
			bool alt = (controlKeyState & (LeftAltPressed | RightAltPressed)) != 0;
			bool shift = (controlKeyState & ShiftPressed) != 0;

			ConsoleKey consoleKey = VirtualKeyToConsoleKey(vk);
			char c = uc == 0 ? '\0' : (char)uc;

			// Neither a key to name nor a character to insert: nothing happened.
			if (consoleKey == ConsoleKey.None && c == '\0') return true;

			// Punctuation that types nothing by itself is a dead key: the accent arrives with the letter.
			if (c == '\0' && IsPunctuationVirtualKey(vk) && !ctrl && !alt) return true;

			key = new ConsoleKeyInfo(c, consoleKey, shift, alt, ctrl);
			return true;
		}

		// ControlKeyState bits, as the Windows console reports them. Ctrl and Alt are reported per
		// side, and either side means the modifier is held.
		private const int RightAltPressed = 0x0001;
		private const int LeftAltPressed = 0x0002;
		private const int RightCtrlPressed = 0x0004;
		private const int LeftCtrlPressed = 0x0008;
		private const int ShiftPressed = 0x0010;

		/// <summary>VK_OEM_1 to VK_OEM_3 (with plus, comma, minus and period), VK_OEM_4 to VK_OEM_8, VK_OEM_102.</summary>
		private static bool IsPunctuationVirtualKey(int vk) =>
			vk is (>= 0xBA and <= 0xC0) or (>= 0xDB and <= 0xDF) or 0xE2;

		/// <summary>VK_MENU.</summary>
		private const int AltVirtualKey = 0x12;

		/// <summary>A key that only modifies others, and so is not itself a keystroke.</summary>
		private static bool IsModifierVirtualKey(int vk) => vk switch
		{
			0x10 or 0x11 or AltVirtualKey => true,   // Shift, Control, Menu(Alt)
			0xA0 or 0xA1 => true,           // L/R Shift
			0xA2 or 0xA3 => true,           // L/R Control
			0xA4 or 0xA5 => true,           // L/R Menu(Alt)
			0x14 => true,                   // Caps Lock
			0x90 or 0x91 => true,           // Num Lock, Scroll Lock
			_ => false,
		};

		/// <summary>
		/// Maps a Windows virtual key code to the <see cref="ConsoleKey"/> this library reports,
		/// or <see cref="ConsoleKey.None"/> when there is no name for it.
		/// </summary>
		/// <remarks>
		/// <see cref="ConsoleKey"/>'s values are the virtual key codes for every key named here, so
		/// the mapping is a RANGE CHECK rather than a table: casting an unvalidated code would
		/// invent names for codes that have none. Letters, digits, function keys, the numeric keypad
		/// and the named editing keys all pass through; anything else is left unnamed, and its
		/// character still types.
		/// </remarks>
		private static ConsoleKey VirtualKeyToConsoleKey(int vk)
		{
			// Letters and digits: VK_A-VK_Z and VK_0-VK_9 equal ConsoleKey.A-Z / D0-D9.
			if ((vk >= 0x41 && vk <= 0x5A) || (vk >= 0x30 && vk <= 0x39))
				return (ConsoleKey)vk;

			// F1-F24, numeric keypad, and the arrows/editing block.
			if (vk >= 0x70 && vk <= 0x87) return (ConsoleKey)vk;   // VK_F1-VK_F24
			if (vk >= 0x60 && vk <= 0x69) return (ConsoleKey)vk;   // VK_NUMPAD0-9
			if (vk >= 0x21 && vk <= 0x28) return (ConsoleKey)vk;   // PageUp..DownArrow
			if (vk >= 0x2D && vk <= 0x2E) return (ConsoleKey)vk;   // Insert, Delete

			// Punctuation, named by position as the console itself does: which character it types depends
			// on the layout, and arrives separately.
			if (IsPunctuationVirtualKey(vk)) return (ConsoleKey)vk;

			return vk switch
			{
				0x08 => ConsoleKey.Backspace,
				0x09 => ConsoleKey.Tab,
				0x0C => ConsoleKey.Clear,
				0x0D => ConsoleKey.Enter,
				0x13 => ConsoleKey.Pause,
				0x1B => ConsoleKey.Escape,
				0x20 => ConsoleKey.Spacebar,
				0x29 => ConsoleKey.Select,
				0x2A => ConsoleKey.Print,
				0x2B => ConsoleKey.Execute,
				0x2C => ConsoleKey.PrintScreen,
				0x2F => ConsoleKey.Help,
				0x5B => ConsoleKey.LeftWindows,
				0x5C => ConsoleKey.RightWindows,
				0x5D => ConsoleKey.Applications,
				0x5F => ConsoleKey.Sleep,
				0x6A => ConsoleKey.Multiply,
				0x6B => ConsoleKey.Add,
				0x6C => ConsoleKey.Separator,
				0x6D => ConsoleKey.Subtract,
				0x6E => ConsoleKey.Decimal,
				0x6F => ConsoleKey.Divide,
				_ => ConsoleKey.None,
			};
		}

		/// <summary>
		/// Decodes xterm's <c>modifyOtherKeys</c> report, <c>CSI 27 ; mod ; code ~</c>.
		/// </summary>
		/// <param name="paramStr">The CSI parameter string, expected as <c>27;mod;code</c>.</param>
		/// <param name="key">The decoded keystroke, when the form matches.</param>
		/// <returns><c>true</c> when this was a well-formed report and <paramref name="key"/> is set.</returns>
		/// <remarks>
		/// A terminal sends this for a modified key that has no distinct control code: Ctrl+O and
		/// Ctrl+Shift+O both collapse to 0x0F as a raw byte, and this form is how the two are told
		/// apart (issue #95). Returning <c>false</c> leaves the sequence to the ordinary tilde
		/// handling, so a bare <c>CSI 27 ~</c> and anything malformed are not turned into keys.
		/// </remarks>
		private static bool TryModifyOtherKeys(string paramStr, out KeyInputEvent key)
		{
			key = default!;

			var parts = paramStr.Split(';');
			if (parts.Length != 3) return false;
			if (!int.TryParse(parts[2], out int codePoint)) return false;

			DecodeXtermModifier(parts[1], out bool shift, out bool alt, out bool ctrl);
			key = KeyFromCodePoint(codePoint, shift, alt, ctrl);
			return true;
		}

		/// <summary>
		/// Decodes the Kitty / fixterms <c>CSI u</c> form, <c>CSI code ; mod u</c>.
		/// </summary>
		/// <remarks>
		/// The modifier section is optional (<c>CSI code u</c> is an unmodified key), and Kitty adds
		/// further sections after it which carry the event type, ignored here, and the text the key
		/// typed. That text is what the user gets, because only the terminal knows the keyboard's
		/// layout. A non-numeric code point is not a key and is reported as an unknown sequence, the
		/// same as any other sequence this parser cannot make sense of.
		/// </remarks>
		private static void DispatchCsiU(string paramStr, string text, List<InputEvent> events, List<byte> pending)
		{
			var parts = paramStr.Split(';');

			if (!int.TryParse(parts[0], out int codePoint))
			{
				events.Add(new UnknownSequenceEvent(pending.ToArray()));
				return;
			}

			bool shift = false, alt = false, ctrl = false;
			if (parts.Length >= 2)
				DecodeXtermModifier(parts[1], out shift, out alt, out ctrl);

			if (text.Length > 0 && !ctrl)
			{
				// One event per UTF-16 unit, as for text that arrives as plain bytes.
				foreach (char c in text)
					events.Add(KeyFromCodePoint(c, shift, alt, ctrl));
				return;
			}

			codePoint = KittyKey.WithoutKeypadEnter(codePoint);
			if (KittyKey.KeypadNavigation(codePoint) is { } navigation)
				events.Add(MakeKey(navigation, shift, alt, ctrl));
			else if (KittyKey.HasNoCharacter(codePoint))
				events.Add(new UnknownSequenceEvent(pending.ToArray()));
			else
				events.Add(KeyFromCodePoint(
					KittyKey.WithCapital(codePoint, parts.ElementAtOrDefault(1) ?? "", shift, ctrl || alt), shift, alt, ctrl));
		}

		/// <summary>
		/// Decodes the xterm modifier parameter: 1 is none, and the value above that is a bitmask of
		/// Shift(1) / Alt(2) / Ctrl(4). This is the same encoding the arrow keys already use.
		/// </summary>
		private static void DecodeXtermModifier(string value, out bool shift, out bool alt, out bool ctrl)
		{
			shift = false;
			alt = false;
			ctrl = false;

			if (!int.TryParse(value, out int modCode)) return;

			modCode--; // 1 means "no modifiers"
			shift = (modCode & 1) != 0;
			alt = (modCode & 2) != 0;
			ctrl = (modCode & 4) != 0;
		}

		/// <summary>
		/// Builds a keystroke from a Unicode code point reported by one of the modified-key forms.
		/// </summary>
		/// <remarks>
		/// Keys with a name of their own keep it, so Ctrl+Enter reported this way is still
		/// <see cref="ConsoleKey.Enter"/> rather than a letter. Everything else goes through
		/// <see cref="CharToConsoleKey"/>, the mapping both input backends share, and keeps the
		/// character it produced because the typing paths consume it.
		/// </remarks>
		private static KeyInputEvent KeyFromCodePoint(int codePoint, bool shift, bool alt, bool ctrl)
		{
			switch (codePoint)
			{
				case 13: return new KeyInputEvent(new ConsoleKeyInfo('\r', ConsoleKey.Enter, shift, alt, ctrl));
				case 9: return new KeyInputEvent(new ConsoleKeyInfo('\t', ConsoleKey.Tab, shift, alt, ctrl));
				case 8:
				case 127: return new KeyInputEvent(new ConsoleKeyInfo('\b', ConsoleKey.Backspace, shift, alt, ctrl));
				case 27: return new KeyInputEvent(new ConsoleKeyInfo('\x1b', ConsoleKey.Escape, shift, alt, ctrl));
				case 32: return new KeyInputEvent(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, shift, alt, ctrl));
			}

			char c = (char)codePoint;
			ConsoleKey mapped = CharToConsoleKey(c);

			// NoName means there is no sensible ConsoleKey; the character is still what was typed.
			return new KeyInputEvent(new ConsoleKeyInfo(
				c, mapped == ConsoleKey.NoName ? ConsoleKey.None : mapped, shift, alt, ctrl));
		}

		private static void ParseModifiers(string paramStr, out string numericPart, out bool shift, out bool alt, out bool ctrl)
		{
			shift = false;
			alt = false;
			ctrl = false;
			numericPart = paramStr;

			var parts = paramStr.Split(';');
			if (parts.Length >= 2)
			{
				numericPart = parts[0];
				if (int.TryParse(parts[1], out int modCode))
				{
					modCode--; // Convert to 0-based
					shift = (modCode & 1) != 0;
					alt = (modCode & 2) != 0;
					ctrl = (modCode & 4) != 0;
				}
			}
		}

		private static KeyInputEvent MakeKey(ConsoleKey key, bool shift, bool alt, bool ctrl)
		{
			char keyChar = key switch
			{
				ConsoleKey.Home or ConsoleKey.End or ConsoleKey.Insert or
				ConsoleKey.Delete or ConsoleKey.PageUp or ConsoleKey.PageDown or
				ConsoleKey.Clear => '\x1b',
				ConsoleKey.Enter => '\r',
				ConsoleKey.Tab => '\t',
				ConsoleKey.Backspace => '\b',
				ConsoleKey.Spacebar => ' ',
				_ => '\0'
			};
			return new KeyInputEvent(new ConsoleKeyInfo(keyChar, key, shift, alt, ctrl));
		}

		/// <summary>
		/// Maps a printable character to its <see cref="ConsoleKey"/>, or
		/// <see cref="ConsoleKey.NoName"/> when there is no sensible mapping.
		/// </summary>
		/// <remarks>
		/// Shared with the Windows ReadKey path (see <c>NetConsoleDriver.NormalizeKey</c>) so both
		/// input backends report the same <see cref="ConsoleKey"/> for the same keystroke. They used to
		/// disagree: this mapping existed only here, so a plain letter arrived as
		/// <see cref="ConsoleKey.NoName"/> on Windows.
		/// </remarks>
		internal static ConsoleKey CharToConsoleKey(char c)
		{
			return c switch
			{
				>= 'a' and <= 'z' => (ConsoleKey)(c - 'a' + 'A'), // Map lowercase to ConsoleKey.A-Z
				>= 'A' and <= 'Z' => (ConsoleKey)c,
				>= '0' and <= '9' => (ConsoleKey)c,               // ConsoleKey.D0-D9 = '0'-'9'
				' ' => ConsoleKey.Spacebar,
				'\t' => ConsoleKey.Tab,
				'\r' => ConsoleKey.Enter,
				'\b' => ConsoleKey.Backspace,
				'/' => ConsoleKey.Divide,
				'*' => ConsoleKey.Multiply,
				'-' => ConsoleKey.OemMinus,
				'+' => ConsoleKey.OemPlus,
				'.' => ConsoleKey.OemPeriod,
				',' => ConsoleKey.OemComma,
				';' => ConsoleKey.Oem1,
				'=' => ConsoleKey.OemPlus,
				'[' => ConsoleKey.Oem4,
				']' => ConsoleKey.Oem6,
				'\\' => ConsoleKey.Oem5,
				'\'' => ConsoleKey.Oem7,
				'`' => ConsoleKey.Oem3,
				_ => ConsoleKey.NoName
			};
		}
	}
}
