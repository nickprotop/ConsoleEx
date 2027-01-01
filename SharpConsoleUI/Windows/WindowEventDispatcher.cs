// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Layout;
using Size = System.Drawing.Size;

namespace SharpConsoleUI.Windows
{
	/// <summary>
	/// Handles event dispatching and routing for window mouse/keyboard events.
	/// Extracted from Window class as part of Phase 3.5 refactoring.
	/// Manages focus, hit testing, and event bubbling.
	/// </summary>
	public partial class WindowEventDispatcher
	{
		private readonly Window _window;

		// Mouse tracking for enter/leave events
		private Controls.IWindowControl? _lastMouseOverControl;

		// Click target tracking for double-click consistency
		private IWindowControl? _lastClickTarget;
		private DateTime _lastClickTime;
		private Point _lastClickPosition;

		// Mouse capture: routes drag/release events to the control that received Button1Pressed
		private IWindowControl? _mouseCaptureControl;

		/// <summary>
		/// Returns true if a control currently has mouse capture (active drag in progress).
		/// Used by InputCoordinator to prevent border resize from stealing control drags.
		/// </summary>
		public bool HasMouseCapture => _mouseCaptureControl != null;

		// Escape key tracking: remembers control for Tab restore after Escape
		private IInteractiveControl? _escapedFromControl;

		/// <summary>
		/// Initializes a new instance of the WindowEventDispatcher class.
		/// </summary>
		/// <param name="window">The window this dispatcher belongs to</param>
		public WindowEventDispatcher(Window window)
		{
			_window = window;
			_window.PropertyChanged += FramePointerChanged;
		}

		/// <summary>
		/// Gets the target control for a click event, using cached target for double-click sequences.
		/// This prevents the same logical double-click from being dispatched to different controls
		/// when layout changes (e.g., scroll) occur between the two clicks.
		/// </summary>
		private IWindowControl? GetClickTarget(Events.MouseEventArgs args)
		{
			var timeSinceLastClick = (DateTime.Now - _lastClickTime).TotalMilliseconds;
			var positionChanged = _lastClickPosition != args.WindowPosition;

			bool isSequentialClick =
				timeSinceLastClick < Configuration.ControlDefaults.DefaultDoubleClickThresholdMs &&
				!positionChanged;

			// Reuse cached target for double-click sequences
			// We trust the cached target without validation since it's only used for a short time (< 500ms)
			// and prevents double-click events from being dispatched to different controls when layout changes
			if (isSequentialClick && _lastClickTarget != null)
			{
				return _lastClickTarget;
			}

			// New click sequence - perform fresh hit test
			var targetControl = GetControlAtPosition(args.WindowPosition);

			_lastClickTarget = targetControl;
			_lastClickTime = DateTime.Now;
			_lastClickPosition = args.WindowPosition;

			return targetControl;
		}

		/// <summary>
		/// Forgets the control under the last click, because something else is under the pointer now.
		/// </summary>
		/// <remarks>
		/// For a popup that opened or closed. A second click in the same place would otherwise go through the
		/// popup, to what was there before it.
		/// </remarks>
		internal void ForgetClickTarget() => _lastClickTarget = null;

		/// <summary>
		/// Walks UP the parent chain from <paramref name="origin"/> (exclusive), offering the click to
		/// each ancestor <see cref="Controls.IMouseAwareControl"/> until one consumes it. Mirrors the
		/// scroll-event bubbling: a click that the deepest hit-target (or captured control) did not
		/// consume surfaces to a hosting container, so e.g. a click on a PanelControl-facade widget's
		/// passive <see cref="Controls.MarkupControl"/> content reaches the hosting
		/// CollapsiblePanel/PanelControl which raises its own MouseClick. Each ancestor receives a
		/// position relative to itself.
		/// </summary>
		/// <param name="origin">The control that already had its chance (its container is tried first).</param>
		/// <param name="args">Window-relative mouse event.</param>
		/// <returns>True if an ancestor consumed the click.</returns>
		private bool BubbleClickToAncestors(IWindowControl origin, Events.MouseEventArgs args)
		{
			var current = origin.Container as IWindowControl;
			while (current != null)
			{
				if (current is Controls.IMouseAwareControl ancestorAware && ancestorAware.WantsMouseEvents)
				{
					var ancestorPosition = GetControlRelativePosition(current, args.WindowPosition);
					var ancestorArgs = args.WithPosition(ancestorPosition);
					// Tag the originating control so a container ancestor (e.g. CollapsiblePanel) does
					// not re-dispatch the click to the same child a second time.
					ancestorArgs.BubbleOriginControl = origin;

					using var _bubbleScope = new Core.UiCallbackScope(_window._windowSystem, _window, current, Core.UiOp.Click);
					if (ancestorAware.ProcessMouseEvent(ancestorArgs))
						return true;
				}
				current = current.Container as IWindowControl;
			}
			return false;
		}

		/// <summary>
		/// Delivers a plain mouse-move (ReportMousePosition) to each ancestor <see cref="Controls.IMouseAwareControl"/>
		/// of <paramref name="origin"/>, so a host container surfaces continuous MouseMove notifications
		/// when the cursor is over a passive descendant. Does not consume the event — move never "handles".
		/// Each ancestor receives a position relative to itself.
		/// </summary>
		private void DispatchMoveToAncestors(IWindowControl origin, Events.MouseEventArgs args)
		{
			var current = origin.Container as IWindowControl;
			while (current != null)
			{
				if (current is Controls.IMouseAwareControl ancestorAware && ancestorAware.WantsMouseEvents)
				{
					var ancestorPosition = GetControlRelativePosition(current, args.WindowPosition);
					var ancestorArgs = args.WithPosition(ancestorPosition);
					using var _moveScope = new Core.UiCallbackScope(_window._windowSystem, _window, current, Core.UiOp.MouseScroll);
					ancestorAware.ProcessMouseEvent(ancestorArgs);
				}
				current = current.Container as IWindowControl;
			}
		}

		/// <summary>
		/// Builds the hover/containment chain for a control: the control itself followed by each of its
		/// ancestors up to (but not including) the window root. Used for enter/leave tracking so a
		/// container only fires MouseEnter when the cursor first enters its subtree and MouseLeave when
		/// it leaves the entire subtree — not on every move between the container's own area and a child.
		/// </summary>
		private static List<IWindowControl> BuildHoverChain(IWindowControl? control)
		{
			var chain = new List<IWindowControl>();
			var current = control;
			while (current != null)
			{
				chain.Add(current);
				current = current.Container as IWindowControl;
			}
			return chain;
		}

		/// <summary>Ends hover when the pointer leaves this window in a single motion.</summary>
		/// <remarks>Use for motion routed away from this window. Captured drags keep their own routing.</remarks>
		/// <param name="windowPosition">The new pointer position relative to the window, possibly outside its bounds.</param>
		/// <param name="absolutePosition">The same position in terminal cells, including desktop panels.</param>
		internal void ClearHover(Point windowPosition, Point absolutePosition)
		{
			lock (_window._lock)
			{
				if (RetainCapturedPointer) return;
				ResetPointer();
				if (_lastMouseOverControl == null || HasMouseCapture) return;
				UpdateHover(null, new MouseEventArgs([MouseFlags.MouseLeave],
					windowPosition, absolutePosition, windowPosition, _window));
			}
		}

		/// <summary>Ends hover when this window stops being the active one, wherever the pointer is.</summary>
		internal void ClearHover() => ClearHover(new Point(-1, -1), new Point(-1, -1));

		private void UpdateHover(IWindowControl? current, MouseEventArgs args)
		{
			if (ReferenceEquals(current, _lastMouseOverControl)) return;
			var previousChain = BuildHoverChain(_lastMouseOverControl);
			var currentChain = BuildHoverChain(current);
			NotifyHoverChange(previousChain, currentChain, MouseFlags.MouseLeave, args);
			NotifyHoverChange(currentChain, previousChain, MouseFlags.MouseEnter, args);

			// From a part of a container to one of its children: the mouse did not leave the container.
			if (_lastMouseOverControl is BaseControl container && currentChain.Contains(container)) container.OnPointerOverChild();
			_lastMouseOverControl = current;
		}

		private void NotifyHoverChange(List<IWindowControl> chain, List<IWindowControl> other,
			MouseFlags change, MouseEventArgs args)
		{
			foreach (var control in chain)
			{
				if (other.Contains(control)) continue;
				if (control is not IMouseAwareControl { WantsMouseEvents: true } target) continue;

				// Replace flags so a hover notification never repeats the original click or wheel event (#82).
				var position = GetControlRelativePosition(control, args.WindowPosition);
				target.ProcessMouseEvent(args.WithPosition(position).WithReplacedFlags(change));
			}
		}

		/// <summary>
		/// The control a left press is about to reach, while open portals are being told it landed outside
		/// them; null at any other time. The owner of a portal needs it to tell a press on itself, which
		/// closes what it opened, from a press elsewhere.
		/// </summary>
		internal IWindowControl? LeftPressTarget { get; private set; }

		/// <summary>
		/// Handles mouse events for this window and propagates them to controls
		/// </summary>
		/// <param name="args">Mouse event arguments with window-relative coordinates</param>
		/// <returns>True if the event was handled</returns>
		public bool ProcessMouseEvent(Events.MouseEventArgs args)
		{
			lock (_window._lock)
			{
				// Ensure layout is current before processing mouse events
				UpdateControlLayout();
				if (TakeClickOutsidePortal(args)) return true;

				// Route drag/release events to the captured control (mouse capture).
				// This must run before enter/leave tracking to prevent synthetic
				// enter/leave events from interfering with active drags.
				// Include Button1Pressed because SGR mouse format uses Button1Pressed+ReportMousePosition
				// for drag events (without Button1Dragged flag).
				if (_mouseCaptureControl != null && args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Dragged, MouseFlags.Button1Released))
				{
					var capturedControl = _mouseCaptureControl;
					if (args.HasFlag(MouseFlags.Button1Released))
					{
						_mouseCaptureControl = null;
						RestorePointerAfterDrag(args.AbsolutePosition);
					}

					if (capturedControl is Controls.IMouseAwareControl mouseCapture && mouseCapture.WantsMouseEvents)
					{
						var controlPosition = GetControlRelativePosition(capturedControl, args.WindowPosition);
						var controlArgs = args.WithPosition(controlPosition);
						using var _capScope = new Core.UiCallbackScope(_window._windowSystem, _window, capturedControl, Core.UiOp.Click);
						if (mouseCapture.ProcessMouseEvent(controlArgs))
							return true;

						// The captured control did not consume the event. For a terminating click (a left
						// click, left double-click, or right click) bubble it up the parent chain so a host
						// container can react — e.g. a press+release (or double-click) on a PanelControl-facade
						// widget's passive MarkupControl content. Mouse capture routes the whole press→release
						// gesture straight here (bypassing the hit-test/bubble path below), so without this a
						// click on a passive captured leaf is silently dropped. We bubble only on the
						// terminating click, never on intermediate drag/move frames.
						bool isTerminatingClick = args.HasAnyFlag(
							MouseFlags.Button1Clicked, MouseFlags.Button1DoubleClicked, MouseFlags.Button3Clicked);
						if (isTerminatingClick && BubbleClickToAncestors(capturedControl, args))
							return true;

						return false;
					}
				}

				// Find the control at the current mouse position
				Controls.IWindowControl? currentControl = null;
				if (IsClickInWindowContent(args.WindowPosition))
				{
					currentControl = GetControlAtPosition(args.WindowPosition);
				}

				UpdatePointer(currentControl, args.WindowPosition, args.AbsolutePosition);
				UpdateHover(currentControl, args);

				// Check if the click is within the window content area (not borders/title)
				if (IsClickInWindowContent(args.WindowPosition))
				{
					// Hit test - use cached target for click sequences to prevent double-click bugs
					IWindowControl? targetControl;

					// For click events, use cached target to maintain consistency across double-click sequences
					// This prevents the same logical double-click from dispatching to different controls
					// when layout changes (e.g., scroll) occur between clicks
					bool isClickEvent = args.HasAnyFlag(
						MouseFlags.Button1Pressed,
						MouseFlags.Button1Released,
						MouseFlags.Button1Clicked,
						MouseFlags.Button1DoubleClicked,
						MouseFlags.Button1TripleClicked,
						MouseFlags.Button2Pressed,
						MouseFlags.Button2Released,
						MouseFlags.Button2Clicked,
						MouseFlags.Button2DoubleClicked,
						MouseFlags.Button2TripleClicked,
						MouseFlags.Button3Pressed,
						MouseFlags.Button3Released,
						MouseFlags.Button3Clicked,
						MouseFlags.Button3DoubleClicked,
						MouseFlags.Button3TripleClicked,
						MouseFlags.Button4Pressed,
						MouseFlags.Button4Released,
						MouseFlags.Button4Clicked,
						MouseFlags.Button4DoubleClicked,
						MouseFlags.Button4TripleClicked);

					if (isClickEvent)
					{
						targetControl = GetClickTarget(args);
					}
					else
					{
						// For non-click events (scroll, move), always use fresh hit test
						targetControl = GetControlAtPosition(args.WindowPosition);
					}

					// === NEW: SCROLL EVENT BUBBLING ===
					// For scroll events, try bubbling up the parent chain
					if (args.HasAnyFlag(MouseFlags.WheeledUp, MouseFlags.WheeledDown))
					{
						// Build parent chain from deepest to shallowest
						var parentChain = new List<IWindowControl>();
						var current = targetControl;
						while (current != null)
						{
							parentChain.Add(current);
							current = current.Container as IWindowControl;
						}

						// Try each control in chain (deepest first)
						foreach (var control in parentChain)
						{
							if (control is Controls.IMouseAwareControl mouseAware && mouseAware.WantsMouseEvents)
							{
								// Calculate relative position for this control
								var controlPosition = GetControlRelativePosition(control, args.WindowPosition);
								var controlArgs = args.WithPosition(controlPosition);

								using var _scrollScope = new Core.UiCallbackScope(_window._windowSystem, _window, control, Core.UiOp.MouseScroll);
								bool result = mouseAware.ProcessMouseEvent(controlArgs);
								if (result)
								{
									return true; // Event consumed
								}
							}
						}
					}
					else
					{
						// Resolve the target's control-relative click position NOW, while the DOM tree is
						// still intact. HandleClickFocus below sets focus, which can invalidate the DOM
						// (InvalidateDOM nulls the root node + control→node map until the next render). If we
						// deferred this translation until after focus handling, the node lookup would miss and
						// the click would be delivered in the wrong coordinate space (e.g. a CollapsiblePanel
						// header click landing off-header → no toggle). Computed once here, reused below.
						Point? targetClickPosition =
							(targetControl is Controls.IMouseAwareControl preMouseAware && preMouseAware.WantsMouseEvents)
								? GetControlRelativePosition(targetControl, args.WindowPosition)
								: null;

						// === DISMISS PORTALS ON OUTSIDE CLICK ===
						LeftPressTarget = args.HasFlag(MouseFlags.Button1Pressed) ? targetControl : null;
						DismissOutsideClickPortals(args);

						// === EXISTING: NON-SCROLL EVENTS (clicks, etc.) ===
						// A fresh left-press clears the active text selection regardless of where it lands
						// (empty space, a panel, or another control). The control under the cursor — if it
						// is selectable — re-establishes its own selection as the drag proceeds. We guard on
						// "no mouse capture in progress" so SGR drag-continuation presses (Button1Pressed sent
						// during an active drag) don't wipe the selection being extended. We also skip the
						// clear when the press lands inside an open portal (e.g. a right-click context menu
						// whose "Copy" item acts on the current selection) — otherwise the selection would be
						// gone before the menu action runs.
						if (args.HasFlag(MouseFlags.Button1Pressed) && _mouseCaptureControl == null
							&& !IsPositionInsideAnyPortal(args))
						{
							_window.SelectionManager.ClearSelection();
						}

						// A press outside every open window portal dismisses them, BEFORE the event is
						// routed. Dismissal used to ride on UnhandledMouseClick, which by definition only
						// fires when nothing handled the click - so an open menu closed when the strip's
						// own whitespace was clicked and stayed open when the click landed on a button, an
						// editor or a tree, because those consume the event and return first.
						//
						// Outside-press-dismisses is the behaviour of every menu, so it belongs here rather
						// than in whatever control happened to be hit. The click still reaches its target:
						// this only notifies the portal owner, it does not consume the frame.
						if (args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button3Pressed)
							&& !IsPositionInsideAnyPortal(args))
						{
							DismissPortalOwnersOnOutsideClick(args);
						}
						LeftPressTarget = null;

						// Centralized focus handling on click (left-click and right-click)
						if (args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Clicked,
											MouseFlags.Button3Pressed, MouseFlags.Button3Clicked))
						{
							HandleClickFocus(targetControl);
						}

						// Propagate mouse event to control if applicable
						if (targetControl != null && targetControl is Controls.IMouseAwareControl mouseAware && mouseAware.WantsMouseEvents)
						{
							// Set mouse capture on Button1Pressed so drag/release events route here
							if (args.HasFlag(MouseFlags.Button1Pressed))
								_mouseCaptureControl = targetControl;

							// Use the position resolved BEFORE focus handling (see targetClickPosition above),
							// which may have invalidated the DOM; recompute only if it was not captured.
							var controlPosition = targetClickPosition
								?? GetControlRelativePosition(targetControl, args.WindowPosition);
							var controlArgs = args.WithPosition(controlPosition);

							using var _clickScope = new Core.UiCallbackScope(_window._windowSystem, _window, targetControl, Core.UiOp.Click);
							if (mouseAware.ProcessMouseEvent(controlArgs))
								return true;

							// The deepest hit-target did not consume the event. Bubble it up the parent
							// chain so a host container can react — but ONLY for a terminating click (left
							// click, left double-click, or right click). Never bubble press/enter/leave
							// frames: they would flood every ancestor with spurious events every time the
							// mouse moves over a passive leaf.
							bool isTerminatingClick = args.HasAnyFlag(
								MouseFlags.Button1Clicked, MouseFlags.Button1DoubleClicked, MouseFlags.Button3Clicked);
							if (isTerminatingClick && BubbleClickToAncestors(targetControl, args))
								return true;

							// A plain mouse move (ReportMousePosition with no button) over a passive leaf is
							// surfaced to ancestor containers as a MouseMove so a host (e.g. a PanelControl
							// facade) gets continuous move notifications over its body content. This does NOT
							// consume the event (move never "handles" anything) and is skipped while a button
							// is down (those are drags, routed via mouse capture above).
							if (args.HasFlag(MouseFlags.ReportMousePosition)
								&& !args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Dragged, MouseFlags.Button1Released))
							{
								DispatchMoveToAncestors(targetControl, args);
							}
							// No ancestor consumed it either — fall through to UnhandledMouseClick
						}

						// Click was on a non-mouse-aware control (focus already handled above)
						// Fire UnhandledMouseClick so listeners (e.g., MenuControl) can dismiss
						if (targetControl != null && targetControl is not Controls.IMouseAwareControl)
						{
							if (args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Clicked,
												MouseFlags.Button3Pressed, MouseFlags.Button3Clicked))
							{
								_window.RaiseUnhandledMouseClick(args);
							}
							return true;
						}

						// Fire UnhandledMouseClick event for clicks on empty/unhandled space
						if (args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Clicked,
											MouseFlags.Button3Pressed, MouseFlags.Button3Clicked))
						{
							_window.RaiseUnhandledMouseClick(args);
							return true; // Considered handled after event fires
						}
					}
				}

				// Handle mouse wheel scrolling in DOM mode
				if (_window._renderer != null)
				{
					if (args.HasFlag(MouseFlags.WheeledUp))
					{
						_window._renderer.ScrollBy(-ControlDefaults.DefaultWindowScrollWheelLines);
						_window.Invalidate(Invalidation.Relayout);
						return true;
					}
					else if (args.HasFlag(MouseFlags.WheeledDown))
					{
						_window._renderer.ScrollBy(ControlDefaults.DefaultWindowScrollWheelLines);
						_window.Invalidate(Invalidation.Relayout);
						return true;
					}
				}

				return false; // Event not handled
			}
		}

		/// <summary>
		/// Returns true if the given window position lands inside any open portal's bounds.
		/// Used so that clicking inside an overlay (e.g. a context menu acting on the current text
		/// selection) does not trigger the window-level clear-selection-on-press.
		/// </summary>
		/// <summary>
		/// Tells every control that owns an open window portal that a press landed outside all of
		/// them, so it can close.
		/// </summary>
		/// <remarks>
		/// Routed through <see cref="Window.RaiseUnhandledMouseClick"/>, which is the event menus
		/// already listen on; what changed is WHEN it fires. It previously fired only after routing
		/// found nobody to take the click, which made dismissal depend on what happened to be under
		/// the cursor. The event does not consume the frame, so the click still reaches its target:
		/// clicking a button both closes the menu and presses the button, which is what a user
		/// expects from a menu that is merely in the way.
		/// </remarks>
		private void DismissPortalOwnersOnOutsideClick(MouseEventArgs args)
		{
			var root = _window.RootLayoutNode;
			if (root == null) return;

			bool anyPortal = false;
			root.Visit(node =>
			{
				if (node.PortalChildren.Count > 0) anyPortal = true;
			});
			if (!anyPortal) return;

			_window.RaiseUnhandledMouseClick(args);
		}

		private bool IsPositionInsideAnyPortal(MouseEventArgs args)
		{
			var root = _window.RootLayoutNode;
			if (root == null) return false;

			var contentPos = GetContentCoordinates(args.WindowPosition);
			bool inside = false;
			root.Visit(node =>
			{
				foreach (var portal in node.PortalChildren)
				{
					if (portal.Control is IHasPortalBounds hasPortalBounds
						&& hasPortalBounds.GetPortalBounds().Contains(contentPos))
					{
						inside = true;
					}
				}
			});
			return inside;
		}

		/// <summary>
		/// Dismisses portals that have DismissOnOutsideClick enabled when a click lands outside their bounds.
		/// Collects targets first to avoid modifying collections during iteration.
		/// </summary>
		private void DismissOutsideClickPortals(MouseEventArgs args)
		{
			var root = _window.RootLayoutNode;
			if (root == null) return;

			if (!args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Clicked,
								 MouseFlags.Button3Pressed, MouseFlags.Button3Clicked))
				return;

			var contentPos = GetContentCoordinates(args.WindowPosition);
			var toDismiss = new List<LayoutNode>();

			root.Visit(node =>
			{
				foreach (var portal in node.PortalChildren)
				{
					if (portal.Control is IHasPortalBounds hasPortalBounds
						&& hasPortalBounds.DismissOnOutsideClick)
					{
						var bounds = hasPortalBounds.GetPortalBounds();
						if (!bounds.Contains(contentPos))
						{
							toDismiss.Add(portal);
						}
					}
				}
			});

			foreach (var portal in toDismiss)
			{
				if (portal.Control is PortalContentBase portalContent)
					portalContent.RaiseDismissRequested();

				// Window.RemovePortal always removes from root node regardless of ownerControl,
				// so we pass the portal's own control as a placeholder.
				if (portal.Control != null)
					_window.RemovePortal(portal.Control, portal);
			}
		}

		/// <summary>
		/// Checks if a window-relative position is within the content area (not title bar or borders)
		/// </summary>
		private bool IsClickInWindowContent(Point windowPosition)
		{
			// Window content starts at (1,1) to account for borders
			// Title bar is at Y=0, so content starts at Y=1
			return windowPosition.X >= _window.InsetLeft && windowPosition.X < _window.Width - _window.InsetRight &&
				   windowPosition.Y >= _window.InsetTop && windowPosition.Y < _window.Height - _window.InsetBottom;
		}

		/// <summary>
		/// Converts window-relative coordinates to content coordinates (accounting for borders and scroll)
		/// </summary>
		private Point GetContentCoordinates(Point windowPosition)
		{
			// Subtract border offset only - DOM layout handles scroll offset in absolute bounds
			return new Point(windowPosition.X - _window.InsetLeft, windowPosition.Y - _window.InsetTop);
		}

		/// <summary>
		/// Calculates the position relative to a specific control using the new layout system
		/// </summary>
		internal Point GetControlRelativePosition(IWindowControl control, Point windowPosition)
		{
			// Use DOM bounds if available (for sticky and container controls)
			var node = _window._renderer?.GetLayoutNode(control);
			if (node != null)
			{
				// Convert window position to content position
				var contentPos = GetContentCoordinates(windowPosition);

				// Make relative to control's AbsoluteBounds
				return new Point(
					contentPos.X - node.AbsoluteBounds.X,
					contentPos.Y - node.AbsoluteBounds.Y
				);
			}

			// Fallback to layout manager for controls not in DOM
			var bounds = _window._layoutManager.GetOrCreateControlBounds(control);
			return bounds.WindowToControl(windowPosition);
		}

		/// <summary>
		/// Centralized focus handling for mouse clicks.
		/// Routes click through FocusManager for keyboard + visual focus.
		/// </summary>
		/// <param name="clickedControl">The control at click position, or null if clicked on empty space</param>
		private void HandleClickFocus(IWindowControl? clickedControl)
		{
			_window.FocusManager.HandleClick(clickedControl);
		}

		/// <summary>
		/// Updates the layout manager with current control positions and bounds
		/// using DOM-based layout information.
		/// </summary>
		private void UpdateControlLayout()
		{
			lock (_window._lock)
			{
				var availableWidth = _window.ContentWidth; // Account for borders
				var availableHeight = _window.ContentHeight; // Account for borders

				// Ensure DOM tree is built
				if (_window._renderer?.RootLayoutNode == null)
				{
					_window.RebuildDOMTree();
				}

				// Update layout bounds from DOM nodes
				foreach (var control in _window._controls)
				{
					var node = _window._renderer?.GetLayoutNode(control);
					if (node == null)
						continue;

					if (!control.Visible)
						continue;

					var bounds = _window._layoutManager.GetOrCreateControlBounds(control);
					var nodeBounds = node.AbsoluteBounds;

					bounds.ControlContentBounds = new Rectangle(
						nodeBounds.X,
						nodeBounds.Y,
						nodeBounds.Width,
						nodeBounds.Height
					);


					bounds.ViewportSize = new Size(availableWidth, availableHeight);
					bounds.HasInternalScrolling = control is MultilineEditControl;
					bounds.ScrollOffset = control.StickyPosition == StickyPosition.None
						? new Point(0, _window.ScrollOffset)
						: Point.Empty;
					bounds.IsVisible = true;
				}
			}
		}

		/// <summary>
		/// Gets the control at the specified window-relative coordinates.
		/// </summary>
		/// <param name="point">The window-relative coordinates to check.</param>
		/// <returns>The control at the specified position, or null if none found or outside content area.</returns>
		public IWindowControl? GetControlAtPosition(Point? point)
		{
			lock (_window._lock)
			{
				if (point == null) return null;

				var windowPoint = point.Value;

				// Convert window coords to content coords (subtract border offset)
				// Title bar is at window Y=0, content starts at Y=1
				var contentX = windowPoint.X - _window.InsetLeft;
				var contentY = windowPoint.Y - _window.InsetTop;

				// Return null if outside content area (title bar, borders)
				if (contentX < 0 || contentY < 0 ||
					contentX >= _window.ContentWidth || contentY >= _window.ContentHeight)
					return null;

				// Use DOM tree hit-testing for correct nested control detection
				return HitTestDOM(contentX, contentY);
			}
		}

		/// <summary>
		/// Hit-tests the DOM tree to find the control at the specified content coordinates.
		/// </summary>
		private IWindowControl? HitTestDOM(int x, int y)
		{
			return _window._renderer?.HitTestDOM(x, y);
		}

		/// <summary>Delivers an atomic paste block to the focused control if it accepts paste.</summary>
		public void ProcessPaste(string text)
		{
			if (string.IsNullOrEmpty(text)) return;
			lock (_window._lock)
			{
				if (_window._renderer?.KeyPortal is { } portal && PasteIntoPortal(portal, () => text)) return;

				var focused = _window.FocusManager.FocusedControl;
				if (focused is Controls.IPasteTarget target)
				{
					target.Paste(text);
					RevealFocusRows();
				}
			}
		}

		/// <summary>Copies the window's text selection when the key asks for it. Returns whether it did.</summary>
		private bool CopySelection(ConsoleKeyInfo key)
		{
			if (_window.SelectionManager.HasSelection)
			{
				var active = _window.SelectionManager.ActiveSelection;
				if (active is Controls.ICopyableControl copyable)
				{
					if (copyable.CopyEnabled
						&& key.Key == copyable.CopyKey
						&& key.Modifiers == copyable.CopyModifiers)
					{
						// Breadcrumb the copy so a stall here is named in the watchdog log (issue #42).
						using var _copyScope = new Core.UiCallbackScope(_window._windowSystem, "Copy: CopySelectionToClipboard");
						copyable.CopySelectionToClipboard();
						return true;
					}
				}
				else if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
				{
					using var _copyScope = new Core.UiCallbackScope(_window._windowSystem, "Copy: SetText(selection)");
					Helpers.ClipboardHelper.SetText(_window.SelectionManager.GetSelectedText() ?? string.Empty);
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Processes keyboard input for the window and its controls.
		/// </summary>
		/// <remarks>Use for standalone presses when no physical release is available.</remarks>
		/// <param name="key">The key information to process.</param>
		/// <returns>True if the input was handled; otherwise false.</returns>
		public bool ProcessInput(ConsoleKeyInfo key) => ProcessInput(key, reportsRelease: false);

		/// <summary>Dispatches a key while preserving the availability of its release.</summary>
		/// <remarks>Use the public overload for synthetic input that has no matching release.</remarks>
		/// <param name="key">The press to route through preview, focused control and bubbling.</param>
		/// <param name="reportsRelease">True when the driver identified a physical key-down.</param>
		internal bool ProcessInput(ConsoleKeyInfo key, bool reportsRelease)
		{
			lock (_window._lock)
			{
				bool contentKeyHandled = false;
				bool windowHandled = false;

				// An open portal comes first of all: the window's own handlers would act on a key meant for it.
				if (_window._renderer?.KeyPortal is { } portal && ProcessPortalInput(portal, key))
					return true;

				// PreviewKeyPressed fires before any control sees the key.
				// If a handler marks it handled, skip control processing entirely.
				bool previewHandled = _window.OnPreviewKeyPressed(key);
				if (previewHandled)
					return true;

				// Window-level copy: the configured shortcut copies the active text selection
				// (plain text) if any selectable control owns one. Controls implementing
				// ICopyableControl can customize the key/modifiers or disable the shortcut; other
				// selectable controls (e.g. MultilineEdit) keep the default Ctrl+C behavior.
				if (CopySelection(key)) return true;

				// Window-level paste: Ctrl+V routes to the focused control if it accepts paste,
				// reading the clipboard (local-session source). Bracketed paste uses ProcessPaste
				// directly. Only intercept when the focused control is an IPasteTarget.
				if (key.Key == ConsoleKey.V && key.Modifiers.HasFlag(ConsoleModifiers.Control))
				{
					if (_window.FocusManager.FocusedControl is Controls.IPasteTarget pasteTarget)
					{
						// Read with a timeout so a slow OS clipboard tool (Unix xclip/wl-paste/pbpaste) can never
						// stall the UI thread on Ctrl+V (issue #42: the Windows powershell read did exactly that).
						using var _pasteScope = new Core.UiCallbackScope(_window._windowSystem, "Paste: GetTextWithTimeout+Paste");
						pasteTarget.Paste(Helpers.ClipboardHelper.GetTextWithTimeout() ?? string.Empty);
						RevealFocusRows();
						return true;
					}
				}

				if (HasActiveInteractiveContent(out var activeInteractiveContent))
				{
					// Watchdog breadcrumb: name the window + focused control while its key handler
					// (and any ancestor bubbling) runs, so a stall here is reported in BlockedIn.
					using var _keyScope = new Core.UiCallbackScope(
						_window._windowSystem, _window, activeInteractiveContent as IWindowControl, Core.UiOp.Key);

					// Intercept Tab/Shift+Tab — route to FocusManager unless the
					// control wants Tab (e.g. editor in edit mode for indent/dedent).
					if (key.Key == ConsoleKey.Tab)
					{
						// Let the control handle Tab if it opts in via WantsTabKey
						if (activeInteractiveContent is Controls.IInteractiveControl tabControl
							&& tabControl.WantsTabKey)
						{
							var before = _window.FocusManager.FocusedControl;
							if (tabControl.ProcessKey(key))
							{
								// Control consumed Tab, perhaps to move the focus among its own children
								if (!ReferenceEquals(before, _window.FocusManager.FocusedControl)) RevealFocusedControl();
								return true;
							}
						}

						// Control didn't want/consume Tab — route to focus traversal
						if (_window.FocusManager.FocusedControl == null
							&& activeInteractiveContent is IFocusableControl legacyFocused)
						{
							_window.FocusManager.SetFocus(legacyFocused, Controls.FocusReason.Programmatic);
						}
						_window.FocusManager.MoveFocus(backward: key.Modifiers.HasFlag(ConsoleModifiers.Shift));
						RevealFocusedControl();
						return true;
					}

					contentKeyHandled = _window.FocusManager.ProcessKey(activeInteractiveContent!, key, reportsRelease);
					if (contentKeyHandled) RevealFocusRows();

					// Bubble unhandled keys up the visual tree to ancestor containers.
					// Standard UI framework behavior: events propagate from leaf to root.
					if (!contentKeyHandled && activeInteractiveContent is IWindowControl leafWc)
					{
						IWindowControl? ancestor = Core.FocusManager.ResolveParentWindowControl(leafWc);
						_window.IsBubblingKey = true;
						try
						{
							while (ancestor != null && !contentKeyHandled)
							{
								if (ancestor is Controls.IInteractiveControl parentIc && parentIc.IsEnabled)
									contentKeyHandled = parentIc.ProcessKey(key);
								ancestor = Core.FocusManager.ResolveParentWindowControl(ancestor);
							}
						}
						finally
						{
							_window.IsBubblingKey = false;
						}
					}
				}
				else
				{
				}

				// Continue with key handling only if not handled by the focused interactive content
				if (!contentKeyHandled)
				{
					if (key.Key == ConsoleKey.Tab && key.Modifiers.HasFlag(ConsoleModifiers.Shift))
					{
						SwitchFocus(true); // Pass true to indicate backward focus switch
						windowHandled = true;
					}
					else if (key.Key == ConsoleKey.Tab)
					{
						SwitchFocus(false); // Pass false to indicate forward focus switch
						windowHandled = true;
					}
					else if (key.Key == ConsoleKey.Escape && _window.FocusManager.FocusedControl != null)
					{
						// Escape unfocuses the current control (for regular controls, not inside ScrollablePanel
						// which handles Escape internally via ProcessKey returning contentKeyHandled=true)
						var currentFocused = _window.FocusManager.FocusedControl;
						// Save before ClearFocus so Tab after Escape can restore
						_escapedFromControl = currentFocused as Controls.IInteractiveControl;
						_window.FocusManager.SetFocus(null, Controls.FocusReason.Programmatic);
						windowHandled = true;
					}
					else
					{
						switch (key.Key)
						{
							case ConsoleKey.UpArrow:
								if (key.Modifiers != ConsoleModifiers.None) break;
								_window._renderer?.ScrollBy(-1);
								_window.Invalidate(Invalidation.Relayout);
								windowHandled = true;
								break;

							case ConsoleKey.DownArrow:
								if (key.Modifiers != ConsoleModifiers.None) break;
								_window._renderer?.ScrollBy(1);
								_window.Invalidate(Invalidation.Relayout);
								windowHandled = true;
								break;

							case ConsoleKey.PageUp:
								if (key.Modifiers != ConsoleModifiers.None) break;
								if (_window._renderer != null)
								{
									_window._renderer.PageUp();
									_window.Invalidate(Invalidation.Relayout);
									windowHandled = true;
								}
								break;

							case ConsoleKey.PageDown:
								if (key.Modifiers != ConsoleModifiers.None) break;
								if (_window._renderer != null)
								{
									_window._renderer.PageDown();
									_window.Invalidate(Invalidation.Relayout);
									windowHandled = true;
								}
								break;

							case ConsoleKey.Home:
								if ((key.Modifiers == ConsoleModifiers.None || key.Modifiers == ConsoleModifiers.Control) && _window._renderer != null)
								{
									_window._renderer.ScrollToTop();
									_window.Invalidate(Invalidation.Relayout);
									windowHandled = true;
								}
								break;

							case ConsoleKey.End:
								if ((key.Modifiers == ConsoleModifiers.None || key.Modifiers == ConsoleModifiers.Control) && _window._renderer != null)
								{
									_window._renderer.ScrollToBottom();
									_window.Invalidate(Invalidation.Relayout);
									windowHandled = true;
								}
								break;
						}
					}
				}

				var handled = _window.OnKeyPressed(key, contentKeyHandled || windowHandled);

				return (handled || contentKeyHandled || windowHandled);
			}
		}

		/// <summary>
		/// Determines whether there is an active interactive control with focus.
		/// </summary>
		/// <param name="interactiveContent">The active interactive control, if found.</param>
		/// <returns>True if there is an active interactive control; otherwise false.</returns>
		public bool HasActiveInteractiveContent(out IInteractiveControl? interactiveContent)
		{
			// New: prefer FocusManager as source of truth
			if (_window.FocusManager.FocusedControl is IInteractiveControl focusedInteractive
				&& focusedInteractive.IsEnabled)
			{
				interactiveContent = focusedInteractive;
				return true;
			}

			// Legacy fallback during migration — keep existing logic here unchanged
			// First try to find focused control in _interactiveContents (direct children)
			interactiveContent = _window._interactiveContents.LastOrDefault(ic => ic.IsEnabled && ic is Controls.IFocusableControl fc && _window.FocusManager.IsFocused(fc));

			// Fallback: route keyboard to the control that currently has focus via FocusManager.
			// This handles nested controls in containers (e.g. a leaf inside ScrollablePanel).
			if (interactiveContent == null)
			{
				var focused = _window.FocusManager.FocusedControl;
				if (focused is Controls.IInteractiveControl focusedIc && focusedIc.IsEnabled)
					interactiveContent = focusedIc;
			}


			return interactiveContent != null;
		}

		/// <summary>
		/// Determines whether there is interactive content that needs cursor display.
		/// </summary>
		/// <param name="cursorPosition">When returning true, contains the cursor position in window coordinates.</param>
		/// <returns>True if cursor should be displayed; otherwise false.</returns>
		public bool HasInteractiveContent(out Point cursorPosition)
		{
			bool inPortal = _window._renderer?.KeyPortal?.KeyMode == Controls.PortalKeyMode.All;
			if (inPortal ? CaretControl != null : HasActiveInteractiveContent(out _))
			{
				HasActiveInteractiveContent(out var activeInteractiveContent);
				if ((inPortal ? CaretControl : activeInteractiveContent as IWindowControl) is { } control)
				{
					// Use FocusManager as the source of truth for the deepest focused control
					var focusedControl = CaretControl;
					if (focusedControl != null)
					{
						control = focusedControl;
					}

					// Use the new layout manager for coordinate translation
					var windowCursorPos = _window._layoutManager.TranslateLogicalCursorToWindow(control);
					if (windowCursorPos != null)
					{
						cursorPosition = windowCursorPos.Value;

						// Check if the cursor position is actually visible in the window
						if (_window.IsCursorPositionVisible(cursorPosition, control))
						{
							return true;
						}
					}
				}
			}

			cursorPosition = Point.Empty;
			return false;
		}

		/// <summary>
		/// Switches focus to the next or previous interactive control.
		/// Delegates to FocusManager for all focus decisions.
		/// </summary>
		/// <param name="backward">True to switch backward; false to switch forward.</param>
		public void SwitchFocus(bool backward = false)
		{
			lock (_window._lock)
			{
				// Tab restore after Escape: re-focus the escaped control instead of advancing
				if (_escapedFromControl != null)
				{
					var restoreTarget = _escapedFromControl;
					_escapedFromControl = null;

					_window.FocusManager.SetFocus(restoreTarget as Controls.IFocusableControl, Controls.FocusReason.Keyboard);
					RevealFocusedControl();
					return;
				}

				_window.FocusManager.MoveFocus(backward);
				RevealFocusedControl();
			}
		}

		/// <summary>
		/// Scrolls the window as little as it takes to show the focused control. The scrolling containers
		/// between the two have already done their part when it took the focus.
		/// </summary>
		/// <remarks>
		/// For focus the user moves with the keyboard. A window does not scroll because the application
		/// focused something, or because a control was added to it.
		/// </remarks>
		private void RevealFocusedControl()
		{
			if (_window.FocusManager.FocusedControl is not IWindowControl focused) return;

			// Taking the focus can change a control's size, and its containers may just have scrolled.
			_window.EnsureContentReady();
			var node = _window._layoutManager.ResolveLaidOutNode(focused);
			if (node == null) return;
			Reveal(node, node.AbsoluteBounds);

			// A container that paints its own children has the only node there is. Its bounds are enough
			// unless it is taller than the window; then the child's own place, known once painted, decides.
			if (ReferenceEquals(node.Control, focused)) return;
			_window.EnsureContentReady();
			var bounds = new LayoutRect(focused.ActualX, focused.ActualY, focused.ActualWidth, focused.ActualHeight);
			if (bounds.Height > 0 && bounds.Y >= node.AbsoluteBounds.Y && bounds.Bottom <= node.AbsoluteBounds.Bottom)
				Reveal(node, bounds);
		}

		/// <summary>
		/// Scrolls the panels around the focused control, and the window, to the rows its keys are on. Only
		/// where a part of the control may be out of view, which takes a layout to know.
		/// </summary>
		private void RevealFocusRows()
		{
			if (_window.FocusManager.FocusedControl is not IWindowControl focused || focused is not Controls.IFocusRows rows) return;
			if (Helpers.FocusScrollHelper.ScrollerOf(focused) == null && focused.ActualHeight <= _window.ContentHeight) return;

			// The key may have made the control taller
			_window.EnsureContentReady();
			if (rows.FocusRows is not { } at || _window.GetLayoutNode(focused) is not { } node) return;
			Helpers.FocusScrollHelper.RevealRows(node, at.Top, at.Height);

			_window.EnsureContentReady();
			Reveal(node, new LayoutRect(node.AbsoluteBounds.X, node.AbsoluteBounds.Y + at.Top, node.AbsoluteBounds.Width, at.Height));
		}

		/// <summary>Scrolls the window to show a rectangle that lies within a node.</summary>
		private void Reveal(LayoutNode node, LayoutRect target)
		{
			// The child of the root this is in is what scrolls. A docked control is a child of the root
			// itself: it is always in view.
			var body = node;
			while (body.Parent?.Parent != null) body = body.Parent;
			if (ReferenceEquals(body, node)) return;

			var viewport = body.AbsoluteBounds;
			int above = target.Y - viewport.Y;
			int below = target.Bottom - viewport.Bottom;

			// Something taller than the viewport that already fills it shows as much as it can (#67).
			if (above <= 0 && below >= 0) return;

			_window.ScrollBy(above < 0 ? above : Math.Clamp(below, 0, above));
		}
	}
}
