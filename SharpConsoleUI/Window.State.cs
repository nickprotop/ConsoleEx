// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI
{
	public partial class Window
	{
		/// <summary>
		/// Gets or sets the current state of the window (Normal, Minimized, Maximized).
		/// </summary>
		public WindowState State
		{
			get => _state;
			set
			{
				WindowState previous_state = _state;

				if (previous_state == value)
				{
					return;
				}

				_state = value;
				// Maximizing or restoring can change the caption without changing the bounds.
				InvalidateBorderCache();
				Invalidate(Invalidation.Repaint);

				switch (value)
				{
					case WindowState.Minimized:
						// Remember what to come back to. Minimizing does not resize the window, so a
						// maximized window is still desktop-sized while minimized; restoring it to Normal
						// would leave State and bounds disagreeing (issue #70).
						_stateBeforeMinimize = previous_state;
						_windowSystem?.WindowStateService.EndInteractionWith(this);
						// Clear the window area before minimizing
						_windowSystem?.Renderer?.ClearArea(Left, Top, Width, Height, _windowSystem.Theme, _windowSystem.Windows);
						Invalidate(Invalidation.Relayout);
						break;

					case WindowState.Maximized:
						// Capture the restore target ONLY when the current bounds are the normal ones.
						// Minimizing leaves the bounds alone, so a window minimized from Normal still has
						// them; one minimized from Maximized is at desktop size, and capturing that would
						// destroy the restore target for good.
						if (previous_state == WindowState.Normal ||
							(previous_state == WindowState.Minimized && _stateBeforeMinimize == WindowState.Normal))
						{
							OriginalWidth = Width;
							OriginalHeight = Height;
							OriginalLeft = Left;
							OriginalTop = Top;
						}
						// Position window at desktop origin (0,0 in desktop coordinates)
						// Desktop coordinates are automatically offset by DesktopUpperLeft during rendering
						Left = 0;
						Top = 0;
						// Use centralized SetSize which handles invalidation order correctly. A maximized
						// window fills the full desktop area; the window-content blit now writes the last
						// desktop row correctly (see Renderer's blit bound / issue #60).
						// A window already at that size still reports the maximize, exactly once.
						if (!ApplySize(
							_windowSystem?.DesktopDimensions.Width ?? 80,
							_windowSystem?.DesktopDimensions.Height ?? 24))
							Core.AsyncEvent.Raise(OnResize, OnResizeAsync, this, EventArgs.Empty, _windowSystem?.LogService);
						break;

					case WindowState.Normal:
						if (previous_state == WindowState.Maximized)
						{
							// Clear the old maximized area before restoring
							_windowSystem?.Renderer?.ClearArea(Left, Top, Width, Height, _windowSystem.Theme, _windowSystem.Windows);

							Top = OriginalTop;
							Left = OriginalLeft;
							// Use centralized SetSize which handles invalidation order correctly
							if (!ApplySize(OriginalWidth, OriginalHeight))
								Core.AsyncEvent.Raise(OnResize, OnResizeAsync, this, EventArgs.Empty, _windowSystem?.LogService);
						}
						else if (previous_state == WindowState.Minimized)
						{
							// Just need to redraw - position hasn't changed
							Invalidate(Invalidation.Relayout);
						}
						break;
				}

				OnStateChanged(value);
			}
		}

		/// <summary>
		/// Checks if the window can be closed by firing the OnClosing event.
		/// Does not modify any state — only queries whether close is allowed.
		/// To actually close the window, use <see cref="Close"/>.
		/// </summary>
		/// <param name="force">If true, bypasses IsClosable check and ignores Allow from OnClosing.
		/// The OnClosing event is still fired so handlers can perform pre-close work.</param>
		/// <returns>True if the window can be closed; false if close was cancelled (only when force=false).</returns>
		public bool CanClose(bool force = false)
		{
			// Already closing - allow it to proceed
			if (_isClosing) return true;

			// Check IsClosable (unless forced)
			if (!force && !IsClosable) return false;

			// Fire OnClosing event
			if (OnClosing != null)
			{
				var args = new ClosingEventArgs(force);
				OnClosing(this, args);

				// Only respect Allow if not forced
				if (!force && !args.Allow)
				{
					return false;  // Close cancelled by handler
				}
			}

			return true;
		}


		/// <summary>
		/// Attempts to close the window.
		/// If the window is in a system, delegates to CloseWindow() for proper cleanup.
		/// </summary>
		/// <param name="force">If true, forces the window to close even if IsClosable is false or OnClosing cancels.</param>
		/// <returns>True if the window was closed or close was initiated; false if closing was cancelled.</returns>
		public bool Close(bool force = false)
		{
			// Prevent re-entrancy
			if (_isClosing) return true;

			// Handle async thread cleanup with timeout (must happen before CloseWindow removes from system)
			if (_windowThreadCts != null && _windowTask != null)
			{
				// Check if close is allowed first
				if (!CanClose(force))
				{
					return false;  // Close cancelled - nothing changed
				}

				// Commit to closing
				_isClosing = true;

				_windowThreadCts.Cancel();

				var cts = _windowThreadCts;
				var task = _windowTask;
				_windowThreadCts = null;
				_windowTask = null;

				// Start grace period with visual feedback
				// When done, it will call CloseWindow() to remove from system
				BeginGracePeriodClose(task, cts);
				return true; // Close initiated (not completed yet)
			}

			// No async thread - delegate to CloseWindow if window is in a system
			if (_windowSystem != null)
			{
				// Read first: CloseWindow answers false both for "not mine" and for "refused", and only
				// the former may fall through. Treating a refusal as an orphan asked OnClosing a second
				// time and could dispose a window the system was still showing.
				bool registered = _windowSystem.Windows.ContainsKey(Guid);
				bool closedBySystem = _windowSystem.CloseWindow(this, force: force);
				if (closedBySystem || registered)
					return closedBySystem;
			}

			// Orphan window (not in a system OR system couldn't close it) - handle locally
			if (!CanClose(force))
			{
				return false;  // Close cancelled - nothing changed
			}

			_isClosing = true;
			CompleteClose();
			return true;
		}

		/// <summary>
		/// Begins the grace period for window thread cleanup with visual feedback.
		/// </summary>
		private void BeginGracePeriodClose(Task windowTask, CancellationTokenSource cts)
		{
			Windows.WindowLifecycleHelper.BeginGracePeriodClose(this, windowTask, cts);
		}

		/// <summary>
		/// Completes the window close operation by disposing controls and firing OnClosed event.
		/// Called by ConsoleWindowSystem after removing the window from collections.
		/// </summary>
		internal void CompleteClose()
		{
			CancelWindowThread();

			// Clean up any desktop portals created by this window
			CloseOpenPortals();
			CleanupDesktopPortals();

			Core.AsyncEvent.Raise(OnClosed, OnClosedAsync, this, EventArgs.Empty, _windowSystem?.LogService);

			foreach (var content in _controls.ToList())
			{
				(content as IWindowControl)?.Dispose();
			}
		}

		/// <summary>
		/// Tells the window's async thread to stop, if it has one that has not been told already.
		/// </summary>
		/// <remarks>
		/// <see cref="Close"/> cancels it before its grace period, but the title bar button, Ctrl+X and
		/// <c>ConsoleWindowSystem.CloseWindow</c> do not go through there, and used to leave the thread
		/// running against a disposed window.
		/// </remarks>
		private void CancelWindowThread()
		{
			var cts = Interlocked.Exchange(ref _windowThreadCts, null);
			if (cts == null) return;

			var task = _windowTask;
			_windowTask = null;
			try
			{
				cts.Cancel();
			}
			catch (AggregateException ex)
			{
				_windowSystem?.LogService?.LogError($"Window thread cancellation callback failed: {ex.Message}", ex, "Window");
			}

			// Disposed only once nothing can still be observing the token.
			task?.ContinueWith(_ => cts.Dispose(), TaskScheduler.Default);
		}

		/// <summary>
		/// Transforms this window into an error boundary showing hung thread information.
		/// </summary>
		private void TransformToErrorWindow(IWindowControl? statusControl)
		{
			Windows.WindowLifecycleHelper.TransformToErrorWindow(this, statusControl);
		}

		/// <summary>
		/// Gets a value indicating whether this window is currently active.
		/// </summary>
		/// <returns>True if the window is active; otherwise false.</returns>
		public bool GetIsActive()
		{
			return _isActive;
		}

		/// <summary>
		/// Scrolls the window content to the bottom. Does nothing if the window is not scrollable.
		/// </summary>
		public void GoToBottom()
		{
			if (!IsScrollable || _renderer == null) return;

			lock (_lock)
			{
				// Content that changed since the last frame moved the bottom.
				EnsureContentReady();
				_renderer.ScrollToBottom();
			}
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Scrolls the window content to the top.
		/// </summary>
		public void GoToTop()
		{
			ScrollOffset = 0;
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Scrolls the window to ensure the specified control is visible in the viewport.
		/// If the control is already fully visible, no scrolling occurs.
		/// Handles both partially visible and completely off-screen controls.
		/// </summary>
		/// <param name="control">The control to scroll into view</param>
		public void ScrollToControl(IWindowControl control)
		{
			if (_layoutManager == null || _renderer == null) return;

			try
			{
				// CRITICAL: Force layout update to get fresh widget positions
				// Without this, we get stale cached bounds from before the previous scroll
				Invalidate(Invalidation.Relayout);

				var bounds = _layoutManager.GetOrCreateControlBounds(control);
				if (bounds == null) return;

				var controlBounds = bounds.ControlContentBounds;
				int contentTop = controlBounds.Y;
				int contentHeight = controlBounds.Height;
				int contentBottom = contentTop + contentHeight;

				int currentScrollOffset = ScrollOffset;

				// IMPORTANT: Control bounds Y values are RELATIVE to scrollOffset, not absolute!
				// When scrollOffset=0, widget at absolute Y=50 has relative Y=50
				// When scrollOffset=50, same widget has relative Y=0
				int visibleTop = 0;
				int visibleBottom = ContentHeight;  // window height minus the frame on top and bottom

				// Check if widget is not fully visible
				bool topCutOff = contentTop < visibleTop;
				bool bottomCutOff = contentBottom > visibleBottom;

				if (topCutOff)
				{
					// Widget top is cut off - scroll up to align top with viewport top
					int absoluteY = currentScrollOffset + contentTop;
					ScrollOffset = Math.Max(0, absoluteY);
					Invalidate(Invalidation.Relayout);
				}
				else if (bottomCutOff)
				{
					// Widget bottom is cut off - scroll down to show widget
					int absoluteTopY = currentScrollOffset + contentTop;
					int newOffset = Math.Min(absoluteTopY, _renderer.MaxScrollOffset);
					ScrollOffset = Math.Max(0, newOffset);
					Invalidate(Invalidation.Relayout);
				}

				// If neither topCutOff nor bottomCutOff, widget is already fully visible - no scroll needed
			}
			catch
			{
				// If layout access fails, widget may be off-screen but won't crash
			}
		}

		/// <summary>
		/// Checks if a cursor position is visible within the current window viewport
		/// </summary>
		/// <param name="cursorPosition">The cursor position in window coordinates</param>
		/// <param name="control">The control that owns the cursor</param>
		/// <returns>True if the cursor position is visible</returns>
		internal bool IsCursorPositionVisible(Point cursorPosition, IWindowControl control)
		{
			// Resolve the node that actually positions this control on screen, and prefer it over the
			// cached ControlContentBounds. That cache is only ever written by
			// WindowEventDispatcher.UpdateControlLayout(), which runs from ProcessMouseEvent, so once
			// populated it freezes at the layout the pointer last saw — and this reader decides
			// WHETHER to show the caret, so a stale rectangle can hide a caret that is on screen.
			//
			// A control inside a self-painting container (ScrollablePanelControl) has only an ORPHAN
			// registered node (empty bounds, not reachable from the root); its real position is
			// governed by its nearest root-reachable ancestor (the host), whose node ResolveLaidOutNode
			// returns instead. The host has already validated the cursor against its own viewport, so
			// checking the cursor against the host bounds here is the correct visibility gate.
			var node = _layoutManager.ResolveLaidOutNode(control);

			Rectangle controlBounds;
			if (node != null)
			{
				var ab = node.AbsoluteBounds;
				controlBounds = new Rectangle(ab.X, ab.Y, ab.Width, ab.Height);
			}
			else
			{
				// No node positions this control — the cached bounds are the only source left.
				var bounds = _layoutManager.GetOrCreateControlBounds(control);
				if (bounds == null) return false;
				controlBounds = bounds.ControlContentBounds;
				if (controlBounds.Width == 0 && controlBounds.Height == 0) return false;
			}

			// Convert cursor position from window coordinates to window content coordinates
			// Window coordinates have border at (0,0), content starts at (1,1)
			// Window content coordinates (used by ControlContentBounds) have content at (0,0)
			var cursorInContentCoords = new Point(cursorPosition.X - InsetLeft, cursorPosition.Y - InsetTop);

			// Check if cursor is within the control's actual content bounds
			if (cursorInContentCoords.X < controlBounds.X ||
				cursorInContentCoords.X >= controlBounds.X + controlBounds.Width ||
				cursorInContentCoords.Y < controlBounds.Y ||
				cursorInContentCoords.Y >= controlBounds.Y + controlBounds.Height)
			{
				return false;
			}


			// For sticky controls, the cursor is visible if it's within the window bounds
			// (bounds check already passed above)
			if (control.StickyPosition == StickyPosition.Top || control.StickyPosition == StickyPosition.Bottom)
			{
				// Sticky controls are always visible if within window bounds
				var result = cursorPosition.X >= InsetLeft && cursorPosition.X < Width - InsetRight &&
							 cursorPosition.Y >= InsetTop && cursorPosition.Y < Height - InsetBottom;
				return result;
			}
			else
			{
				// For scrollable (non-sticky) controls, check if cursor is within window viewport
				var scrollableAreaTop = InsetTop;
				var scrollableAreaBottom = Height - InsetBottom;


				// Check if cursor Y is within the scrollable area bounds
				if (cursorPosition.Y < scrollableAreaTop || cursorPosition.Y >= scrollableAreaBottom)
				{
					return false;
				}

				// Check if the control itself is visible in the current scroll position
				// Control is visible if any part of it intersects with the visible scrollable area.
				// Its bounds already have the scroll offset in them.
				var controlTop = controlBounds.Y;
				var controlBottom = controlTop + controlBounds.Height;
				var result = controlBottom > 0 && controlTop < scrollableAreaBottom - scrollableAreaTop;
				return result;
			}
		}

		/// <summary>
		/// Marks the window as needing the given frame work on the next render. The window-level
		/// endpoint of <see cref="IContainer.Invalidate(Invalidation, IWindowControl?)"/>.
		/// </summary>
		/// <param name="work">The kind of work requested (Repaint or Relayout).</param>
		/// <param name="caller">The control that initiated the invalidation (unused at the window root).</param>
		public void Invalidate(Invalidation work, IWindowControl? caller = null)
		{
			Request(work, caller);
		}

		/// <summary>
		/// Compatibility overload preserving the previous boolean signature: <c>true</c> maps to
		/// <see cref="Invalidation.Relayout"/>, <c>false</c> to <see cref="Invalidation.Repaint"/>.
		/// Declared explicitly on <see cref="Window"/> so a <c>window.Invalidate(true/false)</c> call is
		/// unambiguous despite the boolean overload being defaulted on both <see cref="IWindowControl"/>
		/// and <see cref="IContainer"/>.
		/// </summary>
		/// <param name="redrawAll"><c>true</c> for a full re-layout, <c>false</c> for an appearance-only repaint.</param>
		public void Invalidate(bool redrawAll)
			=> Request(redrawAll ? Invalidation.Relayout : Invalidation.Repaint);

		/// <summary>
		/// Invalidates cached border strings, forcing them to be regenerated on next render.
		/// Called when properties affecting border rendering change (width, height, title, border style, active state).
		/// </summary>
		internal void InvalidateBorderCache()
		{
			_borderRenderer?.InvalidateCache();
		}

		/// <summary>
		/// Maximizes the window to fill the entire desktop area.
		/// </summary>
		/// <param name="force">
		/// If true, bypasses the <see cref="IsMaximizable"/> check and forces maximization.
		/// Default is false, which respects the <see cref="IsMaximizable"/> property.
		/// Use force=true for programmatic maximization that should override user preferences.
		/// </param>
		/// <remarks>
		/// When force is false (default), the method will silently return if IsMaximizable is false.
		/// This maintains backward compatibility with existing code.
		/// </remarks>
		public void Maximize(bool force = false)
		{
			if (!force && !IsMaximizable)
				return;
			State = WindowState.Maximized;
		}

		/// <summary>
		/// Minimizes the window.
		/// </summary>
		/// <param name="force">
		/// If true, bypasses the <see cref="IsMinimizable"/> check and forces minimization.
		/// Default is false, which respects the <see cref="IsMinimizable"/> property.
		/// Use force=true for programmatic minimization (e.g., UAC-style dialogs) that
		/// should override user preferences.
		/// </param>
		/// <remarks>
		/// When force is false (default), the method will silently return if IsMinimizable is false.
		/// This maintains backward compatibility with existing code.
		/// </remarks>
		public void Minimize(bool force = false)
		{
			if (!force && !IsMinimizable)
				return;
			State = WindowState.Minimized;
		}

		/// <summary>
		/// Restores the window from its current state.
		/// <para>
		/// A minimized window returns to whatever it was before it was minimized — a window minimized
		/// while maximized comes back maximized, which is what every desktop window manager does and
		/// what the taskbar caption implies. From any other state this restores to
		/// <see cref="WindowState.Normal"/>, so the title-bar restore button is unchanged.
		/// </para>
		/// </summary>
		public void Restore()
		{
			State = _state == WindowState.Minimized ? _stateBeforeMinimize : WindowState.Normal;
		}

		/// <summary>
		/// Sets the active state of the window.
		/// </summary>
		/// <param name="value">True to activate the window; false to deactivate.</param>
		public void SetIsActive(bool value)
		{
			_isActive = value;

			if (value)
			{
				Core.AsyncEvent.Raise(Activated, ActivatedAsync, this, EventArgs.Empty, _windowSystem?.LogService);
			}
			else
			{
				DismissAutoClosePortals();
				// The mouse is routed to the active window from now on, so nothing here would see it leave.
				EventDispatcher?.ClearHover();
				Core.AsyncEvent.Raise(Deactivated, DeactivatedAsync, this, EventArgs.Empty, _windowSystem?.LogService);

				if (CloseOnDeactivate)
				{
					// Defer close to avoid re-entrancy — we're inside SetIsActive
					_windowSystem!.EnqueueOnUIThread(() => Close(force: true), "window.SetIsActive");
				}
			}
			InvalidateBorderCache();

			// Invalidate window to redraw border with new active/inactive colors
			Invalidate(Invalidation.Repaint);  // Border-only invalidation

			var currentFocus = FocusManager.FocusedControl;
			if (value)
			{
				if (_savedFocusOnDeactivate != null)
				{
					// Re-activate: restore focus to the saved control
					FocusManager.SetFocus(_savedFocusOnDeactivate, Controls.FocusReason.Programmatic);
					_savedFocusOnDeactivate = null;
				}
			}
			else if (currentFocus != null)
			{
				// Deactivate: save current focus and clear it
				_savedFocusOnDeactivate = currentFocus;
				FocusManager.SetFocus(null, Controls.FocusReason.Programmatic);
			}
		}

		/// <summary>
		/// Sets the position of the window.
		/// </summary>
		/// <param name="point">The new position with X as left and Y as top.</param>
		public void SetPosition(Point point)
		{
			if (point.X < 0 || point.Y < 0) return;

			// Use public setters which go through WindowPositioningManager for proper invalidation
			Left = point.X;
			Top = point.Y;
		}

		/// <summary>
		/// Internal method to set position directly without triggering invalidation logic.
		/// Used by WindowPositioningManager to avoid recursion.
		/// Note: Negative coordinates are allowed - rendering pipeline handles them safely.
		/// </summary>
		internal void SetPositionDirect(Point point)
		{
			_left = point.X;
			_top = point.Y;
		}

		/// <summary>
		/// Sets position and size atomically, with a single invalidation pass.
		/// Prevents the render thread from seeing partial state (old position with new size).
		/// </summary>
		internal void SetPositionAndSize(Point position, int width, int height)
		{
			// Apply constraints
			if (_minimumWidth != null && width < _minimumWidth)
				width = (int)_minimumWidth;
			if (_minimumHeight != null && height < _minimumHeight)
				height = (int)_minimumHeight;

			bool changed = _left != position.X || _top != position.Y ||
						   _width != width || _height != height;
			if (!changed) return;

			// Update all fields together
			_left = position.X;
			_top = position.Y;
			_width = width;
			_height = height;

			// Single invalidation pass
			InvalidateBorderCache();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Sets the window size with proper invalidation and constraint handling.
		/// </summary>
		/// <param name="width">The new width in character columns.</param>
		/// <param name="height">The new height in character rows.</param>
		public void SetSize(int width, int height) => ApplySize(width, height);

		/// <summary>Sets both dimensions, raising <see cref="OnResize"/> once if either changed.</summary>
		/// <returns>True if the size changed and the event was raised.</returns>
		private bool ApplySize(int width, int height)
		{
			if (_width == width && _height == height)
			{
				return false;
			}

			// Apply constraints
			if (_minimumWidth != null && width < _minimumWidth)
				width = (int)_minimumWidth;
			if (_minimumHeight != null && height < _minimumHeight)
				height = (int)_minimumHeight;

			// Whatever the window no longer covers has to be repainted, as the Width and Height
			// setters arrange for themselves.
			_windowSystem?.Render?.AddPendingDesktopClear(new Rectangle(_left, _top, _width, _height));

			// Set backing fields directly to avoid property setters calling
			// UpdateControlLayout() before both dimensions are set
			_width = width;
			_height = height;

			// Border cache depends on dimensions
			InvalidateBorderCache();

			// IMPORTANT: Invalidate controls FIRST so they clear their caches
			Invalidate(Invalidation.Relayout);

			// Layout will be updated lazily on next event

			Core.AsyncEvent.Raise(OnResize, OnResizeAsync, this, EventArgs.Empty, _windowSystem?.LogService);
			return true;
		}

		/// <summary>
		/// Called when the window has been added to the window system.
		/// </summary>
		public void WindowIsAdded()
		{
			Core.AsyncEvent.Raise(OnShown, OnShownAsync, this, EventArgs.Empty, _windowSystem?.LogService);

			// Auto-focus the first control when the window is added to the system
			if (FocusManager.FocusedControl == null)
				FocusManager.MoveFocus(false);
		}

		/// <summary>
		/// Raises the PreviewKeyPressed event before the key reaches any control.
		/// </summary>
		/// <returns>True if a handler set Handled=true (prevents control processing).</returns>
		protected internal virtual bool OnPreviewKeyPressed(ConsoleKeyInfo key)
		{
			var handler = PreviewKeyPressed;
			if (handler != null)
			{
				var args = new KeyPressedEventArgs(key, false);
				handler(this, args);
				return args.Handled;
			}
			return false;
		}

		/// <summary>
		/// Raises the KeyPressed event.
		/// </summary>
		/// <param name="key">The key information.</param>
		/// <param name="alreadyHandled">Indicates whether the key was already handled.</param>
		/// <returns>True if the event was handled; otherwise false.</returns>
		protected internal virtual bool OnKeyPressed(ConsoleKeyInfo key, bool alreadyHandled)
		{
			var handler = KeyPressed;
			if (handler != null)
			{
				var args = new KeyPressedEventArgs(key, alreadyHandled);
				handler(this, args);
				return args.Handled;
			}
			return false;
		}

		/// <summary>
		/// Raises the StateChanged event.
		/// </summary>
		/// <param name="newState">The new window state.</param>
		protected virtual void OnStateChanged(WindowState newState)
		{
			Core.AsyncEvent.Raise(StateChanged, StateChangedAsync, this, new WindowStateChangedEventArgs(newState), _windowSystem?.LogService);
		}

		// Helper method to set up initial position for subwindows
		private void SetupInitialPosition()
		{
			// Only set position if this is a subwindow and both Left and Top are at their default values (0)
			if (_parentWindow != null && Left == 0 && Top == 0)
			{
				// Position the subwindow in the center of the parent window
				int parentCenterX = _parentWindow.Left + (_parentWindow.Width / 2);
				int parentCenterY = _parentWindow.Top + (_parentWindow.Height / 2);

				// Center this window on the parent's center
				Left = Math.Max(0, parentCenterX - (Width / 2));
				Top = Math.Max(0, parentCenterY - (Height / 2));

				// If we're a modal window, ensure we're visible and properly centered
				if (IsModal)
				{
					// Use a smaller offset for modal windows to make them look more like dialogs
					// Ensure the window fits within the parent window bounds
					Left = Math.Max(0, _parentWindow.Left + Configuration.ControlDefaults.ModalWindowLeftOffset);
					Top = Math.Max(0, _parentWindow.Top + Configuration.ControlDefaults.ModalWindowTopOffset);

					// Make sure the window isn't too large for the parent
					if (_windowSystem != null)
					{
						// Make sure the window fits on the screen
						if (Left + Width > _windowSystem.DesktopBottomRight.X)
							Left = Math.Max(0, _windowSystem.DesktopBottomRight.X - Width);

						if (Top + Height > _windowSystem.DesktopBottomRight.Y)
							Top = Math.Max(0, _windowSystem.DesktopBottomRight.Y - Height);
					}
				}
			}
		}

		/// <summary>
		/// Provides data for the window state changed event.
		/// </summary>
		public class WindowStateChangedEventArgs : EventArgs
		{
			/// <summary>
			/// Initializes a new instance of the <see cref="WindowStateChangedEventArgs"/> class.
			/// </summary>
			/// <param name="newState">The new window state.</param>
			public WindowStateChangedEventArgs(WindowState newState)
			{
				NewState = newState;
			}

			/// <summary>
			/// Gets the new window state.
			/// </summary>
			public WindowState NewState { get; }
		}
	}
}
