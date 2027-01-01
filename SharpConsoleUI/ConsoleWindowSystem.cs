// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using SharpConsoleUI.Animation;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Input;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Models;
using SharpConsoleUI.Performance;
using SharpConsoleUI.Plugins;
using SharpConsoleUI.Rendering;
using SharpConsoleUI.Themes;
using SharpConsoleUI.Windows;
using static SharpConsoleUI.Window;
using Size = SharpConsoleUI.Helpers.Size;

namespace SharpConsoleUI
{

	/// <summary>
	/// The main window system that manages console windows, input processing, and rendering.
	/// Provides window management, focus handling, theming, and event processing for console applications.
	/// </summary>
	public partial class ConsoleWindowSystem
	{
		#region Fields

		private readonly Renderer _renderer;
		private readonly object _consoleLock = new(); // Shared lock for ALL Console I/O operations
		private readonly VisibleRegions _visibleRegions;

		private IConsoleDriver _consoleDriver;
		private volatile int _exitCode;
		private volatile int _idleTime = Configuration.SystemDefaults.DefaultIdleTimeMs;
		private volatile bool _running;

		// UI thread action queue - allows background threads to schedule work on the main thread.
		// Each item carries an optional best-effort label for the watchdog breadcrumb.
		private readonly ConcurrentQueue<(Action Action, string? Label)> _uiActionQueue = new();

		/// <summary>The queued actions that are RUNNING, which the queue cannot report.</summary>
		private readonly Core.WorkInFlight _uiActionsRunning = new();

		/// <summary>What is outstanding, and what that leaves unsettled.</summary>
		private readonly Core.WorkingState _workingState;

		/// <summary>Test seam: whether a dequeued UI action is executing.</summary>
		internal bool IsRunningUiAction => _uiActionsRunning.IsRunning;
		private volatile bool _uiActionsPending;

		// Managed thread id of the main-loop (UI) thread; set at Run() start. -1 until then.
		private int _uiThreadId = -1;

		// System-wide default hardware-cursor blink behavior, resolved once at startup from the
		// driver's options. Per-cursor providers (ICursorBlinkProvider) override this per frame.
		private Core.CursorBlink _defaultCursorBlink = Core.CursorBlink.Blinking;

		// Signal to wake the main loop when input or UI actions arrive
		private readonly ManualResetEventSlim _wakeSignal = new(false);

		// Piped-stdin capture. Null when stdin is a TTY, capture is disabled, or stdin is unreadable.

		/// <summary>The clock the multi-click window is measured on.</summary>
		public TimeProvider MouseTime => _mouseTime;

		private readonly Core.SwappableTimeProvider _mouseTime;

		/// <summary>The clocks this system runs on, by the name the socket uses.</summary>
		internal Core.SwappableTimeProvider ClockFor(string target) => target switch
		{
			"mouse" => _mouseTime,
			"repaint" => _scheduleRepaintTime,
			"animation" => _animationTime,
			_ => throw new ArgumentException(
				$"unknown clock '{target}'; known: mouse, repaint, animation", nameof(target)),
		};

		/// <summary>The names <see cref="ClockFor"/> accepts.</summary>
		internal static IReadOnlyList<string> ClockNames { get; } = ["mouse", "repaint", "animation"];

		/// <summary>
		/// The clock controls that repaint on a cadence are scheduled against - a
		/// panel clock, an FPS readout, an indeterminate progress bar.
		/// </summary>
		public TimeProvider ScheduleRepaintTime => _scheduleRepaintTime;

		private readonly Core.SwappableTimeProvider _scheduleRepaintTime;

		/// <summary>
		/// The clock the per-frame animation delta is measured on: every tween, and
		/// animated desktop backgrounds.
		/// </summary>
		/// <remarks>
		/// Not the same as frame PACING, which stays on the machine clock -
		/// see <see cref="Configuration.TimeOptions"/>.
		/// </remarks>
		public TimeProvider AnimationTime => _animationTime;

		private readonly Core.SwappableTimeProvider _animationTime;

		/// <summary>
		/// Whether this system captures piped standard input.
		/// </summary>
		/// <remarks>
		/// Resolved from <see cref="Configuration.ConsoleWindowSystemOptions.PipedInput"/>
		/// when one was given, and otherwise from the driver: a headless system does not
		/// read stdin, since nothing it is attached to is a terminal.
		/// </remarks>
		public bool PipedInputEnabled => _pipedInputOptions.Enabled;

		#region Periodic repainting

		/// <summary>A scheduled repaint, cancelled by disposing it.</summary>
		private sealed class RepaintSchedule : IDisposable
		{
			internal TimeSpan Interval;
			internal DateTime Due;
			internal Action Callback = null!;
			internal ConsoleWindowSystem? Owner;

			public void Dispose()
			{
				var owner = Interlocked.Exchange(ref Owner, null);
				owner?.RemoveRepaintSchedule(this);
			}
		}

		private readonly List<RepaintSchedule> _repaintSchedules = new();
		private readonly object _repaintLock = new();

		/// <summary>
		/// Asks to be called back roughly every <paramref name="interval"/>, on the UI
		/// thread, so something can repaint itself periodically.
		/// </summary>
		/// <param name="interval">How often, at best. A frame is the finest resolution.</param>
		/// <param name="callback">What to run. It is already on the UI thread.</param>
		/// <returns>A handle; dispose it to stop.</returns>
		/// <remarks>
		/// <para>
		/// This replaces a private <see cref="System.Threading.Timer"/> per widget. A
		/// clock in a panel, an FPS readout, an indeterminate progress bar and an
		/// animated desktop each had one, and each was a clock the system could not
		/// see: it kept ticking when the application was idle, it read the machine
		/// clock rather than a clock the application chose, and it fired on a pool thread, so the
		/// widget had to publish its state with <c>Interlocked</c> for the renderer to
		/// read it safely.
		/// </para>
		/// <para>
		/// The callback runs on the UI thread, between input and paint, so it may touch
		/// control state directly. It is NOT a precise timer: a frame is the finest
		/// resolution, and an application idle for a minute gets ONE catch-up call
		/// rather than a minute's worth.
		/// </para>
		/// </remarks>
		public IDisposable ScheduleRepaint(TimeSpan interval, Action callback)
		{
			ArgumentNullException.ThrowIfNull(callback);

			if (interval <= TimeSpan.Zero)
				throw new ArgumentOutOfRangeException(nameof(interval), "interval must be positive");

			var schedule = new RepaintSchedule
			{
				Interval = interval,
				Due = ScheduleRepaintTime.GetUtcNow().UtcDateTime + interval,
				Callback = callback,
				Owner = this,
			};

			lock (_repaintLock) { _repaintSchedules.Add(schedule); }

			return schedule;
		}

		private void RemoveRepaintSchedule(RepaintSchedule schedule)
		{
			lock (_repaintLock) { _repaintSchedules.Remove(schedule); }
		}

		/// <summary>Test-only: how many periodic repaints are currently registered.</summary>
		/// <remarks>
		/// Each live schedule forces a frame at its interval whether or not anything on screen
		/// changed, so "nothing is scheduled" is the observable form of "the loop can settle".
		/// </remarks>
		internal int RepaintScheduleCount
		{
			get { lock (_repaintLock) { return _repaintSchedules.Count; } }
		}

		/// <summary>
		/// Runs whichever schedules are due. Called once per frame.
		/// </summary>
		/// <returns>True when at least one ran, so the caller knows to render.</returns>
		/// <remarks>
		/// A schedule that has fallen behind is moved to one interval from NOW rather
		/// than caught up tick by tick: sixty missed seconds of a one-second clock is
		/// one repaint, not sixty.
		/// </remarks>
		public bool ServiceRepaintSchedules()
		{
			RepaintSchedule[] due;
			DateTime now = ScheduleRepaintTime.GetUtcNow().UtcDateTime;

			lock (_repaintLock)
			{
				if (_repaintSchedules.Count == 0) return false;

				due = _repaintSchedules.Where(s => s.Due <= now).ToArray();

				foreach (var schedule in due) schedule.Due = now + schedule.Interval;
			}

			foreach (var schedule in due)
			{
				try
				{
					schedule.Callback();
				}
				catch (Exception ex)
				{
					// One widget's bad repaint must not stop the loop or the others.
					LogService?.LogError(
						$"A scheduled repaint threw: {ex.Message}", ex, "Render");
				}
			}

			return due.Length > 0;
		}

		#endregion

		#region Settling

		/// <summary>
		/// Whether the system has finished reacting to everything it has been given.
		/// </summary>
		/// <remarks>
		/// <para>
		/// Every condition has to be clear, and <see cref="Core.WorkingState"/>
		/// holds the list of them. Any one outstanding means another frame will
		/// change something.
		/// </para>
		/// <para>
		/// Work that has been picked up still counts until it is finished: a key,
		/// a mouse event or a queued action being handled, and a frame being drawn.
		/// Each has already left the place where it was waiting, so asking only
		/// what is waiting would answer too early.
		/// </para>
		/// <para>
		/// Distinct from <see cref="IsIdle"/>, which is a wall-clock timeout - "no
		/// key for a while". That can be true while work is queued, and it needs
		/// real time to pass. This is the question a test is actually asking: is it
		/// safe to look at the screen yet.
		/// </para>
		/// </remarks>
		public bool IsSettled => _workingState.IsSettled;

		/// <summary>
		/// Why the system is not settled, for a caller that has to report it.
		/// </summary>
		/// <returns>
		/// The conditions that are holding it, or an empty string when it is settled.
		/// </returns>
		/// <remarks>
		/// A bare false is not actionable. A test that times out wants to know whether
		/// it was an animation that never finished or a window that never painted.
		/// </remarks>
		public string SettleBlockers() => _workingState.Blockers;

		/// <summary>
		/// Completes once another frame has been composed.
		/// </summary>
		/// <param name="cancellationToken">Cancels the wait.</param>
		/// <returns>The frame number reached.</returns>
		/// <remarks>
		/// The frame counter is the same one the diagnostics socket's <c>frame</c>
		/// verb reports, so a test in process and a cxdbg session agree on what a
		/// frame is rather than inventing two definitions.
		/// </remarks>
		public async Task<long> WaitForFrameAsync(CancellationToken cancellationToken = default)
		{
			long start = ConsoleDriver.FrameNumber;

			// An idle loop composes nothing, so ask for the frame rather than hope something else does.
			if (_running)
				EnqueueOnUIThread(() => Render.DesktopNeedsRender = true, "diagnostics.waitForFrame");

			while (ConsoleDriver.FrameNumber <= start)
			{
				cancellationToken.ThrowIfCancellationRequested();
				await Task.Yield();

				// A system that is not running its own loop will never advance on its
				// own, so a caller that renders by hand still gets an answer.
				if (ConsoleDriver.FrameNumber <= start) await Task.Delay(1, cancellationToken);
			}

			return ConsoleDriver.FrameNumber;
		}

		/// <summary>
		/// Completes once <see cref="IsSettled"/> is true AND a frame has been
		/// composed since the call.
		/// </summary>
		/// <param name="cancellationToken">Cancels the wait.</param>
		/// <remarks>
		/// <para>
		/// Replaces polling for a window to have a height and then polling again for
		/// the effect of an input. Pumps the UI queue and renders when the system is
		/// not running its own loop, so a test need not interleave the two by hand.
		/// </para>
		/// <para>
		/// The frame is a floor, not a formality, and it is why this is not simply
		/// <c>while (!IsSettled)</c>. Every settling condition asks whether work is
		/// still OUTSTANDING, and work already done synchronously is not
		/// outstanding - so after an input dispatched inline, such as a mouse
		/// event, all of them read true with the frame that input caused not yet
		/// composed. The frame is what turns "nothing is pending" into "you may
		/// look now".
		/// </para>
		/// <para>
		/// It cannot stall on an idle UI: the counter advances on every composed
		/// frame, changed or not, so the floor is always reachable.
		/// </para>
		/// </remarks>
		public async Task WaitUntilSettledAsync(CancellationToken cancellationToken = default)
		{
			// Read BEFORE the first check, so a frame composed while this method
			// runs counts. Taken after it, a frame could land in between and be
			// waited for twice.
			long floor = ConsoleDriver.FrameNumber;

			while (!IsSettled || ConsoleDriver.FrameNumber <= floor)
			{
				cancellationToken.ThrowIfCancellationRequested();

				if (!_running)
				{
					DrainUIActionQueue();
					Render.UpdateDisplay();
				}
				else
				{
					await WaitForFrameAsync(cancellationToken).ConfigureAwait(false);
				}

				await Task.Yield();
			}
		}

		#endregion

		private readonly Core.PipedInputCapture? _pipedInputCapture;
		private readonly Configuration.PipedInputOptions _pipedInputOptions;

		// Hosted-loop state. The sync-context pair were locals of Run(); they are fields now because
		// StartHostedCore() sets them and StopHostedCore() consumes them.
		private SynchronizationContext? _previousSyncContext;
		private bool _installedSyncContext;
		private volatile bool _hostedStopped;
		private volatile bool _shutDown;

		/// <summary>True once a loop that was running has stopped, and until another one starts.</summary>
		internal bool LoopHasEnded => _hostedStopped;

		// Frame rate limiting (configured via ConsoleWindowSystemOptions)
		private DateTime _lastRenderTime = DateTime.UtcNow;

		/// <summary>When the loop last ticked, on the machine clock.</summary>
		private DateTime _lastTickTime = DateTime.UtcNow;

		/// <summary>When animations were last advanced.</summary>
		/// <remarks>
		/// Separate from <see cref="_lastRenderTime"/> because animations advance on
		/// every tick and rendering does not: sharing one timestamp made a tick that
		/// skipped rendering count its elapsed span twice.
		/// </remarks>
		private DateTime _lastAnimationTime;   // seeded from AnimationTime in the constructor

		// Performance metrics tracking - delegated to PerformanceTracker
		private ConsoleWindowSystemOptions _options;

		/// <summary>
		/// Gets the performance tracker for monitoring frame rates and render times.
		/// </summary>
		public PerformanceTracker Performance;

		// Event handlers stored for proper cleanup
		private EventHandler<ConsoleKeyInfo>? _keyPressedHandler;
		private EventHandler<string>? _pasteHandler;
		private EventHandler<Core.TerminalFocusEventArgs>? _focusHandler;
		private EventHandler<Size>? _screenResizedHandler;

		// Logging service - created first so other services can use it
		private readonly LogService _logService = new();

		// State services
		private readonly CursorStateService _cursorStateService;
		private readonly WindowStateService _windowStateService;
		private readonly ModalStateService _modalStateService;
		private readonly Core.WindowPlacementService _windowPlacementService;
		private readonly ThemeStateService _themeStateService;
		private readonly Core.ThemeRegistryStateService _themeRegistryStateService;
		private readonly InputStateService _inputStateService;
		private readonly NotificationStateService _notificationStateService;
		private readonly PanelStateService _panelStateService;
		private readonly SettingsRegistrationService _settingsRegistrationService = new();
		private readonly Core.DesktopPortalService _desktopPortalService;
		private readonly Core.DesktopBackgroundService _desktopBackgroundService;
		private readonly Core.ToastService _toastService;

		// Plugin system
		private readonly PluginStateService _pluginStateService;

		// Registry system (optional — null if no RegistryConfiguration was provided)
		private readonly RegistryStateService? _registryStateService;

		// Diagnostics system (optional, for testing and debugging)
		private Diagnostics.RenderingDiagnostics? _renderingDiagnostics;

		// Global keyboard shortcuts registered by the application
		private readonly Dictionary<(ConsoleModifiers Modifiers, ConsoleKey Key), Func<bool>> _globalShortcuts = new();

		// Main loop watchdog — detects stalled frames and provides emergency Ctrl+Q exit
		private readonly MainLoopWatchdog _watchdog;

		// Resolved interval at which a long UI-action drain pulses the heartbeat (¼ of the stale
		// threshold, capped/floored). Set in the constructor; read by DrainUIActionQueue.
		private readonly int _uiDrainHeartbeatIntervalMs;

		// Breadcrumbs for the watchdog: which phase the main loop is in and which UI-thread "frame"
		// (window / control / operation, or a free-form label) is currently executing. Read from the
		// watchdog timer thread, written from the UI thread. All volatile; cross-field publication is
		// not atomic, but a torn read is a harmless best-effort inconsistency (see UiCallbackScope).
		private volatile Core.MainLoopPhase _currentPhase = Core.MainLoopPhase.Idle;
		private volatile Window? _frameWindow;
		private volatile Controls.IWindowControl? _frameControl;
		private volatile Core.UiOp _frameOp;
		private volatile string? _frameLabel;

		// Frame breadcrumb helpers. Called from the UI thread via UiCallbackScope (a using-scoped
		// ref struct). Writes are plain volatile-field stores; cross-field publication is not atomic
		// but a torn read only produces a slightly inconsistent best-effort label (see UiCallbackScope).

		/// <summary>Captures the current frame breadcrumb so a scope can restore it on exit.</summary>
		internal void CaptureFrame(out Window? window, out Controls.IWindowControl? control, out Core.UiOp op, out string? label)
		{
			window = _frameWindow;
			control = _frameControl;
			op = _frameOp;
			label = _frameLabel;
		}

		/// <summary>Sets a structured frame (window / control / operation), clearing any free-form label.</summary>
		internal void SetFrame(Window? window, Controls.IWindowControl? control, Core.UiOp op)
		{
			_frameWindow = window;
			_frameControl = control;
			_frameOp = op;
			_frameLabel = null;
		}

		/// <summary>Sets a free-form frame label, clearing the structured window / control / operation.</summary>
		internal void SetFrameLabel(string? label)
		{
			_frameWindow = null;
			_frameControl = null;
			_frameOp = Core.UiOp.UIAction;
			_frameLabel = label;
		}

		/// <summary>Restores a previously captured frame breadcrumb.</summary>
		internal void RestoreFrame(Window? window, Controls.IWindowControl? control, Core.UiOp op, string? label)
		{
			_frameWindow = window;
			_frameControl = control;
			_frameOp = op;
			_frameLabel = label;
		}

		/// <summary>
		/// Builds the best-effort breadcrumb string for <see cref="Core.UnresponsiveEventArgs.BlockedIn"/>
		/// from the current frame. Read from the watchdog timer thread while the UI thread is stalled.
		/// </summary>
		internal string? FormatCurrentCallback()
		{
			// Snapshot the volatile fields once for a consistent-as-possible read.
			var op = _frameOp;
			var label = _frameLabel;
			var window = _frameWindow;
			var control = _frameControl;

			if (op == Core.UiOp.None && label is null && window is null)
				return null;

			// Free-form label (drained UI actions / async continuations).
			if (label is not null)
				return $"{op}: {label}";

			// Structured frame: "Op on '<window title>' / <ControlType>".
			var sb = new System.Text.StringBuilder();
			sb.Append(op);
			if (window is not null)
			{
				sb.Append(" on '");
				sb.Append(window.Title);
				sb.Append('\'');
			}
			if (control is not null)
			{
				sb.Append(" / ");
				sb.Append(control.GetType().Name);
			}
			return sb.ToString();
		}

		// Input coordination
		/// <summary>
		/// Gets the input coordinator for managing keyboard and mouse input across windows.
		/// </summary>
		internal InputCoordinator Input;

		// Render coordination
		/// <summary>
		/// Gets the render coordinator for managing window rendering and invalidation.
		/// </summary>
		internal RenderCoordinator Render { get; private set; } = null!; // Initialized in constructor after renderer

		// Window lifecycle coordination

		// Window positioning coordination
		/// <summary>
		/// Gets the window positioning manager for handling window movement and resizing.
		/// </summary>
		internal WindowPositioningManager Positioning { get; private set; } = null!; // Initialized in constructor after renderer

		/// <summary>
		/// Gets the animation manager for creating and controlling tweened animations.
		/// </summary>
		public AnimationManager Animations { get; } = new();

		// --- Drag-select autoscroll registry (at most one active drag, enforced by mouse capture) ---
		private Controls.IDragAutoScrollTarget? _dragAutoScrollTarget;
		private double _dragAutoScrollCarry;

		/// <summary>
		/// Registers the control whose active drag-select should drive continuous autoscroll. The main
		/// loop advances it each frame while the cursor is held past the viewport edge. Pass the same
		/// target again to refresh; call <see cref="UnregisterDragAutoScroll"/> when the drag ends.
		/// </summary>
		public void RegisterDragAutoScroll(Controls.IDragAutoScrollTarget target)
		{
			_dragAutoScrollTarget = target;
			_dragAutoScrollCarry = 0;
		}

		/// <summary>Stops drag-select autoscroll. Safe to call when nothing is registered.</summary>
		public void UnregisterDragAutoScroll(Controls.IDragAutoScrollTarget target)
		{
			if (ReferenceEquals(_dragAutoScrollTarget, target))
			{
				_dragAutoScrollTarget = null;
				_dragAutoScrollCarry = 0;
			}
		}

		/// <summary>True while a drag-select autoscroll is registered (keeps the loop at fast cadence).</summary>
		private bool DragAutoScrollActive => _dragAutoScrollTarget != null;

		/// <summary>Advances drag-select autoscroll one frame. Independent of the animation subsystem.</summary>
		private void StepDragAutoScroll(double elapsedMs)
		{
			var target = _dragAutoScrollTarget;
			if (target == null || !target.IsDragSelecting || !target.IsViewportReady)
				return;

			int step = Helpers.DragAutoScroll.ComputeStep(
				target.LastDragRelativeY, target.ViewportHeightRows, elapsedMs, ref _dragAutoScrollCarry);
			if (step == 0)
				return;

			target.AutoScrollStep(step);
			target.ExtendSelectionToRevealedEdge(Math.Sign(step));
		}

		/// <summary>Test-only: advances drag autoscroll one frame. Mirrors the main-loop call.</summary>
		internal void StepDragAutoScrollForTest(double elapsedMs) => StepDragAutoScroll(elapsedMs);

		// Region invalidation helper

		private ITheme _theme = null!; // Initialized in constructor - kept for backward compatibility in internal code

		// Convenience properties for drag/resize state (delegated to service)
		private bool IsDragging => _windowStateService.IsDragging;
		private bool IsResizing => _windowStateService.IsResizing;
		private Window? DragWindow => IsDragging ? _windowStateService.CurrentDrag?.Window :
									   (IsResizing ? _windowStateService.CurrentResize?.Window : null);

		#endregion

		#region Constructors

		/// <summary>
		/// Initializes a new instance with a render mode.
		/// </summary>
		/// <param name="renderMode">The rendering mode to use.</param>
		/// <param name="options">Optional configuration options for system behavior.</param>
		/// <param name="registryConfiguration">Optional registry configuration for persistent key-value storage.</param>
		public ConsoleWindowSystem(RenderMode renderMode, ConsoleWindowSystemOptions? options = null, RegistryConfiguration? registryConfiguration = null)
			: this(CreateDriver(renderMode, options), options, registryConfiguration)
		{
		}

		private static NetConsoleDriver CreateDriver(RenderMode renderMode, ConsoleWindowSystemOptions? options)
		{
			return new NetConsoleDriver(new NetConsoleDriverOptions
			{
				RenderMode = renderMode
			});
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ConsoleWindowSystem"/> class with the default theme.
		/// </summary>
		/// <param name="driver">Pre-configured console driver.</param>
		/// <param name="options">Optional configuration options for system behavior.</param>
		/// <param name="registryConfiguration">Optional registry configuration for persistent key-value storage.</param>
		public ConsoleWindowSystem(IConsoleDriver driver, ConsoleWindowSystemOptions? options = null, RegistryConfiguration? registryConfiguration = null)
			: this(driver, new Core.ThemeRegistryStateService().GetDefaultTheme(), options, registryConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ConsoleWindowSystem"/> class with a theme specified by name.
		/// </summary>
		/// <param name="driver">Pre-configured console driver.</param>
		/// <param name="themeName">The name of the theme to use.</param>
		/// <param name="options">Optional configuration options for system behavior.</param>
		/// <param name="registryConfiguration">Optional registry configuration for persistent key-value storage.</param>
		public ConsoleWindowSystem(IConsoleDriver driver, string themeName, ConsoleWindowSystemOptions? options = null, RegistryConfiguration? registryConfiguration = null)
			: this(driver, new Core.ThemeRegistryStateService().GetThemeOrDefault(themeName, new ModernGrayTheme()), options, registryConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ConsoleWindowSystem"/> class with a specific theme instance.
		/// </summary>
		/// <param name="driver">Pre-configured console driver.</param>
		/// <param name="theme">The theme instance to use.</param>
		/// <param name="options">Optional configuration options for system behavior.</param>
		/// <param name="registryConfiguration">Optional registry configuration for persistent key-value storage.</param>
		public ConsoleWindowSystem(IConsoleDriver driver, ITheme theme, ConsoleWindowSystemOptions? options = null, RegistryConfiguration? registryConfiguration = null)
		{
			// Resolve diagnostics-socket consent FIRST, before anything touches the terminal.
			// The prompt needs plain line-buffered stdin and an unpainted screen; once the
			// driver puts the terminal into raw mode and the alternate screen, a prompt either
			// scribbles over the UI or is swallowed, and there is no second chance to ask.
			// Only the DECISION happens here - the socket itself opens at the end of the
			// constructor, once there is a system for it to serve.
			var diagnosticsDecision = Diagnostics.Socket.DiagnosticsConsent.Resolve(
				(options ?? ConsoleWindowSystemOptions.Create()).DiagnosticsSocket,
				driver);

			// Begin capturing piped stdin. Started before the driver initializes so no input is missed,
			// but NOT waited on here: stdin held open by a live writer (a streaming producer, or a parent
			// process that keeps the pipe open) would otherwise block construction forever, before the
			// application could draw anything. See PipedInputCapture and PipedInput.
			// The DEFAULT is per driver. Capturing piped stdin is right for a terminal
			// application started with `cat file | app`. It is wrong for a headless
			// one: nothing it is attached to is a terminal, and the common case by
			// far is a test runner or a CI job that redirected stdin for its own
			// reasons - reading that is never what anyone wanted. Piping INTO a
			// headless app still works; it is opt-in now rather than assumed.
			_pipedInputOptions = (options ?? ConsoleWindowSystemOptions.Create()).PipedInput
				?? (driver is Drivers.HeadlessConsoleDriver
					? new Configuration.PipedInputOptions(Enabled: false)
					: new Configuration.PipedInputOptions());
			var timeOptions = (options ?? ConsoleWindowSystemOptions.Create()).Time
				?? new Configuration.TimeOptions();

			// Wrapped, so the diagnostics socket can point one at a frozen clock
			// while the application runs. Consumers capture the provider they are
			// given - the gesture recognizer holds a closure over it - so the swap
			// has to happen behind them rather than by replacing a property.
			_mouseTime = new Core.SwappableTimeProvider(timeOptions.Resolve(timeOptions.Mouse));
			_scheduleRepaintTime = new Core.SwappableTimeProvider(timeOptions.Resolve(timeOptions.ScheduleRepaint));
			_animationTime = new Core.SwappableTimeProvider(timeOptions.Resolve(timeOptions.Animation));

			// Seeded from the CONFIGURED clock, not the field initialiser's
			// DateTime.UtcNow: a fake clock usually starts at some fixed instant, and
			// the first animation delta would otherwise be the gap between that and
			// the real year - hugely negative, or hugely positive.
			_lastAnimationTime = AnimationTime.GetUtcNow().UtcDateTime;
			// Deliberately NOT gated on Windows. Whether piped input can reach the application is a
			// property of the DRIVER, not the OS: NetConsoleDriver refuses redirected stdio on Windows
			// and throws from its own constructor — which runs before this one, since the driver is
			// passed in — so it never reaches here. Every driver that does reach here (headless,
			// embedded, a future front-end) reads no console handles and can consume piped data fine
			// on any platform. An OS check here would discard their input for a reason that does not
			// apply to them.
			if (_pipedInputOptions.Enabled && Console.IsInputRedirected)
			{
				try { _pipedInputCapture = new Core.PipedInputCapture(Console.In); }
				catch { /* stdin unreadable — leave the capture null, PipedInput stays null */ }
			}

			_consoleDriver = driver ?? throw new ArgumentNullException(nameof(driver));
			_theme = theme ?? new ModernGrayTheme();

			// Initialize options with environment variable fallback
			_options = options ?? ConsoleWindowSystemOptions.Create();
			Animations.IsEnabled = _options.EnableAnimations;

			// Build the watchdog from the resolved options (all constructors chain here).
			var wd0 = _options.Watchdog ?? new Configuration.WatchdogOptions();
			_watchdog = new MainLoopWatchdog(wd0.StaleThresholdMs, wd0.UnresponsiveThresholdMs, wd0.PollIntervalMs);

			// How often a long UI-action drain pulses the heartbeat (see DrainUIActionQueue). Scale it to
			// the configured stale threshold (¼ of it) so it stays effective even under an aggressive
			// threshold, capped at the default and floored so it can never busy-pulse every action.
			_uiDrainHeartbeatIntervalMs = Math.Max(20,
				Math.Min(Configuration.SystemDefaults.UiDrainHeartbeatIntervalMs, wd0.StaleThresholdMs / 4));

			// Initialize state services BEFORE driver.Initialize() call
			_cursorStateService = new CursorStateService(_consoleDriver);
			_modalStateService = new ModalStateService(_logService);
			_windowPlacementService = new Core.WindowPlacementService(() => this);
			_themeRegistryStateService = new Core.ThemeRegistryStateService();
			_themeStateService = new ThemeStateService(_theme, _logService);
			_inputStateService = new InputStateService();

			// Built here, once, with what it reads. The driver goes in as a
			// function because ConsoleDriver has a setter: a captured instance
			// would answer for a driver that had been replaced.
			_workingState = new Core.WorkingState(
				_inputStateService,
				_uiActionQueue,
				_uiActionsRunning,
				() => _consoleDriver,
				() => Animations.HasActiveAnimations,
				() => Windows.Values,
				() => Render);
			_inputStateService.WakeCallback = () => _wakeSignal.Set();
			_panelStateService = new PanelStateService(_logService, () => this);
			_desktopPortalService = new Core.DesktopPortalService(_logService, this);

			// Initialize desktop background service
			// Advanced by the animator, which hands out capped deltas and keeps the
			// loop rendering while something is moving - so a background stays
			// smooth under heavy UI work rather than waiting on a timer that does
			// not know how busy the frame is. The elapsed time a PaintCallback
			// receives is animation time: a callback that reads it runs at the
			// same speed whatever the frame rate does, and one that ignores it and
			// steps per call will not.
			_desktopBackgroundService = new Core.DesktopBackgroundService(
				() => Theme,
				() => Render.DesktopNeedsRender = true,
				Animations);

			if (options?.DesktopBackground != null)
				_desktopBackgroundService.Config = options.DesktopBackground;

			// Initialize notification service (needs 'this' reference)
			_notificationStateService = new NotificationStateService(this, _logService);

			// Initialize toast service (needs 'this' reference)
			_toastService = new Core.ToastService(this, _logService);
			Tooltips = new Core.TooltipService(this, (_options.Time ?? new TimeOptions()).Resolve(_options.Time?.Tooltips));

			// Initialize plugin state service
			_pluginStateService = new PluginStateService(this, _logService);

			// Initialize registry state service (optional)
			if (registryConfiguration != null)
				_registryStateService = RegistryStateService.Create(registryConfiguration);

			// Initialize WindowStateService (merged from WindowLifecycleManager)
			// Note: Renderer is set later via property after it is created
			_windowStateService = new WindowStateService(
				_logService,
				() => this,
				_modalStateService,
				null, // Renderer not yet created
				_consoleDriver);
			// Initialize input coordinator (handles all mouse and keyboard input)
			Input = new InputCoordinator(
				_consoleDriver,
				_inputStateService,
				_windowStateService,
				_logService,
				this);

			// Initialize the visible regions
			_visibleRegions = new VisibleRegions(this);

			// Initialize the renderer
			_renderer = new Renderer(this);

			// Set renderer on WindowStateService for screen redraws during window close
			_windowStateService.SetRenderer(_renderer);


			// Initialize performance tracker (tracks frame timing and metrics)
			Performance = new PerformanceTracker(
				() => _options,
				(opts) => _options = opts,
				_logService,
				() => Render?.InvalidateStatusCache());

			// Initialize render coordinator (needs renderer, performance tracker, and other services)
			Render = new RenderCoordinator(
				_consoleDriver,
				_renderer,
				_windowStateService,
				_logService,
				this,
				() => _options,
				Performance);

			// Initialize window lifecycle manager (manages window add, close, flash, etc.)

			// Initialize window positioning manager (manages window move, resize, bounds)
			Positioning = new WindowPositioningManager(
				_renderer,
				Render,
				() => this);

			// Initialize diagnostics BEFORE driver.Initialize() so driver can connect them.
			//
			// The recorder always exists; the option decides whether it starts
			// ENABLED (its constructor reads EnableDiagnostics). The cost that
			// made diagnostics opt-in is per frame, not per object - every
			// capture path returns immediately when IsEnabled is false - so an
			// app that never asks pays for one small object and nothing else,
			// while an app that IS misbehaving can be switched on over the
			// socket instead of being restarted, which is the one thing that
			// loses the state you wanted to look at.
			_renderingDiagnostics = new Diagnostics.RenderingDiagnostics(_options);

			// The input tape, for the same reason: off unless asked for.
			Input.RecordEvents = _options.EnableDiagnostics;

			// NOW initialize driver with 'this' reference (after services and diagnostics exist)
			_consoleDriver.Initialize(this);

			// Set window system context on ThemeStateService for window invalidation
			_themeStateService.SetWindowSystemContext(() => this);

			// Wire desktop background service to theme changes
			_themeStateService.ThemeChanged += (_, _) => _desktopBackgroundService.OnThemeChanged();

			// Plugins are registered in-process via PluginStateService.LoadPlugin(...).
			// File-based auto-loading was removed for NativeAOT compatibility.

			// Initialize panels from config or legacy StatusBarOptions
			_panelStateService.InitializePanels(_options);

			// Resolve the system-wide default cursor-blink behavior once from the driver's options
			// (if it exposes them). Headless/other drivers leave the default (Blinking).
			if (_consoleDriver is Drivers.NetConsoleDriver netDriver)
			{
				_defaultCursorBlink = netDriver.Options.CursorBlink;
			}

			// The socket opens last: consent was resolved at the top of this constructor, but
			// the server needs a fully-built system to serve.
			StartDiagnosticsSocket(diagnosticsDecision);
		}

		private Diagnostics.Socket.DiagnosticsServer? _diagnosticsServer;
		private Diagnostics.Socket.DiagnosticsConsent.Decision _diagnosticsDecision;
		private bool _diagnosticsClosedWithLoop;

		private void StartDiagnosticsSocket(Diagnostics.Socket.DiagnosticsConsent.Decision decision)
		{
			_diagnosticsDecision = decision;
			if (!decision.Allowed)
			{
				// A denial that the user chose, or that the non-interactive rule made for
				// them, is worth a log line. "Nothing was asked for" is not.
				if (decision.DenialReason != null)
					_logService.LogWarning(decision.DenialReason, "Diagnostics");
				return;
			}

			// A socket opened from the environment had no prompt behind it - a headless
			// app has nobody to ask. That is deliberate, and it is exactly the kind of
			// thing that should leave a record: an unexplained socket is worth being
			// able to trace back to the run that opened it.
			if (decision.FromEnvironment)
			{
				_logService.LogWarning(
					$"Diagnostics socket opened from the environment at {decision.SocketPath}. "
					+ "Anything running as this user can read what this application "
					+ "displays and send it input.",
					"Diagnostics");
			}

			try
			{
				_diagnosticsServer = new Diagnostics.Socket.DiagnosticsServer(this, decision.SocketPath!);
				_diagnosticsServer.Start();
			}
			catch (Exception ex)
			{
				// A diagnostics channel must never stop the application it is meant to help.
				_logService.LogError("Diagnostics socket failed to start", ex, "Diagnostics");
				_diagnosticsServer = null;
			}
		}

		#endregion

		#region Properties

		#region Core Properties

		/// <summary>
		/// Gets a value indicating whether the window system is currently running.
		/// </summary>
		public bool IsRunning => _running;

		/// <summary>
		/// Gets or sets the current console window system options.
		/// </summary>
		public ConsoleWindowSystemOptions Options
		{
			get => _options;
			set
			{
				bool relight = _options.HoverHighlighting != value.HoverHighlighting;
				if (_options.Tooltips != value.Tooltips) Tooltips.Stop();
				_options = value;
				if (relight) Render.InvalidateAllWindows(); // what is lit now goes out, or the other way round
			}
		}

		/// <summary>
		/// Gets or sets the console driver used for low-level console operations.
		/// </summary>
		public IConsoleDriver ConsoleDriver
		{ get { return _consoleDriver; } set { _consoleDriver = value; } }

		/// <summary>
		/// Gets the shared console lock used to synchronize ALL Console I/O operations.
		/// This lock MUST be used by all code that accesses System.Console to prevent
		/// thread-safety violations that corrupt Console internal state.
		/// </summary>
		/// <remarks>
		/// InputLoop thread and rendering thread must coordinate through this lock to prevent
		/// Console.KeyAvailable from returning incorrect values during concurrent Console.Write operations.
		/// </remarks>
		internal object ConsoleLock => _consoleLock;

		/// <summary>
		/// Gets the renderer for drawing operations.
		/// </summary>
		internal Renderer Renderer => _renderer;

		#endregion

		#region State Services

		/// <summary>
		/// Gets the cursor state service for managing cursor visibility and position.
		/// </summary>
		internal CursorStateService CursorStateService => _cursorStateService;

		/// <summary>
		/// Gets the window state service for managing window lifecycle and state.
		/// </summary>
		public WindowStateService WindowStateService => _windowStateService;


		/// <summary>
		/// Gets the modal state service for managing modal window behavior.
		/// </summary>
		public ModalStateService ModalStateService => _modalStateService;

		/// <summary>
		/// Gets the window placement service that resolves declarative <see cref="Layout.Placement"/>
		/// values into absolute window bounds against the live usable desktop.
		/// </summary>
		public Core.WindowPlacementService WindowPlacementService => _windowPlacementService;

		/// <summary>
		/// Gets the theme state service for managing theme application.
		/// </summary>
		public ThemeStateService ThemeStateService => _themeStateService;

		/// <summary>
		/// Gets the per-instance theme registry (catalog of available themes by name). Themes
		/// registered here — including those contributed by loaded plugins — are scoped to this
		/// window system and do not leak to other instances.
		/// </summary>
		public Core.ThemeRegistryStateService ThemeRegistryService => _themeRegistryStateService;

		/// <summary>
		/// Gets the input state service for managing input queue and idle state.
		/// </summary>
		internal InputStateService InputStateService => _inputStateService;

		/// <summary>
		/// Gets the notification state service for managing notifications and toasts.
		/// </summary>
		public NotificationStateService NotificationStateService => _notificationStateService;

		/// <summary>
		/// Gets the plugin state service for managing plugins and their contributions.
		/// </summary>
		public PluginStateService PluginStateService => _pluginStateService;

		/// <summary>
		/// Gets the registry state service for persistent key-value storage.
		/// Null if no RegistryConfiguration was provided at construction.
		/// </summary>
		public RegistryStateService? RegistryStateService => _registryStateService;

		/// <summary>
		/// Gets the panel state service for managing panels, Start menu, and panel visibility.
		/// </summary>
		public PanelStateService PanelStateService => _panelStateService;

		/// <summary>
		/// Gets the settings registration service for adding custom settings pages.
		/// </summary>
		public SettingsRegistrationService SettingsRegistrationService => _settingsRegistrationService;

		/// <summary>
		/// Gets the desktop portal service for managing desktop-level overlay portals.
		/// </summary>
		public Core.DesktopPortalService DesktopPortalService => _desktopPortalService;

		/// <summary>Gets the toast notification service.</summary>
		public Core.ToastService ToastService => _toastService;

		/// <summary>Shows the tooltips of the controls.</summary>
		internal Core.TooltipService Tooltips { get; }

		/// <summary>
		/// Gets the text that was piped into the application via stdin, or null if stdin is a TTY.
		/// Captured automatically — available throughout the app lifecycle.
		/// </summary>
		/// <remarks>
		/// The capture starts at construction and runs in the background, so constructing the system
		/// never blocks. For the usual finite pipe (<c>echo x | app</c>) it has already finished by the
		/// time anything reads this, and the full text is returned immediately.
		///
		/// <para>On Windows this is null in practice for a terminal application, because
		/// <c>NetConsoleDriver</c> refuses redirected stdio outright — but that is the driver's
		/// limitation, not this property's: a headless or embedded driver receives piped input on
		/// every platform.</para>
		///
		/// <para>Reading this property before <see cref="Run"/> waits up to
		/// <see cref="Configuration.PipedInputOptions.PreUiTimeoutMs"/> for input still in flight, then
		/// returns what arrived — a bounded wait, because no UI exists yet to report a longer one. Once
		/// the UI is up, <see cref="Run"/> surfaces a still-pending capture as a cancellable progress
		/// dialog instead, and this property returns the text captured by the time it resolved.</para>
		/// </remarks>
		public string? PipedInput
		{
			get
			{
				var capture = _pipedInputCapture;
				if (capture == null) return null;

				// Once the UI is running, the dialog owns the waiting; block only before that.
				return capture.IsCompleted || _running
					? capture.PartialText
					: capture.WaitForText(_pipedInputOptions.PreUiTimeoutMs);
			}
		}

		/// <summary>
		/// Gets the piped stdin split into lines, or null if stdin is a TTY.
		/// </summary>
		public string[]? PipedLines => PipedInput?
			.ReplaceLineEndings("\n")
			.TrimEnd('\n')
			.Split('\n');

		/// <summary>Gets or sets the desktop background configuration.</summary>
		public DesktopBackgroundConfig? DesktopBackground
		{
			get => _desktopBackgroundService.Config;
			set => _desktopBackgroundService.Config = value;
		}

		/// <summary>
		/// Gets or sets the desktop background color directly.
		/// This is a convenience property — it creates/updates the DesktopBackgroundConfig.
		/// Set to Color.Transparent for terminal-level transparency.
		/// </summary>
		public Color? DesktopBackgroundColor
		{
			get => _desktopBackgroundService.Config?.BackgroundColor;
			set
			{
				var config = _desktopBackgroundService.Config ?? new Rendering.DesktopBackgroundConfig();
				_desktopBackgroundService.Config = config with { BackgroundColor = value };
				_desktopBackgroundService.NeedsScreenUpdate = true;
			}
		}

		/// <summary>Gets the desktop background service.</summary>
		public Core.DesktopBackgroundService DesktopBackgroundService => _desktopBackgroundService;

		/// <summary>
		/// Gets the top panel (desktop bar) if configured, or null.
		/// </summary>
		public Panel.Panel? TopPanel => _panelStateService.TopPanel;

		/// <summary>
		/// Gets the bottom panel (desktop bar) if configured, or null.
		/// </summary>
		public Panel.Panel? BottomPanel => _panelStateService.BottomPanel;

		/// <summary>
		/// Gets the library-managed logging service.
		/// Subscribe to LogAdded event or call GetRecentLogs() to access internal logs.
		/// </summary>
		public ILogService LogService => _logService;

		/// <summary>
		/// Gets a value indicating whether the input system is currently idle (no input for the configured threshold).
		/// </summary>
		public bool IsIdle => _inputStateService.IsIdle;

		/// <summary>
		/// Raised when the input idle state changes (idle started or ended).
		/// </summary>
		public event EventHandler<Core.IdleStateEventArgs>? IdleStateChanged
		{
			add { _inputStateService.IdleStateChanged += value; }
			remove { _inputStateService.IdleStateChanged -= value; }
		}

		/// <summary>
		/// Raised for every mouse event before any panel, portal, window or control sees it, after the
		/// framework has added its gestures (clicks, double clicks, drags) to what the driver reported.
		/// </summary>
		/// <remarks>
		/// <para>
		/// The arguments carry the event in screen coordinates (<see cref="Events.MouseEventArgs.Position"/>,
		/// <see cref="Events.MouseEventArgs.AbsolutePosition"/> and
		/// <see cref="Events.MouseEventArgs.WindowPosition"/> are all the screen cell). Set
		/// <see cref="Events.MouseEventArgs.Handled"/> to stop the event there, or replace
		/// <see cref="Events.MouseEventArgs.Flags"/> to change what the rest of dispatch sees: for example,
		/// to take the button flags off a press the application has answered itself while still letting the
		/// movement through.
		/// </para>
		/// <para>
		/// Raised on the UI thread, like every other mouse handler, so windows and controls can be changed
		/// directly. A handler that blocks holds up the whole application.
		/// The window equivalent for keys is <see cref="Window.PreviewKeyPressed"/>.
		/// </para>
		/// </remarks>
		public event EventHandler<Events.MouseEventArgs>? PreviewMouseEvent;

		internal bool HasPreviewMouseHandlers => PreviewMouseEvent != null;

		internal void RaisePreviewMouseEvent(Events.MouseEventArgs args) => PreviewMouseEvent?.Invoke(this, args);

		/// <summary>
		/// Raised on the watchdog timer thread when the main loop blocks past the unresponsive
		/// threshold. Handlers MUST be thread-safe and MUST NOT touch the UI. Set
		/// <see cref="Core.UnresponsiveEventArgs.ShowBanner"/> = false to own the display.
		/// </summary>
		public event EventHandler<Core.UnresponsiveEventArgs>? Unresponsive;

		/// <summary>
		/// Raised on the UI thread when the main loop recovers after a stall. Safe to touch the UI.
		/// </summary>
		public event EventHandler<Core.RecoveredEventArgs>? Recovered;

		/// <summary>
		/// Raised on the UI thread after the console has been resized AND the framework has repositioned/resized
		/// all windows. Handlers perform app-specific layout reflow by mutating controls directly (they are already
		/// on the UI thread). The framework re-invalidates all windows after every handler returns, so a handler
		/// MUST NOT call Invalidate itself. This is the application-facing console-resize event; prefer it over the
		/// low-level <see cref="IConsoleDriver.ScreenResized"/>.
		/// </summary>
		public event EventHandler<Size>? WindowResized;

		/// <summary>
		/// Raised on the UI thread when the terminal's own window gains or loses the desktop's focus.
		/// </summary>
		/// <remarks>
		/// Fires only when the driver reports focus: for <see cref="NetConsoleDriver"/>, set
		/// <see cref="NetConsoleDriverOptions.ReportFocus"/>. A terminal that does not support
		/// DEC mode 1004 never raises it, so treat silence as "unknown", not as "focused".
		/// </remarks>
		public event EventHandler<Core.TerminalFocusEventArgs>? TerminalFocusChanged;

		/// <summary>
		/// Gets the rendering diagnostics system for testing and debugging.
		/// Only available when EnableDiagnostics is true in options.
		/// </summary>
		internal Diagnostics.RenderingDiagnostics? RenderingDiagnostics => _renderingDiagnostics;

		#endregion

		#region Desktop Properties

		/// <summary>
		/// Gets the upper-left coordinate of the usable desktop area (excluding status bars).
		/// </summary>
		public Point DesktopUpperLeft => new Point(0, Render.GetTopStatusHeight());

		/// <summary>
		/// Gets the bottom-right coordinate of the usable desktop area (excluding status bars).
		/// </summary>
		/// <remarks>
		/// The Y coordinate is the last desktop row above the bottom status bar. The top status bar
		/// only shifts where the desktop <em>starts</em> (<see cref="DesktopUpperLeft"/>.Y), not where it
		/// ends, so only the bottom-bar height is subtracted here — subtracting the top-bar height too
		/// (as an earlier version did) reported the bottom one row short per top-bar row, clipping desktop
		/// portals and mis-clamping windows against the bottom edge.
		/// </remarks>
		public Point DesktopBottomRight => new Point(
			_consoleDriver.ScreenSize.Width - 1,
			Math.Max(Render.GetTopStatusHeight(), _consoleDriver.ScreenSize.Height - 1 - Render.GetBottomStatusHeight()));

		/// <summary>
		/// Gets the dimensions of the usable desktop area (excluding status bars).
		/// </summary>
		public Helpers.Size DesktopDimensions => new Helpers.Size(
			_consoleDriver.ScreenSize.Width,
			Math.Max(0, _consoleDriver.ScreenSize.Height - Render.GetTopStatusHeight() - Render.GetBottomStatusHeight()));


		/// <summary>
		/// Gets the visible regions manager for calculating window visibility.
		/// </summary>
		internal VisibleRegions VisibleRegions => _visibleRegions;

		#endregion


		#region Window Properties

		/// <summary>
		/// Gets a read-only dictionary of all windows in the system, keyed by their GUID.
		/// </summary>
		public IReadOnlyDictionary<string, Window> Windows => _windowStateService.Windows;

		/// <summary>
		/// Gets the currently active window, or null if no window is active.
		/// </summary>
		public Window? ActiveWindow => _windowStateService.ActiveWindow;

		#endregion

		#region Theme Property

		/// <summary>
		/// Gets the theme used for styling windows and controls.
		/// Use ThemeStateService.CurrentTheme or ThemeStateService.SetTheme() for theme management.
		/// </summary>
		public ITheme Theme => _themeStateService.CurrentTheme;

		#endregion

		#endregion

		#region Public Methods

		/// <summary>
		/// Enqueues an action to be executed on the UI thread during the next main loop iteration.
		/// Safe to call from any thread. Actions run between input processing and rendering.
		/// </summary>
		/// <param name="action">The action to execute on the UI thread.</param>
		public void EnqueueOnUIThread(Action action) => EnqueueOnUIThread(action, null);

		/// <summary>
		/// Enqueues an action to be executed on the UI thread during the next main loop iteration,
		/// tagging it with a best-effort label that appears in <see cref="Core.UnresponsiveEventArgs.BlockedIn"/>
		/// if the action stalls the loop. Safe to call from any thread.
		/// </summary>
		/// <param name="action">The action to execute on the UI thread.</param>
		/// <param name="label">A diagnostic label for the watchdog breadcrumb, or null.</param>
		public void EnqueueOnUIThread(Action action, string? label)
		{
			ArgumentNullException.ThrowIfNull(action);
			_uiActionQueue.Enqueue((action, label));
			_uiActionsPending = true;
			_wakeSignal.Set();
		}

		/// <summary>Test-only: synchronously runs all queued UI-thread actions. Not for production use.</summary>
		internal void DrainUiThreadQueueForTests()
		{
			while (_uiActionQueue.TryDequeue(out var item))
			{
				try { item.Action(); } catch { /* swallow in tests */ }
			}
		}

		/// <summary>True when the caller is on the main-loop (UI) thread.</summary>
		public bool IsOnUIThread => Environment.CurrentManagedThreadId == _uiThreadId;

		/// <summary>
		/// True if a UI SynchronizationContext was installed for the current Run() — i.e. awaited
		/// continuations in UI handlers resume on the UI (main-loop) thread (WinForms/WPF-style).
		/// Reflects the resolved state, not merely the requested option. False before Run() starts
		/// and after it returns.
		/// </summary>
		public bool SynchronizationContextInstalled { get; private set; }

		/// <summary>
		/// Whether work has to be handed to the UI thread: the loop is running, and this is not its thread.
		/// </summary>
		internal bool MustMarshalToUIThread => _uiThreadId != -1 && !LoopHasEnded && !IsOnUIThread;

		/// <summary>
		/// Runs work where windows may be touched: on the UI thread, or here when this is it or no loop runs.
		/// </summary>
		internal void RunOnUIThread(Action work, string label)
		{
			if (MustMarshalToUIThread) EnqueueOnUIThread(work, label);
			else work();
		}

		/// <summary>
		/// Tells the watchdog the loop is getting through its work, between pieces of a long stretch of it.
		/// </summary>
		internal void ReportProgress() => _watchdog.Heartbeat();

		/// <summary>Throws if the caller is not on the UI thread.</summary>
		public void VerifyAccess()
		{
			if (!IsOnUIThread)
				throw new InvalidOperationException("This operation must run on the UI (main-loop) thread.");
		}

		/// <summary>Marshals work onto the UI thread and awaits completion. Runs inline if already on it.</summary>
		public Task InvokeAsync(Action work) => InvokeAsync(work, null);

		/// <summary>
		/// Marshals work onto the UI thread and awaits completion, tagging it with a best-effort
		/// watchdog label. Runs inline if already on the UI thread.
		/// </summary>
		/// <param name="work">The work to execute on the UI thread.</param>
		/// <param name="label">A diagnostic label for the watchdog breadcrumb, or null.</param>
		public Task InvokeAsync(Action work, string? label)
		{
			ArgumentNullException.ThrowIfNull(work);
			if (IsOnUIThread) { work(); return Task.CompletedTask; }
			var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			EnqueueOnUIThread(() => { try { work(); tcs.SetResult(); } catch (Exception ex) { tcs.SetException(ex); } }, label);
			return tcs.Task;
		}

		/// <summary>Marshals work onto the UI thread, awaits, and returns its result. Runs inline if already on it.</summary>
		public Task<T> InvokeAsync<T>(Func<T> work) => InvokeAsync(work, null);

		/// <summary>
		/// Marshals work onto the UI thread, awaits, and returns its result, tagging it with a
		/// best-effort watchdog label. Runs inline if already on the UI thread.
		/// </summary>
		/// <param name="work">The work to execute on the UI thread.</param>
		/// <param name="label">A diagnostic label for the watchdog breadcrumb, or null.</param>
		public Task<T> InvokeAsync<T>(Func<T> work, string? label)
		{
			ArgumentNullException.ThrowIfNull(work);
			if (IsOnUIThread) return Task.FromResult(work());
			var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
			EnqueueOnUIThread(() => { try { tcs.SetResult(work()); } catch (Exception ex) { tcs.SetException(ex); } }, label);
			return tcs.Task;
		}

		/// <summary>Test hook: drains pending UI actions synchronously on the calling thread.</summary>
		internal void DrainPendingUIActionsForTest() => DrainUIActionQueue();

		/// <summary>
		/// Test hook: wires the console driver's <see cref="IConsoleDriver.ScreenResized"/> event to the
		/// framework's resize handler exactly as <see cref="Run"/> does, without starting the blocking main
		/// loop. Lets headless tests drive the full resize path. Idempotent within a test's lifetime.
		/// </summary>
		private void SubscribeTerminalFocus()
		{
			if (_focusHandler != null) return;
			// The driver raises it on its input thread; handlers get it on the UI thread.
			_focusHandler = (_, e) => EnqueueOnUIThread(() => TerminalFocusChanged?.Invoke(this, e), "terminal:focus");
			_consoleDriver.FocusChanged += _focusHandler;
		}

		/// <summary>Subscribes to the driver's focus reports as <see cref="Run"/> does, without the main loop.</summary>
		internal void WireTerminalFocusForTest() => SubscribeTerminalFocus();

		internal void WireScreenResizeForTest()
		{
			if (_screenResizedHandler != null) return;
			_screenResizedHandler = HandleScreenResize;
			Positioning.NoteDesktopSize();
			_consoleDriver.ScreenResized += _screenResizedHandler;
		}

		#region Window Management

		/// <summary>
		/// Adds a window to the window system.
		/// </summary>
		/// <param name="window">The window to add.</param>
		/// <param name="activateWindow">Whether to activate the window after adding. Defaults to true.</param>
		/// <returns>The added window.</returns>
		public Window AddWindow(Window window, bool activateWindow = true)
		{
			return _windowStateService.AddWindow(window, activateWindow);
		}

		/// <summary>
		/// Closes a window and removes it from the window system.
		/// </summary>
		/// <param name="window">The window to close. If null or not in the system, returns false.</param>
		/// <param name="activateParent">Whether to activate the parent window after closing. Defaults to true.</param>
		/// <param name="force">If true, forces the window to close even if IsClosable is false or OnClosing cancels.</param>
		/// <returns>True if the window was closed successfully; false otherwise.</returns>
		public bool CloseWindow(Window? window, bool activateParent = true, bool force = false)
		{
			return _windowStateService.CloseWindow(window, activateParent, force);
		}

		/// <summary>
		/// Closes a modal window and optionally activates its parent window.
		/// </summary>
		/// <param name="modalWindow">The modal window to close. If null or not a modal window, the method returns without action.</param>
		public void CloseModalWindow(Window? modalWindow)
		{
			_windowStateService.CloseModalWindow(modalWindow);
		}


		#endregion

		#region Window Activation

		/// <summary>
		/// Sets the specified window as the active window, handling modal window logic and focus.
		/// </summary>
		/// <param name="window">The window to activate. If null, the method returns without action.</param>
		public void SetActiveWindow(Window window)
		{
			_windowStateService.SetActiveWindow(window);
		}

		/// <summary>
		/// Cycles to the next active window (Ctrl+T handler).
		/// </summary>
		public void CycleActiveWindow()
		{
			// Delegate to service - it handles window cycling and restoring minimized windows
			_windowStateService.ActivateNextWindow();
		}


		#endregion

		#region Window Operations


		/// <summary>
		/// Finds the topmost window at the specified point.
		/// </summary>
		/// <param name="point">The point in absolute screen coordinates.</param>
		/// <returns>The topmost window at the point, or null if none found.</returns>
		public Window? GetWindowAtPoint(Point point)
		{
			return WindowQueryHelper.GetWindowAtPoint(point, this);
		}

		#endregion

		#region System Control

		/// <summary>
		/// Whether <see cref="HostedSession.Tick"/> waits out its idle interval before returning.
		/// </summary>
		/// <remarks>
		/// <c>true</c> (the default) is what <see cref="Run"/> needs: the loop sleeps between frames
		/// rather than spinning. A host driving frames from its own event loop should set this to
		/// <c>false</c> and pace the calls itself — on a single-threaded host such as WebAssembly a
		/// blocking wait here holds the only thread and no further tick can fire.
		/// </remarks>
		public bool BlockWhenIdle { get; set; } = true;

		/// <summary>
		/// Starts the system for a host that owns its own event loop, and returns a session whose
		/// <see cref="HostedSession.Tick"/> renders one frame.
		/// </summary>
		/// <remarks>
		/// <see cref="Run"/> is this plus a loop: it is the same machinery, differing only in who owns
		/// the loop. Use this when the host already has one — a browser, a game loop, a GUI application
		/// embedding a console surface.
		/// <example>
		/// <code>
		/// using var session = ws.BeginHosted();
		/// while (session.Tick()) await Task.Delay(33);
		/// </code>
		/// </example>
		/// <para>Disposing the session tears down what this established. Call <see cref="HostedSession.Tick"/>
		/// on the thread that called this method — the first call captures it as the UI thread.</para>
		/// </remarks>
		/// <exception cref="InvalidOperationException">The system is already running.</exception>
		public HostedSession BeginHosted()
		{
			if (_running)
				throw new InvalidOperationException("The console window system is already running.");

			StartHostedCore();
			return new HostedSession(this);
		}

		/// <summary>The one-time startup shared by <see cref="Run"/> and <see cref="BeginHosted"/>.</summary>
		private void StartHostedCore()
		{
			try
			{
				StartHostedCoreUnguarded();
			}
			catch
			{
				// The driver may already have switched the terminal to raw mode and the alternate
				// screen. The caller gets the exception; the user gets their terminal back.
				StopHostedCore();
				throw;
			}
		}

		private void StartHostedCoreUnguarded()
		{
			_hostedStopped = false;

			if (_diagnosticsClosedWithLoop)
			{
				_diagnosticsClosedWithLoop = false;
				StartDiagnosticsSocket(_diagnosticsDecision);
			}

			_running = true;

			// Capture the UI (main-loop) thread so IsOnUIThread / InvokeAsync work regardless of
			// the SynchronizationContext setting below.
			_uiThreadId = Environment.CurrentManagedThreadId;

			// Optionally install a UI SynchronizationContext so that `await` in handlers resumes on
			// the main-loop (UI) thread, mirroring the WinForms/WPF model. Opt-out for legacy apps
			// that block on async work on the UI thread (see ConsoleWindowSystemOptions).
			_previousSyncContext = null;
			_installedSyncContext = false;
			if (_options.InstallSynchronizationContext)
			{
				_previousSyncContext = SynchronizationContext.Current;
				SynchronizationContext.SetSynchronizationContext(
					new Core.ConsoleUISynchronizationContext(EnqueueOnUIThread, () => IsOnUIThread, () => LoopHasEnded));
				_installedSyncContext = true;
			}

			// Report the resolved async model so user code can query it at runtime (Issue #35).
			SynchronizationContextInstalled = _installedSyncContext;

			// Subscribe to the console driver events
			// Store handlers in fields so they can be properly unsubscribed in Shutdown()
			_keyPressedHandler = (sender, key) =>
			{
				_inputStateService.EnqueueKey(key);
			};

			_pasteHandler = (_, text) => _inputStateService.EnqueuePaste(text);
			_consoleDriver.Paste += _pasteHandler;

			SubscribeTerminalFocus();

			Positioning.NoteDesktopSize();
			_screenResizedHandler = HandleScreenResize;
			_consoleDriver.ScreenResized += _screenResizedHandler;

			// Register input coordinator event handlers
			Input.RegisterEventHandlers(_keyPressedHandler);

			// Start the console driver
			_consoleDriver.Start();

			// Start watchdog — monitors main loop liveness, provides emergency Ctrl+Q exit
			var wd = _options.Watchdog ?? new Configuration.WatchdogOptions();
			if (wd.Enabled)
			{
				_watchdog.WithLogging(msg => _logService.LogWarning(msg, "Watchdog"));
				_watchdog.WithBreadcrumb(FormatCurrentCallback);
				_watchdog.Start(
					scanForEmergencyExit: ScanInputQueueForEmergencyExit,
					onForceExit: () =>
					{
						_logService.LogCritical("Watchdog: forcing exit \u2014 main loop unresponsive", null, "Watchdog");

						// Stop the loop and restore the terminal either way.
						_running = false;
						_wakeSignal.Set();

						if (!wd.AllowProcessExit)
						{
							// Embedded: the process belongs to the host, and killing it over one wedged
							// loop is not ours to decide. Stop the driver so the terminal is usable and
							// let the host handle a Run() that has returned.
							try { _consoleDriver.Stop(); } catch { }
							return;
						}

						// Hard kill in 1s — guarantees exit even if Stop() deadlocks
						new Thread(() => { Thread.Sleep(1000); Environment.Exit(1); })
						{ IsBackground = true, Name = "WatchdogKill" }.Start();
						try { _consoleDriver.Stop(); } catch { }
						Environment.Exit(1);
					},
					onRecovery: () =>
					{
						// Force full repaint to clear the ANSI banner that was written
						// directly to the terminal, bypassing the CharacterBuffer.
						Render.DesktopNeedsRender = true;
						Render.InvalidateAllWindows();
					},
					onUnresponsive: stalledFor =>
					{
						var args = new Core.UnresponsiveEventArgs(
							stalledFor, _currentPhase, FormatCurrentCallback(), DateTime.UtcNow,
							showBanner: wd.ShowUnresponsiveBanner);
						Unresponsive?.Invoke(this, args);
						return args.ShowBanner;
					},
					onRecovered: wasStalledFor =>
					{
						var args = new Core.RecoveredEventArgs(
							wasStalledFor, DateTime.UtcNow, fullRefresh: wd.FullRefreshOnRecovery);
						Recovered?.Invoke(this, args);
						if (args.FullRefresh)
							ForceFullRepaint();
					});
			}

			// Initialize the console window system with background color and character
			_renderer.FillDesktopBackground(Theme, _consoleDriver.ScreenSize.Width, _consoleDriver.ScreenSize.Height);

			BeginPipedInputDialogWatch();
		}

		/// <summary>
		/// Surfaces a still-running piped-stdin capture as a cancellable progress dialog, once the UI is up.
		/// </summary>
		/// <remarks>
		/// Stdin held open by a live writer never reaches end-of-input, so the capture can outlast startup.
		/// Rather than blocking (which is the bug this replaces) or waiting invisibly, the wait becomes
		/// something the user can see and dismiss. Cancelling leaves <see cref="PipedInput"/> holding
		/// whatever arrived, which is what an application reading best-effort piped input expects.
		/// </remarks>
		private void BeginPipedInputDialogWatch()
		{
			var capture = _pipedInputCapture;
			if (capture == null || capture.IsCompleted) return;
			if (!_pipedInputOptions.ShowDialog) return;

			_ = ShowPipedInputDialogAsync(capture);
		}

		internal async Task ShowPipedInputDialogAsync(Core.PipedInputCapture capture)
		{
			try
			{
				// Grace period: the common finite pipe finishes in well under a millisecond, and a dialog
				// that appears and vanishes reads as a glitch. Only a genuinely slow capture gets one.
				var delay = Task.Delay(_pipedInputOptions.DialogDelayMs);
				if (await Task.WhenAny(capture.Completion, delay).ConfigureAwait(false) == capture.Completion)
					return;

				if (!_running || capture.IsCompleted) return;

				// Building the dialog adds a window, which belongs to the loop thread; the await above
				// resumed on the pool. Only the build is marshalled - its completion is awaited here.
				var completion = await InvokeAsync(() => Dialogs.Dialogs.RunWithProgressAsync<object?>(
					this,
					_pipedInputOptions.DialogTitle,
					_pipedInputOptions.DialogMessage,
					async (CancellationToken cancellationToken, IProgress<Dialogs.ProgressUpdate> _) =>
					{
						// Completes on end-of-input, or unblocks when the user cancels; either way the
						// capture keeps whatever it read, and the background thread is left to finish.
						var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
						using (cancellationToken.Register(() => cancelled.TrySetResult(true)))
							await Task.WhenAny(capture.Completion, cancelled.Task).ConfigureAwait(false);

						return (object?)null;
					}), "system:pipedInputDialog").ConfigureAwait(false);
				await completion.ConfigureAwait(false);
			}
			catch (Exception ex)
			{
				// The dialog is a courtesy over a best-effort capture: never let it take down the app.
				_logService.LogWarning($"Piped-input dialog failed: {ex.Message}", "System");
			}
		}

		/// <summary>Runs one iteration of the main loop. Returns <c>false</c> once the system should stop.</summary>
		internal bool TickCore()
		{
			if (!_running) return false;

			_watchdog.Heartbeat();
			_currentPhase = Core.MainLoopPhase.Input;
			Input.ProcessInput();
			_currentPhase = Core.MainLoopPhase.Drain;
			DrainUIActionQueue();

			// Periodic repaints, on the UI thread, between the queue and the paint.
			// A widget that wants to redraw itself every N ms asks for this rather
			// than running a timer of its own on a pool thread.
			bool repaintDue = ServiceRepaintSchedules();

			// TWO clocks here, deliberately.
			//
			// `machineNow` paces the FRAME. Frame-rate limiting is a statement about
			// the terminal - do not redraw more than TargetFPS times a second - so it
			// belongs to the machine. Pacing on a configured clock means a frozen one
			// renders nothing at all, and an application cannot even start.
			//
			// `now` is what the application BELIEVES the time is, and feeds the
			// animation delta. Reading the machine clock for that meant a
			// TimeProvider an application supplied was ignored by every tween.
			var machineNow = DateTime.UtcNow;
			var elapsed = (machineNow - _lastRenderTime).TotalMilliseconds;

			var now = AnimationTime.GetUtcNow().UtcDateTime;

			// Track performance metrics on EVERY iteration (independent of rendering)
			bool metricsNeedUpdate = false;
			if (Performance.IsPerformanceMetricsEnabled)
			{
				metricsNeedUpdate = Performance.BeginFrame();
				if (metricsNeedUpdate)
				{
					Render.InvalidateStatusCache();
				}

				Performance.UpdateMetrics(
					Windows.Count,
					Windows.Values.Count(w => w.PendingWork != FrameWork.None)
				);
			}

			// Advance animations before rendering.
			//
			// NOT `elapsed`: that is measured from the last RENDER, while this runs
			// on every TICK. A tick that does not render leaves _lastRenderTime
			// alone, so the next tick counts the same span again - and a window
			// being dragged produces many such ticks, which is how an animated
			// desktop background came to run visibly fast while the mouse moved.
			// Animations need time since the last time ANIMATIONS were advanced.
			if (Animations.HasActiveAnimations)
			{
				Animations.Update(now - _lastAnimationTime);
			}

			_lastAnimationTime = now;

			// Advance drag-select autoscroll (independent of EnableAnimations). Per TICK, for the reason
			// given above: an idle spell is not time spent dragging.
			if (DragAutoScrollActive)
			{
				StepDragAutoScroll((machineNow - _lastTickTime).TotalMilliseconds);
			}

			_lastTickTime = machineNow;

			// Advance inline [spinner] markup. ShouldKeepRendering below only keeps the loop calling
			// UpdateDisplay; it does not dirty any window, and RenderWindows skips a clean one. Tick
			// invalidates the controls that painted an inline spinner, so their glyph advances on
			// time instead of only when some other event happens to dirty the window.
			Parsing.MarkupSpinnerClock.Tick(Animations.IsEnabled);

			// Frame pacing: render if windows are dirty OR metrics need update OR desktop needs render OR animations active
			bool shouldRender = repaintDue || AnyWindowDirty() || metricsNeedUpdate || Render.DesktopNeedsRender || Animations.HasActiveAnimations || Parsing.MarkupSpinnerClock.ShouldKeepRendering(Animations.IsEnabled) || Render.IsStatusBarDirty() || _desktopPortalService.AnyPortalDirty() || DragAutoScrollActive;

			// Calculate recommended sleep duration once (used in both branches)
			var recommendedSleep = _inputStateService.GetRecommendedSleepDuration(
				Configuration.SystemDefaults.MinSleepDurationMs,
				Configuration.SystemDefaults.MaxSleepDurationMs);

			if (Performance.IsFrameRateLimitingEnabled)
			{
				// Frame rate limiting enabled: only render if enough time elapsed
				if (shouldRender && elapsed >= Performance.MinFrameTime)
				{
					_currentPhase = Core.MainLoopPhase.Render;
					Render.UpdateDisplay();
					SampleRenderedFrame(elapsed);
					_lastRenderTime = machineNow;

					// Rounded up, not truncated: sleeping 16 ms for a 16.667 ms
					// interval wakes early every frame and the cap drifts high. And
					// floored at one, since MinFrameTime is zero when there is no cap
					// and a zero sleep is a spin.
					_idleTime = Math.Max(1, (int)Math.Ceiling(Performance.MinFrameTime));
				}
				else
				{
					_inputStateService.UpdateIdleState();
					_idleTime = recommendedSleep;
				}
			}
			else
			{
				// Frame rate limiting disabled: render immediately when dirty
				if (shouldRender)
				{
					_currentPhase = Core.MainLoopPhase.Render;
					Render.UpdateDisplay();
					SampleRenderedFrame(elapsed);
					_lastRenderTime = machineNow;
					_idleTime = Configuration.SystemDefaults.FastLoopIdleMs; // Fast loop when dirty, no frame rate cap
				}
				else
				{
					_inputStateService.UpdateIdleState();
					_idleTime = recommendedSleep;
				}
			}

			UpdateCursor();
			if (_uiActionsPending && _idleTime > Configuration.SystemDefaults.MinSleepDurationMs)
				_idleTime = Configuration.SystemDefaults.MinSleepDurationMs;
			_currentPhase = Core.MainLoopPhase.Idle;
			try
			{
				// A host driving frames from its own event loop paces them itself; blocking here would
				// hold its thread (on a single-threaded host, the only one) and starve the next tick.
				if (BlockWhenIdle)
					_wakeSignal.Wait(_idleTime);
				_wakeSignal.Reset();
			}
			catch (ObjectDisposedException)
			{
				// Shutdown disposed the signal — stop ticking.
				_running = false;
			}

			return _running;
		}

		/// <summary>Files the frame just rendered into the performance window.</summary>
		/// <param name="intervalMs">Since the previous rendered frame.</param>
		/// <remarks>
		/// <para>
		/// Called from the render branches only, so what it measures is the rate the
		/// screen actually changes at. The loop iterates far more often than it
		/// renders - it wakes for input and for idle bookkeeping - so sampling per
		/// iteration would report a rate nobody is seeing.
		/// </para>
		/// <para>
		/// The per-stage costs come from the renderer's own metrics, which it records
		/// only while diagnostics are on. Without them the frame is still filed, with
		/// its interval and zero costs: the achieved rate is the thing most worth
		/// having and it must not need a flag.
		/// </para>
		/// </remarks>
		private void SampleRenderedFrame(double intervalMs)
		{
			var m = RenderingDiagnostics?.LastMetrics;

			Performance.Frames.Add(new Performance.FrameSampleRing.Sample(
				IntervalMs: intervalMs,
				LayoutMs: m?.DomLayoutTimeMs ?? 0,
				AnsiMs: m?.AnsiGenerationTimeMs ?? 0,
				OutputMs: m?.ConsoleOutputTimeMs ?? 0,
				CompareMs: m?.BufferComparisonTimeMs ?? 0,
				BytesWritten: m?.BytesWritten ?? 0,
				CellsRendered: m?.CellsActuallyRendered ?? 0,
				CellsMarked: m?.DirtyCellsMarked ?? 0));
		}

		/// <summary>The teardown shared by <see cref="Run"/> and <see cref="HostedSession.Dispose"/>.</summary>
		internal void StopHostedCore()
		{
			if (_hostedStopped) return;
			_hostedStopped = true;
			_running = false;

			// Stop the watchdog with the loop it watches. Left running it would keep sampling a
			// heartbeat nobody is beating any more, decide the loop is hung, and escalate — a
			// finished session must not be able to act on a loop that no longer exists.
			_watchdog.Stop();

			// Restore the previously-installed SynchronizationContext for the calling thread
			// (only if we installed our own).
			if (_installedSyncContext)
				SynchronizationContext.SetSynchronizationContext(_previousSyncContext);
			_installedSyncContext = false;

			// The hosted session has ended — the resolved async model no longer applies.
			SynchronizationContextInstalled = false;

			// Ctrl+Q and RequestExit end the loop without anyone calling Shutdown, so what must not
			// outlive the loop is released here. Everything released is taken up again by the next start.
			UnsubscribeDriverEvents();

			// ALWAYS restore console state (mouse mode, cursor, etc.)
			// This ensures the terminal is usable even if the app crashes
			try
			{
				_consoleDriver.Stop();
			}
			catch
			{
				// Ignore cleanup errors - we're already exiting
			}

			if (_shutDown) return; // Shutdown has already closed the socket and saved the registry

			if (_diagnosticsServer != null)
			{
				_diagnosticsServer.Dispose();
				_diagnosticsServer = null;
				_diagnosticsClosedWithLoop = true;
			}

			try
			{
				_registryStateService?.Save();
			}
			catch (Exception ex)
			{
				_logService.LogError("Registry could not be saved on exit", ex, "System");
			}
		}

		/// <summary>
		/// Runs the console window system until it exits.
		/// </summary>
		/// <returns>The process exit code.</returns>
		/// <summary>
		/// Starts the main event loop of the window system. Blocks until <see cref="Shutdown"/> is called.
		/// </summary>
		/// <remarks>
		/// This is <see cref="BeginHosted"/> plus the loop. A host that owns its own event loop calls
		/// that instead.
		/// </remarks>
		/// <returns>The exit code set by <see cref="Shutdown"/> or 1 if an unhandled exception occurred.</returns>
		/// <exception cref="InvalidOperationException">The driver does not support a blocking loop.</exception>
		public int Run()
		{
			if (!_consoleDriver.SupportsBlockingLoop)
				throw new InvalidOperationException(
					$"{_consoleDriver.GetType().Name} cannot be driven by a blocking loop. " +
					"Use BeginHosted() and drive frames from the host's own event loop.");

			Exception? fatalException = null;
			StartHostedCore();

			try
			{
				while (_running)
				{
					if (!TickCore()) break;
				}
			}
			catch (Exception ex)
			{
				LogService?.LogCritical($"Unhandled exception in main loop: {ex.Message}", ex, "System");
				fatalException = ex;
				_exitCode = 1;
			}
			finally
			{
				StopHostedCore();
			}

			// After console is restored, show error message to user
			if (fatalException != null)
			{
				Console.ForegroundColor = ConsoleColor.Red;
				Console.WriteLine($"Fatal error: {fatalException.Message}");
				Console.ResetColor();
				Console.WriteLine(fatalException.StackTrace);
			}

			return _exitCode;
		}

		/// <summary>
		/// Starts the system on a background thread and returns once it has rendered a frame.
		/// </summary>
		/// <param name="startTimeout">
		/// How long to wait for that first frame before giving up. The default is ample for a
		/// real application; raise it only if startup does heavy work.
		/// </param>
		/// <param name="stopTimeout">How long <see cref="BackgroundSession.Dispose"/> waits for the loop to end.</param>
		/// <returns>A session that keeps the application running until disposed.</returns>
		/// <exception cref="InvalidOperationException">The system is already running, or it did not start in time.</exception>
		/// <remarks>
		/// <para>
		/// <see cref="Run"/> owns the loop and blocks; <see cref="BeginHosted"/> hands the loop
		/// to the caller. This is the third case - the system owns the loop and the caller keeps
		/// its thread - which is what a host needs when something else owns the main thread: a
		/// web server, a test, an agent driving the application from outside.
		/// </para>
		/// <para>
		/// Returns after the FIRST FRAME, not merely after the thread starts. A caller that
		/// connects to the diagnostics socket or captures the screen immediately afterwards
		/// would otherwise race the application into existence.
		/// </para>
		/// <para>
		/// A failure during startup is thrown from here, where the caller cannot miss it. A
		/// failure afterwards lands in <see cref="BackgroundSession.Fault"/>, because nobody is
		/// awaiting the thread and the only other symptom would be a screen that stopped
		/// changing.
		/// </para>
		/// <example>
		/// <code>
		/// var ws = new ConsoleWindowSystem(new HeadlessConsoleDriver(120, 40), options);
		/// BuildUI(ws);
		///
		/// using var session = ws.RunInBackground();
		/// // the app is up and has painted; drive it, capture it, assert on it
		/// </code>
		/// </example>
		/// </remarks>
		public BackgroundSession RunInBackground(
			TimeSpan? startTimeout = null,
			TimeSpan? stopTimeout = null)
		{
			if (_running)
				throw new InvalidOperationException("The console window system is already running.");

			// Same restriction as Run: a host whose platform has one thread cannot be given a
			// second one to loop on. Such a host drives frames itself through BeginHosted.
			if (!_consoleDriver.SupportsBlockingLoop)
				throw new InvalidOperationException(
					$"{_consoleDriver.GetType().Name} cannot be driven by a loop on another thread. " +
					"Use BeginHosted() and drive frames from the host's own event loop.");

			var started = new TaskCompletionSource<Exception?>(
				TaskCreationOptions.RunContinuationsAsynchronously);

			BackgroundSession? session = null;

			var thread = new Thread(() =>
			{
				try
				{
					StartHostedCore();
				}
				catch (Exception ex)
				{
					// Startup failed, so there will never be a frame. Hand the exception to the
					// caller rather than letting it die unobserved on this thread.
					started.TrySetResult(ex);
					return;
				}

				try
				{
					while (_running && session?.Stopping != true)
					{
						if (!TickCore()) break;

						// Signal on a real FRAME, not on a tick. A tick does input and
						// animation work whether or not it paints - rendering is gated by the
						// frame-rate check - so signalling per tick would let the caller
						// return to a screen that does not exist yet.
						if (_consoleDriver.FrameNumber > 0) started.TrySetResult(null);
					}
				}
				catch (Exception ex)
				{
					_logService.LogCritical($"Unhandled exception in background loop: {ex.Message}", ex, "System");

					if (session != null) session.Fault = ex;
					started.TrySetResult(ex);
				}
				finally
				{
					StopHostedCore();

					// A loop that exited before painting must not leave the caller waiting out
					// the full timeout for a frame that is never coming.
					started.TrySetResult(null);
				}
			})
			{
				IsBackground = true,
				Name = $"SharpConsoleUI loop ({_consoleDriver.GetType().Name})",
			};

			session = new BackgroundSession(this, thread, stopTimeout ?? TimeSpan.FromSeconds(5));
			thread.Start();

			var timeout = startTimeout ?? TimeSpan.FromSeconds(30);
			if (!started.Task.Wait(timeout))
			{
				session.Dispose();
				throw new InvalidOperationException(
					$"The console window system did not render a frame within {timeout.TotalSeconds:0.#}s. "
					+ "Startup is either blocked or slower than the timeout allows; pass a larger "
					+ "startTimeout if it is genuinely slow.");
			}

			if (started.Task.Result is { } startupFailure)
			{
				session.Dispose();
				throw new InvalidOperationException(
					$"The console window system failed to start: {startupFailure.Message}", startupFailure);
			}

			return session;
		}

		/// <summary>Detaches from everything <see cref="StartHostedCoreUnguarded"/> subscribed to.</summary>
		private void UnsubscribeDriverEvents()
		{
			if (_keyPressedHandler != null)
			{
				Input.UnregisterEventHandlers(_keyPressedHandler);
				_keyPressedHandler = null;
			}

			if (_pasteHandler != null)
			{
				_consoleDriver.Paste -= _pasteHandler;
				_pasteHandler = null;
			}

			if (_focusHandler != null)
			{
				_consoleDriver.FocusChanged -= _focusHandler;
				_focusHandler = null;
			}

			if (_screenResizedHandler != null)
			{
				_consoleDriver.ScreenResized -= _screenResizedHandler;
				_screenResizedHandler = null;
			}
		}

		/// <summary>
		/// Gracefully shuts down the console window system with the specified exit code
		/// </summary>
		/// <param name="exitCode">The exit code to return</param>
		public void Shutdown(int exitCode = 0)
		{
			_logService.LogDebug($"Console window system shutting down (exit code: {exitCode})");
			_exitCode = exitCode;
			_running = false;

			_shutDown = true;

			UnsubscribeDriverEvents();

			// Dispose desktop background service (stops animation timer)
			_desktopBackgroundService.Dispose();

			// Dispose watchdog (stops timer thread)
			_watchdog.Dispose();

			// Close the diagnostics socket and remove its file, so a later run does not trip
			// over a stale one.
			_diagnosticsServer?.Dispose();
			_diagnosticsServer = null;

			// Dispose wake signal
			_wakeSignal.Dispose();

			// Save registry on shutdown (auto-on-shutdown flush mode)
			_registryStateService?.Dispose();
		}

		/// <summary>
		/// Scans the input queue for emergency exit keys (Ctrl+Q or Ctrl+C).
		/// Called by the watchdog on its timer thread when the main loop is stale.
		/// It only looks: the keys stay where they are, in their place among the
		/// clicks, for the main loop to handle if it recovers.
		/// </summary>
		private bool ScanInputQueueForEmergencyExit()
		{
			bool found = _inputStateService.HasPendingKey(key =>
				key.Modifiers.HasFlag(ConsoleModifiers.Control) && key.Key is (ConsoleKey.Q or ConsoleKey.C));
			if (found)
				_logService.LogWarning("Watchdog: emergency exit key found in the waiting input", "Watchdog");

			return found;
		}

		/// <summary>
		/// Forces an immediate render cycle, bypassing frame rate limiting.
		/// Intended for benchmarking and testing scenarios.
		/// </summary>
		public void ForceRender()
		{
			Render.UpdateDisplay();
		}

		/// <summary>
		/// Processes one iteration of the main loop (input, queued UI actions, display, cursor).
		/// This is useful for modal dialogs that need to block while still processing UI events,
		/// and for a host that owns its own loop and drives frames itself.
		/// </summary>
		/// <remarks>
		/// Drains the <see cref="EnqueueOnUIThread(Action)"/> queue, in the same order
		/// <see cref="Run"/> does. Without that, work marshalled from a background thread never
		/// runs under a host that pumps this method instead of calling <c>Run</c> - it simply
		/// accumulates, and every caller that waits on it times out. A modal dialog that
		/// awaits a background task, and the diagnostics socket, both depend on this.
		/// </remarks>
		public void ProcessOnce()
		{
			Input.ProcessInput();
			DrainUIActionQueue();
			Render.UpdateDisplay();
			UpdateCursor();
		}

		/// <summary>
		/// Forces a full screen clear and desktop repaint.
		/// Used when desktop bounds change (e.g., panel visibility toggle).
		/// </summary>
		public void ForceFullRedraw()
		{
			_consoleDriver.Clear();
			_renderer.FillDesktopBackground(Theme, _consoleDriver.ScreenSize.Width, _consoleDriver.ScreenSize.Height);
			Render.DesktopNeedsRender = true;
			Render.InvalidateAllWindows();
		}

		/// <summary>
		/// Forces a complete screen repaint that re-emits every cell, including regions the diff
		/// renderer would otherwise skip. Resets the driver's front buffer so stray terminal output
		/// (manual console writes, the unresponsive banner) is overwritten. Called on recovery.
		/// </summary>
		public void ForceFullRepaint()
		{
			_consoleDriver.InvalidateFrontBuffer();
			_renderer.FillDesktopBackground(Theme, _consoleDriver.ScreenSize.Width, _consoleDriver.ScreenSize.Height);
			Render.DesktopNeedsRender = true;
			Render.InvalidateAllWindows();
		}

		/// <summary>
		/// Requests the window system to exit with the specified exit code.
		/// </summary>
		public void RequestExit(int exitCode)
		{
			_exitCode = exitCode;
			_running = false;
		}


		#endregion

		#endregion

		#region Private Methods

		#region Event Handlers

		/// <summary>
		/// Handles screen resize events by adjusting window positions and sizes.
		/// </summary>
		private void HandleScreenResize(object? sender, Size size)
			=> RunOnUIThread(() => ApplyScreenResize(size), "resize");

		private void ApplyScreenResize(Size size)
		{
			// Use the size reported by the resize event rather than re-querying the
			// driver. The event size is the one the console buffer was just rebuilt
			// with; re-reading ScreenSize here can return a transient/stale value while
			// the terminal is still settling after a maximize/restore (e.g. on Windows,
			// where Console.WindowWidth/Height lag during the animation), which would
			// size windows inconsistently with the buffer. See issue #31.
			Helpers.Size desktopSize = new Helpers.Size(
				size.Width,
				Math.Max(0, size.Height - Render.GetTopStatusHeight() - Render.GetBottomStatusHeight()));

			_consoleDriver.Clear();

			_renderer.FillDesktopBackground(Theme, size.Width, size.Height);

			var freeWindows = new List<Window>();
			foreach (var window in Windows.Values)
			{
				if (window.State == WindowState.Maximized)
				{
					window.SetSize(desktopSize.Width, desktopSize.Height);
					window.SetPosition(new Point(0, 0));
				}
				else if (window.Placement is Layout.Placement placement)
				{
					// Sticky placement: re-resolve against the new usable desktop (like Maximized re-fits).
					// Plain SetSize/SetPosition is safe here — the manual-clear only fires from
					// StartDrag/StartResize (user interaction), not from these bound-sets.
					var r = WindowPlacementService.ResolveDesktopBounds(placement);
					window.SetSize(r.Width, r.Height);
					window.SetPosition(new Point(r.X, r.Y));
				}
				else
				{
					freeWindows.Add(window);
				}

				window.Invalidate(Invalidation.Relayout);
			}
			Positioning.KeepInView(freeWindows, desktopSize);

			Render.InvalidateStatusCache();

			// App-facing resize hook: run consumer reflow on the UI thread, then re-invalidate behind it.
			// Queue order (FIFO on the UI thread) guarantees the re-invalidate runs after the reflow handlers.
			// Skipped entirely when no app subscribed — apps that don't reflow pay nothing new (pass 1 covered them).
			if (WindowResized != null)
			{
				EnqueueOnUIThread(() => RaiseWindowResized(size), "resize:reflow");
				EnqueueOnUIThread(InvalidateAllWindows, "resize:reinvalidate");
			}
		}

		/// <summary>
		/// Invokes every <see cref="WindowResized"/> handler in isolation so one throwing handler can neither
		/// break the resize nor prevent the framework's post-handler re-invalidation. Runs on the UI thread.
		/// </summary>
		private void RaiseWindowResized(Size size)
		{
			var handlers = WindowResized;
			if (handlers == null) return;
			foreach (var d in handlers.GetInvocationList())
			{
				try { ((EventHandler<Size>)d).Invoke(this, size); }
				catch (Exception ex) { LogService?.LogError($"WindowResized handler error: {ex.Message}", ex, "System"); }
			}
		}

		/// <summary>
		/// Re-invalidates every window for relayout (pass 2 after a console resize reflow). Runs on the UI thread.
		/// </summary>
		private void InvalidateAllWindows()
		{
			foreach (var window in Windows.Values)
				window.Invalidate(Invalidation.Relayout);
		}

		#endregion

		#region Helper Methods

		/// <summary>
		/// Drains all pending UI actions from the queue. Called on the main thread.
		/// </summary>
		private void DrainUIActionQueue()
		{
			if (!_uiActionsPending) return;
			_uiActionsPending = false;

			// The drain processes the WHOLE queue in this single main-loop iteration, but the heartbeat
			// only fires once per iteration (at the loop top). A caller that floods EnqueueOnUIThread
			// faster than the loop iterates — e.g. a frame loop whose await-continuation re-enqueues the
			// next frame WHILE this drain is still running, so the queue never empties — would make one
			// drain run hundreds of short actions back-to-back and falsely trip the watchdog, even though
			// the UI thread is actively making progress. Pulse the heartbeat as the drain advances so a
			// long-but-productive drain reads as alive. This does NOT mask a real hang: the pulse sits
			// BETWEEN actions, so a single action that blocks longer than the threshold still stalls.
			long lastPulse = Environment.TickCount64;

			while (_uiActionQueue.TryDequeue(out var item))
			{
				// Counted for as long as it runs. TryDequeue takes the action OUT
				// of the queue before it executes, so between those two moments
				// the work exists nowhere the system can see: the queue answers
				// empty, truthfully, while the action it held is halfway done,
				// and a caller asking whether the system has settled is told yes.
				//
				// Outside the catch below, which is per action: the count has to
				// come back down even when the action throws.
				_uiActionsRunning.While(() =>
				{
					using (new Core.UiCallbackScope(this, item.Label ?? "UIAction"))
					{
						try
						{
							item.Action();
						}
						catch (Exception ex)
						{
							LogService?.LogError($"Error in EnqueueOnUIThread action: {ex.Message}", ex, "System");
						}
					}
				});

				long nowTick = Environment.TickCount64;
				if (nowTick - lastPulse >= _uiDrainHeartbeatIntervalMs)
				{
					_watchdog.Heartbeat();
					lastPulse = nowTick;
				}
			}

			// A drained queue deliberately does NOT set DesktopNeedsRender. An action that
			// changes something drawable invalidates what it changed - that is the framework's
			// dirty contract, and SetProperty upholds it for every control property - so
			// claiming the whole desktop needs repainting on behalf of every action was both
			// unnecessary and unbounded: an application that posts work every frame (a progress
			// pump, an await-continuation that re-enqueues) kept the flag true on every tick and
			// sat at the frame cap forever, compositing frames that wrote nothing. The queue
			// being non-empty is a reason to look, not a reason to paint.
			//
			// Actions that move a window or change desktop geometry still force the full redraw
			// themselves, through ForceFullRedraw and the window-state paths, and the tick
			// already shortens its sleep off _uiActionsPending, so queued work is still
			// serviced promptly without a frame being manufactured for it.
		}

		/// <summary>
		/// Checks if any window has the dirty flag set.
		/// </summary>
		private bool AnyWindowDirty()
		{
			foreach (var window in Windows.Values)
			{
				if (window.PendingWork != FrameWork.None) return true;
			}
			return false;
		}

		/// <summary>
		/// Computes a hash representing the current state of windows for task bar caching.
		/// Includes window titles, states, and count to detect changes.
		/// </summary>
		private void MoveOrResizeOperation(Window? window, WindowTopologyAction windowTopologyAction, Direction direction)
		{
			Positioning.MoveOrResizeOperation(window, windowTopologyAction, direction);

		}

		internal void UpdateCursor()
		{
			// A desktop portal (e.g. a command palette) renders on top of windows and owns focus
			// independently of the window's FocusManager. When the top portal hosts a focused text
			// input, it — not the active window — must drive the caret. Falls through to the window
			// path (and so restores the window's own cursor behavior) when no portal owns a cursor.
			if (TryUpdateCursorFromActivePortal())
			{
				lock (_consoleLock)
				{
					_cursorStateService.ApplyCursorToConsole(
						_consoleDriver.ScreenSize.Width,
						_consoleDriver.ScreenSize.Height);
				}
				return;
			}

			// Read once: the window may be closed from another thread while its cursor is worked out
			var window = ActiveWindow;
			if (window?.EventDispatcher is { } dispatcher && dispatcher.HasInteractiveContent(out var cursorPosition))
			{
				var (absoluteLeft, absoluteTop) = GeometryHelpers.TranslateToAbsolute(window, new Point(cursorPosition.X, cursorPosition.Y), DesktopUpperLeft.Y);

				int windowScreenTop = window.Top + DesktopUpperLeft.Y;

				// Check if the cursor position is within the console window boundaries
				// and within the active window's boundaries
				bool isWithinBounds =
					absoluteLeft >= 0 && absoluteLeft < _consoleDriver.ScreenSize.Width &&
					absoluteTop >= DesktopUpperLeft.Y && absoluteTop < DesktopUpperLeft.Y + DesktopDimensions.Height &&
					absoluteLeft >= window.Left && absoluteLeft < window.Left + window.Width &&
					windowScreenTop <= absoluteTop && absoluteTop < windowScreenTop + window.Height;


				if (isWithinBounds)
				{
					// Get the owner control if available
					IWindowControl? ownerControl = null;
					CursorShape cursorShape = CursorShape.Block;
					// Seed blink from the system-wide default; a per-cursor provider may override it below.
					CursorBlink cursorBlink = _defaultCursorBlink;

					if (dispatcher.CaretOwner is { } windowControl)
					{
						ownerControl = windowControl;

						// Use FocusManager as the source of truth for the deepest focused control
						var deepestControl = dispatcher.CaretControl;

						// Check deepest control first, then fall back to top-level control
						if (deepestControl is ICursorShapeProvider deepShapeProvider &&
							deepShapeProvider.PreferredCursorShape.HasValue)
						{
							cursorShape = deepShapeProvider.PreferredCursorShape.Value;
						}
						else if (windowControl is ICursorShapeProvider shapeProvider &&
							shapeProvider.PreferredCursorShape.HasValue)
						{
							cursorShape = shapeProvider.PreferredCursorShape.Value;
						}

						// Blink resolves the same way: deepest provider first, then top-level control.
						if (deepestControl is ICursorBlinkProvider deepBlinkProvider &&
							deepBlinkProvider.PreferredCursorBlink.HasValue)
						{
							cursorBlink = deepBlinkProvider.PreferredCursorBlink.Value;
						}
						else if (windowControl is ICursorBlinkProvider blinkProvider &&
							blinkProvider.PreferredCursorBlink.HasValue)
						{
							cursorBlink = blinkProvider.PreferredCursorBlink.Value;
						}
					}

					// Update cursor state service with new state
					_cursorStateService.UpdateFromWindowSystem(
						ownerWindow: window,
						logicalPosition: cursorPosition,
						absolutePosition: new Point(absoluteLeft, absoluteTop),
						ownerControl: ownerControl,
						shape: cursorShape,
						blink: cursorBlink);
				}
				else
				{
					_cursorStateService.HideCursor();
				}
			}
			else
			{
				_cursorStateService.HideCursor();
			}

			// Apply cursor state to the actual console
			// CRITICAL: Protect Console I/O with lock to prevent concurrent writes
			// from corrupting ANSI sequences during InputLoop's mouse parsing
			lock (_consoleLock)
			{
				_cursorStateService.ApplyCursorToConsole(
					_consoleDriver.ScreenSize.Width,
					_consoleDriver.ScreenSize.Height);
			}
		}

		/// <summary>
		/// Drives the caret from the top desktop portal's focused child when one owns a logical cursor.
		/// Returns true when a portal owns the cursor surface (so the window cursor path is skipped),
		/// false to let <see cref="UpdateCursor"/> fall through to the active window.
		/// </summary>
		/// <remarks>
		/// Portals manage focus via <see cref="Controls.PortalContentBase.PortalFocusedControl"/>, not the
		/// window's FocusManager, so the focused child's cursor never reaches the window cursor path. The
		/// portal reports its child's cursor in portal-buffer space; adding the portal's
		/// <see cref="Core.DesktopPortal.BufferOrigin"/> lands it on screen. When the top portal exposes no
		/// cursor (no focused text input), this returns false and the window keeps its own caret behavior.
		/// </remarks>
		private bool TryUpdateCursorFromActivePortal()
		{
			// A tooltip may be above what the user types in.
			var portal = _desktopPortalService.Portals.LastOrDefault(open => open.IsHitTestVisible);
			if (portal?.Content is not Controls.PortalContentBase portalContent)
				return false;

			var portalCursor = portalContent.GetPortalBufferCursor();
			if (portalCursor == null)
				return false; // Portal has no focused text-input cursor — let the window path run.

			int absoluteLeft = portal.BufferOrigin.X + portalCursor.Value.X;
			int absoluteTop = portal.BufferOrigin.Y + portalCursor.Value.Y;

			bool isWithinBounds =
				absoluteLeft >= 0 && absoluteLeft < _consoleDriver.ScreenSize.Width &&
				absoluteTop >= 0 && absoluteTop < _consoleDriver.ScreenSize.Height;

			if (!isWithinBounds)
			{
				_cursorStateService.HideCursor();
				return true;
			}

			var cursorShape = portalContent.PortalCursorShape ?? CursorShape.Block;

			_cursorStateService.UpdateFromWindowSystem(
				ownerWindow: ActiveWindow,
				logicalPosition: portalCursor.Value,
				absolutePosition: new Point(absoluteLeft, absoluteTop),
				ownerControl: portalContent,
				shape: cursorShape,
				blink: _defaultCursorBlink);

			return true;
		}

		private void UpdateStatusBarBounds()
		{
			Render.UpdateStatusBarBounds();
		}

		#endregion

		#endregion

		#region Settings Registration

		/// <summary>
		/// Registers a settings group with multiple pages, shown in the Settings dialog.
		/// </summary>
		/// <param name="name">The display name of the settings group.</param>
		/// <param name="accentColor">The accent color used for this group in the navigation sidebar.</param>
		/// <param name="configure">Action that configures the group's pages via a builder.</param>
		public void RegisterSettingsGroup(string name, Color accentColor, Action<SettingsGroupBuilder> configure)
			=> _settingsRegistrationService.RegisterGroup(name, accentColor, configure);

		/// <summary>
		/// Registers a single settings page under the "Extensions" group in the Settings dialog.
		/// </summary>
		/// <param name="name">The display name of the settings page.</param>
		/// <param name="icon">Optional icon character or string shown beside the page name.</param>
		/// <param name="subtitle">Optional subtitle shown below the page name.</param>
		/// <param name="content">Factory that populates the page content panel.</param>
		public void RegisterSettingsPage(string name, string? icon = null,
			string? subtitle = null, Action<ScrollablePanelControl>? content = null)
			=> _settingsRegistrationService.RegisterPage(name, icon, subtitle, content);

		#endregion

		#region Global Shortcuts

		/// <summary>
		/// Registers a global keyboard shortcut that is handled before routing to windows.
		/// The key is always consumed (it does not continue to the focused window). To let the
		/// handler decide whether the key is consumed, use the <see cref="Func{TResult}"/> overload.
		/// </summary>
		/// <param name="modifiers">The modifier keys (e.g. Control, Alt, Shift).</param>
		/// <param name="key">The key to bind.</param>
		/// <param name="action">The action to invoke when the shortcut is pressed.</param>
		public void RegisterGlobalShortcut(ConsoleModifiers modifiers, ConsoleKey key, Action action)
			=> _globalShortcuts[(modifiers, key)] = () => { action(); return true; };

		/// <summary>
		/// Registers a global keyboard shortcut whose handler decides whether the key is consumed.
		/// Return <c>true</c> to consume the key (stop routing); return <c>false</c> to decline,
		/// letting the key continue down the normal pipeline (window cycle, exit key, active window).
		/// This enables conditional shortcuts — e.g. a global Ctrl+Q that reaches a focused control
		/// but acts globally when nothing relevant is focused.
		/// </summary>
		/// <param name="modifiers">The modifier keys (e.g. Control, Alt, Shift).</param>
		/// <param name="key">The key to bind.</param>
		/// <param name="action">
		/// The handler to invoke; returns <c>true</c> to consume the key, <c>false</c> to decline.
		/// </param>
		public void RegisterGlobalShortcut(ConsoleModifiers modifiers, ConsoleKey key, Func<bool> action)
			=> _globalShortcuts[(modifiers, key)] = action;

		/// <summary>
		/// Tries to execute a registered global shortcut for the given key info.
		/// Returns the handler's result (<c>true</c> = consumed), or <c>false</c> when no shortcut
		/// is registered for the key or the handler declined.
		/// </summary>
		internal bool TryHandleGlobalShortcut(ConsoleKeyInfo keyInfo)
			=> _globalShortcuts.TryGetValue((keyInfo.Modifiers, keyInfo.Key), out var action) && action();

		#endregion

	}
}
