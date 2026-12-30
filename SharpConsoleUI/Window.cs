// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Rendering;

namespace SharpConsoleUI
{
	/// <summary>
	/// Specifies the current state of a window.
	/// </summary>
	public enum WindowState
	{
		/// <summary>
		/// Window is displayed at its normal size and position.
		/// </summary>
		Normal,
		/// <summary>
		/// Window is minimized and not visible in the content area.
		/// </summary>
		Minimized,
		/// <summary>
		/// Window is maximized to fill the entire desktop area.
		/// </summary>
		Maximized
	}

	/// <summary>
	/// The kind of work a caller requests when invalidating. There is no <c>None</c>: "request nothing"
	/// is not a meaningful invalidation. Values match <see cref="FrameWork"/>'s non-None values.
	/// </summary>
	public enum Invalidation : int
	{
		/// <summary>Appearance-only change (colour/content of cells). Measure is skipped; cached layout is reused.</summary>
		Repaint = 1,
		/// <summary>Size/position-affecting change. Full Measure + Arrange + Paint.</summary>
		Relayout = 2
	}

	/// <summary>
	/// A window's pending-frame work — the read-only accumulator state the render engine consults.
	/// Ordered (<c>None &lt; Repaint &lt; Relayout</c>); <see cref="None"/> is the clean state and the identity
	/// of the monotone Max-join. Callers never produce <c>None</c>; they use <see cref="Invalidation"/>.
	/// </summary>
	public enum FrameWork : int
	{
		/// <summary>No pending work — the window is clean and is skipped this frame.</summary>
		None = 0,
		/// <summary>Paint-only pending; Measure is skipped.</summary>
		Repaint = 1,
		/// <summary>Layout pending; full Measure + Arrange + Paint.</summary>
		Relayout = 2
	}

	/// <summary>
	/// Specifies the visual style of a window's border.
	/// </summary>
	public enum BorderStyle
	{
		/// <summary>
		/// Double-line border characters (╔═╗║╚╝ when active, ┌─┐│└┘ when inactive).
		/// This is the default and traditional border style.
		/// </summary>
		DoubleLine,

		/// <summary>
		/// Single-line border characters (┌─┐│└┘).
		/// </summary>
		Single,

		/// <summary>
		/// Rounded border characters (╭─╮│╰╯).
		/// </summary>
		Rounded,

		/// <summary>
		/// No visible border. Border areas render as spaces with window background color.
		/// Layout dimensions unchanged - border space still exists but is invisible.
		/// </summary>
		None,

		/// <summary>
		/// No frame at all. Content fills the entire window rect (no reserved border/title row or
		/// column). The window has no interactive frame — no title bar, drag-to-move handle, resize
		/// edges, resize grip, or title buttons — so frame areas cannot be clicked; all mouse events go
		/// to content. Move/resize remain possible programmatically (SetPosition/SetSize) or via
		/// keyboard. Distinct from None, which keeps a 1-cell invisible frame.
		/// </summary>
		Frameless
	}

	/// <summary>
	/// Provides data for the window closing event, allowing cancellation of the close operation.
	/// </summary>
	public class ClosingEventArgs : EventArgs
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ClosingEventArgs"/> class.
		/// </summary>
		/// <param name="force">Whether this is a forced close that cannot be cancelled.</param>
		public ClosingEventArgs(bool force = false)
		{
			Force = force;
		}

		/// <summary>
		/// Gets a value indicating whether this is a forced close.
		/// When true, the close cannot be cancelled (Allow is ignored).
		/// Handlers can use this to perform cleanup knowing the window will close.
		/// </summary>
		public bool Force { get; }

		/// <summary>
		/// Gets or sets a value indicating whether the window close operation should be allowed.
		/// Set to false to cancel the close operation. Ignored when <see cref="Force"/> is true.
		/// </summary>
		public bool Allow { get; set; } = true;
	}

	/// <summary>
	/// Provides data for the key pressed event within a window.
	/// </summary>
	public class KeyPressedEventArgs : EventArgs
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="KeyPressedEventArgs"/> class.
		/// </summary>
		/// <param name="keyInfo">The key information for the pressed key.</param>
		/// <param name="alreadyHandled">Indicates whether the key was already handled by a control.</param>
		public KeyPressedEventArgs(ConsoleKeyInfo keyInfo, bool alreadyHandled)
		{
			KeyInfo = keyInfo;
			AlreadyHandled = alreadyHandled;
		}

		/// <summary>
		/// Gets a value indicating whether the key press was already handled by a focused control.
		/// </summary>
		public bool AlreadyHandled { get; private set; }

		/// <summary>
		/// Gets or sets a value indicating whether this key press event has been handled.
		/// </summary>
		public bool Handled { get; set; }

		/// <summary>
		/// Gets the key information for the pressed key.
		/// </summary>
		public ConsoleKeyInfo KeyInfo { get; }
	}

	/// <summary>
	/// Represents a window in the console UI system that can contain controls and handle user input.
	/// Implements <see cref="IContainer"/> for control management.
	/// </summary>
	public partial class Window : Controls.IContainer, Controls.IBackgroundFiller, Controls.IControlHost, Controls.IPortalHost, Layout.IDockSurfaceProvider, INotifyPropertyChanged
	{
		internal readonly List<IWindowControl> _controls = new();
		internal readonly List<IInteractiveControl> _interactiveContents = new();
		internal readonly object _lock = new();

		private static int _nextCreationOrder = 0;
		private static readonly object _creationOrderLock = new();
		private int _creationOrder;

		private Window? _parentWindow;
		internal WindowLayoutManager _layoutManager;
		private Windows.WindowContentManager _contentManager;
		private Color? _activeBorderForegroundColor;
		private Color? _activeTitleForegroundColor;
		internal int _bottomStickyHeight;
		private List<string> _bottomStickyLines = new List<string>();

		/// <summary>
		/// Gets the number of content lines from the buffer (used for scroll calculations).
		/// </summary>
		internal int ContentLineCount => _renderer?.Buffer?.Height ?? 0;

		private string _guid = string.Empty;
		private Color? _inactiveBorderForegroundColor;
		private Color? _inactiveTitleForegroundColor;
		private bool _isActive;
		private Controls.IFocusableControl? _savedFocusOnDeactivate;
		/// <summary>Manages focus state for this window. Use to set, query, or move focus.</summary>
		public FocusManager FocusManager { get; private set; } = null!;
		/// <summary>Coordinates text selection across selectable controls in this window (single active selection).</summary>
		public SelectionManager SelectionManager { get; private set; } = null!;
		internal WindowRootScope RootScope { get; private set; } = null!;
		private int? _minimumHeight = Configuration.ControlDefaults.DefaultWindowMinimumHeight;
		private int? _minimumWidth = Configuration.ControlDefaults.DefaultWindowMinimumWidth;
		private bool _isModal = false;
		private WindowState _state;

		/// <summary>
		/// The state the window was in when it was minimized, so restoring returns it to that state
		/// rather than always to <see cref="WindowState.Normal"/>. Minimizing does not change geometry,
		/// so a maximized window that is minimized is still desktop-sized; restoring it to Normal would
		/// leave the reported state and the actual bounds disagreeing (issue #70).
		/// </summary>
		private WindowState _stateBeforeMinimize = WindowState.Normal;
		private object? _tag;
		internal int _topStickyHeight;
		private List<string> _topStickyLines = new List<string>();
		internal ConsoleWindowSystem? _windowSystem;
		private Task? _windowTask;
		private WindowThreadDelegateAsync? _windowThreadMethodAsync;
		private CancellationTokenSource? _windowThreadCts;
		private BorderStyle _borderStyle = BorderStyle.DoubleLine;
		private bool _useCompactCaptionButtons;
		private bool _showTitle = true;
		private bool _showCloseButton = true;
		internal volatile bool _isClosing = false;
		private string? _name;
		private TimeSpan _asyncThreadCleanupTimeout = TimeSpan.FromSeconds(Configuration.ControlDefaults.AsyncCleanupTimeoutSeconds);
		private int _left;
		private int _top;
		private Layout.Placement? _placement;

		// Guard: true only while ApplyPlacement is pushing bounds via SetSize/SetPosition. It stops the
		// manual-interaction clear (WindowStateService.StartDrag/StartResize) from mistaking the placement's
		// own bound-set for a user grab, and lets the resize re-resolve stay sticky.
		internal bool _applyingPlacement;

		// DOM-based layout system (delegated to WindowRenderer)
		internal Windows.WindowRenderer? _renderer;

		internal Windows.WindowRenderer? Renderer => _renderer;

		/// <summary>
		/// Raised before the window content is painted to the character buffer.
		/// Attach a handler here to modify or initialize the buffer before normal rendering.
		/// </summary>
		public event Windows.WindowRenderer.BufferPaintDelegate? PreBufferPaint
		{
			add { if (_renderer != null) _renderer.PreBufferPaint += value; }
			remove { if (_renderer != null) _renderer.PreBufferPaint -= value; }
		}

		/// <summary>
		/// Raised after the window content is painted to the character buffer.
		/// Attach a handler here to apply post-processing effects (blur, fade, overlays, etc.).
		/// </summary>
		public event Windows.WindowRenderer.BufferPaintDelegate? PostBufferPaint
		{
			add { if (_renderer != null) _renderer.PostBufferPaint += value; }
			remove { if (_renderer != null) _renderer.PostBufferPaint -= value; }
		}

		/// <summary>
		/// Gets the current character buffer for this window, or null if not yet initialized.
		/// Useful for capturing buffer snapshots in transition effects.
		/// </summary>
		public Layout.CharacterBuffer? Buffer => _renderer?.Buffer;

		// Border rendering (delegated to BorderRenderer)
		private Windows.BorderRenderer? _borderRenderer;

		// Event dispatching (delegated to WindowEventDispatcher)
		private Windows.WindowEventDispatcher? _eventDispatcher;

		/// <summary>
		/// Initializes a new instance of the <see cref="Window"/> class with an async background task.
		/// </summary>
		/// <param name="windowSystem">The console window system that manages this window.</param>
		/// <param name="windowThreadMethod">The async delegate to run in the background for this window.</param>
		/// <param name="parentWindow">Optional parent window for positioning and modal behavior.</param>
		public Window(ConsoleWindowSystem windowSystem, WindowThreadDelegateAsync windowThreadMethod, Window? parentWindow = null)
		{
			InitializeCore(windowSystem, parentWindow);
			StartWindowThread(windowThreadMethod, onUIThread: false);
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Window"/> class with an async thread that runs on
		/// the UI thread when <paramref name="onUIThread"/> is true.
		/// </summary>
		/// <param name="windowSystem">The console window system that manages this window.</param>
		/// <param name="windowThreadMethod">The async delegate to run for this window.</param>
		/// <param name="onUIThread">
		/// When true, the delegate runs on the UI thread: its control mutations need no
		/// <see cref="ConsoleWindowSystem.EnqueueOnUIThread(System.Action)"/> marshalling, but it must never
		/// block the UI thread (no <c>.Result</c> / <c>.Wait()</c> / <c>.GetAwaiter().GetResult()</c>, and
		/// keep synchronous stretches between <c>await</c>s short). When false, the delegate runs on a
		/// background thread (same as the other delegate constructor).
		/// </param>
		/// <param name="parentWindow">Optional parent window for positioning and modal behavior.</param>
		public Window(ConsoleWindowSystem windowSystem, WindowThreadDelegateAsync windowThreadMethod, bool onUIThread, Window? parentWindow = null)
		{
			InitializeCore(windowSystem, parentWindow);
			StartWindowThread(windowThreadMethod, onUIThread);
		}

		[System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_layoutManager), nameof(_contentManager))]
		private void InitializeCore(ConsoleWindowSystem windowSystem, Window? parentWindow)
		{
			_guid = System.Guid.NewGuid().ToString();

			lock (_creationOrderLock)
			{
				_creationOrder = _nextCreationOrder++;
			}

			_parentWindow = parentWindow;
			_windowSystem = windowSystem;
			_layoutManager = new WindowLayoutManager(this);

			_renderer = new Windows.WindowRenderer(
				this,
				_windowSystem?.LogService);

			_contentManager = new Windows.WindowContentManager(
				() => Title,
				_windowSystem?.LogService,
				() => Invalidate(Invalidation.Relayout),
				() => _renderer?.InvalidateDOM());

			_borderRenderer = new Windows.BorderRenderer(
				this,
				() => _windowSystem?.ConsoleDriver!,
				() => _windowSystem?.DesktopUpperLeft ?? Point.Empty,
				() => _windowSystem?.DesktopBottomRight ?? Point.Empty);

			_eventDispatcher = new Windows.WindowEventDispatcher(this);
			RootScope = new Core.WindowRootScope(this);
			FocusManager = new Core.FocusManager(this);
			SelectionManager = new Core.SelectionManager(this);

			SetupInitialPosition();
		}

		/// <summary>
		/// Starts the window's async thread. When <paramref name="onUIThread"/> is false the delegate
		/// runs on a background <see cref="System.Threading.Tasks.Task"/> (default); when true it starts on
		/// the UI loop thread under a UI-affine <see cref="Core.ConsoleUISynchronizationContext"/> so its
		/// <c>await</c> continuations resume on the UI thread (see WithWindowThreadOnUI).
		/// </summary>
		private void StartWindowThread(WindowThreadDelegateAsync windowThreadMethod, bool onUIThread)
		{
			_windowThreadMethodAsync = windowThreadMethod;
			_windowThreadCts = new CancellationTokenSource();
			var token = _windowThreadCts.Token;

			if (!onUIThread)
			{
				_windowTask = Task.Run(() => RunWindowThreadAsync(windowThreadMethod, token));
				return;
			}

			// UI-affine: start the delegate on the UI loop thread under a UI-affine SynchronizationContext.
			// The synchronous prologue (up to the first await) runs on the UI thread; the async flow
			// captures the context so continuations Post back to the loop and resume on the UI thread.
			var system = _windowSystem;
			if (system == null)
			{
				// No system yet; fall back to background so the delegate still runs.
				_windowTask = Task.Run(() => RunWindowThreadAsync(windowThreadMethod, token));
				return;
			}

			system.EnqueueOnUIThread(() =>
			{
				// If the window was closed during the gap between enqueue and drain, don't start the
				// delegate on a closed window (the close path may not have cancelled the CTS because
				// _windowTask was still null at close time).
				if (_isClosing || token.IsCancellationRequested)
					return;

				var previous = SynchronizationContext.Current;
				SynchronizationContext.SetSynchronizationContext(
					new Core.ConsoleUISynchronizationContext(system.EnqueueOnUIThread, () => system.IsOnUIThread, () => system.LoopHasEnded));
				try
				{
					_windowTask = RunWindowThreadAsync(windowThreadMethod, token);
				}
				finally
				{
					SynchronizationContext.SetSynchronizationContext(previous);
				}
			}, "WindowThreadOnUI:start");
		}

		private async Task RunWindowThreadAsync(WindowThreadDelegateAsync windowThreadMethod, CancellationToken token)
		{
			try
			{
				await windowThreadMethod(this, token);
			}
			catch (OperationCanceledException)
			{
				// Normal cancellation, ignore
			}
			catch (Exception ex)
			{
				_windowSystem?.LogService?.LogError($"Window thread error: {ex.Message}", ex, "Window");
			}
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Window"/> class without a background task.
		/// </summary>
		/// <param name="windowSystem">The console window system that manages this window.</param>
		/// <param name="parentWindow">Optional parent window for positioning and modal behavior.</param>
		public Window(ConsoleWindowSystem windowSystem, Window? parentWindow = null)
		{
			InitializeCore(windowSystem, parentWindow);
		}

		/// <summary>
		/// Represents an asynchronous method that runs as the window's background task.
		/// </summary>
		/// <param name="window">The window instance.</param>
		/// <param name="cancellationToken">Token to signal cancellation when the window closes.</param>
		/// <returns>A task representing the async operation.</returns>
		public delegate Task WindowThreadDelegateAsync(Window window, CancellationToken cancellationToken);

		/// <summary>
		/// Occurs when the window becomes the active window.
		/// </summary>
		public event EventHandler? Activated;

		/// <summary>Async counterpart of <see cref="Activated"/>.</summary>
		public event Core.AsyncEventHandler<EventArgs>? ActivatedAsync;

		/// <summary>
		/// Occurs when the window loses active status.
		/// </summary>
		public event EventHandler? Deactivated;

		/// <summary>Async counterpart of <see cref="Deactivated"/>.</summary>
		public event Core.AsyncEventHandler<EventArgs>? DeactivatedAsync;

		/// <summary>
		/// Occurs before a key is dispatched to the focused control.
		/// Set <see cref="KeyPressedEventArgs.Handled"/> to true to prevent controls from seeing the key.
		/// </summary>
		public event EventHandler<KeyPressedEventArgs>? PreviewKeyPressed;

		/// <summary>
		/// Occurs when a key is pressed while the window has focus.
		/// </summary>
		public event EventHandler<KeyPressedEventArgs>? KeyPressed;

		/// <summary>
		/// Occurs after the window has been closed.
		/// </summary>
		public event EventHandler? OnClosed;

		/// <summary>Async counterpart of <see cref="OnClosed"/>.</summary>
		public event Core.AsyncEventHandler<EventArgs>? OnClosedAsync;

		/// <summary>
		/// Occurs when the window is about to close, allowing cancellation.
		/// </summary>
		public event EventHandler<ClosingEventArgs>? OnClosing;

		/// <summary>
		/// Occurs when the window is resized.
		/// </summary>
		public event EventHandler? OnResize;

		/// <summary>Async counterpart of <see cref="OnResize"/>.</summary>
		public event Core.AsyncEventHandler<EventArgs>? OnResizeAsync;

		/// <summary>
		/// Occurs when the window is first shown.
		/// </summary>
		public event EventHandler? OnShown;

		/// <summary>Async counterpart of <see cref="OnShown"/>.</summary>
		public event Core.AsyncEventHandler<EventArgs>? OnShownAsync;

		/// <summary>
		/// Occurs when the window state changes (Normal, Minimized, Maximized).
		/// </summary>
		public event EventHandler<WindowStateChangedEventArgs>? StateChanged;

		/// <summary>Async counterpart of <see cref="StateChanged"/>.</summary>
		public event Core.AsyncEventHandler<WindowStateChangedEventArgs>? StateChangedAsync;

		/// <summary>
		/// Occurs when a mouse click happens on empty space (no control at that position).
		/// Used by specialized windows (e.g., OverlayWindow) to detect clicks outside content.
		/// </summary>
		public event EventHandler<Events.MouseEventArgs>? UnhandledMouseClick;

		/// <summary>
		/// Raises the UnhandledMouseClick event. Internal helper for WindowEventDispatcher.
		/// </summary>
		internal void RaiseUnhandledMouseClick(Events.MouseEventArgs args)
		{
			UnhandledMouseClick?.Invoke(this, args);
		}

		/// <summary>
		/// Gets or sets the foreground color of the window border when active.
		/// </summary>
		public Color ActiveBorderForegroundColor
		{ get => _activeBorderForegroundColor ?? _windowSystem?.Theme.ActiveBorderForegroundColor ?? Color.White; set { _activeBorderForegroundColor = value; InvalidateBorderCache(); Invalidate(Invalidation.Repaint); } }

		/// <summary>
		/// Gets or sets the foreground color of the window title when active.
		/// </summary>
		public Color ActiveTitleForegroundColor
		{ get => _activeTitleForegroundColor ?? _windowSystem?.Theme.ActiveTitleForegroundColor ?? Color.White; set { _activeTitleForegroundColor = value; InvalidateBorderCache(); Invalidate(Invalidation.Repaint); } }

		private Color? _backgroundColor;
		private Color? _foregroundColor;

		/// <summary>
		/// Gets or sets the background color of the window content area.
		/// If not set, uses the theme's WindowBackgroundColor (or ModalBackgroundColor for modals).
		/// </summary>
		public Color BackgroundColor
		{
			get => _backgroundColor ?? (IsModal
				? _windowSystem?.Theme.ModalBackgroundColor
				: _windowSystem?.Theme.WindowBackgroundColor) ?? Color.Black;
			set
			{
				_backgroundColor = value;
				InvalidateBorderCache();
				Invalidate(Invalidation.Repaint);
			}
		}

		private GradientBackground? _backgroundGradient;

		/// <summary>
		/// Gets or sets the gradient background for this window.
		/// When set, the gradient is rendered over the solid background color before controls are painted.
		/// Set to null to disable gradient background.
		/// </summary>
		public GradientBackground? BackgroundGradient
		{
			get => _backgroundGradient;
			set
			{
				_backgroundGradient = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		private Rendering.TransparencyBrush? _transparencyBrush;

		/// <summary>
		/// Gets or sets the transparency brush for this window.
		/// When set, overrides the default true-transparency compositing behavior
		/// with the specified brush style (Acrylic, Mica, Tinted, Custom).
		/// Only applies when BackgroundColor has alpha &lt; 255.
		/// </summary>
		public Rendering.TransparencyBrush? TransparencyBrush
		{
			get => _transparencyBrush;
			set
			{
				_transparencyBrush = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the default foreground color for window content.
		/// If not set, uses the theme's WindowForegroundColor.
		/// </summary>
		public Color ForegroundColor
		{
			get => _foregroundColor ?? _windowSystem?.Theme.WindowForegroundColor ?? Color.White;
			set
			{
				_foregroundColor = value;
				InvalidateBorderCache();
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets the console window system that manages this window.
		/// </summary>
		public ConsoleWindowSystem? GetConsoleWindowSystem => _windowSystem;

		/// <summary>
		/// Gets the unique identifier for this window instance.
		/// </summary>
		public string Guid => _guid.ToString();

		/// <summary>
		/// Gets the creation order of this window. Windows are numbered sequentially as they're created.
		/// This provides a stable ordering for features like Alt+number shortcuts.
		/// </summary>
		public int CreationOrder => _creationOrder;

		private int _height = Configuration.ControlDefaults.DefaultWindowHeight;

		/// <summary>
		/// Gets or sets the height of the window in character rows.
		/// </summary>
		public int Height
		{
			get => _height;
			set
			{
				if (_height != value)
				{
					// Clear the old bounds so vacated screen area is repainted
					if (_windowSystem?.Render != null)
					{
						var oldBounds = new System.Drawing.Rectangle(_left, _top, _width, _height);
						_windowSystem.Render.AddPendingDesktopClear(oldBounds);
					}

					_height = value;
					InvalidateBorderCache();
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>
		/// Gets or sets the foreground color of the window border when inactive.
		/// </summary>
		public Color InactiveBorderForegroundColor
		{ get => _inactiveBorderForegroundColor ?? _windowSystem?.Theme.InactiveBorderForegroundColor ?? Color.White; set { _inactiveBorderForegroundColor = value; InvalidateBorderCache(); Invalidate(Invalidation.Repaint); } }

		/// <summary>
		/// Gets or sets the foreground color of the window title when inactive.
		/// </summary>
		public Color InactiveTitleForegroundColor
		{ get => _inactiveTitleForegroundColor ?? _windowSystem?.Theme.InactiveTitleForegroundColor ?? Color.White; set { _inactiveTitleForegroundColor = value; InvalidateBorderCache(); Invalidate(Invalidation.Repaint); } }

		/// <summary>
		/// Gets or sets a value indicating whether the window can be closed by the user.
		/// </summary>
		public bool IsClosable { get; set; } = true;

		/// <summary>
		/// Gets or sets a value indicating whether the close button [X] is shown in the title bar.
		/// This only affects the visual display - use IsClosable to prevent closing entirely.
		/// </summary>
		public bool ShowCloseButton
		{
			get => _showCloseButton;
			set
			{
				if (_showCloseButton != value)
				{
					_showCloseButton = value;
					InvalidateBorderCache();
					Invalidate(Invalidation.Repaint);
				}
			}
		}

		/// <summary>
		/// Gets or sets a value indicating whether the window can be maximized.
		/// </summary>
		public bool IsMaximizable { get; set; } = true;

		/// <summary>
		/// Gets or sets a value indicating whether the window can be minimized.
		/// </summary>
		public bool IsMinimizable { get; set; } = true;

		/// <summary>
		/// Gets or sets a value indicating whether the window content is visible.
		/// </summary>
		public bool IsContentVisible { get; set; } = true;

		/// <summary>
		/// The window's pending-frame work, Interlocked-backed (<see cref="FrameWork"/> as an int).
		/// Starts at <see cref="FrameWork.Relayout"/> so a freshly-created window measures + paints once.
		/// </summary>
		private int _pendingWork = (int)FrameWork.Relayout;

		/// <summary>Per-frame count of invalidation requests (the coalescing metric, §5). Snapshot+reset each frame.</summary>
		private int _requestsThisFrame;

		/// <summary>
		/// The ONLY mutator of <see cref="_pendingWork"/>. Monotone Max-join — <see cref="FrameWork.Relayout"/>
		/// dominates <see cref="FrameWork.Repaint"/> dominates <see cref="FrameWork.None"/>. Lock-free and safe
		/// from any thread (no <c>Monitor.TryEnter</c>), so a cross-thread invalidation under render-lock
		/// contention can never drop the intent.
		/// </summary>
		private void Request(Invalidation work) => Request(work, null);

		/// <summary>
		/// As <see cref="Request(Invalidation)"/>, recording who asked when
		/// diagnostics are on.
		/// </summary>
		private void Request(Invalidation work, IWindowControl? caller)
		{
			RecordInvalidation(work, caller);

			int w = (int)work;
			int cur;
			do
			{
				cur = Volatile.Read(ref _pendingWork);
				if (w <= cur) break;
			}
			while (Interlocked.CompareExchange(ref _pendingWork, w, cur) != cur);

			Interlocked.Increment(ref _requestsThisFrame);
		}

		/// <summary>One recorded invalidation: what was asked for, and by whom.</summary>
		/// <param name="Work">The kind of frame work requested.</param>
		/// <param name="Control">
		/// The control's name, or null for an invalidation with no control behind
		/// it - a window-level one, or a control that was never named.
		/// </param>
		public readonly record struct InvalidationEntry(Invalidation Work, string? Control);

		/// <summary>The most recent invalidations, when diagnostics are on.</summary>
		/// <remarks>
		/// Bounded, because a control invalidating in a loop is exactly the bug
		/// this exists to find and must not also become a leak. The oldest entries
		/// are dropped, since the recent ones are what a reader is looking at.
		/// </remarks>
		private readonly System.Collections.Generic.Queue<InvalidationEntry> _invalidationTrace = new();

		private readonly object _invalidationTraceLock = new();

		/// <summary>How many invalidations the trace keeps before dropping the oldest.</summary>
		private const int InvalidationTraceLimit = 512;

		/// <summary>Records an invalidation, when the system was asked for diagnostics.</summary>
		/// <remarks>
		/// <see cref="Request(Invalidation, IWindowControl?)"/> is lock-free and on
		/// the hot path, so an app with diagnostics off does no work here beyond
		/// one flag check. Gated on IsEnabled rather than on the recorder
		/// existing: the recorder is always constructed so it can be switched on
		/// mid-session, and testing for it would put a lock and an allocation on
		/// the invalidation path of every application.
		/// </remarks>
		private void RecordInvalidation(Invalidation work, IWindowControl? caller)
		{
			if (_windowSystem?.RenderingDiagnostics?.IsEnabled != true) return;

			lock (_invalidationTraceLock)
			{
				if (_invalidationTrace.Count >= InvalidationTraceLimit)
					_invalidationTrace.Dequeue();

				// The id, not the name: most controls are unnamed, and a name
				// of null collapsed every one of them into "(window)" - which
				// made the verb that exists to say WHICH control asked for a
				// frame unable to answer for the common case.
				_invalidationTrace.Enqueue(new InvalidationEntry(
					work,
					caller is { } c
						? Diagnostics.Socket.DiagnosticsSerializer.ControlId(c)
						: null));
			}
		}

		/// <summary>
		/// Returns the invalidations recorded since the last call, and clears them.
		/// </summary>
		/// <returns>
		/// What asked for frame work, oldest first. Always empty unless
		/// <c>EnableDiagnostics</c> was set.
		/// </returns>
		/// <remarks>
		/// A window counts how many invalidations folded into a frame, which says
		/// a repaint was asked for a hundred times but not by whom - and "whom" is
		/// the question. A chart repainting every frame because one setter fires
		/// in a loop looks exactly like a chart repainting because its data
		/// changed.
		/// </remarks>
		public System.Collections.Generic.IReadOnlyList<InvalidationEntry> ConsumeInvalidationTrace()
		{
			lock (_invalidationTraceLock)
			{
				var snapshot = _invalidationTrace.ToArray();
				_invalidationTrace.Clear();
				return snapshot;
			}
		}

		/// <summary>
		/// Gets the window's pending-frame work — the read-only frame intent the render engine consults
		/// instead of the removed <c>IsDirty</c> flag. <see cref="FrameWork.None"/> means clean (skip this window).
		/// </summary>
		public FrameWork PendingWork => (FrameWork)Volatile.Read(ref _pendingWork);

		/// <summary>True while an unhandled key is being offered to the focused control's containers.</summary>
		internal bool IsBubblingKey { get; set; }

		/// <summary>
		/// The number of invalidation requests that folded into the most recently consumed frame (the
		/// coalescing metric, §5). A high value with a <see cref="FrameWork.Repaint"/> frame is cheap coalesced
		/// churn; a high value with <see cref="FrameWork.Relayout"/> every frame is the expensive case. Read-only;
		/// no behaviour depends on it.
		/// </summary>
		public int LastFrameRequests { get; private set; }

		internal bool IsDragging { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether the window can be moved by the user.
		/// </summary>
		public bool IsMovable { get; set; } = true;

		/// <summary>
		/// Gets or sets a value indicating whether the window can be resized by the user.
		/// </summary>
		public bool IsResizable { get; set; } = true;

		/// <summary>
		/// Gets or sets per-border movement permissions for resizing. Only meaningful when
		/// <see cref="IsResizable"/> is <c>true</c>. Defaults to <see cref="ResizeBorderDirections.All"/>.
		/// </summary>
		public ResizeBorderDirections AllowedResizeDirections { get; set; } = ResizeBorderDirections.All;

		/// <summary>
		/// Gets or sets a value indicating whether the window content is scrollable.
		/// </summary>
		public bool IsScrollable { get; set; } = true;

		/// <summary>
		/// Gets or sets a value indicating whether this window always renders on top of normal windows.
		/// AlwaysOnTop windows render after normal windows regardless of ZIndex.
		/// </summary>
		public bool AlwaysOnTop { get; set; } = false;

		/// <summary>
		/// Gets or sets whether this window appears in the taskbar and window lists.
		/// Defaults to true. Set to false for transient UI like start menus and popups.
		/// </summary>
		public bool ShowInTaskbar { get; set; } = true;

		/// <summary>
		/// Gets or sets whether this window automatically closes when deactivated.
		/// Used for transient UI like start menus and popup panels.
		/// The close is deferred to the UI thread to avoid re-entrancy issues.
		/// </summary>
		public bool CloseOnDeactivate { get; set; } = false;

		/// <summary>
		/// Gets or sets whether child portals (dropdowns, submenus) are rendered as desktop-level
		/// portals instead of being clipped to this window's bounds. Used for windows like the
		/// Start menu where flyout submenus must extend beyond the window border.
		/// </summary>
		public bool UseDesktopPortals { get; set; } = false;

		private PointerShape? _titleButtonPointerShape;
		private bool _resizePointersEnabled;

		/// <summary>Raised when a window frame pointer setting changes.</summary>
		public event PropertyChangedEventHandler? PropertyChanged;

		/// <summary>Gets or sets the pointer over enabled title buttons. Null leaves the terminal default.</summary>
		public PointerShape? TitleButtonPointerShape
		{
			get => _titleButtonPointerShape;
			set
			{
				if (_titleButtonPointerShape == value) return;
				_titleButtonPointerShape = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TitleButtonPointerShape)));
			}
		}

		/// <summary>Gets or sets whether resizable edges and corners show directional resize pointers.</summary>
		public bool ResizePointersEnabled
		{
			get => _resizePointersEnabled;
			set
			{
				if (_resizePointersEnabled == value) return;
				_resizePointersEnabled = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ResizePointersEnabled)));
			}
		}

		internal bool CanShowResizePointer => ResizePointersEnabled && IsResizable;

		private bool _renderLock = false;

		internal bool RenderLock
		{
			get => _renderLock;
			set
			{
				if (_renderLock != value)
				{
					_renderLock = value;

					// When unlocking, force re-render to show accumulated changes
					if (!_renderLock)
					{
						Request(Invalidation.Relayout);
					}
				}
			}
		}

		/// <summary>
		/// Gets or sets the left position of the window in character columns.
		/// When set, automatically invalidates exposed regions for proper rendering.
		/// </summary>
		public int Left
		{
			get => _left;
			set
			{
				if (_left == value) return;

				// Use WindowPositioningManager for proper invalidation when system is initialized
				if (_windowSystem?.Positioning != null)
				{
					_windowSystem.Positioning.MoveWindowTo(this, value, _top);
				}
				else
				{
					// Fallback for initialization (before windowSystem is set)
					_left = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets whether this window is modal (blocks input to other windows).
		/// </summary>
		public bool IsModal
		{
			get => _isModal;
			set { _isModal = value; }
		}

		internal int OriginalHeight { get; set; }
		internal int OriginalLeft { get; set; }
		internal int OriginalTop { get; set; }
		internal int OriginalWidth { get; set; }

		/// <summary>
		/// Gets the parent window if this is a subwindow, otherwise null.
		/// </summary>
		public Window? ParentWindow
		{
			get
			{
				return _parentWindow;
			}
		}

		/// <summary>
		/// Gets or sets the vertical scroll offset for window content.
		/// </summary>
		public int ScrollOffset
		{
			get => _renderer?.ScrollOffset ?? 0;
			set
			{
				if (_renderer != null)
					_renderer.ScrollOffset = value;
			}
		}


		/// <summary>
		/// Scrolls the window content vertically by <paramref name="delta"/> rows (negative = up),
		/// clamped to the valid scroll range. No-op if the window is not scrollable or not yet
		/// rendered. Used by drag-select autoscroll.
		/// </summary>
		/// <param name="delta">Rows to scroll; positive scrolls down, negative scrolls up.</param>
		public void ScrollBy(int delta)
		{
			if (!IsScrollable || _renderer == null || delta == 0)
				return;
			int max = _renderer.MaxScrollOffset;
			int next = Math.Max(0, Math.Min(ScrollOffset + delta, max));
			if (next != ScrollOffset)
			{
				ScrollOffset = next;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Gets or sets an arbitrary object value that can be attached to this window.
		/// </summary>
		public object? Tag { get => _tag; set => _tag = value; }

		/// <summary>
		/// Gets or sets the title displayed in the window's title bar.
		/// </summary>
		private string _title = "Window";

		/// <summary>
		/// Gets or sets the title displayed in the window's title bar.
		/// </summary>
		public string Title
		{
			get => _title;
			set
			{
				if (_title != value)
				{
					_title = value;
					InvalidateBorderCache();
					Invalidate(Invalidation.Repaint);
				}
			}
		}

		/// <summary>
		/// Optional unique name for finding/identifying this window.
		/// User-defined string for singleton window patterns (e.g., "LogViewer", "Settings").
		/// </summary>
		public string? Name
		{
			get => _name;
			set => _name = value;
		}

		/// <summary>
		/// Gets or sets the timeout for async window thread cleanup.
		/// If thread doesn't respond to cancellation within this time, window transforms to error state.
		/// Default is 5 seconds.
		/// </summary>
		public TimeSpan AsyncThreadCleanupTimeout
		{
			get => _asyncThreadCleanupTimeout;
			set => _asyncThreadCleanupTimeout = value;
		}

		/// <summary>
		/// Gets or sets the top position of the window in character rows.
		/// When set, automatically invalidates exposed regions for proper rendering.
		/// </summary>
		public int Top
		{
			get => _top;
			set
			{
				if (_top == value) return;

				// Use WindowPositioningManager for proper invalidation when system is initialized
				if (_windowSystem?.Positioning != null)
				{
					_windowSystem.Positioning.MoveWindowTo(this, _left, value);
				}
				else
				{
					// Fallback for initialization (before windowSystem is set)
					_top = value;
				}
			}
		}

		/// <summary>
		/// Gets or sets the declarative <see cref="Layout.Placement"/> of this window against the live usable
		/// desktop. Setting a non-null value immediately snaps the window to the resolved bounds and makes the
		/// placement <em>sticky</em>: a subsequent desktop resize re-resolves it to the new geometry (mirroring
		/// how a maximized window re-fits). Beginning a manual drag or resize detaches the window
		/// (<see cref="Placement"/> becomes <c>null</c>, leaving it free-floating). Set to <c>null</c> to detach
		/// programmatically.
		/// </summary>
		/// <remarks>
		/// Placement is orthogonal to <see cref="WindowState"/>: a placed window stays <see cref="WindowState.Normal"/>.
		/// The concrete bounds are computed by <see cref="Core.WindowPlacementService.Resolve"/> against the current
		/// desktop, so identical placements re-resolve correctly across resizes.
		/// </remarks>
		public Layout.Placement? Placement
		{
			get => _placement;
			set
			{
				if (Nullable.Equals(_placement, value)) return;
				_placement = value;
				if (value is Layout.Placement p && _windowSystem != null)
				{
					ApplyPlacement(p);
				}
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Resolves <paramref name="p"/> to concrete bounds and applies them via <see cref="SetSize"/> /
		/// <see cref="SetPosition"/>, guarded by <see cref="_applyingPlacement"/> so the framework does not
		/// mistake the placement's own bound-set for a manual interaction and clear it.
		/// </summary>
		private void ApplyPlacement(Layout.Placement p)
		{
			if (_windowSystem == null) return;

			_applyingPlacement = true;
			try
			{
				int oldWidth = Width, oldHeight = Height;
				int oldLeft = Left, oldTop = Top;

				var r = _windowSystem.WindowPlacementService.ResolveDesktopBounds(p);
				SetSize(r.Width, r.Height);
				SetPosition(new Point(r.X, r.Y));

				// If the window moved or shrank, the desktop region it vacated still shows the old
				// frame. Repaint the desktop so those ghosts clear (the same thing a terminal resize
				// does). Only when the footprint actually changed, to avoid needless full redraws.
				if (r.Width != oldWidth || r.Height != oldHeight || r.X != oldLeft || r.Y != oldTop)
					_windowSystem.ForceFullRedraw();
			}
			finally
			{
				_applyingPlacement = false;
			}
		}

		/// <summary>
		/// Gets whether the window is mid-apply of its <see cref="Placement"/> (bounds being pushed by the
		/// framework). Manual drag/resize handlers check this so the placement's own bound-set does not
		/// self-clear the placement.
		/// </summary>
		internal bool IsApplyingPlacement => _applyingPlacement;

		/// <summary>
		/// Gets the total number of content lines including sticky headers.
		/// </summary>
		public int TotalLines
		{
			get
			{
				if (_renderer != null)
				{
					// DOM mode: return total scrollable content height
					return _renderer.ScrollableContentHeight;
				}
				return ContentLineCount + _topStickyHeight;
			}
		}

		private int _width = Configuration.ControlDefaults.DefaultWindowWidth;

		/// <summary>
		/// Gets or sets the width of the window in character columns.
		/// </summary>
		public int Width
		{
			get => _width;
			set
			{
				if (_width != value)
				{
					// Clear the old bounds so vacated screen area is repainted
					if (_windowSystem?.Render != null)
					{
						var oldBounds = new System.Drawing.Rectangle(_left, _top, _width, _height);
						_windowSystem.Render.AddPendingDesktopClear(oldBounds);
					}

					_width = value;
					InvalidateBorderCache();
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>
		/// Gets or sets the padding (space inside the window between the frame and the content), per
		/// side. Defaults to <see cref="Padding.None"/>. Applies to every window: for a frameless
		/// window it is the only inset; for a bordered window it adds inner space on top of the border.
		/// </summary>
		public Padding Padding
		{
			get => _padding;
			set
			{
				if (!_padding.Equals(value))
				{
					_padding = value;
					InvalidateBorderCache();
					Invalidate(Invalidation.Relayout);
				}
			}
		}
		private Padding _padding = Padding.None;

		/// <summary>
		/// Gets the symmetric frame thickness, in cells, of the reserved border/title ring on each side.
		/// <c>1</c> for bordered styles (including <see cref="BorderStyle.None"/>'s invisible frame),
		/// <c>0</c> for <see cref="BorderStyle.Frameless"/> (no reserved frame).
		/// </summary>
		internal int FrameThickness => BorderStyle == BorderStyle.Frameless ? 0 : 1;

		/// <summary>
		/// Gets whether this window has an interactive frame (title bar, resize edges, resize grip,
		/// title buttons). <c>false</c> for <see cref="BorderStyle.Frameless"/> — there is no frame
		/// surface to host those affordances, so frame mouse-zones are suppressed and all clicks reach
		/// content. Move/resize capability via SetPosition/SetSize is unaffected.
		/// </summary>
		internal bool HasInteractiveFrame => BorderStyle != BorderStyle.Frameless;

		/// <summary>Gets the content inset on the left side (frame + left padding).</summary>
		internal int InsetLeft => FrameThickness + Padding.Left;

		/// <summary>Gets the content inset on the top side (frame + top padding).</summary>
		internal int InsetTop => FrameThickness + Padding.Top;

		/// <summary>Gets the content inset on the right side (frame + right padding).</summary>
		internal int InsetRight => FrameThickness + Padding.Right;

		/// <summary>Gets the content inset on the bottom side (frame + bottom padding).</summary>
		internal int InsetBottom => FrameThickness + Padding.Bottom;

		/// <summary>
		/// Back-compat alias for the symmetric frame thickness. Border-draw geometry (which is inherently
		/// symmetric) uses this; content/coordinate math uses the per-side <c>Inset*</c> accessors.
		/// </summary>
		internal int FrameInset => FrameThickness;

		/// <summary>Gets the usable content width (window width minus the per-side insets). Clamped &gt;= 0.</summary>
		internal int ContentWidth => Math.Max(0, Width - InsetLeft - InsetRight);

		/// <summary>Gets the usable content height (window height minus the per-side insets). Clamped &gt;= 0.</summary>
		internal int ContentHeight => Math.Max(0, Height - InsetTop - InsetBottom);

		/// <summary>
		/// Gets the screen-space origin of the content area (the window's top-left, offset inward by the
		/// per-side top/left insets).
		/// </summary>
		internal System.Drawing.Point ContentOrigin => new System.Drawing.Point(Left + InsetLeft, Top + InsetTop);

		/// <summary>
		/// Gets where the content area starts on the SCREEN: <see cref="ContentOrigin"/>, which is in
		/// desktop coordinates, moved past whatever sits above the desktop such as a top panel.
		/// </summary>
		internal System.Drawing.Point ContentScreenOrigin
		{
			get
			{
				var content = ContentOrigin;
				var desktop = _windowSystem?.DesktopUpperLeft ?? System.Drawing.Point.Empty;
				return new System.Drawing.Point(content.X + desktop.X, content.Y + desktop.Y);
			}
		}

		/// <summary>
		/// For a frameless window, whether a vertical scrollbar should be shown (and its column
		/// reserved). The decision is computed from the caller-supplied full-width line count so it is
		/// width-stable: it never depends on the reserved column, breaking the wrap-vs-overflow loop.
		/// </summary>
		/// <param name="totalLines">Content line count measured at full content width.</param>
		internal bool FramelessScrollbarReserved(int totalLines) =>
			BorderStyle == BorderStyle.Frameless && IsScrollable && totalLines > ContentHeight;

		/// <summary>
		/// The layout/clip width for a frameless window's content: <see cref="ContentWidth"/>, minus one
		/// column when a scrollbar is reserved (see <see cref="FramelessScrollbarReserved"/>).
		/// </summary>
		/// <param name="totalLines">Content line count measured at full content width.</param>
		internal int FramelessLayoutWidth(int totalLines) =>
			Math.Max(0, ContentWidth - (FramelessScrollbarReserved(totalLines) ? 1 : 0));

		/// <summary>
		/// Gets or sets the Z-order index for layering windows.
		/// </summary>
		public int ZIndex { get; set; }

		/// <summary>
		/// Gets or sets the border style for this window.
		/// When set to BorderStyle.None, border areas render as spaces with window background color
		/// while preserving layout dimensions.
		/// </summary>
		public BorderStyle BorderStyle
		{
			get => _borderStyle;
			set
			{
				if (_borderStyle != value)
				{
					_borderStyle = value;
					InvalidateBorderCache();
					Invalidate(Invalidation.Repaint);
				}
			}
		}

		/// <summary>Gets or sets whether the window uses compact caption buttons. Defaults to false.</summary>
		/// <remarks>
		/// Enable this when the terminal displays each caption symbol in one cell. Leave it off
		/// on terminals that draw ambiguous-width characters in two cells. It works with every
		/// border style that has a title bar. Each button keeps its three-cell mouse target.
		/// </remarks>
		public bool UseCompactCaptionButtons
		{
			get => _useCompactCaptionButtons;
			set
			{
				if (_useCompactCaptionButtons == value) return;
				_useCompactCaptionButtons = value;
				InvalidateBorderCache();
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets whether the window title is displayed in the title bar.
		/// When false, only the border is shown without the title text.
		/// </summary>
		public bool ShowTitle
		{
			get => _showTitle;
			set
			{
				if (_showTitle != value)
				{
					_showTitle = value;
					InvalidateBorderCache();
					Invalidate(Invalidation.Repaint);
				}
			}
		}
	}
}
