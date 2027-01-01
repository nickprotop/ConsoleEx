// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Themes;
using Size = SharpConsoleUI.Helpers.Size;

namespace SharpConsoleUI.Drivers
{
	/// <summary>
	/// Specifies the rendering mode for console output.
	/// </summary>
	public enum RenderMode
	{
		/// <summary>
		/// Retired. Renders the same way as <see cref="Buffer"/>.
		/// </summary>
		/// <remarks>
		/// This was an unbuffered path from before the compositor existed, kept then as a
		/// way to check the system end to end without double buffering in the way. The
		/// compositor has been the only rendering foundation for a long time, and the
		/// unbuffered path had drifted: it flickered, it retained nothing to screenshot or
		/// diff, and two of its own write paths disagreed about whether text decorations
		/// survived.
		/// <para>
		/// The value remains so that existing code keeps compiling, and selects buffered
		/// rendering. Nothing needs to change; <see cref="Buffer"/> says the same thing
		/// more clearly.
		/// </para>
		/// </remarks>
		[Obsolete("Renders as Buffer. Pass RenderMode.Buffer instead.")]
		Direct,

		/// <summary>
		/// Double-buffered rendering: the only mode.
		/// </summary>
		/// <remarks>
		/// Changes accumulate in a buffer and reach the terminal in one pass, with only the
		/// cells that actually changed rewritten. This is what every application gets.
		/// </remarks>
		Buffer
	}

	/// <summary>
	/// Provides a cross-platform console driver implementation.
	/// </summary>
	/// <remarks>
	/// <para>
	/// <b>Windows:</b> Uses .NET Console APIs with Win32 console mode configuration for
	/// virtual terminal input/output and mouse reporting.
	/// </para>
	/// <para>
	/// <b>Unix:</b> Bypasses .NET's Console infrastructure entirely,
	/// using raw libc I/O for both input (read from stdin fd 0) and output (write to stdout fd 1).
	/// Terminal is put into raw mode via tcgetattr/tcsetattr (cfmakeraw equivalent), and an
	/// alternate screen buffer is used for clean display. Console.Out is redirected to /dev/null
	/// to prevent .NET runtime code from touching stdout. Window size is queried via ioctl
	/// TIOCGWINSZ instead of Console.WindowWidth/Height. SIGINT/SIGTSTP are suppressed via
	/// signal() instead of Console.TreatControlCAsInput.
	/// </para>
	/// <para>
	/// <b>Why:</b> .NET's ConsolePal.Unix calls tcsetattr on every Console.ReadKey, Console.SetCursorPosition,
	/// Console.CursorVisible, and even Console.OutputEncoding access. Each tcsetattr briefly toggles
	/// the ECHO flag, creating windows where raw mouse/keyboard ANSI sequences leak to the screen.
	/// The only reliable fix is to never touch any Console.* property on the hot path.
	/// </para>
	/// <para>
	/// <b>Approach inspired by Terminal.Gui v2</b> (https://github.com/gui-cs/Terminal.Gui),
	/// which solved the same problem in their Unix NetDriver by using raw file descriptor I/O
	/// and avoiding all .NET Console APIs on Unix. Key techniques adopted: reading from stdin fd 0
	/// directly (not /dev/tty, to avoid byte competition with .NET's internal fd 0 reader),
	/// tcflush to clear pending input, and alternate screen buffer usage.
	/// </para>
	/// </remarks>
	public class NetConsoleDriver : IConsoleDriver, IGraphicsProtocol
	{
		private const uint DISABLE_NEWLINE_AUTO_RETURN = 8;

		/// <summary>Safety cap on bracketed-paste payload chars on the Windows ReadKey path, so a
		/// missing ESC[201~ end marker can never hang the input loop. ~1 MiB of text.</summary>
		private const int MaxBracketedPasteChars = 1_048_576;

		/// <summary>Safety cap on the parameter/intermediate bytes of a single CSI/SS3 sequence on
		/// the Windows ReadKey path, so a malformed sequence can't grow the buffer unbounded.</summary>
		internal const int MaxAnsiSequenceChars = 64;

		/// <summary>Per-byte wait budget while collecting an in-flight CSI/SS3 sequence on the Windows
		/// ReadKey path. A bracketed-paste start marker (ESC[200~) can be split across console-input
		/// chunks, so the reader must wait briefly for the next byte instead of bailing the instant
		/// Console.KeyAvailable reads false — that premature bail garbled consecutive pastes (issue
		/// #42). Bounded so a genuine lone ESC[ (e.g. Alt+[) still terminates instead of hanging.</summary>
		private const int AnsiSequenceByteTimeoutMs = 50;
		private const uint ENABLE_ECHO_INPUT = 4;
		private const uint ENABLE_EXTENDED_FLAGS = 128;
		private const uint ENABLE_INSERT_MODE = 32;
		private const uint ENABLE_LINE_INPUT = 2;
		private const uint ENABLE_LVB_GRID_WORLDWIDE = 10;
		private const uint ENABLE_MOUSE_INPUT = 16;

		// Input modes.
		private const uint ENABLE_PROCESSED_INPUT = 1;

		// Output modes.
		private const uint ENABLE_PROCESSED_OUTPUT = 1;

		private const uint ENABLE_QUICK_EDIT_MODE = 64;
		private const uint ENABLE_VIRTUAL_TERMINAL_INPUT = 512;
		private const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 4;
		private const uint ENABLE_WINDOW_INPUT = 8;
		private const uint ENABLE_WRAP_AT_EOL_OUTPUT = 2;
		private const int STD_ERROR_HANDLE = -12;
		private const int STD_INPUT_HANDLE = -10;
		private const int STD_OUTPUT_HANDLE = -11;

		// CreateFile access/share/disposition flags, for opening the console device directly
		// (CONIN$/CONOUT$) when a standard stream is redirected. See ResolveWindowsConsoleHandle.
		private const uint GENERIC_READ = 0x80000000;
		private const uint GENERIC_WRITE = 0x40000000;
		private const uint FILE_SHARE_READ = 0x00000001;
		private const uint FILE_SHARE_WRITE = 0x00000002;
		private const uint OPEN_EXISTING = 3;
		private static readonly nint INVALID_HANDLE_VALUE = -1;

		// ===== FIX TOGGLES =====

		private ConsoleWindowSystem? _consoleWindowSystem;
		private object _consoleLock = new object(); // Shared lock for thread-safe Console I/O (initialized to prevent race conditions)
		private bool _useDirectAnsi; // True on Unix when raw mode active — bypasses ConsolePal

		/// <summary>The raw tty reader, so Stop can end its auto-repeat.</summary>
		private Input.UnixStdinReader? _unixReader;
		private CancellationTokenSource? _rawInputCts;

		/// <summary>The task running the raw tty reader, so Stop can wait for it to leave the terminal.</summary>
		private Task? _inputTask;
		private readonly nint _errorHandle;
		private readonly nint _inputHandle;
		private readonly uint _originalErrorConsoleMode;
		private readonly uint _originalInputConsoleMode;
		private readonly uint _originalOutputConsoleMode;
		private readonly nint _outputHandle;

		// Console-device handles this driver opened itself (CONIN$/CONOUT$) because the matching
		// standard stream was redirected. Closed on cleanup; INVALID_HANDLE_VALUE when unused.
		private nint _ownedConInHandle = INVALID_HANDLE_VALUE;
		private nint _ownedConOutHandle = INVALID_HANDLE_VALUE;

		// Whether each handle is a real console whose mode we captured and must restore.
		private readonly bool _inputModeCaptured;

		/// <summary>Whether the Windows console is in the mode keys are read in.</summary>
		private bool _readingKeys;

		private readonly bool _outputModeCaptured;
		private readonly bool _errorModeCaptured;
		private ConsoleBuffer? _consoleBuffer;
		private ResizeWatch _resizeWatch = new(new Size(0, 0));
		private PosixSignalRegistration? _resizeSignal;
		private bool _running = false;
		private EventHandler? _processExitHandler;
		private UnhandledExceptionEventHandler? _unhandledExceptionHandler;

		/// <summary>Set once a dying process has begun putting the terminal back: nothing may draw after that.</summary>
		private volatile bool _terminalHandedBack;
		private volatile bool _hasStarted;

		/// <summary>
		/// Initializes a new instance of the <see cref="NetConsoleDriver"/> class with configuration options.
		/// </summary>
		/// <param name="options">Configuration options for the driver.</param>
		/// <exception cref="ArgumentNullException">
		/// Thrown when <paramref name="options"/> is null.
		/// </exception>
		/// <remarks>
		/// On Windows a redirected standard stream is not an error: the driver opens the console device
		/// (<c>CONIN$</c>/<c>CONOUT$</c>) instead, so the UI reaches the terminal while the redirected
		/// stream keeps carrying the caller's data.
		/// </remarks>
		/// <exception cref="PlatformNotSupportedException">
		/// Windows only, when stdin or stdout is redirected. See <see cref="ThrowIfWindowsStdioRedirected"/>.
		/// </exception>
		public NetConsoleDriver(NetConsoleDriverOptions options)
		{
			Options = options ?? throw new ArgumentNullException(nameof(options));

			// Buffered rendering, whatever was asked for. The retired mode remains a legal
			// value so existing code compiles; resolving it here means the rest of the
			// driver has one path rather than two, and callers who never looked at this
			// enum get the behaviour they already expected.
			RenderMode = RenderMode.Buffer;

			// Refuse redirected stdio on Windows before touching Console at all — see the method.
			ThrowIfWindowsStdioRedirected();

			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				// Windows: safe to use Console.* APIs
				Console.OutputEncoding = Encoding.UTF8;
				// Force UTF-8 on input too: without this, Console.ReadKey decodes pasted/typed
				// non-ASCII via the legacy console input code page, garbling Cyrillic/CJK (issue
				// #42). Wrapped in try/catch because some hosts (redirected stdin, certain
				// terminals) reject setting InputEncoding — copy/paste of ASCII must still work.
				try { Console.InputEncoding = Encoding.UTF8; } catch { /* best-effort */ }
			}
			else
			{
				// Unix: avoid ALL Console.* calls to prevent ConsolePal initialization
				SuppressUnixSignal(SigInt);
				SuppressUnixSignal(SuspendSignal(OperatingSystem.IsLinux()));
			}

			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				// Resolve the input handle. When stdin is redirected (a pipe or file, as in
				// `type data.txt | app`), the standard handle is not a console and console-mode calls
				// against it fail — so fall back to the console device, CONIN$. This mirrors what the
				// Unix path does with /dev/tty: the UI talks to the terminal while the redirected
				// stream stays free to carry the script's data.
				_inputHandle = ResolveWindowsConsoleHandle(
					STD_INPUT_HANDLE, "CONIN$", GENERIC_READ | GENERIC_WRITE, ref _ownedConInHandle);

				if (GetConsoleMode(_inputHandle, out uint mode))
				{
					_originalInputConsoleMode = mode;
					_inputModeCaptured = true;

					// Whether the console takes VT input is worth knowing rather than guessing: with it OFF
					// the console reports ControlKeyState itself and Ctrl+Shift+letter works through the
					// legacy path, while with it ON that state is zeroed and only win32-input-mode can
					// carry the modifier. Two different mechanisms behind the same outcome, so the flag is
					// recorded for diagnostics.
					//
					// Only tried here, and put back. Start changes the mode: until then the application
					// may still ask a question with Console.ReadLine.
					VirtualTerminalInputEnabled = SetConsoleMode(_inputHandle, mode | ENABLE_VIRTUAL_TERMINAL_INPUT)
						&& GetConsoleMode(_inputHandle, out uint after)
						&& (after & ENABLE_VIRTUAL_TERMINAL_INPUT) != 0;
					SetConsoleMode(_inputHandle, mode);
				}

				// stderr is only ever written to; it is never reopened against the console device,
				// because a redirected stderr is a deliberate choice by the caller (2> log.txt).
				// Read before stdout is changed: both are usually the same console, and the mode saved
				// here is the one restored last.
				_errorHandle = GetStdHandle(STD_ERROR_HANDLE);
				if (GetConsoleMode(_errorHandle, out uint errorMode))
				{
					_originalErrorConsoleMode = errorMode;
					_errorModeCaptured = true;
				}

				_outputHandle = ResolveWindowsConsoleHandle(
					STD_OUTPUT_HANDLE, "CONOUT$", GENERIC_READ | GENERIC_WRITE, ref _ownedConOutHandle);

				if (GetConsoleMode(_outputHandle, out mode))
				{
					_originalOutputConsoleMode = mode;
					_outputModeCaptured = true;
				}

				// Only captured here, like the input mode above. Start applies the drawing
				// modes: a program that is ended with Ctrl+C before Run never reaches the
				// ProcessExit cleanup, so changing the output mode in the constructor left
				// the parent console with VT processing and DISABLE_NEWLINE_AUTO_RETURN
				// still on (issue #112). Until Start, the application may still print
				// normally and expect the shell's mode.
			}

			_consoleKeys = new Input.PassedOnSequenceReader(
				new Input.WindowsConsoleKeySource(_inputHandle, AnsiSequenceByteTimeoutMs));

			// Register process exit handler for emergency cleanup
			_processExitHandler = OnProcessExit;
			AppDomain.CurrentDomain.ProcessExit += _processExitHandler;

			// An unhandled exception ends the process without raising ProcessExit.
			_unhandledExceptionHandler = OnUnhandledException;
			AppDomain.CurrentDomain.UnhandledException += _unhandledExceptionHandler;

			// Nor does a Ctrl+C or Ctrl+Break signal on Windows (issue #128).
			if (OperatingSystem.IsWindows())
				WindowsSignalExit.Ending += HandBackTerminal;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="NetConsoleDriver"/> class with a specific render mode.
		/// </summary>
		/// <param name="renderMode">The rendering mode to use. Defaults to <see cref="RenderMode.Buffer"/>.</param>
		/// <exception cref="ApplicationException">
		/// Thrown when console mode configuration fails on Windows platforms.
		/// </exception>
		public NetConsoleDriver(RenderMode renderMode = RenderMode.Buffer)
			: this(new NetConsoleDriverOptions { RenderMode = renderMode })
		{
		}

		/// <inheritdoc/>
		public event EventHandler<ConsoleKeyInfo>? KeyPressed;

		internal event Action<KeyInputEvent>? KeyTransition;
		private AnsiInputParser? _rawParser;

		/// <summary>Requests distinct key transitions only for controls that consume them.</summary>
		/// <remarks>Keep ordinary text input in the default terminal mode. Pop before leaving the alternate screen.</remarks>
		/// <param name="enabled">True while the focused control needs release events.</param>
		internal void SetKeyReporting(bool enabled)
		{
			if (_useDirectAnsi)
				_rawParser?.KeyboardReporting.Update(enabled, TerminalRawMode.WriteStdout);
		}

		/// <inheritdoc/>
		public event EventHandler<string>? Paste;

		/// <inheritdoc />
		public event EventHandler<UnrecognizedInputEventArgs>? UnrecognizedInput;

		/// <inheritdoc/>
		public event EventHandler<Core.TerminalFocusEventArgs>? FocusChanged;

		/// <inheritdoc/>
		public event IConsoleDriver.MouseEventHandler? MouseEvent;

		/// <inheritdoc/>
		public event EventHandler<Size>? ScreenResized;

		/// <summary>
		/// Gets the driver configuration options.
		/// </summary>
		public NetConsoleDriverOptions Options { get; }

		/// <summary>
		/// Gets the rendering mode for console output.
		/// </summary>
		/// <value>The current render mode.</value>
		/// <remarks>
		/// The render mode is set during driver construction and cannot be changed afterward.
		/// </remarks>
		public RenderMode RenderMode { get; }

		/// <summary>
		/// Whether direct ANSI mode is active (bypassing ConsolePal).
		/// </summary>
		internal bool UseDirectAnsi => _useDirectAnsi;

		/// <summary>Reads the terminal size and reports whether a fallback had to stand in for it.</summary>
		private (Size Size, bool Substituted) ReadScreenSize()
		{
			if (_useDirectAnsi)
			{
				var (w, h, substituted) = TerminalRawMode.GetWindowSize();
				return (new Size(w, h), substituted);
			}

			var (cw, ch, consoleSubstituted) = TerminalRawMode.UsableWindowSize(Console.WindowWidth, Console.WindowHeight);
			return (new Size(cw, ch), consoleSubstituted);
		}

		/// <inheritdoc/>
		public Size ScreenSize => ReadScreenSize().Size;

		/// <summary>
		/// Restores the console to its original configuration.
		/// </summary>
		/// <remarks>
		/// On Windows, this restores the original console modes for whichever of the input, output, and
		/// error handles were real consoles, and closes any console device the driver opened itself.
		/// Failures are ignored: this runs while tearing down, where throwing would leave the terminal
		/// unrestored. Called automatically by <see cref="Stop"/>.
		/// </remarks>
		public void Cleanup()
		{
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				// Restore only the modes actually captured: a redirected handle never had one, and
				// this runs on the teardown path, where throwing would leave the terminal unrestored.
				if (_inputModeCaptured)
					SetConsoleMode(_inputHandle, _originalInputConsoleMode);

				if (_outputModeCaptured)
					SetConsoleMode(_outputHandle, _originalOutputConsoleMode);

				if (_errorModeCaptured)
					SetConsoleMode(_errorHandle, _originalErrorConsoleMode);

				// Release console devices this driver opened itself.
				if (_ownedConInHandle != INVALID_HANDLE_VALUE)
				{
					CloseHandle(_ownedConInHandle);
					_ownedConInHandle = INVALID_HANDLE_VALUE;
				}

				if (_ownedConOutHandle != INVALID_HANDLE_VALUE)
				{
					CloseHandle(_ownedConOutHandle);
					_ownedConOutHandle = INVALID_HANDLE_VALUE;
				}
			}
		}

		/// <inheritdoc/>
		public void Initialize(ConsoleWindowSystem windowSystem)
		{
			_consoleWindowSystem = windowSystem ?? throw new ArgumentNullException(nameof(windowSystem));
			_consoleLock = windowSystem.ConsoleLock;
		}

		/// <inheritdoc/>
		public void Clear()
		{
			_consoleBuffer?.Clear();
		}

		/// <inheritdoc/>
		public void InvalidateFrontBuffer()
		{
			if (RenderMode == RenderMode.Buffer)
				_consoleBuffer?.InvalidateFrontBuffer();
		}

		/// <inheritdoc/>
		public void Flush()
		{
			if (RenderMode.Buffer == RenderMode)
			{
				_consoleBuffer?.Render();
			}
		}

		/// <inheritdoc/>
		public void Start()
		{
			var log = _consoleWindowSystem?.LogService;
			if (log?.IsLevelEnabled(Logging.LogLevel.Debug) == true)
				log.LogDebug(
					$"Driver starting (OS={RuntimeInformation.OSDescription}, Arch={RuntimeInformation.ProcessArchitecture}, RenderMode={RenderMode})",
					"Driver");

			// Unix always uses raw mode to bypass ConsolePal
			bool isUnix = !RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
			_useDirectAnsi = isUnix;
			_hasStarted = true;

			// The Windows drawing modes are applied here, not in the constructor (issue #112),
			// and before anything is drawn or written.
			if (!isUnix)
				ApplyDrawingModes();

			// A title or pointer shape set before Start was held back rather than written
			// without VT processing, where it would have printed as text. Apply it now.
			ApplyPendingTitleAndPointer();

			// Enter raw mode before creating console buffer (so ioctl is available)
			if (_useDirectAnsi)
			{
				if (!TerminalRawMode.EnterRawMode())
				{
					_useDirectAnsi = false; // Fallback to ConsolePal if raw mode fails
					log?.LogWarning("Raw mode failed to enter — falling back to ConsolePal", "Driver");
				}
				else
				{
					log?.LogDebug("Raw terminal mode active — ConsolePal bypassed on hot path", "Driver");
				}
			}

			var (screenSize, sizeSubstituted) = ReadScreenSize(); // Uses ioctl if _useDirectAnsi
			if (sizeSubstituted)
				log?.LogWarning($"The terminal reports no usable size; using {screenSize.Width}x{screenSize.Height}", "Driver");
			log?.LogDebug($"Terminal size: {screenSize.Width}x{screenSize.Height}", "Driver");

			if (RenderMode.Buffer == RenderMode)
			{
				_consoleBuffer = new ConsoleBuffer(screenSize.Width, screenSize.Height, _consoleWindowSystem?.Options, _consoleLock);
				_consoleBuffer.SynchronizedOutput = Options.SynchronizedOutput;

				// Connect diagnostics if enabled
				if (_consoleWindowSystem?.RenderingDiagnostics != null)
				{
					_consoleBuffer.Diagnostics = _consoleWindowSystem.RenderingDiagnostics;
				}
			}

			_running = true;

			// Hide cursor via service (if available) or directly
			if (_consoleWindowSystem != null)
			{
				_consoleWindowSystem.CursorStateService.HideCursor();
				_consoleWindowSystem.CursorStateService.ApplyCursorToConsole(screenSize.Width, screenSize.Height);
			}
			else
			{
				SetCursorVisible(false);
			}


			// Enter alternate screen buffer (like Terminal.Gui v2)
			// Provides clean slate and separates our output from the main screen
			if (_useDirectAnsi)
			{
				WriteOutput("\x1b[?1049h");
			}

			// Enable mouse reporting: basic -> SGR encoding -> tracking modes
			// Note: urxvt mode (1015) is intentionally NOT enabled — Kitty and Ghostty
			// switch from SGR to urxvt encoding when 1015 is set after 1006, producing
			// events the parser cannot decode. SGR (1006) is the superior protocol.
			WriteOutput("\x1b[?1000h");  // Enable basic mouse reporting
			WriteOutput("\x1b[?1006h");  // Enable SGR extended mouse mode
			WriteOutput("\x1b[?1002h");  // Enable button event tracking (drag mode)
			WriteOutput("\x1b[?1003h");  // Enable any event mouse (motion tracking)

			// win32-input-mode: ask the terminal to report the raw console key record instead of
			// translating it to legacy ANSI. Windows only, because it is a Windows console protocol.
			//
			// This is the ONLY way to tell Ctrl+Shift+O from Ctrl+O there: conhost zeroes
			// ControlKeyState on the legacy path once ENABLE_VIRTUAL_TERMINAL_INPUT is set, and the
			// control byte 0x0F is identical for both chords (issue #95).
			//
			// Nothing is probed, and nothing depends on the answer. Windows Terminal and WezTerm
			// honour it, and so does classic conhost on Windows 11 - measured with KeyProbe under
			// conhost.exe itself, VT input ON, Ctrl+O and Ctrl+Shift+O distinct. A terminal that
			// ignores it simply keeps sending what it sent before, which the parser still decodes.
			// The fallback is therefore the ABSENCE of a change rather than a second code path.
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				StartReadingKeys();
				WriteOutput("\x1b[?9001h");
			}

			// Disable autowrap to prevent terminal scroll when writing to bottom-right corner
			WriteOutput("\x1b[?7l");

			// Enable bracketed paste so terminal-native paste is delivered as one atomic block
			// (recognized via ESC[200~ .. ESC[201~) instead of key-by-key.
			WriteOutput("\x1b[?2004h");

			// Focus reporting, only when asked for and only where the reader decodes it.
			bool reportFocus = Options.ReportFocus && _useDirectAnsi;
			if (reportFocus)
				WriteOutput("\x1b[?1004h");

			// The kitty keyboard protocol, if asked for (Unix only: the Windows path decodes
			// win32-input-mode instead). Pushed, so stopping pops exactly what was pushed.
			if (_useDirectAnsi && Options.KeyboardEnableSequence is { } keyboardOn)
				WriteOutput(keyboardOn);

			// Detect SSH / tmux / screen, for the kitty graphics probe and the clipboard (OSC 52).
			Helpers.TerminalCapabilities.DetectClipboardEnvironment();

			// Probe terminal VS16 widening support before input loops start.
			// Uses DSR cursor position query to measure actual emoji width.
			ProbeTerminalCapabilities();

			// Wire the emitter so ClipboardHelper can route OSC 52 through this driver's locked output.
			Helpers.ClipboardHelper.RegisterOsc52Emitter(WriteClipboardOsc52);

			_resizeWatch = new ResizeWatch(screenSize);
			if (!OperatingSystem.IsWindows())
			{
				var watch = _resizeWatch;
				_resizeSignal = PosixSignalRegistration.Create(PosixSignal.SIGWINCH, _ => watch.Signal());
			}

			if (_useDirectAnsi)
			{
				// Unix: use raw /dev/tty reader — zero ConsolePal on hot path
				_rawInputCts = new CancellationTokenSource();
				var ttyStream = TerminalRawMode.TtyInputStream;
				if (ttyStream == null)
				{
					log?.LogWarning("TtyInputStream is null — input reader will not start", "Driver");
				}
				if (ttyStream != null)
				{
					var parser = _rawParser = new AnsiInputParser { ReportsFocus = reportFocus };
					var reader = new UnixStdinReader(ttyStream, parser, TerminalRawMode.CanWaitForInput() ? TerminalRawMode.WaitForInput : null);
					var cts = _rawInputCts;

					// Held so Stop can end the auto-repeat without waiting for the
					// read loop to notice. Cancelling the token does NOT interrupt a
					// running handler, so a button held across shutdown would otherwise
					// keep raising events on a stopped driver until the loop left.
					_unixReader = reader;

					// Disposed when the loop ends, so the auto-repeat cannot outlive
					// the reader that started it.
					_inputTask = Task.Run(() =>
					{
						using (reader) reader.ReadLoop(
						cts.Token,
						onKey: key => KeyPressed?.Invoke(this, key),
						onMouse: RaiseMouse,
						onPaste: text => Paste?.Invoke(this, text),
						continuousButtonPressedHandler: RepeatMouse,
						onFocus: focused => FocusChanged?.Invoke(this, new Core.TerminalFocusEventArgs(focused)),
						onUnknown: bytes => UnrecognizedInput?.Invoke(this, new UnrecognizedInputEventArgs(bytes)),
						onError: LogInputHandlerFailure,
						onTransition: key => KeyTransition?.Invoke(key));
					});
				}
			}
			else
			{
				// Windows or fallback: use Console.ReadKey-based InputLoop.
				// Note: bracketed paste (and thus the Paste event) is produced only by the
				// Unix raw-mode stdin reader above; this Console.ReadKey path never raises Paste.
				var inputTask = Task.Run(() => RunDriverLoop("Input", InputLoop));
			}

			var resizeTask = Task.Run(() => RunDriverLoop("Resize", ResizeLoop));
		}

		/// <summary>
		/// Puts the Windows output and error consoles in the mode drawing needs. Called from
		/// <see cref="Start"/> only: the constructor merely captures the shell's modes, so a
		/// program ended before <c>Run</c> leaves the console exactly as it found it (issue #112).
		/// <see cref="Cleanup"/> puts the shell's modes back.
		/// </summary>
		private void ApplyDrawingModes()
		{
			if (_outputModeCaptured)
				SetConsoleMode(_outputHandle, DrawingOutputMode(_originalOutputConsoleMode));

			if (_errorModeCaptured)
			{
				// Read again, now the output mode is set: stdout and stderr are usually the
				// same screen buffer and share one mode, so deriving the error mode from the
				// value saved in the constructor would turn VT processing back off (a shell
				// mode of 0x0003 would end at 0x000B). This mirrors the constructor's order.
				uint errorMode = GetConsoleMode(_errorHandle, out uint current)
					? current
					: _originalErrorConsoleMode;
				SetConsoleMode(_errorHandle, DrawingErrorMode(errorMode));
			}
		}

		/// <summary>The output mode for drawing: VT processing for escape sequences, and no
		/// automatic newline return, which would scroll the last line.</summary>
		/// <param name="shellMode">The mode the console was in.</param>
		internal static uint DrawingOutputMode(uint shellMode)
			=> shellMode | ENABLE_VIRTUAL_TERMINAL_PROCESSING | DISABLE_NEWLINE_AUTO_RETURN;

		/// <summary>The error mode for drawing: only the newline behaviour changes, because
		/// stderr is never written escape sequences by the driver. Applied to the mode read
		/// back after the output mode is set, so a shared screen buffer keeps VT processing.</summary>
		/// <param name="currentMode">The mode the error console is in when this is applied.</param>
		internal static uint DrawingErrorMode(uint currentMode)
			=> currentMode | DISABLE_NEWLINE_AUTO_RETURN;

		/// <summary>
		/// Puts the Windows console in the mode keys are read in. <see cref="Cleanup"/> puts the shell's
		/// mode back.
		/// </summary>
		private void StartReadingKeys()
		{
			if (!_inputModeCaptured) return;
			SetConsoleMode(_inputHandle, KeyReadingMode(_originalInputConsoleMode, VirtualTerminalInputEnabled));
			_readingKeys = true;
		}

		/// <summary>
		/// The input mode for reading keys one by one: with the mouse, with Ctrl+C as a key, and without
		/// line input. While that is on, Windows takes Ctrl+S as "pause the output": every write waits
		/// until another key is pressed, and both keys are lost.
		/// </summary>
		/// <param name="shellMode">The mode the console was in.</param>
		/// <param name="vtInput">Whether the console takes VT input. One that does not still works, with
		/// a poorer input encoding.</param>
		internal static uint KeyReadingMode(uint shellMode, bool vtInput)
		{
			// Echo is only allowed together with line input.
			uint mode = (shellMode | ENABLE_MOUSE_INPUT) & ~(ENABLE_PROCESSED_INPUT | ENABLE_LINE_INPUT | ENABLE_ECHO_INPUT);
			return vtInput ? mode | ENABLE_VIRTUAL_TERMINAL_INPUT : mode;
		}

		/// <summary>
		/// Called once the terminal was told to stop reporting. Throws away what it reported until then,
		/// such as the release of the key that quit the application, so the shell does not show it as text.
		/// Unix does the same when it leaves raw mode.
		/// </summary>
		private void DiscardLateInput()
		{
			if (!_readingKeys) return;
			_readingKeys = false;
			Thread.Sleep(Configuration.SystemDefaults.ExitInputWaitMs);
			FlushConsoleInputBuffer(_inputHandle);
		}

		/// <summary>Waits, within a limit, for the input reader to finish.</summary>
		/// <param name="reader">The reader task; null when no raw reader runs.</param>
		/// <param name="limit">The longest time to wait.</param>
		/// <remarks>Does nothing when called from the reader itself, which cannot wait for its own end.</remarks>
		internal static void WaitForReader(Task? reader, TimeSpan limit)
		{
			if (reader == null || Task.CurrentId == reader.Id)
				return;

			// A reader that failed is finished too; its fault is not Stop's to report.
			try { reader.Wait(limit); } catch (AggregateException) { }
		}

		/// <inheritdoc/>
		public void Stop()
		{
			_running = false;

			_resizeSignal?.Dispose();
			_resizeSignal = null;

			// Cancel raw input reader if active
			try { _rawInputCts?.Cancel(); } catch { }

			// Do not hand the terminal back while the reader may still take bytes from it.
			WaitForReader(_inputTask, TimeSpan.FromMilliseconds(Configuration.SystemDefaults.InputReaderStopWaitMs));
			if (_inputTask is { IsCompleted: false })
				_consoleWindowSystem?.LogService?.LogDebug("Input reader still running after Stop", "Driver");
			_inputTask = null;

			// SequenceHelper's click/press state is process-wide. Clearing it here stops any
			// continuous-press loop still running against this driver's callback, and prevents a
			// driver created later in the same process from inheriting a half-finished click.
			try { Helpers.SequenceHelper.Reset(); } catch { }

			// The Unix side's equivalent. SequenceHelper.Reset only reaches the
			// Windows adapter's repeat; this one belongs to the raw reader.
			try { _unixReader?.Dispose(); } catch { }
			_unixReader = null;

			bool wasDirectAnsi = _useDirectAnsi;

			// Give the shell back its title, pointer and cursor while output still goes to the terminal.
			SetKeyReporting(false);
			_rawParser = null;
			RestoreTitleAndPointer();
			ResetCursorShape();

			// Write cleanup sequences BEFORE restoring terminal (while raw write still works)
			if (_useDirectAnsi)
			{
				var mouseDisable =
					"\x1b[?1003l" +  // Disable any event mouse
					"\x1b[?1002l" +  // Disable button event tracking
					"\x1b[?1006l" +  // Disable SGR extended mouse mode
					"\x1b[?1000l";   // Disable basic mouse reporting

				// Disable mouse, show cursor, leave alternate screen — all via raw write
				TerminalRawMode.WriteStdout(mouseDisable);
				TerminalRawMode.WriteStdout(mouseDisable); // Second time
				TerminalRawMode.WriteStdout(mouseDisable); // Third time
				TerminalRawMode.WriteStdout("\x1b[?7h");   // Re-enable autowrap
				TerminalRawMode.WriteStdout("\x1b[0m");    // Reset ANSI attributes
				TerminalRawMode.WriteStdout("\x1b[?25h");  // Make cursor visible
				TerminalRawMode.WriteStdout("\x1b[?2004l"); // Disable bracketed paste
				TerminalRawMode.WriteStdout("\x1b[?1004l"); // Disable focus reporting
															// Leaving win32-input-mode on would hand the user's shell a key encoding it does
															// not speak; harmless on a terminal that never honoured the request.
				TerminalRawMode.WriteStdout("\x1b[?9001l"); // Disable win32-input-mode
				if (Options.KeyboardDisableSequence is { } keyboardOff)
					TerminalRawMode.WriteStdout(keyboardOff); // Pop the kitty keyboard protocol
				TerminalRawMode.WriteStdout("\x1b[?1049l"); // Leave alternate screen buffer
			}

			// Restore terminal from raw mode (restores termios + Console.Out)
			if (_useDirectAnsi)
			{
				TerminalRawMode.RestoreTerminal();
				_useDirectAnsi = false;
			}

			// Unregister emergency handler - we're doing proper cleanup now
			if (_processExitHandler != null)
			{
				AppDomain.CurrentDomain.ProcessExit -= _processExitHandler;
				_processExitHandler = null;
			}
			if (_unhandledExceptionHandler != null)
			{
				AppDomain.CurrentDomain.UnhandledException -= _unhandledExceptionHandler;
				_unhandledExceptionHandler = null;
			}
			if (OperatingSystem.IsWindows())
				WindowsSignalExit.Ending -= HandBackTerminal;

			// Post-restore cleanup via Console (now that Console.Out is back)
			var mouseDisablePost =
				"\x1b[?1003l" +
				"\x1b[?1002l" +
				"\x1b[?1006l" +
				"\x1b[?1000l";

			var cleanupSequence =
				mouseDisablePost +
				mouseDisablePost +
				mouseDisablePost +
				"\x1b[?7h" +
				"\x1b[0m" +
				"\x1b[?25h" +
				"\x1b[?2004l" +   // Disable bracketed paste
				"\x1b[?9001l" +   // Disable win32-input-mode
				"\n";

			// Write to /dev/tty on Unix
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ||
				RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ||
				RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD))
			{
				try
				{
					using var tty = new System.IO.FileStream("/dev/tty",
						System.IO.FileMode.Open,
						System.IO.FileAccess.Write,
						System.IO.FileShare.ReadWrite);
					var bytes = Encoding.UTF8.GetBytes(cleanupSequence);
					tty.Write(bytes, 0, bytes.Length);
					tty.Flush();
					tty.Write(bytes, 0, bytes.Length);
					tty.Flush();
				}
				catch
				{
					Console.Error.Write(cleanupSequence);
					Console.Error.Flush();
				}
			}
			else
			{
				Console.Error.Write(cleanupSequence);
				Console.Error.Flush();
			}

			// The terminal was put right above. Redirected, stdout is the application's own output, and
			// escape codes in it end up in somebody's file.
			bool stdoutIsTerminal = !Console.IsOutputRedirected;
			if (stdoutIsTerminal)
			{
				Console.Out.Write(cleanupSequence);
				Console.Out.Flush();
				Console.ResetColor();
			}

			Thread.Sleep(50);

			if (stdoutIsTerminal)
				Console.Clear();

			// Restore cursor visibility on shutdown
			SetCursorVisible(true);
			if (stdoutIsTerminal)
				ResetCursorShape();

			DiscardLateInput();

			// Last: with its own modes back, a console that does not process escape codes prints them.
			Cleanup();

			// Unregister the OSC 52 emitter so a stopped driver doesn't keep a dangling delegate.
			Helpers.ClipboardHelper.RegisterOsc52Emitter(null);

		}

		/// <inheritdoc/>
		public void SetCursorPosition(int x, int y)
		{
			if (_terminalHandedBack) return;
			int col = Math.Clamp(x + 1, 1, 9999);
			int row = Math.Clamp(y + 1, 1, 9999);
			if (_useDirectAnsi)
				WriteOutput($"\x1b[{row};{col}H");
			else
				Console.SetCursorPosition(Math.Max(0, x), Math.Max(0, y));
		}

		/// <inheritdoc/>
		public void SetCursorVisible(bool visible)
		{
			if (_terminalHandedBack) return;
			if (_useDirectAnsi)
				WriteOutput(visible ? "\x1b[?25h" : "\x1b[?25l");
			else
				Console.CursorVisible = visible;
		}

		internal static int DecscusrCode(Core.CursorShape shape, Core.CursorBlink blink)
		{
			if (blink == Core.CursorBlink.TerminalDefault) return 0;
			bool blinking = blink == Core.CursorBlink.Blinking;
			return shape switch
			{
				Core.CursorShape.Block => blinking ? 1 : 2,
				Core.CursorShape.Underline => blinking ? 3 : 4,
				Core.CursorShape.VerticalBar => blinking ? 5 : 6,
				_ => blinking ? 1 : 2,
			};
		}

		/// <inheritdoc/>
		public void SetCursorShape(Core.CursorShape shape)
		{
			SetCursorShape(shape, Options.CursorBlink);
		}

		/// <inheritdoc/>
		public void SetCursorShape(Core.CursorShape shape, Core.CursorBlink blink)
		{
			if (_terminalHandedBack) return;
			int code = DecscusrCode(shape, blink);
			WriteOutput($"\x1b[{code} q");
		}

		/// <inheritdoc/>
		public void ResetCursorShape()
		{
			// Redirected, stdout is the application's own output and not the terminal.
			if (!_useDirectAnsi && Console.IsOutputRedirected) return;
			WriteOutput("\x1b[0 q");
		}

		/// <inheritdoc/>
		public void WriteRaw(string sequence)
		{
			if (string.IsNullOrEmpty(sequence)) return;
			lock (_consoleLock)
			{
				WriteOutput(sequence);
			}
		}

		private bool _titleSaved;
		private string? _savedWindowsTitle;
		private bool _pointerSet;
		private string? _pendingTitle;
		private bool _hasPendingTitle;
		private string? _pendingPointerShape;
		private bool _hasPendingPointerShape;

		/// <inheritdoc/>
		public void SetTitle(string? title)
		{
			lock (_consoleLock)
			{
				// Before Start there is no VT processing on Windows yet, so the sequence
				// would print as text. Hold it and let Start apply it.
				if (!_hasStarted)
				{
					_pendingTitle = title;
					_hasPendingTitle = title != null;
					return;
				}

				if (title == null)
				{
					if (_titleSaved)
					{
						if (_savedWindowsTitle != null)
							Console.Title = _savedWindowsTitle;
						else
							WriteOutput(TerminalSequences.PopTitle);
						_savedWindowsTitle = null;
						_titleSaved = false;
					}
					return;
				}

				if (!_titleSaved)
				{
					// Windows consoles accept OSC 2 but do not restore the title with CSI 23;2t.
					// Capture it once, before the first change, including an empty original title.
					if (OperatingSystem.IsWindows())
					{
						try { _savedWindowsTitle = Console.Title; }
						catch (IOException) { /* Fall back to the terminal's title stack. */ }
					}
					if (_savedWindowsTitle == null)
						WriteOutput(TerminalSequences.PushTitle);
					_titleSaved = true;
				}
				WriteOutput(TerminalSequences.Title(title));
			}
		}

		/// <inheritdoc/>
		public void SetPointerShape(string? shape)
		{
			string? sequence = TerminalSequences.PointerShape(shape);
			if (sequence == null) return;
			lock (_consoleLock)
			{
				// As SetTitle: held until Start, when VT processing is on.
				if (!_hasStarted)
				{
					_pendingPointerShape = shape;
					_hasPendingPointerShape = shape != null;
					return;
				}

				WriteOutput(sequence);
				_pointerSet = shape != null;
			}
		}

		/// <summary>Applies a title or pointer shape that was set before <see cref="Start"/>,
		/// once the drawing modes (and with them VT processing) are on.</summary>
		private void ApplyPendingTitleAndPointer()
		{
			string? title;
			bool hasTitle;
			string? shape;
			bool hasShape;
			lock (_consoleLock)
			{
				title = _pendingTitle;
				hasTitle = _hasPendingTitle;
				shape = _pendingPointerShape;
				hasShape = _hasPendingPointerShape;
				_pendingTitle = null;
				_hasPendingTitle = false;
				_pendingPointerShape = null;
				_hasPendingPointerShape = false;
			}

			if (hasTitle) SetTitle(title);
			if (hasShape) SetPointerShape(shape);
		}

		private void RestoreTitleAndPointer()
		{
			try
			{
				if (_pointerSet) SetPointerShape(null);
				if (_titleSaved) SetTitle(null);
			}
			catch { }
		}

		/// <inheritdoc/>
		public void WriteClipboardOsc52(string sequence)
		{
			if (string.IsNullOrEmpty(sequence)) return;
			lock (_consoleLock)
			{
				WriteOutput(sequence);
			}
		}

		/// <summary>
		/// Drains the Windows <see cref="Console.ReadKey(bool)"/> queue after an <c>ESC[200~</c>
		/// start marker, accumulating the pasted characters until the <c>ESC[201~</c> end marker,
		/// and returns the payload (markers stripped). Bounded by <see cref="MaxBracketedPasteChars"/>
		/// so a missing end marker cannot hang the loop. ReadKey blocks for the in-flight payload, so
		/// this does not gate on <see cref="Console.KeyAvailable"/> (which can briefly read false mid-paste).
		/// </summary>
		private string ReadBracketedPastePayload()
			=> ReadBracketedPastePayload(_consoleKeys);

		/// <summary>
		/// Reads a bracketed-paste payload from <paramref name="source"/> until the <c>ESC[201~</c> end
		/// marker, the size cap, or a gap in the input.
		/// </summary>
		/// <remarks>
		/// This runs while the input loop holds <c>_consoleLock</c>, which every writer to the console
		/// also takes — including the OSC 52 clipboard emitter on the UI thread. It must therefore
		/// always terminate. It previously called <c>Console.ReadKey(true)</c>, which blocks until a
		/// key arrives with no timeout: a start marker whose end marker never came (a truncated or
		/// malformed paste) parked the input thread here holding the lock, and the next copy blocked
		/// the UI thread behind it until the watchdog reported the application unresponsive.
		///
		/// <para>Uses the same gap-tolerant, time-bounded reader as the CSI path, which was already
		/// written to "terminate instead of hanging" for exactly this reason.</para>
		/// </remarks>
		internal static string ReadBracketedPastePayload(IConsoleKeySource source)
		{
			var sb = new StringBuilder();
			while (sb.Length < MaxBracketedPasteChars)
			{
				if (!source.TryReadKey(out var k))
					break; // No further bytes within the budget — the paste is over or was truncated.

				sb.Append(k.KeyChar);
				if (k.KeyChar == '_') ReplaceKeyReport(sb);
				if (TryExtractBracketedPaste(sb, out string payload))
					return payload;
			}

			// Cap or gap reached without an end marker: return whatever we have, stripping a trailing
			// partial marker.
			return StripPasteEndMarker(sb.ToString());
		}

		/// <summary>
		/// If <paramref name="buffer"/> ends with a win32-input-mode report, puts the character it types in
		/// its place. In that mode pasted text can arrive as key presses between the two markers.
		/// </summary>
		private static void ReplaceKeyReport(StringBuilder buffer)
		{
			int start = buffer.Length - 1;
			int earliest = Math.Max(0, buffer.Length - MaxAnsiSequenceChars);
			while (start > earliest && buffer[start] != '\x1b') start--;
			if (buffer[start] != '\x1b' || buffer[start + 1] != '[') return;

			const int introducer = 2; // ESC [
			string fields = buffer.ToString(start + introducer, buffer.Length - start - introducer - 1);
			if (!Input.AnsiInputParser.TryDecodeWin32Input(fields, out ConsoleKeyInfo? key)) return;

			buffer.Length = start;
			if (key is { KeyChar: not '\0' } typed) buffer.Append(typed.KeyChar);
		}

		/// <summary>
		/// Pure helper: if <paramref name="buffer"/> ends with the bracketed-paste end marker
		/// <c>ESC[201~</c>, sets <paramref name="payload"/> to the content before it and returns true.
		/// Kept static/parameterized so the marker logic is unit-testable without a live console.
		/// </summary>
		internal static bool TryExtractBracketedPaste(StringBuilder buffer, out string payload)
		{
			const string end = "\x1b[201~";
			if (buffer.Length >= end.Length)
			{
				bool match = true;
				for (int i = 0; i < end.Length; i++)
				{
					if (buffer[buffer.Length - end.Length + i] != end[i]) { match = false; break; }
				}
				if (match)
				{
					payload = buffer.ToString(0, buffer.Length - end.Length);
					return true;
				}
			}
			payload = string.Empty;
			return false;
		}

		/// <summary>Removes a trailing (possibly partial) <c>ESC[201~</c> end marker from a paste payload.</summary>
		internal static string StripPasteEndMarker(string text)
		{
			int esc = text.LastIndexOf('\x1b');
			if (esc >= 0 && "\x1b[201~".StartsWith(text.Substring(esc), StringComparison.Ordinal))
				return text.Substring(0, esc);
			return text;
		}

		/// <summary>
		/// Minimal key-input abstraction so the CSI/SS3 sequence reader can be unit-tested without a
		/// live console. <see cref="TryReadKey"/> waits up to a short budget for the next byte and
		/// returns false if none arrives, so a split sequence stays together while an incomplete one
		/// still terminates.
		/// </summary>
		internal interface IConsoleKeySource
		{
			bool TryReadKey(out ConsoleKeyInfo key);

			/// <summary>Whether something is waiting right now.</summary>
			bool KeyAvailable => true;
		}

		/// <summary>What the Windows input loop reads.</summary>
		private readonly Input.PassedOnSequenceReader _consoleKeys;

		/// <summary>
		/// Collects the parameter/intermediate/final bytes of a CSI/SS3 sequence after the initial
		/// <c>ESC[</c> (or <c>ESC O</c>) has already been read, appending each <see cref="ConsoleKeyInfo"/>
		/// to <paramref name="sequence"/> and returning the chars as a string. Reads via
		/// <see cref="IConsoleKeySource.TryReadKey"/>, which tolerates a transient gap between bytes —
		/// it must NOT bail the instant the next byte is momentarily unavailable, or a fast,
		/// back-to-back bracketed-paste start marker (<c>ESC[200~</c>) gets split and its payload leaks
		/// through the per-char parser and garbles (issue #42, consecutive-paste regression). Stops at
		/// the final byte (letter / <c>~</c> / <c>_</c> / CR / Tab) so it does not consume the paste payload, and
		/// is bounded by <see cref="MaxAnsiSequenceChars"/>.
		/// </summary>
		internal static string ReadAnsiSequence(IConsoleKeySource source, List<ConsoleKeyInfo> sequence)
		{
			var sb = new StringBuilder();
			while (sb.Length < MaxAnsiSequenceChars && source.TryReadKey(out var k))
			{
				sequence.Add(k);
				sb.Append(k.KeyChar);
				// '_' terminates a win32-input-mode report (ESC[Vk;Sc;Uc;Kd;Cs;Rc_), which contains
				// no letter and no '~' — without it this reads to MaxAnsiSequenceChars on every
				// keystroke and swallows whatever followed.
				if (char.IsLetter(k.KeyChar) || k.KeyChar == '~' || k.KeyChar == '_'
					|| k.KeyChar == '\r' || k.KeyChar == '\t')
					break;
			}
			return sb.ToString();
		}

		/// <inheritdoc/>
		public void SetNarrowCell(int x, int y, char character, Color fg, Color bg)
		{
			_consoleBuffer?.SetNarrowCell(x, y, character, fg, bg);
		}

		/// <inheritdoc/>
		public void FillCells(int x, int y, int width, char character, Color fg, Color bg)
		{
			_consoleBuffer?.FillCells(x, y, width, character, fg, bg);
		}

		/// <inheritdoc/>
		public void WriteBufferRegion(int destX, int destY, Layout.CharacterBuffer source, int srcX, int srcY, int width, Color fallbackBg)
		{
			_consoleBuffer?.SetCellsFromBuffer(destX, destY, source, srcX, srcY, width, fallbackBg);
		}

		/// <summary>
		/// Whether <c>ENABLE_VIRTUAL_TERMINAL_INPUT</c> is actually active on the console input
		/// handle. Always <c>false</c> off Windows, where the mode does not exist.
		/// </summary>
		/// <remarks>
		/// Diagnostic, not a switch: nothing branches on it. It tells apart two consoles that behave
		/// identically from the outside. With VT input OFF the console reports
		/// <c>ControlKeyState</c> itself, so Ctrl+Shift+letter arrives intact through the legacy
		/// path; with it ON that state is zeroed and the modifier survives only when the terminal
		/// honours win32-input-mode. Knowing which one is in play is the difference between a
		/// measurement and a guess when a key behaves differently on two Windows terminals.
		/// </remarks>
		public bool VirtualTerminalInputEnabled { get; private set; }

		/// <inheritdoc />
		public bool SupportsKittyGraphics => TerminalCapabilities.SupportsKittyGraphics;

		/// <inheritdoc />
		public void TransmitImage(uint imageId, byte[] pngData, int columns, int rows)
		{
			var chunks = Imaging.KittyProtocol.BuildTransmitChunks(imageId, pngData, columns, rows);
			lock (_consoleLock)
			{
				foreach (var chunk in chunks)
				{
					if (TerminalRawMode.IsRawModeActive)
						TerminalRawMode.WriteStdout(chunk);
					else
						Console.Write(chunk);
				}
			}
		}

		/// <inheritdoc />
		public void DeleteImage(uint imageId)
		{
			string cmd = Imaging.KittyProtocol.BuildDeleteCommand(imageId);
			lock (_consoleLock)
			{
				if (TerminalRawMode.IsRawModeActive)
					TerminalRawMode.WriteStdout(cmd);
				else
					Console.Write(cmd);
			}
		}

		/// <inheritdoc />
		public void TransmitRawRgb(uint imageId, byte[] rgbData, int pixelWidth, int pixelHeight, int columns, int rows)
		{
			var chunks = Imaging.KittyProtocol.BuildRawRgbTransmitChunks(imageId, rgbData, pixelWidth, pixelHeight, columns, rows);
			lock (_consoleLock)
			{
				foreach (var chunk in chunks)
				{
					if (TerminalRawMode.IsRawModeActive)
						TerminalRawMode.WriteStdout(chunk);
					else
						Console.Write(chunk);
				}
			}
		}

		/// <inheritdoc />
		public void UpdateRawRgbFrame(uint imageId, byte[] rgbData, int pixelWidth, int pixelHeight)
		{
			var chunks = Imaging.KittyProtocol.BuildRawRgbFrameUpdateChunks(imageId, rgbData, pixelWidth, pixelHeight);
			lock (_consoleLock)
			{
				foreach (var chunk in chunks)
				{
					if (TerminalRawMode.IsRawModeActive)
						TerminalRawMode.WriteStdout(chunk);
					else
						Console.Write(chunk);
				}
			}
		}

		/// <inheritdoc/>
		public long FrameNumber => _consoleBuffer?.FrameNumber ?? 0;

		/// <inheritdoc/>
		public Diagnostics.Snapshots.ConsoleBufferSnapshot? CaptureComposed() =>
			_consoleBuffer?.CaptureComposed();

		/// <summary>
		/// Gets the count of dirty characters in the rendering buffer.
		/// </summary>
		/// <returns>The number of dirty characters, or 0 if not using buffered rendering.</returns>
		public int GetDirtyCharacterCount()
		{
			return RenderMode == RenderMode.Buffer && _consoleBuffer != null
				? _consoleBuffer.GetDirtyCharacterCount()
				: 0;
		}

		/// <summary>
		/// Emergency cleanup handler called on process exit.
		/// </summary>
		/// <remarks>
		/// This handler ensures console cleanup even during forceful termination,
		/// crashes, or abnormal exits. Errors are swallowed since process is exiting.
		/// </remarks>
		private void OnProcessExit(object? sender, EventArgs e) => HandBackTerminal();

		/// <summary>
		/// Puts the terminal back when an exception nobody caught is about to end the process.
		/// </summary>
		private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
		{
			if (e.IsTerminating) HandBackTerminal();
		}

		/// <summary>Runs the emergency cleanup once, with the painting stopped.</summary>
		private void HandBackTerminal()
		{
			if (_terminalHandedBack) return;
			_terminalHandedBack = true;

			// Nothing to give back before Start, on any OS: the constructor only captures the
			// Windows console modes, and Start is what changes them (issue #112). The codes would
			// only end up in the output of a script that checked its input and stopped.
			if (!_hasStarted) return;

			try
			{
				// The other threads are still running. A frame under way finishes first; the next one
				// finds the buffer locked. Not waited for without end: the thread that is painting may
				// be the one that is stuck.
				if (_consoleBuffer is { } buffer) buffer.Lock = true;
				if (Monitor.TryEnter(_consoleLock, Configuration.SystemDefaults.ExitPaintWaitMs))
					Monitor.Exit(_consoleLock);

				EmergencyCleanup();
			}
			catch
			{
				// Ignore all errors during emergency cleanup - process is exiting anyway
			}
		}

		/// <summary>
		/// Performs minimal essential cleanup when process is terminating.
		/// </summary>
		/// <remarks>
		/// Only executes critical escape sequences to restore terminal state.
		/// Does not clear screen or perform complex operations.
		/// All errors are swallowed to ensure cleanup completes.
		/// </remarks>
		private void EmergencyCleanup()
		{
			try
			{
				SetKeyReporting(false);
				RestoreTitleAndPointer();
				ResetCursorShape();

				// Write cleanup via raw write BEFORE restoring terminal
				if (TerminalRawMode.IsRawModeActive)
				{
					var mouseDisable =
						"\x1b[?1003l\x1b[?1002l\x1b[?1006l\x1b[?1000l";
					try
					{
						TerminalRawMode.WriteStdout(mouseDisable);
						TerminalRawMode.WriteStdout("\x1b[?7h\x1b[0m\x1b[?25h");
						TerminalRawMode.WriteStdout("\x1b[?2004l"); // Disable bracketed paste
						TerminalRawMode.WriteStdout("\x1b[?1004l"); // Disable focus reporting
						if (Options.KeyboardDisableSequence is { } keyboardOff)
							TerminalRawMode.WriteStdout(keyboardOff); // Pop the kitty keyboard protocol
						TerminalRawMode.WriteStdout("\x1b[?9001l"); // Disable win32-input-mode
						TerminalRawMode.WriteStdout("\x1b[?1049l"); // Leave alternate screen
					}
					catch { }
				}

				// Restore terminal from raw mode
				TerminalRawMode.RestoreTerminal();

				var mouseDisablePost =
					"\x1b[?1003l\x1b[?1002l\x1b[?1006l\x1b[?1000l";

				var cleanupSequence =
					mouseDisablePost +
					mouseDisablePost +
					mouseDisablePost +
					"\x1b[?7h" +
					"\x1b[0m" +
					"\x1b[?25h" +
					"\x1b[?2004l" +   // Disable bracketed paste
					"\x1b[?9001l" +   // Disable win32-input-mode
					"\n";

				// Write to /dev/tty on Unix
				if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ||
					RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ||
					RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD))
				{
					try
					{
						using var tty = new System.IO.FileStream("/dev/tty",
							System.IO.FileMode.Open,
							System.IO.FileAccess.Write,
							System.IO.FileShare.ReadWrite);
						var bytes = Encoding.UTF8.GetBytes(cleanupSequence);
						tty.Write(bytes, 0, bytes.Length);
						tty.Flush();
						tty.Write(bytes, 0, bytes.Length);
						tty.Flush();
					}
					catch
					{
						Console.Error.Write(cleanupSequence);
						Console.Error.Flush();
					}
				}
				else
				{
					// There is no alternate screen to leave here. What the runtime prints next goes below
					// what is left of the application, not across it.
					cleanupSequence = "\x1b[9999;1H" + cleanupSequence;
					Console.Error.Write(cleanupSequence);
					Console.Error.Flush();
				}

				if (!Console.IsOutputRedirected)
				{
					Console.Out.Write(cleanupSequence);
					Console.Out.Flush();
					Console.ResetColor();

					try { Console.Out.Write("\x1b[?25h"); Console.Out.Flush(); } catch { }
				}

				Thread.Sleep(50);

				DiscardLateInput();
				Cleanup(); // Windows: the console modes the shell had
			}
			catch
			{
				// Swallow all errors - exiting anyway
			}
		}

		/// <summary>
		/// Writes output using raw libc write() when direct ANSI mode is active,
		/// or Console.Out.Write as fallback. Raw write completely bypasses .NET's
		/// Console/StreamWriter/SyncTextWriter infrastructure.
		/// </summary>
		/// <summary>Counts mouse events being dispatched right now.</summary>
		/// <remarks>
		/// Raising it is synchronous. The window system only queues the event, so what
		/// is counted here is the raising and any other subscriber's handler; the work
		/// a control does is counted where it is done, on the UI thread.
		/// </remarks>
		private readonly Core.WorkInFlight _mouseDispatch = new();

		/// <summary>Whether a mouse handler is running on any thread.</summary>
		public bool IsDispatchingMouse => _mouseDispatch.IsRunning;

		private void LogInputHandlerFailure(Exception ex) =>
			_consoleWindowSystem?.LogService?.LogError($"Input handler threw: {ex.Message}", ex, "Driver");

		/// <summary>
		/// Records a failure in a driver loop and says whether the loop should carry on.
		/// </summary>
		/// <param name="ex">What was thrown.</param>
		/// <param name="loop">Which loop, for the log.</param>
		/// <param name="consecutiveFailures">Failures since the loop last completed a pass.</param>
		private bool SurvivesLoopFailure(Exception ex, string loop, ref int consecutiveFailures)
		{
			consecutiveFailures++;
			_consoleWindowSystem?.LogService?.LogError($"{loop} loop failed: {ex.Message}", ex, "Driver");
			return consecutiveFailures < Configuration.SystemDefaults.MaxConsecutiveDriverLoopFailures;
		}

		/// <summary>
		/// Raises <see cref="MouseEvent"/>, counting the dispatch while it runs.
		/// </summary>
		/// <param name="flags">What the terminal reported.</param>
		/// <param name="position">Where, in cells.</param>
		/// <remarks>
		/// One place rather than the seven the invoke used to be spread across.
		/// A counter in seven places is seven chances to miss one; here it is a
		/// property of raising the event at all.
		/// </remarks>
		private void RaiseMouse(List<MouseFlags> flags, Point position)
		{
			// A subscriber of the driver's own event runs here, on the only thread reading the terminal
			// (or on the auto-repeat's). If it throws it loses its own event, not all input after it.
			try
			{
				_mouseDispatch.While(() => MouseEvent?.Invoke(this, flags, position));
			}
			catch (Exception ex)
			{
				LogInputHandlerFailure(ex);
			}
		}

		/// <summary>
		/// Raises the press of a button that is still held, unless mouse input is already waiting. Repeats
		/// that queued up behind a busy application would go on after the button had been let go.
		/// </summary>
		internal void RepeatMouse(MouseFlags button, Point position)
		{
			if (_consoleWindowSystem?.InputStateService.HasPendingMouse == true) return;
			RaiseMouse(new List<MouseFlags> { button }, position);
		}

		private void WriteOutput(string text)
		{
			if (_useDirectAnsi)
				TerminalRawMode.WriteStdout(text);
			else
				Console.Out.Write(text);
		}

		/// <summary>
		/// Probes the terminal to detect VS16 emoji widening support.
		/// Uses DSR cursor position query to measure actual rendering width.
		/// Must be called after raw/alternate screen setup, before input loops.
		/// </summary>
		private void ProbeTerminalCapabilities()
		{
			try
			{
				if (!_useDirectAnsi)
				{
					// Windows: always assume VS16 supported.
					// Windows Terminal and conhost (Win11+) both render VS16 emoji
					// as 2 columns. DSR probing via Console.In is unreliable on Windows
					// because escape sequence responses don't arrive as regular input.
					TerminalCapabilities.SetVS16Widening(true);
				}
				else
				{
					// Unix (Linux/macOS): probe via poll()+read() for actual terminal behavior.
					TerminalRawMode.FlushStdin();

					TerminalCapabilities.Probe(
						write: text => TerminalRawMode.WriteStdout(text),
						readByte: () => TerminalRawMode.ReadByteWithTimeout(150),
						overrides: Options.Capabilities);
				}

				_consoleWindowSystem?.LogService?.Log(
					Logging.LogLevel.Debug,
					$"Terminal VS16 widening: {(TerminalCapabilities.SupportsVS16Widening ? "supported" : "not supported")}",
					"Capabilities");
			}
			catch
			{
				// Probe failure is non-fatal — default to modern terminal assumption
			}
		}

		[DllImport("kernel32.dll")]
		private static extern bool GetConsoleMode(nint hConsoleHandle, out uint lpMode);

		[DllImport("kernel32.dll")]
		private static extern uint GetLastError();

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern nint GetStdHandle(int nStdHandle);

		[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
		private static extern nint CreateFileW(
			string lpFileName, uint dwDesiredAccess, uint dwShareMode, nint lpSecurityAttributes,
			uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

		[DllImport("kernel32.dll", SetLastError = true)]
		private static extern bool CloseHandle(nint hObject);

		[DllImport("kernel32.dll")]
		private static extern bool FlushConsoleInputBuffer(nint hConsoleInput);

		[DllImport("kernel32.dll")]
		private static extern bool SetConsoleMode(nint hConsoleHandle, uint dwMode);

		// Unix signal constants for direct suppression via libc signal()
		private const int SigInt = 2;     // Ctrl+C
		private const int SigTstpLinux = 20; // Ctrl+Z
		private const int SigTstpBsd = 18;   // Ctrl+Z on macOS and the BSDs, where 20 is SIGCHLD

		/// <summary>The number SIGTSTP has on this platform.</summary>
		/// <remarks>
		/// Ignoring 20 on macOS ignored SIGCHLD, which breaks waiting for child processes, and left
		/// Ctrl+Z suspending the application.
		/// </remarks>
		internal static int SuspendSignal(bool isLinux) => isLinux ? SigTstpLinux : SigTstpBsd;

		private static void SuppressUnixSignal(int signum)
		{
			try { _unixSignal(signum, new IntPtr(1)); } catch { }
		}

		[DllImport("libc", EntryPoint = "signal")]
		private static extern IntPtr _unixSignal(int signum, IntPtr handler);

		/// <summary>
		/// Refuses to construct a Windows driver over redirected standard streams.
		/// </summary>
		/// <remarks>
		/// On Windows this driver renders and reads input through the managed <see cref="Console"/>
		/// APIs — <c>ReadKey</c>, <c>KeyAvailable</c>, <c>Write</c>, the cursor and buffer APIs — and
		/// every one of them acts on the process's STANDARD handles. When those are redirected they
		/// refer to a pipe or a file rather than the console, so input cannot be read and UI frames
		/// would be written into the caller's data stream. The failures are not theoretical:
		/// <c>KeyAvailable</c> throws for redirected stdin, and <c>CursorVisible</c> throws for
		/// redirected stdout, neither with a helpful message.
		///
		/// <para>Unix does not have this problem because the driver never uses <see cref="Console"/>
		/// for UI there: it opens <c>/dev/tty</c>, writes to that fd directly, and points
		/// <see cref="Console.Out"/> at <see cref="TextWriter.Null"/> so the runtime cannot leak into
		/// the pipe. Giving Windows the same treatment means reading via <c>ReadConsoleInput</c> on
		/// <c>CONIN$</c> and writing to <c>CONOUT$</c> — a separate Windows I/O backend, not a patch.
		/// Until that exists, failing immediately with an explanation beats crashing later from a
		/// cursor call, or silently painting escape sequences into somebody's output file.</para>
		///
		/// <para>Redirecting stderr is unaffected: <c>2&gt; log.txt</c> is a normal choice and the
		/// driver only ever writes there.</para>
		/// </remarks>
		/// <exception cref="PlatformNotSupportedException">stdin or stdout is redirected on Windows.</exception>
		private static void ThrowIfWindowsStdioRedirected()
		{
			if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				return;

			bool stdinRedirected = Console.IsInputRedirected;
			bool stdoutRedirected = Console.IsOutputRedirected;

			if (!stdinRedirected && !stdoutRedirected)
				return;

			throw new PlatformNotSupportedException(
				"Piped or redirected stdin/stdout is not supported on Windows." + Environment.NewLine +
				Environment.NewLine +
				"SharpConsoleUI renders through the Windows console APIs, which act on the process's " +
				"standard handles. When those are redirected they refer to a pipe or file rather than " +
				"the console, so input cannot be read and UI output would be written into your data stream." +
				Environment.NewLine + Environment.NewLine +
				$"stdin redirected: {stdinRedirected}   stdout redirected: {stdoutRedirected}" +
				Environment.NewLine + Environment.NewLine +
				"Workarounds:" + Environment.NewLine +
				"  - Run without redirection." + Environment.NewLine +
				"  - Read the piped data yourself before constructing the window system." + Environment.NewLine +
				"  - Use Linux/macOS, where the driver opens /dev/tty and pipelines work fully.");
		}

		/// <summary>
		/// Returns a console handle for the given standard stream, falling back to the console device
		/// when that stream is redirected.
		/// </summary>
		/// <param name="stdHandle">The <c>STD_*_HANDLE</c> identifier to try first.</param>
		/// <param name="deviceName">The console device to open instead — <c>CONIN$</c> or <c>CONOUT$</c>.</param>
		/// <param name="access">Desired access for the device open.</param>
		/// <param name="ownedHandle">
		/// Receives the handle when this method opens the device itself, so cleanup can close it.
		/// </param>
		/// <remarks>
		/// A redirected standard stream (<c>type in.txt | app</c>, <c>app &gt; out.txt</c>) is a pipe or
		/// file, not a console, so console-mode calls against it fail. Opening <c>CONIN$</c>/<c>CONOUT$</c>
		/// reaches the terminal directly and leaves the redirected stream carrying the caller's data —
		/// the Windows counterpart of the Unix <c>/dev/tty</c> path in <see cref="Input.TerminalRawMode"/>.
		///
		/// <para>Falls back to the standard handle when no console is attached at all (a detached or
		/// service process): there is nothing better to return, and callers treat a non-console handle
		/// as "no mode to configure" rather than as an error.</para>
		///
		/// <para>Note: the redirected branch is currently unreachable, because
		/// <see cref="ThrowIfWindowsStdioRedirected"/> refuses that case first. It is kept because it is
		/// correct, costs nothing, and is the foundation a real Windows device backend would build on.
		/// The reachable path today is the no-console fallback.</para>
		/// </remarks>
		private static nint ResolveWindowsConsoleHandle(int stdHandle, string deviceName, uint access, ref nint ownedHandle)
		{
			nint handle = GetStdHandle(stdHandle);

			// Already a console: use it directly, exactly as before.
			if (handle != INVALID_HANDLE_VALUE && handle != 0 && GetConsoleMode(handle, out _))
				return handle;

			// Redirected. Reach the terminal through the console device instead.
			nint device = CreateFileW(
				deviceName, access, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, 0, 0);

			if (device != INVALID_HANDLE_VALUE && GetConsoleMode(device, out _))
			{
				ownedHandle = device;
				return device;
			}

			if (device != INVALID_HANDLE_VALUE)
				CloseHandle(device);

			// No console available (detached process, service, redirected CI runner). The caller
			// skips mode configuration; rendering degrades rather than throwing.
			return handle;
		}

		/// <summary>Runs a driver loop until the driver stops, resuming it after a failure.</summary>
		/// <remarks>
		/// These loops call application handlers and the console, and both can throw. Unguarded, one
		/// exception ended the loop's task unobserved: the application kept painting and never
		/// received another key, or never noticed another resize.
		/// </remarks>
		private void RunDriverLoop(string name, DriverLoop loop)
		{
			int consecutiveFailures = 0;
			while (_running)
			{
				try
				{
					loop(ref consecutiveFailures);
				}
				catch (Exception ex)
				{
					if (!_running || !SurvivesLoopFailure(ex, name, ref consecutiveFailures)) return;
					Thread.Sleep(Configuration.SystemDefaults.DriverLoopRetryDelayMs);
				}
			}
		}

		/// <summary>A loop body, which clears the failure count each time it completes a pass.</summary>
		private delegate void DriverLoop(ref int consecutiveFailures);

		private void InputLoop(ref int consecutiveFailures)
		{
			while (_running == true)
			{
				// CRITICAL: Acquire lock BEFORE checking Console.KeyAvailable to prevent
				// concurrent Console I/O from corrupting ANSI sequence parsing
				lock (_consoleLock)
				{
					if (_consoleKeys.KeyAvailable && _consoleKeys.TryReadFirstKey(out var key))
					{

						List<ConsoleKeyInfo> consoleKeyInfoSequence = new List<ConsoleKeyInfo>();
						consoleKeyInfoSequence.Add(key);

						// Normalize Ctrl+Space: Terminals often send this as Ctrl+2 (D2) with NUL character (0x00)
						if (key.Key == ConsoleKey.D2 && (key.Modifiers & ConsoleModifiers.Control) != 0 && key.KeyChar == '\0')
						{
							var normalizedKey = new ConsoleKeyInfo(
								'\0',                         // NUL char (matches raw byte, prevents isTypingKey misdetection)
								ConsoleKey.Spacebar,          // Spacebar key
								false,                        // shift
								false,                        // alt
								true                          // ctrl
							);
							KeyPressed?.Invoke(this, normalizedKey);
							continue;
						}

						// Map control characters
						if (IsControlLetter(key.KeyChar))
						{
							KeyPressed?.Invoke(this, BuildControlCharKey(key));
							continue;
						}

						switch (key.KeyChar)
						{
							case '\b': // Backspace
								KeyPressed?.Invoke(this, new ConsoleKeyInfo('\b', ConsoleKey.Backspace, (key.Modifiers & ConsoleModifiers.Shift) != 0, (key.Modifiers & ConsoleModifiers.Alt) != 0, (key.Modifiers & ConsoleModifiers.Control) != 0));
								continue;
							case '\x7f': // Backspace
								KeyPressed?.Invoke(this, new ConsoleKeyInfo('\x7f', ConsoleKey.Backspace, (key.Modifiers & ConsoleModifiers.Shift) != 0, (key.Modifiers & ConsoleModifiers.Alt) != 0, (key.Modifiers & ConsoleModifiers.Control) != 0));
								continue;
							case '\t': // Tab
								KeyPressed?.Invoke(this, new ConsoleKeyInfo('\t', ConsoleKey.Tab, (key.Modifiers & ConsoleModifiers.Shift) != 0, (key.Modifiers & ConsoleModifiers.Alt) != 0, (key.Modifiers & ConsoleModifiers.Control) != 0));
								continue;
							case '\r': // Enter
								KeyPressed?.Invoke(this, new ConsoleKeyInfo('\r', ConsoleKey.Enter, (key.Modifiers & ConsoleModifiers.Shift) != 0, (key.Modifiers & ConsoleModifiers.Alt) != 0, (key.Modifiers & ConsoleModifiers.Control) != 0));
								continue;
							case ' ': // Spacebar
								KeyPressed?.Invoke(this, new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, (key.Modifiers & ConsoleModifiers.Shift) != 0, (key.Modifiers & ConsoleModifiers.Alt) != 0, (key.Modifiers & ConsoleModifiers.Control) != 0));
								continue;
						}

						if (key.KeyChar == '\x1b' || key.KeyChar == '\u001b') // ESC character
						{
							if (_consoleKeys.KeyAvailable && _consoleKeys.TryReadKey(out var nextKey))
							{
								consoleKeyInfoSequence.Add(nextKey);

								if (nextKey.KeyChar == '[' || nextKey.KeyChar == 'O') // Handle both CSI and SS3
								{
									// Collect the CSI sequence with a gap-tolerant reader — it must NOT bail the
									// instant Console.KeyAvailable reads false, which can split the ESC[200~
									// start marker between two back-to-back pastes and leak the payload through
									// the per-char parser, garbling it (issue #42, consecutive-paste regression).
									var ansiSequence = new StringBuilder(
										ReadAnsiSequence(_consoleKeys, consoleKeyInfoSequence));

									// Bracketed paste: terminal sent ESC[200~ as the start marker. Collect the
									// payload (decoded by Console.ReadKey under the UTF-8 input encoding) until
									// the ESC[201~ end marker, then raise Paste as one atomic block — mirroring
									// the Unix AnsiInputParser State.Paste path. Without this, VS Code's
									// bracketed paste leaks through the ESC-sequence parser char-by-char and
									// garbles (issue #42).
									if (ansiSequence.ToString() == "200~")
									{
										string pasted = ReadBracketedPastePayload();
										if (pasted.Length > 0)
											Paste?.Invoke(this, pasted);
										continue;
									}

									// win32-input-mode report (ESC[Vk;Sc;Uc;Kd;Cs;Rc_). Once the terminal honours
									// ?9001h EVERY keystroke arrives this way, so it must be decoded here too, not
									// only in AnsiInputParser — falling through to MapAnsiToConsoleKeyInfo drops
									// them all and no key reaches the application.
									if (ansiSequence.Length > 0 && ansiSequence[ansiSequence.Length - 1] == '_')
									{
										if (Input.AnsiInputParser.TryDecodeWin32Input(
												ansiSequence.ToString(0, ansiSequence.Length - 1), out ConsoleKeyInfo? win32Key)
											&& win32Key.HasValue)
										{
											KeyPressed?.Invoke(this, win32Key.Value);
										}
										continue;
									}

									// Check if this is a SGR mouse sequence (format: ESC[<button;x;y M/m)
									if (ansiSequence.ToString().StartsWith("<") && (ansiSequence.ToString().EndsWith("M") || ansiSequence.ToString().EndsWith("m")))
									{
										{
											string mouseSeq = ansiSequence.ToString();
										}

										// Use SequenceHelper for SGR mouse parsing (supports unlimited coordinates)
										// Provide proper continuous button press handler for drag operations
										SequenceHelper.GetMouse(consoleKeyInfoSequence.ToArray(), out List<MouseFlags> mouseFlags, out Point pos,
											RepeatMouse);
										if (mouseFlags.Count > 0)
										{
											RaiseMouse(mouseFlags, pos);
											continue;
										}
										else
										{
										}
									}

									var consoleKeyInfo = MapAnsiToConsoleKeyInfo(ansiSequence.ToString(), consoleKeyInfoSequence);

									if (consoleKeyInfo.isMouse != true && consoleKeyInfo.consoleKeyInfo.HasValue)
									{
										KeyPressed?.Invoke(this, consoleKeyInfo.consoleKeyInfo.Value);
										continue;
									}
								}
								else
								{
									// This is an Alt + key combination (ESC followed by key)
									KeyPressed?.Invoke(this, BuildAltKey(nextKey));
									continue;
								}
							}
							else
							{
								// Plain ESC key
								KeyPressed?.Invoke(this, new ConsoleKeyInfo('\x1b', ConsoleKey.Escape, false, false, false));
								continue;
							}
						}
						else
						{
							// Regular key press
							KeyPressed?.Invoke(this, NormalizeKey(key));
						}
					}
				} // End lock(_consoleLock) - all Console I/O now protected
				consecutiveFailures = 0;
				Thread.Sleep(10);
			}
		}

		/// <summary>
		/// Whether a character is Ctrl+letter. Backspace, Tab and Enter share that range but are keys of
		/// their own.
		/// </summary>
		internal static bool IsControlLetter(char c) =>
			c >= '\u0001' && c <= '\u001A' && c is not ('\b' or '\t' or '\r');

		/// <summary>
		/// Builds the Ctrl+letter event for a control character (0x01-0x1A), keeping the modifiers the
		/// console reported alongside it.
		/// </summary>
		/// <param name="key">The key as the console delivered it, carrying a control character.</param>
		/// <remarks>
		/// A control code carries no case: Ctrl+O and Ctrl+Shift+O both arrive as 0x0F. The Shift that
		/// distinguishes them is in the key record, not the character, so it is read from there rather
		/// than inferred. This previously hardcoded every modifier, which collapsed the two keystrokes
		/// into one <c>(Control, O)</c> event -- a shortcut registered for Ctrl+O then also fired on
		/// Ctrl+Shift+O, and a separate Ctrl+Shift+O binding could never be reached (issue #95).
		///
		/// <para>Unlike the printable path, nothing is guessed here. <see cref="NormalizeKey"/>
		/// deliberately does NOT infer Shift from an uppercase character, because that is wrong for a
		/// key with no case (<c>5</c> versus <c>%</c>); this method only passes through what the
		/// record already states, so an absent modifier stays absent.</para>
		///
		/// <para><b>This is necessary but not sufficient under VT input.</b> conhost zeroes
		/// <c>ControlKeyState</c> on every key record once <c>ENABLE_VIRTUAL_TERMINAL_INPUT</c> is
		/// set - the same limitation <see cref="NormalizeKey"/> documents for Shift+letter - so under
		/// VT input the Shift read here is always absent and Ctrl+Shift+O arrives as Ctrl+O.
		/// Preserving it fixes the VT-input-off case and is where the modifier must survive if it
		/// survives at all. Recovering it under VT input needs <c>win32-input-mode</c>, which the
		/// driver now requests (<c>CSI ?9001h</c>) and which Windows Terminal, WezTerm and Windows 11
		/// conhost all honour - keys then arrive as win32 reports and never reach this method. Only
		/// on a terminal that ignores the request does this path still run under VT input, and there
		/// the two chords stay indistinguishable. Unix cannot distinguish them at all without an
		/// extended protocol - see AnsiInputParser's Ctrl+Letter branch.</para>
		///
		/// <para>Control is asserted rather than copied: a 0x01-0x1A character IS the Ctrl+letter
		/// encoding, which is what reaching this path means, and some terminals report the character
		/// without the modifier flag.</para>
		///
		/// <para>The raw control character is preserved, because the terminal and VT100 paths consume
		/// it.</para>
		/// </remarks>
		internal static ConsoleKeyInfo BuildControlCharKey(ConsoleKeyInfo key)
		{
			// Convert control character to corresponding letter (A-Z): 0x01 -> A, 0x1A -> Z.
			char baseChar = (char)(key.KeyChar + 'A' - 1);

			return new ConsoleKeyInfo(
				key.KeyChar,            // Keep original control character
				(ConsoleKey)baseChar,   // Map to corresponding letter's ConsoleKey
				(key.Modifiers & ConsoleModifiers.Shift) != 0,
				(key.Modifiers & ConsoleModifiers.Alt) != 0,
				true                    // a 0x01-0x1A character is Ctrl+letter by definition
			);
		}

		/// <summary>
		/// Builds the Alt+key event for an <c>ESC</c> followed by a printable character.
		/// </summary>
		/// <param name="nextKey">The key read after the ESC.</param>
		/// <remarks>
		/// Under <c>ENABLE_VIRTUAL_TERMINAL_INPUT</c>, Alt+X arrives as ESC then X, and the X carries
		/// no <see cref="ConsoleKey"/> — the same gap <see cref="NormalizeKey"/> closes for an ordinary
		/// keystroke, reached through a different branch. Measured on Windows: Alt+w produced
		/// <c>Key=None, Mods=Alt, KeyChar=0x77</c> both before and after that fix, because this branch
		/// runs upstream of it.
		///
		/// <para>Shift is taken from the character's case, matching
		/// <c>AnsiInputParser.ProcessEscape</c>. That is an inference and an imperfect one — a shifted
		/// digit gives no uppercase to detect — but Unix has always reported it this way, so the
		/// alternative is for the two backends to disagree about Alt+W, which is the concrete bug here.
		/// See <see cref="NormalizeKey"/> for why Shift is NOT inferred on the ordinary path.</para>
		/// </remarks>
		internal static ConsoleKeyInfo BuildAltKey(ConsoleKeyInfo nextKey)
		{
			var normalized = NormalizeKey(nextKey);
			char c = normalized.KeyChar;

			return new ConsoleKeyInfo(
				c,
				normalized.Key,
				// ASCII-only, matching ProcessEscape's own `b >= 0x20 && b <= 0x7E` range: outside it
				// Unix does not take the Alt path at all, so inferring Shift there would invent a
				// divergence rather than remove one. (char.IsUpper is Unicode-aware; the rule it
				// mirrors is not.)
				(normalized.Modifiers & ConsoleModifiers.Shift) != 0 || (c <= 0x7e && char.IsUpper(c)),
				true, // Alt is pressed
				(normalized.Modifiers & ConsoleModifiers.Control) != 0);
		}

		/// <summary>
		/// Fills in a missing <see cref="ConsoleKeyInfo.Key"/> from the character, leaving everything
		/// else untouched.
		/// </summary>
		/// <remarks>
		/// The driver enables <c>ENABLE_VIRTUAL_TERMINAL_INPUT</c>, under which
		/// <see cref="Console.ReadKey(bool)"/> reports <see cref="ConsoleKey.None"/> for ordinary
		/// characters and sets only <see cref="ConsoleKeyInfo.KeyChar"/>. Verified by A/B on one console
		/// with the same injected keystroke: with VT input off, <c>W</c> arrives as
		/// <c>Key=W, KeyChar=0x77</c>; with it on, as <c>Key=None, KeyChar=0x77</c>.
		///
		/// <para>The effect was that <c>keyInfo.Key == ConsoleKey.W</c> — the obvious way to test for a
		/// keystroke, and the way it works on Unix — was never true on Windows. Ctrl+letter combinations
		/// escaped this only because the control-character branch above rebuilds them from 0x01-0x1A.</para>
		///
		/// <para>Uses the mapping the Unix parser already applies, so both input backends agree rather
		/// than each carrying their own table.</para>
		///
		/// <para>Conservative by design: a key that already carries a <see cref="ConsoleKey"/> is
		/// returned unchanged, and <see cref="ConsoleKeyInfo.KeyChar"/> and the modifiers are always
		/// preserved — the raw character is what the CJK and bracketed-paste paths depend on (issue #42).</para>
		///
		/// <para><b>Known limitation — Shift is not reported on the legacy VT input path.</b> conhost
		/// drops <c>SHIFT_PRESSED</c> before the driver ever sees the record, so Shift+W arrives as
		/// <c>KeyChar='W'</c> with no Shift modifier. Terminals that honour win32-input-mode (Windows
		/// Terminal, WezTerm, Windows 11 conhost) deliver keys as win32 reports instead and do not
		/// reach this method; the limitation remains for a terminal that ignores the request:</para>
		/// <code>
		/// VT off : Key=W(87)   Mods=Shift  KeyChar=0x57
		/// VT on  : Key=W(87)   Mods=None   KeyChar=0x57
		/// </code>
		/// <para>So <c>Key == ConsoleKey.W &amp;&amp; Modifiers.HasFlag(Shift)</c> does not fire on
		/// Windows. This is deliberately NOT worked around here: inferring Shift from an uppercase
		/// character is wrong for anything without a case, where the shifted and unshifted forms are
		/// different characters entirely (<c>5</c> versus <c>%</c>), so it would trade a missing
		/// modifier for a wrong one. Test the character instead when case matters.</para>
		/// </remarks>
		internal static ConsoleKeyInfo NormalizeKey(ConsoleKeyInfo key)
		{
			// Already identified (VT input off, or a key the console resolved itself): leave it alone.
			if (key.Key != ConsoleKey.None)
				return key;

			ConsoleKey mapped = Input.AnsiInputParser.CharToConsoleKey(key.KeyChar);
			if (mapped == ConsoleKey.NoName)
				return key; // No sensible mapping — reporting NoName would be no better than None.

			return new ConsoleKeyInfo(
				key.KeyChar,
				mapped,
				(key.Modifiers & ConsoleModifiers.Shift) != 0,
				(key.Modifiers & ConsoleModifiers.Alt) != 0,
				(key.Modifiers & ConsoleModifiers.Control) != 0);
		}

		internal (ConsoleKeyInfo? consoleKeyInfo, bool isMouse) MapAnsiToConsoleKeyInfo(string ansiSequence, List<ConsoleKeyInfo> consoleKeyInfoSequence)
		{
			bool shift = false;
			bool alt = false;
			bool ctrl = false;

			// ESC [ with nothing after it: the read timed out or the terminal sent a fragment.
			if (ansiSequence.Length == 0)
				return (null, false);

			string originalSequence = ansiSequence;

			// Check for modifier codes in the sequence
			if (ansiSequence.Length > 1 && char.IsDigit(ansiSequence[0]))
			{
				var parts = ansiSequence.Split(';');
				if (parts.Length > 1)
				{
					// Separate the numeric part from the character part
					string numericPart = new string(parts[1].TakeWhile(char.IsDigit).ToArray());
					string charPart = new string(parts[1].SkipWhile(char.IsDigit).ToArray());

					if (int.TryParse(numericPart, out int modifierCode))
					{
						// ANSI terminal modifiers are 1-based where:
						// 1 = No modifier
						// 2 = Shift
						// 3 = Alt
						// 4 = Shift + Alt
						// 5 = Control
						// 6 = Shift + Control
						// 7 = Alt + Control
						// 8 = Shift + Alt + Control
						modifierCode--; // Convert to 0-based for bit operations
						shift = (modifierCode & 1) != 0;  // Shift is bit 0
						alt = (modifierCode & 2) != 0;    // Alt is bit 1
						ctrl = (modifierCode & 4) != 0;   // Ctrl is bit 2
					}

					// Append the character part to the remaining sequence
					ansiSequence = parts[0] + charPart;
				}
			}

			// Handle the final character in the ANSI sequence
			char finalChar = ansiSequence.Last();
			ansiSequence = ansiSequence.TrimEnd(finalChar);

			switch (finalChar)
			{
				// Enter key variations
				case '\r':
					return (new ConsoleKeyInfo('\r', ConsoleKey.Enter, shift, alt, ctrl), false);

				// Tab key variations
				case '\t':
					return (new ConsoleKeyInfo('\t', ConsoleKey.Tab, shift, alt, ctrl), false);

				case 'I':  // Some terminals send this for Tab
					return (new ConsoleKeyInfo('\t', ConsoleKey.Tab, shift, alt, ctrl), false);

				case 'Z':  // Shift+Tab
					return (new ConsoleKeyInfo('\t', ConsoleKey.Tab, true, alt, ctrl), false);

				// Arrow keys
				case 'A': return (new ConsoleKeyInfo('\0', ConsoleKey.UpArrow, shift, alt, ctrl), false);
				case 'B': return (new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, shift, alt, ctrl), false);
				case 'C': return (new ConsoleKeyInfo('\0', ConsoleKey.RightArrow, shift, alt, ctrl), false);
				case 'D': return (new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, shift, alt, ctrl), false);

				// Navigation keys
				case 'H': return (new ConsoleKeyInfo('\x1b', ConsoleKey.Home, shift, alt, ctrl), false);
				case 'F': return (new ConsoleKeyInfo('\x1b', ConsoleKey.End, shift, alt, ctrl), false);
				case 'E': return (new ConsoleKeyInfo('\x1b', ConsoleKey.Clear, shift, alt, ctrl), false);

				// Function keys (CSI O)
				case 'P': return (new ConsoleKeyInfo('\0', ConsoleKey.F1, shift, alt, ctrl), false);
				case 'Q': return (new ConsoleKeyInfo('\0', ConsoleKey.F2, shift, alt, ctrl), false);
				case 'R': return (new ConsoleKeyInfo('\0', ConsoleKey.F3, shift, alt, ctrl), false);
				case 'S': return (new ConsoleKeyInfo('\0', ConsoleKey.F4, shift, alt, ctrl), false);

				case '~':
					switch (ansiSequence)
					{
						// Navigation keys
						case "1": return (new ConsoleKeyInfo('\x1b', ConsoleKey.Home, shift, alt, ctrl), false);
						case "2": return (new ConsoleKeyInfo('\x1b', ConsoleKey.Insert, shift, alt, ctrl), false);
						case "3": return (new ConsoleKeyInfo('\x1b', ConsoleKey.Delete, shift, alt, ctrl), false);
						case "4": return (new ConsoleKeyInfo('\x1b', ConsoleKey.End, shift, alt, ctrl), false);
						case "5": return (new ConsoleKeyInfo('\x1b', ConsoleKey.PageUp, shift, alt, ctrl), false);
						case "6": return (new ConsoleKeyInfo('\x1b', ConsoleKey.PageDown, shift, alt, ctrl), false);

						// Function keys
						case "11": return (new ConsoleKeyInfo('\0', ConsoleKey.F1, shift, alt, ctrl), false);
						case "12": return (new ConsoleKeyInfo('\0', ConsoleKey.F2, shift, alt, ctrl), false);
						case "13": return (new ConsoleKeyInfo('\0', ConsoleKey.F3, shift, alt, ctrl), false);
						case "14": return (new ConsoleKeyInfo('\0', ConsoleKey.F4, shift, alt, ctrl), false);
						case "15": return (new ConsoleKeyInfo('\0', ConsoleKey.F5, shift, alt, ctrl), false);
						case "17": return (new ConsoleKeyInfo('\0', ConsoleKey.F6, shift, alt, ctrl), false);
						case "18": return (new ConsoleKeyInfo('\0', ConsoleKey.F7, shift, alt, ctrl), false);
						case "19": return (new ConsoleKeyInfo('\0', ConsoleKey.F8, shift, alt, ctrl), false);
						case "20": return (new ConsoleKeyInfo('\0', ConsoleKey.F9, shift, alt, ctrl), false);
						case "21": return (new ConsoleKeyInfo('\0', ConsoleKey.F10, shift, alt, ctrl), false);
						case "23": return (new ConsoleKeyInfo('\0', ConsoleKey.F11, shift, alt, ctrl), false);
						case "24": return (new ConsoleKeyInfo('\0', ConsoleKey.F12, shift, alt, ctrl), false);
					}
					break;

				// Media/Special keys  
				case 'M': // Mouse events - legacy X10 format (ESC [ M <button> <x> <y>)
						  // Read the remaining mouse data for X10 format
					if (_consoleKeys.KeyAvailable && _consoleKeys.TryReadKey(out var button))
					{
						consoleKeyInfoSequence.Add(button);

						if (_consoleKeys.KeyAvailable && _consoleKeys.TryReadKey(out var xPos))
						{
							consoleKeyInfoSequence.Add(xPos);

							if (_consoleKeys.KeyAvailable && _consoleKeys.TryReadKey(out var yPos))
							{
								consoleKeyInfoSequence.Add(yPos);

								if (ParseMouseSequence(consoleKeyInfoSequence.ToArray(), out List<MouseFlags> mouseFlags, out Point pos))
								{
									RaiseMouse(mouseFlags, pos);
								}
							}
						}
					}
					break;
			}

			return (null, false);
		}

		/// <summary>Decodes a legacy X10 mouse report and reports it.</summary>
		/// <param name="sequence">The bytes collected after <c>ESC [ M</c>.</param>
		/// <param name="mouseFlags">What the terminal said.</param>
		/// <param name="position">Where, in cells.</param>
		/// <returns>Whether it was a mouse report at all.</returns>
		/// <remarks>
		/// This was a third decoder of the same protocol, beside the two for SGR,
		/// and it disagreed with the one in <see cref="Input.AnsiInputParser"/>
		/// three ways: it read the MODIFIER bits as the button number
		/// (<c>(buttonCode &gt;&gt; 2) &amp; 3</c>), it had the wheel direction
		/// inverted, and its motion branch raised the event itself before
		/// returning true to a caller that raised it again - so every X10 drag
		/// was dispatched twice.
		///
		/// It now decodes with the same code every other path uses, and only
		/// returns: raising is the caller's job, once.
		/// </remarks>
		private static bool ParseMouseSequence(
			ConsoleKeyInfo[] sequence, out List<MouseFlags> mouseFlags, out Point position)
		{
			mouseFlags = new List<MouseFlags>();
			position = Point.Empty;

			// ESC [ M then the button, column and row.
			if (sequence.Length < 6) return false;

			var decoded = Input.AnsiInputParser.DecodeX10Mouse(
				sequence[3].KeyChar, sequence[4].KeyChar, sequence[5].KeyChar);

			if (decoded.Flags.Count == 0) return false;

			mouseFlags = decoded.Flags;
			position = decoded.Position;

			return true;
		}

		private void ResizeLoop(ref int consecutiveFailures)
		{
			while (_running == true)
			{
				var currentSize = ScreenSize; // Uses ioctl when _useDirectAnsi

				// Recorded before the handlers run, so one that throws is not called again for the same
				// resize on every pass.
				if (_resizeWatch.IsNewSize(currentSize, Environment.TickCount64))
				{
					// This thread only watches. The buffer and the windows change on the thread that
					// paints them, or a frame could be drawn half in one size and half in the other.
					if (_consoleWindowSystem is { } system)
						system.RunOnUIThread(() => ApplyResize(currentSize), "resize");
					else
						ApplyResize(currentSize);
				}
				else if (_resizeWatch.HasSettled(Environment.TickCount64))
				{
					if (_consoleWindowSystem is { } system)
						system.RunOnUIThread(system.ForceFullRepaint, "resize:settled");
				}
				consecutiveFailures = 0;
				Thread.Sleep(50);
			}
		}

		private void ApplyResize(Size currentSize)
		{
			// A new buffer would not be locked, and would draw over the shell.
			if (_terminalHandedBack) return;

			if (RenderMode.Buffer == RenderMode)
			{
				_consoleBuffer!.Lock = true;
				long carried = _consoleBuffer.FrameNumber;
				_consoleBuffer = new ConsoleBuffer(currentSize.Width, currentSize.Height, _consoleWindowSystem?.Options, _consoleLock);
				_consoleBuffer.SynchronizedOutput = Options.SynchronizedOutput;

				// Keep the frame count monotonic across the rebuild, or a client
				// tracking it would be told the screen went backwards and wait
				// forever for a frame number it had already passed.
				_consoleBuffer.ResumeFrameNumberFrom(carried);

				// Connect diagnostics if enabled
				if (_consoleWindowSystem?.RenderingDiagnostics != null)
				{
					_consoleBuffer.Diagnostics = _consoleWindowSystem.RenderingDiagnostics;
				}

				_consoleBuffer.Lock = false;
			}

			ScreenResized?.Invoke(this, currentSize);
		}
	}
}
