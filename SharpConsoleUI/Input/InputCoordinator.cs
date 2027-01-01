// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Windows;

namespace SharpConsoleUI.Input
{
	/// <summary>
	/// Coordinates all input processing for the console window system.
	/// Handles keyboard input, mouse events, window dragging, and resizing operations.
	/// Extracted from ConsoleWindowSystem to reduce complexity and improve maintainability.
	/// </summary>
	public class InputCoordinator
	{
		private readonly IConsoleDriver _consoleDriver;
		private readonly InputStateService _inputStateService;
		private readonly WindowStateService _windowStateService;
		private readonly ILogService _logService;
		private readonly ConsoleWindowSystem _context;

		/// <summary>
		/// Initializes a new instance of the InputCoordinator class.
		/// </summary>
		/// <param name="consoleDriver">Console driver for event subscription.</param>
		/// <param name="inputStateService">Service managing keyboard input state.</param>
		/// <param name="windowStateService">Service managing window drag/resize state.</param>
		/// <param name="logService">Logging service for debug output.</param>
		/// <param name="context">Window system context for operations requiring access to window collection and rendering.</param>
		public InputCoordinator(
			IConsoleDriver consoleDriver,
			InputStateService inputStateService,
			WindowStateService windowStateService,
			ILogService logService,
			ConsoleWindowSystem context)
		{
			_consoleDriver = consoleDriver ?? throw new ArgumentNullException(nameof(consoleDriver));
			_inputStateService = inputStateService ?? throw new ArgumentNullException(nameof(inputStateService));
			_windowStateService = windowStateService ?? throw new ArgumentNullException(nameof(windowStateService));
			_logService = logService ?? throw new ArgumentNullException(nameof(logService));
			_context = context ?? throw new ArgumentNullException(nameof(context));

			// The recognizer's clock comes from the system's options, so a test can
			// move time instead of sleeping through the multi-click window. Without
			// this the recognizer was constructed with `new()` and its injectable
			// clock was unreachable from outside the assembly.
			_gestures = new MouseGestureRecognizer(time: context.MouseTime);
		}

		/// <summary>
		/// Registers event handlers for mouse and keyboard input.
		/// Must be called after ConsoleWindowSystem initialization.
		/// </summary>
		public void RegisterEventHandlers(EventHandler<ConsoleKeyInfo> keyPressedHandler)
		{
			_consoleDriver.KeyPressed += keyPressedHandler;
			if (_consoleDriver is NetConsoleDriver driver) driver.KeyTransition += _inputStateService.EnqueueTransition;
			_consoleDriver.MouseEvent += HandleMouseEvent;
		}

		/// <summary>
		/// Unregisters event handlers for mouse and keyboard input.
		/// Must be called during ConsoleWindowSystem cleanup.
		/// </summary>
		public void UnregisterEventHandlers(EventHandler<ConsoleKeyInfo> keyPressedHandler)
		{
			_consoleDriver.KeyPressed -= keyPressedHandler;
			if (_consoleDriver is NetConsoleDriver driver) driver.KeyTransition -= _inputStateService.EnqueueTransition;
			_consoleDriver.MouseEvent -= HandleMouseEvent;
		}

		/// <summary>Sends a mouse event to the window holding the mouse, if one does.</summary>
		private bool RouteToMouseCapture(List<MouseFlags> flags, Point point)
		{
			foreach (var window in _context.Windows.Values)
			{
				if (window.EventDispatcher?.HasMouseCapture == true)
				{
					PropagateMouseEventToWindow(window, flags, point);
					return true;
				}
			}
			return false;
		}

		private bool PasteFromClipboard()
		{
			DeliverPaste(Helpers.ClipboardHelper.GetTextWithTimeout() ?? string.Empty);
			return true;
		}

		/// <summary>Gives a paste block to whatever has the keyboard.</summary>
		private void DeliverPaste(string text)
		{
			var portal = _context.DesktopPortalService.TopCapturingPortal;
			if (portal == null)
			{
				_context.ActiveWindow?.EventDispatcher?.ProcessPaste(text);
				return;
			}

			// The same rule as for keys: a capturing portal takes it or it is lost. It must not land
			// in the window behind, where the user is not looking.
			var target = portal.Content as Controls.IPasteTarget
				?? (portal.Content as Controls.PortalContentBase)?.PortalFocusedControl as Controls.IPasteTarget;
			if (target == null && portal.Content is Controls.PortalContentBase { KeyMode: Controls.PortalKeyMode.First })
				_context.ActiveWindow?.EventDispatcher?.ProcessPaste(text);
			target?.Paste(text);
		}

		/// <summary>
		/// Processes pending input: keys, pastes and mouse reports, in the order they arrived.
		/// Routes input to appropriate handlers based on key combinations and active window state.
		/// </summary>
		public void ProcessInput()
		{
			// The mouse can report faster than its handlers run. What arrives from here on waits for the
			// next turn, or the loop would never get past it to paint.
			long upTo = _inputStateService.LastOrder;

			while (true)
			{
				// A paste is delivered when what came before it has been, and not sooner.
				while (DeliverDuePaste()) { }

				if (DeliverDueMouse(upTo)) continue;

				if (!DeliverDueKey()) break;
			}
			var target = ReleaseTarget();
			if (_consoleDriver is NetConsoleDriver driver)
				driver.SetKeyReporting(target != null);
		}

		/// <summary>Handles the next paste, if one is due.</summary>
		private bool DeliverDuePaste()
		{
			if (!_inputStateService.HasPendingInput) return false;

			bool delivered = false;
			_inputStateService.KeysInFlight.While(() =>
			{
				if (!_inputStateService.TryDequeueDuePaste(out var text)) return;
				delivered = true;
				DeliverPaste(text);
			});
			return delivered;
		}

		private FocusManager? ReleaseTarget()
		{
			var focus = _context.ActiveWindow?.FocusManager;
			if (focus?.WantsKeyRelease == true && _context.DesktopPortalService.TopCapturingPortal == null)
				return focus;

			// A control can be disabled or a portal can take the keyboard without moving focus.
			focus?.CancelKeyPress();
			return null;
		}

		/// <summary>Handles the next key, if one is due.</summary>
		private bool DeliverDueKey()
		{
			if (!_inputStateService.HasPendingInput) return false;

			bool delivered = false;
			_inputStateService.KeysInFlight.While(() =>
			{
				if (_inputStateService.DequeueDueKey() is not { } input) return;
				delivered = true;
				if (input.Phase == KeyPhase.Up)
				{
					ReleaseTarget()?.ReleaseKey(input.KeyInfo.Key);
					return;
				}

				// Repeats of a held activation key must not submit a newly focused field.
				if (input.Phase != KeyPhase.Repeat)
					HandleKey(input.KeyInfo, reportsRelease: input.Phase == KeyPhase.Down);
			});
			return delivered;
		}

		/// <summary>Routes one key to a popup, a shortcut or the active window.</summary>
		private void HandleKey(ConsoleKeyInfo keyInfo, bool reportsRelease)
		{
			// Taped here, where a key enters the dispatch, for the same
			// reason a pointing event is taped after the recognizer: this
			// is the thing the controls actually see. Without it `events`
			// answered half the question - a control that never received a
			// key and one that mishandled it look identical from outside.
			RecordKey(keyInfo);
			_context.Tooltips.OnKey();

			// A CAPTURING desktop portal takes the keyboard while open: its content gets the key first
			// (nav / type-ahead / Enter), a key it does NOT consume falls through to global shortcuts
			// so app-level shortcuts still work, and Escape closes it. The portal then consumes the
			// frame (return).
			//
			// Only capturing portals do this. A passive overlay — a toast — sits on top of the window
			// but must not eat what the user types: swallowing it loses keystrokes with no sign
			// anything happened, which reads as the app ignoring the keyboard. So look past
			// non-capturing portals for the top one that actually wants keys; when there is none,
			// fall through to the normal path exactly as if no portal were open.
			bool shortcutWasAsked = false;
			var topPortal = _context.DesktopPortalService.TopCapturingPortal;
			if (topPortal != null)
			{
				_context.ActiveWindow?.FocusManager.CancelKeyPress();
				bool handled = false, passOn = false;
				if (topPortal.Content is Controls.IInteractiveControl interactive)
				{
					handled = interactive.ProcessKey(keyInfo);
				}
				else if (topPortal.Content is Controls.PortalContentBase { KeyMode: not Controls.PortalKeyMode.None } content)
				{
					// As in a window: a global shortcut comes first, so the one that opened a portal can close it
					// although a prompt inside has a use for the key too
					shortcutWasAsked = true;
					handled = _context.TryHandleGlobalShortcut(keyInfo)
						|| (keyInfo.Key == ConsoleKey.V && keyInfo.Modifiers == ConsoleModifiers.Control
							&& content.PortalFocusedControl is Controls.IPasteTarget
						? PasteFromClipboard()
						: content.ProcessPortalKey(keyInfo));

					// What it does not use is the window's, for a portal that only wants to be asked first
					passOn = !handled && content.KeyMode == Controls.PortalKeyMode.First && keyInfo.Key != ConsoleKey.Escape;
				}
				if (!handled && !passOn && !shortcutWasAsked)
				{
					handled = _context.TryHandleGlobalShortcut(keyInfo);
				}
				// The configured exit key (default Ctrl+Q) is a quit-from-anywhere shortcut — it
				// must work with a portal open too, not be swallowed by the portal capture.
				if (!handled && !passOn && _context.Options.ExitKey.HasValue
					&& (keyInfo.Modifiers & ConsoleModifiers.Control) != 0
					&& keyInfo.Key == _context.Options.ExitKey.Value)
				{
					_context.RequestExit(0);
					handled = true;
				}
				if (!handled && keyInfo.Key == ConsoleKey.Escape)
				{
					_context.DesktopPortalService.RemovePortal(topPortal);
				}
				if (!passOn) return; // A capturing portal consumes the frame
			}

			// Check for Start menu shortcut first
			if (HandleStartMenuShortcut(keyInfo))
			{
				return;
			}

			// Check for application-registered global shortcuts, unless a portal's turn already did
			if (!shortcutWasAsked && _context.TryHandleGlobalShortcut(keyInfo))
			{
				return;
			}

			// Check for window cycling (configurable, default Ctrl+T)
			if (_context.Options.WindowCycleKey.HasValue &&
				(keyInfo.Modifiers & ConsoleModifiers.Control) != 0 &&
				keyInfo.Key == _context.Options.WindowCycleKey.Value)
			{
				_context.CycleActiveWindow();
			}
			// Check for exit (configurable, default Ctrl+Q)
			else if (_context.Options.ExitKey.HasValue &&
				(keyInfo.Modifiers & ConsoleModifiers.Control) != 0 &&
				keyInfo.Key == _context.Options.ExitKey.Value)
			{
				_context.RequestExit(0);
			}
			// Route to active window
			else if (_context.ActiveWindow is { } window)
			{
				bool handled = window.EventDispatcher?.ProcessInput(keyInfo, reportsRelease) ?? false;
				var active = _context.ActiveWindow; // the key may have closed the window, or activated another

				if (!handled)
				{
					// Try window resize (Shift+arrows)
					if ((keyInfo.Modifiers & ConsoleModifiers.Shift) != 0 && active?.IsResizable == true)
					{
						handled = HandleResizeInput(keyInfo);
					}
					// Try window move (Ctrl+arrows)
					else if ((keyInfo.Modifiers & ConsoleModifiers.Control) != 0 && active?.IsMovable == true)
					{
						handled = HandleMoveInput(keyInfo);
					}
					// Try Alt+1-9 window selection (opt-out: an app may want the chord itself)
					else if ((keyInfo.Modifiers & ConsoleModifiers.Alt) != 0 && _context.Options.AltDigitSelectsWindow)
					{
						handled = HandleAltInput(keyInfo);
					}
				}
			}
		}

		#region Mouse Event Handling

		/// <summary>
		/// Feeds a synthetic mouse event through the ordinary dispatch path.
		/// </summary>
		/// <param name="flags">The mouse flags, as the driver would report them.</param>
		/// <param name="point">Screen coordinates.</param>
		/// <remarks>
		/// For the diagnostics socket. Deliberately routes into <see cref="HandleMouseEvent"/>
		/// - the exact method the driver's MouseEvent lands on - rather than reaching into
		/// hit-testing directly. A probe that took a shortcut past dispatch would report
		/// successes a real click could not reproduce.
		/// </remarks>
		internal void InjectMouseEvent(List<MouseFlags> flags, Point point)
			=> HandleMouseEvent(this, flags, point);

		/// <summary>The parser used to decode injected bytes.</summary>
		/// <remarks>
		/// Owned here rather than borrowed from a driver, because not every
		/// driver has one: a headless system takes already-decoded input, since
		/// there is no terminal to send bytes. The parser belongs to whatever is
		/// READING, and this is the first place every configuration converges.
		/// </remarks>
		private Drivers.Input.AnsiInputParser? _injectionParser;

		/// <summary>
		/// Decodes raw terminal bytes and delivers whatever they turn out to be.
		/// </summary>
		/// <param name="bytes">The bytes, as a terminal would send them.</param>
		/// <returns>One line per event, describing what was decoded.</returns>
		/// <remarks>
		/// <para>
		/// The one way into the decoder from outside. Everything else a probe can
		/// send - a key, a click - enters ABOVE it, already decoded, so this is
		/// the only way to drive the decoding itself: X10 mouse reports,
		/// bracketed paste, cursor-position replies and anything malformed, which
		/// is where a parser goes wrong.
		/// </para>
		/// <para>
		/// Each kind of event goes where the drivers send it: keys and paste are
		/// QUEUED, and so is the mouse, except that a caller already on the UI
		/// thread has it handled at once.
		/// </para>
		/// <para>
		/// This decodes bytes the way the library decodes bytes. It does not
		/// pretend a terminal sent them: the byte-reading loops, their partial
		/// reads and their escape timeout are not exercised.
		/// </para>
		/// </remarks>
		internal List<string> InjectBytes(ReadOnlySpan<byte> bytes)
		{
			var parser = _injectionParser ??= new Drivers.Input.AnsiInputParser();
			var described = new List<string>();

			// A sequence that ends mid-way leaves the parser expecting more, and the next injection
			// would be swallowed completing it. Each call stands alone, so anything partial is flushed
			// here - AFTER what was complete, because that is the order it was typed in.
			var events = parser.Parse(bytes, bytes.Length);
			events.AddRange(parser.Flush());

			foreach (var decoded in events) Deliver(decoded, described);

			return described;
		}

		/// <summary>Sends one decoded event where its driver would send it.</summary>
		private void Deliver(Drivers.Input.InputEvent decoded, List<string> described)
		{
			switch (decoded)
			{
				case Drivers.Input.KeyInputEvent key:
					described.Add($"key {Describe(key.KeyInfo)}");
					_inputStateService.EnqueueKey(key.KeyInfo);
					break;

				case Drivers.Input.MouseInputEvent mouse:
					described.Add(
						$"mouse {string.Join("|", mouse.Flags)} @{mouse.Position.X},{mouse.Position.Y}");
					HandleMouseEvent(this, mouse.Flags, mouse.Position);
					break;

				case Drivers.Input.PasteInputEvent paste:
					described.Add($"paste {paste.Text.Length} char(s)");
					_inputStateService.EnqueuePaste(paste.Text);
					break;

				case Drivers.Input.UnknownSequenceEvent unknown:
					// Reported but NOT delivered. The parser could not say what it
					// was, and guessing would be worse than saying so.
					described.Add($"unknown {unknown.Data.Length} byte(s)");
					break;
			}
		}

		/// <summary>A key as a person would write it.</summary>
		private static string Describe(ConsoleKeyInfo key)
		{
			var parts = new List<string>();

			if ((key.Modifiers & ConsoleModifiers.Control) != 0) parts.Add("C");
			if ((key.Modifiers & ConsoleModifiers.Alt) != 0) parts.Add("M");
			if ((key.Modifiers & ConsoleModifiers.Shift) != 0) parts.Add("S");

			string name = key.Key != ConsoleKey.None
				? key.Key.ToString()
				: key.KeyChar switch
				{
					'\0' => "NUL",
					_ => key.KeyChar.ToString(),
				};

			return parts.Count > 0 ? string.Join("-", parts) + "-" + name : name;
		}

		/// <summary>
		/// Derives clicks and drags from the presses and releases the driver reports.
		/// </summary>
		/// <remarks>
		/// One recogniser for every platform and every injected event, so a gesture
		/// means the same thing wherever it came from. The drivers used to each run
		/// their own copy of this logic, which is how they came to disagree.
		/// </remarks>
		private readonly MouseGestureRecognizer _gestures;

		/// <summary>
		/// Main mouse event router - handles all mouse events in priority order.
		/// Priority: release → drag/resize movement → press → click → propagation
		/// </summary>
		/// <summary>
		/// Takes a mouse report from whichever thread raised it. It is handled on the UI thread, where
		/// everything it can reach is painted; there, or with no loop running, it is handled at once.
		/// </summary>
		private void HandleMouseEvent(object sender, List<MouseFlags> rawFlags, Point point)
		{
			var report = new MouseReport(rawFlags, point, _gestures.Now);
			if (_context.MustMarshalToUIThread)
				_inputStateService.EnqueueMouse(report);
			else
				HandleMouseEventCore(report);
		}

		/// <summary>Handles the next mouse report, if one is due.</summary>
		/// <param name="upTo">The newest input this turn of the loop takes on.</param>
		private bool DeliverDueMouse(long upTo)
		{
			if (!_inputStateService.HasPendingMouse) return false;

			bool delivered = false;
			_inputStateService.MouseInFlight.While(() =>
			{
				if (!_inputStateService.TryDequeueDueMouse(upTo, out var report)) return;
				delivered = true;

				// A handler that throws loses its own event, not the application.
				try
				{
					HandleMouseEventCore(report);
				}
				catch (Exception ex)
				{
					_context.LogService?.LogError($"Input handler threw: {ex.Message}", ex, "Driver");
				}
				_context.ReportProgress();
			});
			return delivered;
		}

		/// <summary>One dispatched input event, as the controls saw it.</summary>
		/// <param name="Flags">
		/// For a pointing event, the flags after the recognizer added its
		/// gestures. For a key, the key as a person would write it.
		/// </param>
		/// <param name="X">Screen column, or -1 for a key.</param>
		/// <param name="Y">Screen row, or -1 for a key.</param>
		/// <param name="Kind">"key" or "mouse", so a reader need not guess.</param>
		public readonly record struct TapeEntry(string Flags, int X, int Y, string Kind = "mouse");

		/// <summary>How many events the tape keeps before dropping the oldest.</summary>
		/// <remarks>
		/// Motion arrives continuously, so an unbounded tape is a leak in any app
		/// the pointer moves across. The recent events are what a reader wants.
		/// </remarks>
		private const int TapeLimit = 256;

		private readonly Queue<TapeEntry> _tape = new();

		private readonly object _tapeLock = new();

		/// <summary>Whether events are being taped. Set when a system asks for diagnostics.</summary>
		public bool RecordEvents { get; set; }

		/// <summary>Records a dispatched event, when taping is on.</summary>
		/// <remarks>
		/// Recorded as the CONTROLS will see it - after the recognizer has added
		/// its derived gestures - because that is the sequence a control's
		/// handler reads, and a tape of what the terminal said would hide the
		/// thing that actually reaches them.
		/// </remarks>
		private void RecordKey(ConsoleKeyInfo key)
		{
			if (!RecordEvents) return;

			lock (_tapeLock)
			{
				if (_tape.Count >= TapeLimit) _tape.Dequeue();
				_tape.Enqueue(new TapeEntry(Spell(key), -1, -1, "key"));
			}
		}

		/// <summary>A key as a person would write it, in tmux notation.</summary>
		/// <remarks>
		/// The same spelling the <c>key</c> verb accepts, so what the tape
		/// shows can be sent back verbatim to reproduce it.
		/// </remarks>
		private static string Spell(ConsoleKeyInfo key)
		{
			// From the table that PARSES a spec, so the two cannot disagree:
			// the tape used to say "DownArrow", which the key verb does not
			// take, and the promise that a taped key can be replayed was only
			// true for the ones that happened to match.
			string name = Diagnostics.Socket.KeySpec.NameOf(key.Key)
				?? (key.KeyChar >= ' ' && !char.IsControl(key.KeyChar)
					? key.KeyChar.ToString()
					: key.Key.ToString());

			if ((key.Modifiers & ConsoleModifiers.Control) != 0) name = "C-" + name;
			if ((key.Modifiers & ConsoleModifiers.Alt) != 0) name = "M-" + name;
			if ((key.Modifiers & ConsoleModifiers.Shift) != 0
				&& name.Length > 1) name = "S-" + name;

			return name;
		}

		private void RecordEvent(List<MouseFlags> flags, Point point)
		{
			if (!RecordEvents) return;

			lock (_tapeLock)
			{
				if (_tape.Count >= TapeLimit) _tape.Dequeue();
				_tape.Enqueue(new TapeEntry(string.Join("|", flags), point.X, point.Y));
			}
		}

		/// <summary>
		/// Returns the events dispatched since the last call, and clears them.
		/// </summary>
		/// <remarks>
		/// A control that mishandles a gesture and one that never received it
		/// look identical from outside - nothing happens, or the wrong thing
		/// happens twice. This is the sequence that actually arrived.
		/// </remarks>
		public IReadOnlyList<TapeEntry> ConsumeEventTape()
		{
			lock (_tapeLock)
			{
				var snapshot = _tape.ToArray();
				_tape.Clear();
				return snapshot;
			}
		}

		/// <summary>Whether the button that is down was pressed on a panel, which then has it until the release.</summary>
		private bool _panelTookPress;

		private void HandleMouseEventCore(MouseReport report)
		{
			var point = report.Position;

			// Gestures are derived here, once, and ADDED to what the driver said.
			// A double-click therefore still carries its press, so a control that
			// wants every press gets every press and one that wants word-select on
			// a double-click still gets that too.
			//
			// Idempotent for a caller that already supplied a gesture (the
			// diagnostics socket does, and so do tests): Recognize only adds flags
			// that are not already present.
			bool wasHeld = _gestures.HeldButton == MouseFlags.Button1Pressed;
			var flags = _gestures.Recognize(MouseGestureRecognizer.SeparateModifiers(report.Flags), point, report.At);

			// Taped here rather than on the way in: Recognize is stateful, so a
			// second call to preview the gestures would advance the click run and
			// change the very thing being reported.
			RecordEvent(flags, point);

			// The application sees the event before anything else does, and may stop it or change what
			// the rest of dispatch sees.
			if (_context.HasPreviewMouseHandlers)
			{
				var preview = new Events.MouseEventArgs(flags, point, point, point);
				_context.RaisePreviewMouseEvent(preview);
				if (preview.Handled)
				{
					_context.Tooltips.Stop();
					return;
				}
				flags = preview.Flags;
			}
			_context.Tooltips.OnMouse(flags, point);

			// A held button repeats its press, and says it again with every movement. Neither is a new press
			// for a panel, and neither goes on to the windows when the first one was the panel's.
			if (flags.Contains(MouseFlags.Button1Released)) _panelTookPress = false;
			bool repeatsPress = wasHeld && flags.Contains(MouseFlags.Button1Pressed);
			if (repeatsPress && _panelTookPress) return;

			// Check panel clicks first (both Pressed and Clicked)
			if (!repeatsPress && (flags.Contains(MouseFlags.Button1Pressed) || flags.Contains(MouseFlags.Button1Clicked)))
			{
				// Route to top panel
				if (_context.TopPanel != null && _context.TopPanel.Visible && point.Y == 0)
				{
					var args = new Events.MouseEventArgs(flags, point, point, point);
					if (_context.TopPanel.ProcessMouseEvent(args))
					{
						_panelTookPress = flags.Contains(MouseFlags.Button1Pressed);
						return;
					}
				}

				// Route to bottom panel
				if (_context.BottomPanel != null && _context.BottomPanel.Visible &&
					point.Y == _consoleDriver.ScreenSize.Height - 1)
				{
					var args = new Events.MouseEventArgs(flags, point, point, point);
					if (_context.BottomPanel.ProcessMouseEvent(args))
					{
						_panelTookPress = flags.Contains(MouseFlags.Button1Pressed);
						return;
					}
				}

				// Panel click handling is done above via TopPanel/BottomPanel routing
			}

			// The release of a press a control captured is that control's, even when the press opened a
			// portal under the pointer. Taken by the portal, it would leave the capture held for good.
			if (flags.Contains(MouseFlags.Button1Released) && RouteToMouseCapture(flags, point))
				return;

			// The rest of a click whose press closed a portal. Whatever is under it would act on it: the button
			// that opened the portal, by opening it again.
			if (_dismissedByPress)
			{
				if (flags.Contains(MouseFlags.Button1Released) || flags.Contains(MouseFlags.Button1Clicked))
				{
					_dismissedByPress = false;
					return;
				}
				if (flags.Contains(MouseFlags.Button1Pressed) && point == _dismissedAt) return; // still held
				_dismissedByPress = false;
			}

			// Desktop portal mouse handling — portals intercept clicks before windows
			if (_context.DesktopPortalService.HasPortals)
			{
				if (flags.Contains(MouseFlags.Button1Clicked) || flags.Contains(MouseFlags.Button1Pressed))
				{
					var hitPortal = _context.DesktopPortalService.HitTest(point);
					if (hitPortal != null)
					{
						// Route click to the portal's content
						if (hitPortal.Content is Controls.IMouseAwareControl mouseAware)
						{
							RoutePortalMouse(hitPortal, mouseAware, flags, point);
						}
						return; // Consumed by portal
					}
					else
					{
						// Click outside all portals — check for dismiss
						// Skip dismiss if portal was just created (same click that opened it)
						// A toast above a dropdown must not stop the dropdown from closing.
						var topPortal = _context.DesktopPortalService.TopCapturingPortal
							?? _context.DesktopPortalService.TopPortal;
						if (topPortal is { DismissOnClickOutside: false, Content: Controls.PortalContentBase { KeyMode: Controls.PortalKeyMode.All } })
						{
							// Stays open, and the click is still not for what is behind it
							_dismissedByPress = flags.Contains(MouseFlags.Button1Pressed);
							_dismissedAt = point;
							return;
						}
						if (topPortal != null && topPortal.DismissOnClickOutside
							&& (DateTime.Now - topPortal.CreatedAt).TotalMilliseconds > Configuration.SystemDefaults.PortalDismissDebounceMs)
						{
							bool shouldConsume = topPortal.ConsumeClickOnDismiss;
							// After this event, not during it: the click goes on to whatever is under it, and
							// the control that owns the portal still has to see it open.
							_context.EnqueueOnUIThread(() => _context.DesktopPortalService.DismissForOutsideClick(), "inputCoordinator.action");
							if (shouldConsume)
							{
								_dismissedByPress = flags.Contains(MouseFlags.Button1Pressed);
								_dismissedAt = point;
								return;
							}
						}
					}
				}
				// Other mouse events (movement, scrolling). A capturing portal owns the mouse while it is
				// open; a passive one (a toast) owns only what it handles, or a notification would stop
				// scrolling everywhere until it expired.
				else if (!flags.Contains(MouseFlags.Button1Released))
				{
					if (RoutePortalMovement(flags, point))
						return;
				}
			}
			else
			{
				_hoveredPortal = null;
			}

			// Handle mouse button release first (end drag/resize) - highest priority
			if (flags.Contains(MouseFlags.Button1Released) && DragWindow is { } releasedWindow)
			{
				EndWindowInteraction(releasedWindow, point);
				return;
			}

			// Handle mouse movement during drag/resize operations - second priority
			if ((IsDragging || IsResizing) && DragWindow != null)
			{
				if (IsDragging)
				{
					HandleWindowMove(point);
					return;
				}
				else if (IsResizing)
				{
					HandleWindowResize(point);
					return;
				}
			}

			// Route drag/release events to the window with active control capture,
			// even if the cursor is over a different window.
			if (!IsDragging && !IsResizing &&
				(flags.Contains(MouseFlags.Button1Dragged) || flags.Contains(MouseFlags.Button1Released)))
			{
				foreach (var w in _context.Windows.Values)
				{
					if (w.EventDispatcher?.HasMouseCapture == true)
					{
						PropagateMouseEventToWindow(w, flags, point);
						return;
					}
				}
			}

			// Handle mouse button press (start drag/resize) - third priority
			// Skip entirely if any window has a control with mouse capture (active control drag)
			if (flags.Contains(MouseFlags.Button1Pressed) && !IsDragging && !IsResizing)
			{
				// Check if any window has an active control drag — if so, don't activate
				// other windows, don't start border resize, just let the event flow to
				// the captured control via PropagateMouseEventToWindow.
				bool anyControlDragActive = false;
				foreach (var w in _context.Windows.Values)
				{
					if (w.EventDispatcher?.HasMouseCapture == true)
					{
						anyControlDragActive = true;
						break;
					}
				}

				if (anyControlDragActive)
				{
					// Route event to the window that has the capture
					foreach (var w in _context.Windows.Values)
					{
						if (w.EventDispatcher?.HasMouseCapture == true)
						{
							PropagateMouseEventToWindow(w, flags, point);
							return;
						}
					}
				}

				var window = GetWindowAtPoint(point);
				if (window != null)
				{
					// Activate the window if it's not already active
					if (window != _context.ActiveWindow)
					{
						_context.SetActiveWindow(window);
					}

					// A modal owns the screen: a window it blocks cannot be dragged or resized either.
					if (_context.ModalStateService.IsActivationBlocked(window))
						return;

					var contentControl = window.EventDispatcher?.GetControlAtPosition(GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y));
					bool clickingOnControl = contentControl is Controls.IMouseAwareControl mouseAware
											  && mouseAware.WantsMouseEvents;

					// Only check resize/drag if NOT clicking on an interactive control
					if (!clickingOnControl)
					{
						// Check if we're starting a resize operation
						var resizeDirection = GetResizeDirection(window, point);
						if (resizeDirection != ResizeDirection.None && window.IsResizable)
						{
							window.EventDispatcher?.BeginFrameDrag(point);
							_windowStateService.StartResize(window, resizeDirection, point);
							return;
						}

						// Check if we're starting a move operation (title bar area)
						if (IsInTitleBar(window, point) && window.IsMovable)
						{
							window.EventDispatcher?.BeginFrameDrag(point);
							_windowStateService.StartDrag(window, point);
							return;
						}
					}
				}
			}

			// Handle right-click window activation (no drag/resize, no chrome actions)
			if (flags.Contains(MouseFlags.Button3Pressed) && !IsDragging && !IsResizing)
			{
				var window = GetWindowAtPoint(point);
				if (window != null && window != _context.ActiveWindow)
				{
					_context.SetActiveWindow(window);
				}
			}

			// Handle right-click event propagation
			if (flags.Contains(MouseFlags.Button3Clicked) && !IsDragging && !IsResizing)
			{
				var window = GetWindowAtPoint(point);
				if (window != null)
				{
					HandleWindowClick(window, flags, point);
					return;
				}
			}

			// Handle mouse clicks for window activation and event propagation - lowest priority
			if (flags.Contains(MouseFlags.Button1Clicked) && !IsDragging && !IsResizing)
			{
				var window = GetWindowAtPoint(point);
				if (window != null)
				{
					// Before the title bar buttons, not only before the content: closing the parent out
					// from under its own dialog is exactly what modal means to prevent.
					if (_context.ModalStateService.IsActivationBlocked(window))
					{
						HandleWindowClick(window, flags, point);
						return;
					}

					// Check if close button was clicked
					if (IsOnCloseButton(window, point))
					{
						_context.CloseWindow(window);
						return;
					}

					// Check if maximize button was clicked
					if (IsOnMaximizeButton(window, point))
					{
						if (window.State == WindowState.Maximized)
						{
							window.Restore();
						}
						else
						{
							window.Maximize();
						}
						return;
					}

					// Check if minimize button was clicked
					if (IsOnMinimizeButton(window, point))
					{
						window.Minimize();
						// If the minimized window was active, activate another window
						if (_context.ActiveWindow == window)
						{
							_context.WindowStateService.ActivateNextNonMinimizedWindow(window);
						}
						return;
					}

					HandleWindowClick(window, flags, point);
					return;
				}
				else
				{
					// Clicked on empty desktop - deactivate active window
					_context.WindowStateService.DeactivateCurrentWindow();
				}
			}

			// Handle other mouse events for active window propagation
			if (_context.ActiveWindow is { } activeWindow && !IsDragging && !IsResizing)
				RouteMouseToActiveWindow(activeWindow, flags, point);
		}

		private void EndWindowInteraction(Window window, Point point)
		{
			window.Invalidate(Invalidation.Relayout);
			if (IsDragging)
				_windowStateService.EndDrag();
			else
				_windowStateService.EndResize();
			window.EventDispatcher?.RestorePointerAfterDrag(point);
		}

		private bool RoutePortalMouse(DesktopPortal portal, Controls.IMouseAwareControl target, List<MouseFlags> flags, Point point)
		{
			var local = new Point(point.X - portal.Bounds.X, point.Y - portal.Bounds.Y);
			_context.ActiveWindow?.EventDispatcher?.UpdatePortalPointer(portal.Content, local);
			return target.ProcessMouseEvent(new Events.MouseEventArgs(flags, local, point, local));
		}

		private bool _dismissedByPress;
		private Point _dismissedAt;
		private DesktopPortal? _hoveredPortal;

		private bool RoutePortalMovement(List<MouseFlags> flags, Point point)
		{
			var service = _context.DesktopPortalService;
			var portal = service.HitTest(point);
			UpdateHoveredPortal(portal, point);
			if (portal?.Content is Controls.IMouseAwareControl target)
			{
				// Plain movement stops here even for a toast: what lies under it is covered, and must not light up.
				bool onlyMoves = flags.TrueForAll(flag => flag == MouseFlags.ReportMousePosition) && !IsDragging && !IsResizing;
				return RoutePortalMouse(portal, target, flags, point) || onlyMoves || service.TopCapturingPortal != null;
			}

			return ClearCapturingPortalPointer();
		}

		/// <summary>Ends hover in what the mouse left: the portal before, or the window under the new one.</summary>
		private void UpdateHoveredPortal(DesktopPortal? portal, Point point)
		{
			if (ReferenceEquals(portal, _hoveredPortal)) return;
			var previous = _hoveredPortal;
			_hoveredPortal = portal;

			if (previous?.Content is Controls.IMouseAwareControl left && _context.DesktopPortalService.Portals.Contains(previous))
			{
				var local = new Point(point.X - previous.Bounds.X, point.Y - previous.Bounds.Y);
				left.ProcessMouseEvent(new Events.MouseEventArgs([MouseFlags.MouseLeave], local, point, local));
			}

			if (portal != null && _context.ActiveWindow is { } window)
				window.EventDispatcher?.ClearHover(
					GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y), point);
		}

		private bool ClearCapturingPortalPointer()
		{
			if (_context.DesktopPortalService.TopCapturingPortal == null) return false;
			_context.ActiveWindow?.EventDispatcher?.UpdatePortalPointer(null, Point.Empty);
			return true;
		}

		private void RouteMouseToActiveWindow(Window window, List<MouseFlags> flags, Point point)
		{
			if (GetWindowAtPoint(point) == window)
				PropagateMouseEventToWindow(window, flags, point);
			else if (flags.Contains(MouseFlags.ReportMousePosition))
				window.EventDispatcher?.ClearHover(
					GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y), point);
		}

		#endregion

		#region Window Interaction Detection

		/// <summary>Returns the pointer for an active window's title buttons and resize borders.</summary>
		/// <remarks>Use when the control hit test misses. Content controls resolve their own shapes.</remarks>
		/// <param name="window">The active window under the mouse.</param>
		/// <param name="point">The absolute terminal cell used for the corresponding click hit tests.</param>
		internal PointerShape? FramePointer(Window window, Point point)
		{
			if (window.TitleButtonPointerShape is { } shape && IsTitleButton(window, point))
				return shape;
			if (!window.CanShowResizePointer) return null;
			return ResizePointer(GetResizeDirection(window, point));
		}

		private bool IsTitleButton(Window window, Point point) =>
			IsOnCloseButton(window, point) || IsOnMaximizeButton(window, point) || IsOnMinimizeButton(window, point);

		private static readonly Dictionary<ResizeDirection, PointerShape> EdgePointers = new()
		{
			[ResizeDirection.Left] = PointerShape.HorizontalResize,
			[ResizeDirection.Right] = PointerShape.HorizontalResize,
			[ResizeDirection.Top] = PointerShape.VerticalResize,
			[ResizeDirection.Bottom] = PointerShape.VerticalResize,
			[ResizeDirection.TopLeft] = PointerShape.DiagonalResizeNWSE,
			[ResizeDirection.BottomRight] = PointerShape.DiagonalResizeNWSE,
			[ResizeDirection.TopRight] = PointerShape.DiagonalResizeNESW,
			[ResizeDirection.BottomLeft] = PointerShape.DiagonalResizeNESW
		};

		private static PointerShape? ResizePointer(ResizeDirection direction) =>
			EdgePointers.TryGetValue(direction, out var shape) ? shape : null;

		/// <summary>
		/// Determines resize direction based on mouse position relative to window borders.
		/// </summary>
		private ResizeDirection GetResizeDirection(Window window, Point point)
		{
			// Borderless (None) and frameless windows cannot be resized from borders.
			if (window.BorderStyle == BorderStyle.None || !window.HasInteractiveFrame)
			{
				return ResizeDirection.None;
			}

			var relativePoint = GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y);

			const int borderThickness = 1;
			const int cornerSize = Configuration.LayoutDefaults.TitleCornerWidth;

			// Check if point is within expanded window bounds for resize detection
			if (relativePoint.X < -borderThickness || relativePoint.X >= window.Width + borderThickness ||
				relativePoint.Y < -borderThickness || relativePoint.Y >= window.Height + borderThickness)
			{
				return ResizeDirection.None;
			}

			// Exclude title bar area (Y=0) from TOP resize detection
			bool onLeftBorder = relativePoint.X < borderThickness;
			bool onRightBorder = relativePoint.X >= window.Width - borderThickness;
			bool onTopBorder = relativePoint.Y < borderThickness && relativePoint.Y != 0;
			bool onBottomBorder = relativePoint.Y >= window.Height - borderThickness;

			bool inTitleBarCorner = relativePoint.Y == 0 &&
									   (relativePoint.X < cornerSize || relativePoint.X >= window.Width - cornerSize);

			// Corner resize areas
			if (relativePoint.Y == 0)
			{
				if (inTitleBarCorner && onLeftBorder) return AllowedDirection(window, ResizeDirection.TopLeft);
				if (inTitleBarCorner && onRightBorder) return AllowedDirection(window, ResizeDirection.TopRight);
			}
			else
			{
				if (onTopBorder && onLeftBorder) return AllowedDirection(window, ResizeDirection.TopLeft);
				if (onTopBorder && onRightBorder) return AllowedDirection(window, ResizeDirection.TopRight);
			}

			if (onBottomBorder && onLeftBorder) return AllowedDirection(window, ResizeDirection.BottomLeft);
			if (onBottomBorder && onRightBorder) return AllowedDirection(window, ResizeDirection.BottomRight);

			// Resize grip at bottom-right
			if (IsOnResizeGrip(window, point)) return AllowedDirection(window, ResizeDirection.BottomRight);

			// Edge resize areas
			if (onTopBorder) return AllowedDirection(window, ResizeDirection.Top);
			if (onBottomBorder) return AllowedDirection(window, ResizeDirection.Bottom);
			if (onLeftBorder) return AllowedDirection(window, ResizeDirection.Left);
			if (onRightBorder) return AllowedDirection(window, ResizeDirection.Right);

			return ResizeDirection.None;
		}

		/// <summary>
		/// Returns <paramref name="direction"/> if it is permitted by the window's
		/// <see cref="Window.AllowedResizeDirections"/> (a border is active when at least one of
		/// its two movement directions is enabled); otherwise <see cref="ResizeDirection.None"/>.
		/// </summary>
		private static ResizeDirection AllowedDirection(Window window, ResizeDirection direction)
		{
			var d = window.AllowedResizeDirections;
			bool topActive = d.HasFlag(ResizeBorderDirections.TopExpand) || d.HasFlag(ResizeBorderDirections.TopContract);
			bool bottomActive = d.HasFlag(ResizeBorderDirections.BottomExpand) || d.HasFlag(ResizeBorderDirections.BottomContract);
			bool leftActive = d.HasFlag(ResizeBorderDirections.LeftExpand) || d.HasFlag(ResizeBorderDirections.LeftContract);
			bool rightActive = d.HasFlag(ResizeBorderDirections.RightExpand) || d.HasFlag(ResizeBorderDirections.RightContract);

			bool allowed = direction switch
			{
				ResizeDirection.Top => topActive,
				ResizeDirection.Bottom => bottomActive,
				ResizeDirection.Left => leftActive,
				ResizeDirection.Right => rightActive,
				ResizeDirection.TopLeft => topActive && leftActive,
				ResizeDirection.TopRight => topActive && rightActive,
				ResizeDirection.BottomLeft => bottomActive && leftActive,
				ResizeDirection.BottomRight => bottomActive && rightActive,
				_ => true
			};
			return allowed ? direction : ResizeDirection.None;
		}

		/// <summary>
		/// Clamps a resize delta to zero when the movement direction is not permitted.
		/// </summary>
		private static int ClampResizeDelta(int delta, bool allowNegative, bool allowPositive)
		{
			if (delta < 0 && !allowNegative) return 0;
			if (delta > 0 && !allowPositive) return 0;
			return delta;
		}

		/// <summary>
		/// Checks if a point is in the draggable title bar area.
		/// </summary>
		private bool IsInTitleBar(Window window, Point point)
		{
			if (window.BorderStyle == BorderStyle.None || !window.HasInteractiveFrame)
			{
				return false;
			}

			var relativePoint = GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y);

			// Must be in the top row
			if (relativePoint.Y != 0)
				return false;

			// Between the resize corner and the buttons
			var (start, end) = WindowReach.DraggableTitle(window);
			return relativePoint.X >= start && relativePoint.X < end;
		}

		/// <summary>Whether the close button is drawn. Without it the others move to its place.</summary>
		private static bool HasCloseButton(Window window) => window.IsClosable && window.ShowCloseButton;

		/// <summary>
		/// Checks if a point is on the window close button.
		/// </summary>
		private bool IsOnCloseButton(Window window, Point point)
		{
			if (window.BorderStyle == BorderStyle.None || !window.HasInteractiveFrame)
				return false;

			if (!HasCloseButton(window))
				return false;

			var relativePoint = GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y);

			if (relativePoint.Y != 0)
				return false;

			int closeButtonStart = window.Width - 4;
			int closeButtonEnd = window.Width - 2;

			return relativePoint.X >= closeButtonStart && relativePoint.X <= closeButtonEnd;
		}

		/// <summary>
		/// Checks if a point is on the window maximize button.
		/// </summary>
		private bool IsOnMaximizeButton(Window window, Point point)
		{
			if (window.BorderStyle == BorderStyle.None || !window.HasInteractiveFrame)
				return false;

			if (!window.IsMaximizable)
				return false;

			var relativePoint = GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y);

			if (relativePoint.Y != 0)
				return false;

			int offset = 0;
			if (HasCloseButton(window)) offset += 3;

			int maximizeButtonStart = window.Width - 4 - offset;
			int maximizeButtonEnd = window.Width - 2 - offset;

			return relativePoint.X >= maximizeButtonStart && relativePoint.X <= maximizeButtonEnd;
		}

		/// <summary>
		/// Checks if a point is on the window minimize button.
		/// </summary>
		private bool IsOnMinimizeButton(Window window, Point point)
		{
			if (window.BorderStyle == BorderStyle.None || !window.HasInteractiveFrame)
				return false;

			if (!window.IsMinimizable)
				return false;

			var relativePoint = GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y);

			if (relativePoint.Y != 0)
				return false;

			int offset = 0;
			if (HasCloseButton(window)) offset += 3;
			if (window.IsMaximizable) offset += 3;

			int minimizeButtonStart = window.Width - 4 - offset;
			int minimizeButtonEnd = window.Width - 2 - offset;

			return relativePoint.X >= minimizeButtonStart && relativePoint.X <= minimizeButtonEnd;
		}

		/// <summary>
		/// Checks if a point is on the resize grip (bottom-right corner).
		/// </summary>
		private bool IsOnResizeGrip(Window window, Point point)
		{
			if (window.BorderStyle == BorderStyle.None || !window.HasInteractiveFrame)
				return false;

			if (!window.IsResizable)
				return false;

			var relativePoint = GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y);

			return relativePoint.X == window.Width - 1 && relativePoint.Y == window.Height - 1;
		}

		/// <summary>
		/// Finds the topmost window at the specified point.
		/// </summary>
		private Window? GetWindowAtPoint(Point point)
		{
			return _context.GetWindowAtPoint(point);
		}

		/// <summary>
		/// What a point belongs to, as a click would decide it.
		/// </summary>
		/// <param name="point">A screen point.</param>
		/// <returns>The window there, if any, and which part of it.</returns>
		/// <remarks>
		/// Answered from the same three methods a press uses -
		/// <see cref="GetWindowAtPoint"/>, <see cref="GetResizeDirection"/> and
		/// <see cref="IsInTitleBar"/> - and in the order a press asks them, so
		/// the answer IS the click's answer. A second implementation walking
		/// the layout tree would report what should be under the point rather
		/// than what a click will find there, and the gap between those two is
		/// the bug this is meant to expose.
		/// </remarks>
		internal (Window? Window, string Region, ResizeDirection Resize) ClassifyPoint(Point point)
		{
			var window = GetWindowAtPoint(point);
			if (window == null) return (null, "desktop", ResizeDirection.None);

			// Resize first, then title, then the rest is client - the order the
			// press handler tries them, which is what decides a corner that is
			// also title bar.
			var resize = GetResizeDirection(window, point);
			if (resize != ResizeDirection.None) return (window, "resize", resize);

			if (IsInTitleBar(window, point)) return (window, "title", ResizeDirection.None);

			return (window, "client", ResizeDirection.None);
		}

		#endregion

		#region Drag and Resize Operations

		/// <summary>
		/// Handles window movement during drag operation.
		/// </summary>
		private void HandleWindowMove(Point currentMousePos)
		{
			var currentDrag = _windowStateService.CurrentDrag;
			if (currentDrag == null) return;

			var window = currentDrag.Window;
			int deltaX = currentMousePos.X - currentDrag.StartMousePos.X;
			int deltaY = currentMousePos.Y - currentDrag.StartMousePos.Y;

			int newLeft = currentDrag.StartWindowPos.X + deltaX;
			int newTop = currentDrag.StartWindowPos.Y + deltaY;

			var position = WindowReach.Clamp(window, newLeft, newTop, _context.DesktopDimensions);
			_context.Positioning.MoveWindowTo(window, position.X, position.Y);
		}

		/// <summary>
		/// Handles window resizing during resize operation.
		/// </summary>
		private void HandleWindowResize(Point currentMousePos)
		{
			var currentResize = _windowStateService.CurrentResize;
			if (currentResize == null) return;

			var window = currentResize.Window;
			int deltaX = currentMousePos.X - currentResize.StartMousePos.X;
			int deltaY = currentMousePos.Y - currentResize.StartMousePos.Y;

			int newLeft = currentResize.StartWindowPos.X;
			int newTop = currentResize.StartWindowPos.Y;
			int newWidth = currentResize.StartWindowSize.Width;
			int newHeight = currentResize.StartWindowSize.Height;

			// Apply resize based on direction, clamping each axis to allowed movement directions
			var dirs = window.AllowedResizeDirections;
			switch (currentResize.Direction)
			{
				case ResizeDirection.Left:
					// deltaX < 0 = left border expands left; deltaX > 0 = contracts right
					deltaX = ClampResizeDelta(deltaX, dirs.HasFlag(ResizeBorderDirections.LeftExpand), dirs.HasFlag(ResizeBorderDirections.LeftContract));
					newLeft += deltaX;
					newWidth -= deltaX;
					break;
				case ResizeDirection.Right:
					// deltaX > 0 = right border expands right; deltaX < 0 = contracts left
					deltaX = ClampResizeDelta(deltaX, dirs.HasFlag(ResizeBorderDirections.RightContract), dirs.HasFlag(ResizeBorderDirections.RightExpand));
					newWidth += deltaX;
					break;
				case ResizeDirection.Top:
					// deltaY < 0 = top border expands up; deltaY > 0 = contracts down
					deltaY = ClampResizeDelta(deltaY, dirs.HasFlag(ResizeBorderDirections.TopExpand), dirs.HasFlag(ResizeBorderDirections.TopContract));
					newTop += deltaY;
					newHeight -= deltaY;
					break;
				case ResizeDirection.Bottom:
					// deltaY > 0 = bottom border expands down; deltaY < 0 = contracts up
					deltaY = ClampResizeDelta(deltaY, dirs.HasFlag(ResizeBorderDirections.BottomContract), dirs.HasFlag(ResizeBorderDirections.BottomExpand));
					newHeight += deltaY;
					break;
				case ResizeDirection.TopLeft:
					deltaX = ClampResizeDelta(deltaX, dirs.HasFlag(ResizeBorderDirections.LeftExpand), dirs.HasFlag(ResizeBorderDirections.LeftContract));
					deltaY = ClampResizeDelta(deltaY, dirs.HasFlag(ResizeBorderDirections.TopExpand), dirs.HasFlag(ResizeBorderDirections.TopContract));
					newLeft += deltaX;
					newWidth -= deltaX;
					newTop += deltaY;
					newHeight -= deltaY;
					break;
				case ResizeDirection.TopRight:
					deltaX = ClampResizeDelta(deltaX, dirs.HasFlag(ResizeBorderDirections.RightContract), dirs.HasFlag(ResizeBorderDirections.RightExpand));
					deltaY = ClampResizeDelta(deltaY, dirs.HasFlag(ResizeBorderDirections.TopExpand), dirs.HasFlag(ResizeBorderDirections.TopContract));
					newWidth += deltaX;
					newTop += deltaY;
					newHeight -= deltaY;
					break;
				case ResizeDirection.BottomLeft:
					deltaX = ClampResizeDelta(deltaX, dirs.HasFlag(ResizeBorderDirections.LeftExpand), dirs.HasFlag(ResizeBorderDirections.LeftContract));
					deltaY = ClampResizeDelta(deltaY, dirs.HasFlag(ResizeBorderDirections.BottomContract), dirs.HasFlag(ResizeBorderDirections.BottomExpand));
					newLeft += deltaX;
					newWidth -= deltaX;
					newHeight += deltaY;
					break;
				case ResizeDirection.BottomRight:
					deltaX = ClampResizeDelta(deltaX, dirs.HasFlag(ResizeBorderDirections.RightContract), dirs.HasFlag(ResizeBorderDirections.RightExpand));
					deltaY = ClampResizeDelta(deltaY, dirs.HasFlag(ResizeBorderDirections.BottomContract), dirs.HasFlag(ResizeBorderDirections.BottomExpand));
					newWidth += deltaX;
					newHeight += deltaY;
					break;
			}

			// Apply minimum size constraints
			const int minWidth = 10;
			const int minHeight = 3;

			if (newWidth < minWidth)
			{
				if (currentResize.Direction == ResizeDirection.Left ||
					currentResize.Direction == ResizeDirection.TopLeft ||
					currentResize.Direction == ResizeDirection.BottomLeft)
				{
					newLeft = newLeft + newWidth - minWidth;
				}
				newWidth = minWidth;
			}

			if (newHeight < minHeight)
			{
				if (currentResize.Direction == ResizeDirection.Top ||
					currentResize.Direction == ResizeDirection.TopLeft ||
					currentResize.Direction == ResizeDirection.TopRight)
				{
					newTop = newTop + newHeight - minHeight;
				}
				newHeight = minHeight;
			}

			_context.Positioning.ResizeWindowTo(window, newLeft, newTop, newWidth, newHeight);
		}

		#endregion

		#region Keyboard Input Handlers

		/// <summary>
		/// Handles keyboard-based window movement (Ctrl+arrows, Ctrl+X).
		/// </summary>
		private bool HandleMoveInput(ConsoleKeyInfo key)
		{
			var activeWindow = _context.ActiveWindow;
			if (activeWindow == null) return false;

			switch (key.Key)
			{
				case ConsoleKey.UpArrow:
					_context.Positioning.MoveWindowBy(activeWindow, 0, -1);
					return true;

				case ConsoleKey.DownArrow:
					_context.Positioning.MoveWindowBy(activeWindow, 0, 1);
					return true;

				case ConsoleKey.LeftArrow:
					_context.Positioning.MoveWindowBy(activeWindow, -1, 0);
					return true;

				case ConsoleKey.RightArrow:
					_context.Positioning.MoveWindowBy(activeWindow, 1, 0);
					return true;

				case ConsoleKey.X:
					_context.CloseWindow(activeWindow);
					return true;

				default:
					return false;
			}
		}

		/// <summary>
		/// Handles keyboard-based window resizing (Shift+arrows).
		/// </summary>
		private bool HandleResizeInput(ConsoleKeyInfo key)
		{
			var w = _context.ActiveWindow;
			if (w == null) return false;

			var dirs = w.AllowedResizeDirections;
			var desktop = _context.DesktopDimensions;

			// An edge already at or past the desktop's has nowhere to go.
			//
			// Each arrow key moves the natural border outward (expand only)
			switch (key.Key)
			{
				case ConsoleKey.UpArrow:
					if (!dirs.HasFlag(ResizeBorderDirections.TopExpand)) return false;
					if (w.Top > 0) _context.Positioning.ResizeWindowTo(w, w.Left, w.Top - 1, w.Width, w.Height + 1);
					return true;

				case ConsoleKey.DownArrow:
					if (!dirs.HasFlag(ResizeBorderDirections.BottomExpand)) return false;
					if (w.Top + w.Height < desktop.Height) _context.Positioning.ResizeWindowTo(w, w.Left, w.Top, w.Width, w.Height + 1);
					return true;

				case ConsoleKey.LeftArrow:
					if (!dirs.HasFlag(ResizeBorderDirections.LeftExpand)) return false;
					if (w.Left > 0) _context.Positioning.ResizeWindowTo(w, w.Left - 1, w.Top, w.Width + 1, w.Height);
					return true;

				case ConsoleKey.RightArrow:
					if (!dirs.HasFlag(ResizeBorderDirections.RightExpand)) return false;
					if (w.Left + w.Width < desktop.Width) _context.Positioning.ResizeWindowTo(w, w.Left, w.Top, w.Width + 1, w.Height);
					return true;

				default:
					return false;
			}
		}

		/// <summary>
		/// Handles start menu keyboard shortcut.
		/// Iterates all StartMenuElements across panels; first matching shortcut wins.
		/// </summary>
		private bool HandleStartMenuShortcut(ConsoleKeyInfo key)
		{
			foreach (var element in GetAllStartMenuElements())
			{
				if (key.Key == element.ShortcutKey && key.Modifiers == element.ShortcutModifiers)
				{
					element.Show();
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Collects all StartMenuElements from both panels.
		/// </summary>
		private IEnumerable<Panel.StartMenuElement> GetAllStartMenuElements()
		{
			var panelService = _context.PanelStateService;
			if (panelService.TopPanel != null)
			{
				foreach (var el in panelService.TopPanel.FindAllElements<Panel.StartMenuElement>())
					yield return el;
			}
			if (panelService.BottomPanel != null)
			{
				foreach (var el in panelService.BottomPanel.FindAllElements<Panel.StartMenuElement>())
					yield return el;
			}
		}

		/// <summary>
		/// Handles Alt+1-9 window selection by index.
		/// </summary>
		private bool HandleAltInput(ConsoleKeyInfo key)
		{
			if (key.KeyChar >= (char)ConsoleKey.D1 && key.KeyChar <= (char)ConsoleKey.D9)
			{
				// Get only top-level windows to match what's displayed in bottom status bar
				var topLevelWindows = _context.Windows.Values
					.Where(w => w.ParentWindow == null && w.ShowInTaskbar)
					.OrderBy(w => w.CreationOrder)
					.ToList();

				int index = key.KeyChar - (char)ConsoleKey.D1;
				if (index < topLevelWindows.Count)
				{
					var newActiveWindow = topLevelWindows[index];
					_context.SetActiveWindow(newActiveWindow);
					if (newActiveWindow.State == WindowState.Minimized)
						newActiveWindow.State = WindowState.Normal;
					return true;
				}
			}
			return false;
		}

		#endregion

		#region Mouse Event Propagation

		/// <summary>
		/// Handles window click for activation and mouse event propagation.
		/// </summary>
		private void HandleWindowClick(Window window, List<MouseFlags> flags, Point point)
		{
			// Block clicks on windows that are blocked by a modal — flash the modal instead
			var blockingModal = _context.ModalStateService.GetBlockingModal(window);
			if (blockingModal != null)
			{
				_windowStateService.FlashWindow(blockingModal);
				return;
			}

			if (window != _context.ActiveWindow)
			{
				// Window is not active - activate it
				_context.SetActiveWindow(window);
			}
			else
			{
				// Window is already active - propagate the click event
				PropagateMouseEventToWindow(window, flags, point);
			}
		}

		/// <summary>
		/// Propagates a mouse event to the specified window.
		/// </summary>
		private void PropagateMouseEventToWindow(Window window, List<MouseFlags> flags, Point point)
		{
			// Calculate window-relative coordinates
			var windowPosition = GeometryHelpers.TranslateToRelative(window, point, _context.DesktopUpperLeft.Y);

			// Create mouse event arguments
			var mouseArgs = new Events.MouseEventArgs(
				flags,
				windowPosition, // This will be recalculated for control-relative coordinates in the window
				point, // Absolute desktop coordinates
				windowPosition, // Window-relative coordinates
				window
			);

			// Propagate to the window
			window.EventDispatcher?.ProcessMouseEvent(mouseArgs);
		}

		#endregion

		#region Properties (Delegation to Services)

		/// <summary>Delegation to WindowStateService.IsDragging</summary>
		private bool IsDragging => _windowStateService.IsDragging;

		/// <summary>Delegation to WindowStateService.IsResizing</summary>
		private bool IsResizing => _windowStateService.IsResizing;

		/// <summary>Combines drag and resize window into single property</summary>
		private Window? DragWindow => IsDragging ? _windowStateService.CurrentDrag?.Window :
			(IsResizing ? _windowStateService.CurrentResize?.Window : null);

		#endregion
	}
}
