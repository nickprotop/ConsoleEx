// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Rendering;

namespace SharpConsoleUI.Configuration;

/// <summary>
/// Flags for controlling which diagnostics layers are captured.
/// </summary>
[Flags]
public enum DiagnosticsLayers
{
	/// <summary>No diagnostics captured.</summary>
	None = 0,
	/// <summary>CharacterBuffer snapshots (DOM layer).</summary>
	CharacterBuffer = 1 << 0,
	/// <summary>ANSI lines snapshots (ANSI generation layer).</summary>
	AnsiLines = 1 << 1,
	/// <summary>ConsoleBuffer snapshots (double-buffering layer).</summary>
	ConsoleBuffer = 1 << 2,
	/// <summary>Console output snapshots (final output).</summary>
	ConsoleOutput = 1 << 3,
	/// <summary>All diagnostics layers.</summary>
	All = CharacterBuffer | AnsiLines | ConsoleBuffer | ConsoleOutput
}

/// <summary>
/// Dirty tracking granularity for double-buffering optimization.
/// </summary>
public enum DirtyTrackingMode
{
	/// <summary>
	/// Track dirty at line-level granularity.
	/// When any cell in a line changes, render the entire line.
	/// Pros: Simpler, fewer cursor moves, proven stable.
	/// Cons: Outputs entire line (~200 cells) even for single character change.
	/// </summary>
	Line = 0,

	/// <summary>
	/// Track dirty at cell/region-level granularity.
	/// Only render the specific changed regions within lines.
	/// Pros: Minimal output, optimal for small changes.
	/// Cons: More cursor moves, slightly more complex.
	/// </summary>
	Cell = 1,

	/// <summary>
	/// Smart adaptive mode - chooses LINE or CELL strategy per line based on heuristics.
	/// Analyzes dirty pattern (coverage + fragmentation) and selects optimal rendering strategy.
	/// Pros: Best of both worlds, automatic optimization, no configuration needed.
	/// Cons: Slight decision overhead (optimized single-pass), more complex logic.
	/// </summary>
	Smart = 2
}

/// <summary>
/// Controls how semi-transparent windows behave when the desktop background is transparent (A=0).
/// </summary>
public enum TerminalTransparencyMode
{
	/// <summary>
	/// Semi-transparent window colors blend against black (the RGB of Color.Transparent).
	/// The window shows a dark tinted color. Terminal transparency is lost under the window.
	/// This is the default — predictable, color-preserving behavior.
	/// </summary>
	PreserveWindowColor,

	/// <summary>
	/// Semi-transparent windows over a transparent desktop emit ANSI 49 (terminal default bg).
	/// The window's tint color is lost, but terminal-level transparency shows through.
	/// Use this when terminal transparency is more important than window tinting.
	/// </summary>
	PreserveTerminalTransparency
}

/// <summary>
/// Configuration options for ConsoleWindowSystem behavior.
/// </summary>
public record ConsoleWindowSystemOptions(
	bool EnablePerformanceMetrics = false,
	bool EnableFrameRateLimiting = true,
	int TargetFPS = 60,
	bool ClampToWindowWidth = false,

	// Dirty tracking granularity (Smart = adaptive [default], Cell = minimal output, Line = fewer cursor moves)
	DirtyTrackingMode DirtyTrackingMode = DirtyTrackingMode.Smart,

	// Smart mode tuning parameters (only used when DirtyTrackingMode = Smart)
	float SmartModeCoverageThreshold = 0.6f,      // >60% dirty cells → use LINE mode
	int SmartModeFragmentationThreshold = 5,      // >5 separate regions → use LINE mode

	// Animation system
	bool EnableAnimations = true,

	// Window rendering optimizations
	bool ClearDestinationOnWindowMove = true,

	// ===== DIAGNOSTICS & TESTING =====
	// Rendering diagnostics for testing and debugging (default: false, zero overhead when disabled)
	bool EnableDiagnostics = false,
	int DiagnosticsRetainFrames = 1,
	DiagnosticsLayers DiagnosticsLayers = DiagnosticsLayers.All,
	bool EnableQualityAnalysis = false,
	bool EnablePerformanceProfiling = false,

	// Panel system configuration
	Func<SharpConsoleUI.Panel.PanelBuilder, SharpConsoleUI.Panel.PanelBuilder>? TopPanelConfig = null,
	Func<SharpConsoleUI.Panel.PanelBuilder, SharpConsoleUI.Panel.PanelBuilder>? BottomPanelConfig = null,

	// Panel visibility (both visible by default)
	bool ShowTopPanel = true,
	bool ShowBottomPanel = true,

	// Desktop background configuration (gradient, pattern, animated). Null uses theme defaults.
	DesktopBackgroundConfig? DesktopBackground = null,

	// Terminal transparency behavior for semi-transparent windows over transparent desktop
	TerminalTransparencyMode TerminalTransparencyMode = TerminalTransparencyMode.PreserveWindowColor,

	// Global shortcut overrides. Set to null to disable, or provide a custom key.
	// Default: Ctrl+T cycles windows, Ctrl+Q exits.
	ConsoleKey? WindowCycleKey = ConsoleKey.T,
	ConsoleKey? ExitKey = ConsoleKey.Q,

	// Alt+1..9 activates a top-level window by index — the order the taskbar lists them in.
	// Set false to leave the chord to the application.
	//
	// Without this switch an application that wants Alt+digit for its own panes had to register all
	// nine digits as global shortcuts, including the ones that are out of range, purely to stop the
	// key falling through to the built-in selector. Note the asymmetry with the window move and
	// resize chords beside it in InputCoordinator: those are gated on the ACTIVE window's
	// IsMovable/IsResizable because they act on that window, whereas this one switches between
	// windows and so belongs to the system rather than to any one of them — which is why it is an
	// option here and not a Window property.
	bool AltDigitSelectsWindow = true,

	// Main-loop watchdog configuration. Null uses defaults (new WatchdogOptions()).
	WatchdogOptions? Watchdog = null,

	// Install a UI SynchronizationContext for the duration of Run() so `await` inside handlers
	// resumes on the main-loop (UI) thread (WinForms/WPF model). Default false.
	// Default is false to preserve legacy behavior: awaited continuations resume on the thread
	// pool, so a handler that blocks on async work (.Result/.Wait()/.GetAwaiter().GetResult())
	// freezes-then-recovers instead of deadlocking. Set true to opt into the WinForms/WPF model
	// where `await` resumes on the UI thread — but then handlers MUST use `await` and never block
	// on async work on the UI thread, or the captured continuation deadlocks against the loop.
	bool InstallSynchronizationContext = false,

	// Piped-stdin capture configuration. Null uses defaults (new PipedInputOptions()).
	// Appended last so existing positional arguments keep their meaning.
	PipedInputOptions? PipedInput = null,

	// Diagnostics socket path. Null (the default) means no socket unless the environment
	// variable SHARPCONSOLEUI_DIAGNOSTICS_SOCKET asks for one - and that route always prompts
	// for consent first. Setting this property opens the socket WITHOUT prompting, which is
	// safe for a different reason: a property cannot be inherited from a shell, a .desktop
	// file or a systemd unit, so it can only be here because someone wrote it here.
	// Intended for tests and for an application's own --debug-socket flag.
	// Appended last so existing positional arguments keep their meaning.
	string? DiagnosticsSocket = null,

	// Which clock each part of the system runs on, for a test that needs to move
	// time rather than wait it out. Null means every part uses the real clock, so
	// production behaviour is unchanged. One container rather than a property per
	// clock, so adding one later is a property on TimeOptions and not another
	// positional argument here.
	// Appended last so existing positional arguments keep their meaning.
	TimeOptions? Time = null,

	// Whether what is under the mouse lights up. False switches it off for the whole application, whatever the
	// HoverEnabled of a control says; clicks, menus, charts and the events of the mouse stay as they are.
	// Can be changed while running: system.Options = system.Options with { HoverHighlighting = false }.
	// Appended last so existing positional arguments keep their meaning.
	bool HoverHighlighting = true,

	// The delay, the width and the look of tooltips. Null uses defaults (new TooltipOptions()).
	// Can be changed while running, like HoverHighlighting.
	// Appended last so existing positional arguments keep their meaning.
	TooltipOptions? Tooltips = null
)
{
	private const string PerfMetricsEnvVar = "SHARPCONSOLEUI_PERF_METRICS";

	/// <summary>
	/// The highest number of frames a second the system will render.
	/// </summary>
	/// <value>
	/// Clamped to <see cref="MaxTargetFPS"/>. Zero or less means no cap at all.
	/// </value>
	/// <remarks>
	/// <para>
	/// The cap is a bandwidth control before it is a smoothness one. A terminal UI
	/// writes bytes to a pipe, and over a remote connection an uncapped redraw is
	/// the difference between a usable session and a saturated link.
	/// </para>
	/// <para>
	/// Clamped rather than accepted, because the interval is derived from it: at
	/// 1001 the old integer arithmetic produced a zero-millisecond interval, which
	/// silently removed the cap of someone who had asked for a very high one.
	/// </para>
	/// </remarks>
	public int TargetFPS
	{
		get => _targetFps;
		init => _targetFps = value > MaxTargetFPS ? MaxTargetFPS : value;
	}

	// Initialised FROM the positional parameter, which is the one place it is in
	// scope. A plain `= 60` here compiles with only a warning (CS8907, parameter
	// unread) and makes every positional caller silently render at 60 whatever
	// they asked for - the clamp was never the only thing at stake.
	private readonly int _targetFps = TargetFPS > MaxTargetFPS ? MaxTargetFPS : TargetFPS;

	/// <summary>The highest rate <see cref="TargetFPS"/> accepts.</summary>
	/// <remarks>
	/// A thousand frames a second is already far past what a terminal can show or
	/// a link can carry; the limit exists so the interval stays a usable number.
	/// </remarks>
	public const int MaxTargetFPS = 1000;

	/// <summary>
	/// The minimum time between frames in milliseconds, from <see cref="TargetFPS"/>.
	/// </summary>
	/// <value>Zero when there is no cap.</value>
	/// <remarks>
	/// A double, not an int. Integer division made 144 fps ask for 6 ms, which is
	/// 166 fps - the rate nobody configured. Zero or less means no cap, rather than
	/// the 16 ms a fallback used to produce, so asking for no limit IS no limit.
	/// </remarks>
	public double MinFrameTime => _targetFps > 0 ? 1000.0 / _targetFps : 0.0;

	/// <summary>
	/// Gets the default configuration with frame rate limiting enabled at 60 FPS.
	/// </summary>
	public static ConsoleWindowSystemOptions Default => new();

	/// <summary>
	/// Creates a new configuration, checking environment variable SHARPCONSOLEUI_PERF_METRICS for override.
	/// </summary>
	/// <param name="enableMetrics">Explicit enable flag, or null to check environment variable.</param>
	/// <param name="enableFrameRateLimiting">Enable frame rate limiting (default: true).</param>
	/// <param name="targetFPS">Target frames per second (default: 60).</param>
	/// <returns>A new ConsoleWindowSystemOptions instance.</returns>
	public static ConsoleWindowSystemOptions Create(
		bool? enableMetrics = null,
		bool? enableFrameRateLimiting = null,
		int? targetFPS = null)
	{
		bool metricsEnabled = enableMetrics ?? GetEnvironmentOverride();
		bool frameRateLimitingEnabled = enableFrameRateLimiting ?? true;
		int fps = targetFPS ?? 60;

		return new ConsoleWindowSystemOptions(
			EnablePerformanceMetrics: metricsEnabled,
			EnableFrameRateLimiting: frameRateLimitingEnabled,
			TargetFPS: fps
		);
	}

	private static bool GetEnvironmentOverride()
	{
		var envValue = Environment.GetEnvironmentVariable(PerfMetricsEnvVar);
		if (string.IsNullOrWhiteSpace(envValue))
			return false;

		return envValue.Equals("true", StringComparison.OrdinalIgnoreCase) ||
			   envValue.Equals("1", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Gets a configuration with performance metrics enabled.
	/// </summary>
	public static ConsoleWindowSystemOptions WithMetrics => new(EnablePerformanceMetrics: true);

	/// <summary>
	/// Gets a configuration with frame rate limiting disabled (renders as fast as possible).
	/// </summary>
	public static ConsoleWindowSystemOptions WithoutFrameRateLimiting => new(EnableFrameRateLimiting: false);

	/// <summary>
	/// Gets a configuration with custom target FPS.
	/// </summary>
	public static ConsoleWindowSystemOptions WithTargetFPS(int fps) => new(TargetFPS: fps);
}
