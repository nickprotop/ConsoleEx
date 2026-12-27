// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Configuration
{
	/// <summary>
	/// Centralized default values and constants for ConsoleWindowSystem behavior.
	/// Extracted from magic numbers in ConsoleWindowSystem.cs.
	/// </summary>
	public static class SystemDefaults
	{
		// Main loop timing
		/// <summary>
		/// Default idle time between main loop iterations in milliseconds (default: 10ms)
		/// </summary>
		public const int DefaultIdleTimeMs = 10;

		/// <summary>
		/// Minimum sleep duration for input state service (default: 10ms)
		/// </summary>
		public const int MinSleepDurationMs = 10;

		/// <summary>
		/// Maximum sleep duration for input state service (default: 100ms)
		/// </summary>
		public const int MaxSleepDurationMs = 100;

		// Watchdog timings
		/// <summary>No heartbeat for this long → log + scan for emergency exit (default: 2000ms).</summary>
		public const int WatchdogStaleThresholdMs = 2000;

		/// <summary>No heartbeat for this long → raise Unresponsive + optional banner (default: 5000ms).</summary>
		public const int WatchdogUnresponsiveThresholdMs = 5000;

		/// <summary>Watchdog timer tick cadence in milliseconds (default: 500ms).</summary>
		public const int WatchdogPollIntervalMs = 500;

		/// <summary>
		/// While draining the UI-action queue, pulse the watchdog heartbeat at most this often (default:
		/// 250ms) so a long-but-productive drain (e.g. a flood of enqueued frames) is reported as alive
		/// rather than falsely flagged stale. Well under <see cref="WatchdogStaleThresholdMs"/> so the
		/// loop stays live; large enough that a single action blocking longer than the stale threshold
		/// still trips the watchdog (the pulse only fires BETWEEN actions).
		/// </summary>
		public const int UiDrainHeartbeatIntervalMs = 250;

		// Piped-stdin capture timings (see PipedInputOptions).
		/// <summary>
		/// How long a pre-UI read of <see cref="SharpConsoleUI.ConsoleWindowSystem.PipedInput"/> waits for
		/// the capture to finish before returning what has arrived so far (default: 2000ms).
		/// </summary>
		/// <remarks>
		/// A finite pipe (<c>echo x | app</c>) completes in well under a millisecond, so this bound is
		/// never reached in normal use. It exists so that stdin held open by a live writer — a
		/// <c>tail -f</c> producer, or a parent process that keeps the pipe open — degrades to partial
		/// data instead of hanging the application before it can draw anything.
		/// </remarks>
		public const int PipedInputPreUiTimeoutMs = 2000;

		/// <summary>
		/// How long the capture may stay pending once the UI is up before the progress dialog appears
		/// (default: 300ms). Below this, the dialog would only flash.
		/// </summary>
		public const int PipedInputDialogDelayMs = 300;

		/// <summary>
		/// Debounce time before allowing portal dismiss after creation (default: 200ms).
		/// Prevents the same click that opens a portal from immediately dismissing it.
		/// </summary>
		public const int PortalDismissDebounceMs = 200;

		/// <summary>
		/// How often a blocked <c>SynchronizationContext.Send</c> checks that the loop it is waiting for
		/// still exists, in milliseconds (default: 100ms).
		/// </summary>
		public const int SyncContextSendPollMs = 100;

		/// <summary>
		/// How many times in a row a driver's input or resize loop may fail before it gives up
		/// (default: 10). One failure is an application handler's bug; an unbroken run means the
		/// console itself is gone.
		/// </summary>
		public const int MaxConsecutiveDriverLoopFailures = 10;

		/// <summary>
		/// How long a driver loop waits before trying again after a failure, in milliseconds (default: 50ms).
		/// </summary>
		public const int DriverLoopRetryDelayMs = 50;

		/// <summary>
		/// How long the terminal's size has to be still after a resize before the whole screen is painted
		/// once more, in milliseconds (default: 150ms).
		/// </summary>
		public const int ResizeSettleMs = 150;

		/// <summary>Columns to use when the terminal reports no usable width (default: 80).</summary>
		public const int FallbackTerminalWidth = 80;

		/// <summary>Rows to use when the terminal reports no usable height (default: 24).</summary>
		public const int FallbackTerminalHeight = 24;

		/// <summary>
		/// How long a process that is ending waits for a frame being painted before it puts the terminal
		/// back, in milliseconds (default: 250ms).
		/// </summary>
		public const int ExitPaintWaitMs = 250;

		/// <summary>
		/// How long the Windows driver waits, after it told the terminal to stop reporting keys and the
		/// mouse, before it throws away what still arrived, in milliseconds (default: 100ms).
		/// </summary>
		public const int ExitInputWaitMs = 100;

		/// <summary>
		/// How often the Unix input reader, while nothing is typed, checks whether it was told to stop, in
		/// milliseconds (default: 100ms).
		/// </summary>
		public const int InputReaderPollMs = 100;

		/// <summary>
		/// How long the Unix driver waits for its input reader to finish before it gives the terminal back,
		/// in milliseconds (default: 250ms). Longer than <see cref="InputReaderPollMs"/>.
		/// </summary>
		public const int InputReaderStopWaitMs = 250;

		/// <summary>
		/// Fast loop idle time when rendering without frame rate limit (default: 10ms)
		/// </summary>
		public const int FastLoopIdleMs = 10;

		// Window switching
		/// <summary>
		/// First Alt+Number window switch key (default: Alt+1)
		/// </summary>
		public const ConsoleKey FirstWindowSwitchKey = ConsoleKey.D1;

		/// <summary>
		/// Last Alt+Number window switch key (default: Alt+9)
		/// </summary>
		public const ConsoleKey LastWindowSwitchKey = ConsoleKey.D9;
	}
}
