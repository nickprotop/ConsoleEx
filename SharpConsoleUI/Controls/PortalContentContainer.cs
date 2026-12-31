// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A portal content control that acts as a proper container for child controls.
	/// Unlike DropdownPortalContent and MenuPortalContent which paint manually,
	/// this container hosts arbitrary child controls (ListControl, ButtonControl,
	/// ScrollablePanelControl, etc.) with layout, mouse routing, keyboard delegation,
	/// and focus tracking.
	/// </summary>
	public class PortalContentContainer : PortalContentBase, IContainer, IBackgroundFiller, IContainerControl
	{
		#region Fields

		private readonly object _childrenLock = new();
		private readonly List<IWindowControl> _children = new();

		/// <summary>The control the keys go to. There is one focus in a portal, whoever set it.</summary>
		private IInteractiveControl? _focusedChild => PortalFocusedControl as IInteractiveControl;
		private IMouseAwareControl? _mouseCaptureChild;
		private readonly HoverPath _hover = new();
		private List<LayoutNode> _paintedChildren = new();
		private LayoutRect _paintedBounds;
		private Rectangle _portalBounds;
		private Color? _backgroundColor;
		private Color? _foregroundColor;
		private int _viewportWidth;
		private int _viewportHeight;

		#endregion

		#region Portal Bounds

		/// <summary>
		/// Gets or sets the absolute screen bounds for this portal overlay.
		/// </summary>
		public Rectangle PortalBounds
		{
			get => _portalBounds;
			set
			{
				_portalBounds = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public override Rectangle GetPortalBounds() => _portalBounds;

		#endregion

		#region Child Management

		/// <summary>
		/// Adds a child control to the portal container.
		/// </summary>
		public void AddChild(IWindowControl child)
		{
			lock (_childrenLock)
			{
				_children.Add(child);
			}
			child.Container = this;
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Removes a child control from the portal container.
		/// </summary>
		public void RemoveChild(IWindowControl child)
		{
			lock (_childrenLock)
			{
				if (!_children.Remove(child))
					return;

				if (ReferenceEquals(_mouseCaptureChild, child))
					_mouseCaptureChild = null;
				_hover.Forget(child);
			}
			ForgetFocusIn(child);

			child.Container = null;
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Removes all child controls and disposes them.
		/// </summary>
		public void ClearChildren() => ClearChildren(ControlRemoval.Remove);

		private void ClearChildren(Action<IWindowControl> dispose)
		{
			List<IWindowControl> snapshot;
			lock (_childrenLock)
			{
				_mouseCaptureChild = null;
				_hover.Forget();
				snapshot = new List<IWindowControl>(_children);
				_children.Clear();
			}
			foreach (var child in snapshot)
			{
				ForgetFocusIn(child);
				child.Container = null;
				dispose(child);
			}
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>Clears the portal's focus when it is on a child that is going away, or inside it.</summary>
		private void ForgetFocusIn(IWindowControl child)
		{
			for (object? at = PortalFocusedControl; at is IWindowControl control; at = control.Container)
			{
				if (!ReferenceEquals(control, child)) continue;
				PortalFocusedControl = null;
				return;
			}
		}

		/// <inheritdoc/>
		private protected override void DisposeChildren()
		{
			ClearChildren(ControlRemoval.Destroy);
			base.DisposeChildren();
		}

		/// <summary>
		/// Gets the child controls in this container.
		/// </summary>
		public IReadOnlyList<IWindowControl> Children
		{
			get
			{
				lock (_childrenLock)
				{
					return new List<IWindowControl>(_children);
				}
			}
		}

		#endregion

		#region IContainer Implementation

		/// <inheritdoc/>
		public new Color BackgroundColor
		{
			get => _backgroundColor ?? SurfaceColor ?? ColorResolver.ResolveBackground(null, Container);
			set { _backgroundColor = value; Invalidate(Invalidation.Relayout); }
		}

		/// <inheritdoc/>
		public new Color ForegroundColor
		{
			get => _foregroundColor ?? (HasOwnSurface
				? ColorResolver.ResolveStartMenuForeground(null, GetConsoleWindowSystem?.Theme)
				: Container?.ForegroundColor ?? Color.White);
			set { _foregroundColor = value; Invalidate(Invalidation.Relayout); }
		}

		/// <inheritdoc/>
		public new ConsoleWindowSystem? GetConsoleWindowSystem => Container?.GetConsoleWindowSystem;

		/// <inheritdoc/>
		public void Invalidate(Invalidation work, IWindowControl? callerControl = null)
		{
			Container?.Invalidate(work, callerControl ?? this);
		}

		/// <inheritdoc/>
		public new int? GetVisibleHeightForControl(IWindowControl control)
		{
			// The children share the popup from top to bottom, so a child has what is left below its top
			foreach (var child in _paintedChildren)
				if (ReferenceEquals(child.Control, control))
					return child.AbsoluteBounds.Intersect(_paintedBounds).Height;

			return _viewportHeight > 0 ? _viewportHeight : _portalBounds.Height;
		}

		#endregion

		#region IContainerControl Implementation

		/// <inheritdoc/>
		public IReadOnlyList<IWindowControl> GetChildren()
		{
			lock (_childrenLock)
			{
				return new List<IWindowControl>(_children);
			}
		}

		#endregion


		#region Keyboard Input

		/// <summary>
		/// Processes keyboard input by delegating to the focused child or cycling focus with Tab.
		/// Returns true if the key was handled.
		/// </summary>
		public virtual bool ProcessKey(ConsoleKeyInfo key)
		{
			// Delegate to focused child first
			if (_focusedChild is IInteractiveControl interactive)
			{
				if (interactive.ProcessKey(key))
					return true;
			}

			// Tab/Shift+Tab: cycle focus among focusable children
			if (key.Key == ConsoleKey.Tab)
			{
				bool backward = (key.Modifiers & ConsoleModifiers.Shift) != 0;
				return CycleFocus(backward);
			}

			return false;
		}

		/// <inheritdoc/>
		protected internal override bool ProcessPortalKey(ConsoleKeyInfo key)
		{
			if (ProcessKey(key)) return true;

			// Past the last control: the window has nothing to offer Tab when the portal takes every key
			if (key.Key != ConsoleKey.Tab || KeyMode != PortalKeyMode.All || GetFocusableChildren().Count == 0) return false;
			SetFocusOnChild((key.Modifiers & ConsoleModifiers.Shift) != 0);
			return true;
		}

		/// <inheritdoc/>
		internal override void MoveTo(Rectangle bounds)
		{
			base.MoveTo(bounds);
			PortalBounds = bounds;
		}

		/// <summary>
		/// Sets focus on the first focusable child control.
		/// </summary>
		public void SetFocusOnFirstChild()
		{
			SetFocusOnChild(backward: false);
		}

		/// <summary>
		/// Sets focus on the last focusable child control.
		/// </summary>
		public void SetFocusOnLastChild()
		{
			SetFocusOnChild(backward: true);
		}

		private void SetFocusOnChild(bool backward)
		{
			var focusable = GetFocusableChildren();
			if (focusable.Count == 0) return;

			var target = backward ? focusable[focusable.Count - 1] : focusable[0];
			FocusChild(target);
		}

		private bool CycleFocus(bool backward)
		{
			var focusable = GetFocusableChildren();
			if (focusable.Count == 0) return false;

			int currentIndex = _focusedChild != null
				? focusable.IndexOf(_focusedChild)
				: -1;

			int nextIndex;
			if (currentIndex < 0)
			{
				nextIndex = backward ? focusable.Count - 1 : 0;
			}
			else
			{
				nextIndex = backward ? currentIndex - 1 : currentIndex + 1;
				// Wrap around
				if (nextIndex < 0 || nextIndex >= focusable.Count)
					return false; // Let owner handle (e.g., close portal)
			}

			FocusChild(focusable[nextIndex]);
			return true;
		}

		private void FocusChild(IInteractiveControl child)
		{
			if (_focusedChild != null && _focusedChild != child && _focusedChild is IFocusableControl oldFc)
				oldFc.Container?.Invalidate(Invalidation.Relayout);

			if (child is IFocusableControl fc)
				PortalFocusedControl = fc;
		}

		private List<IInteractiveControl> GetFocusableChildren()
		{
			List<IWindowControl> snapshot;
			lock (_childrenLock)
			{
				snapshot = new List<IWindowControl>(_children);
			}
			var result = new List<IInteractiveControl>();
			foreach (var child in snapshot)
			{
				if (child.Visible && child is IFocusableControl fc && fc.CanReceiveFocus && child is IInteractiveControl ic)
					result.Add(ic);
			}
			return result;
		}

		#endregion

		#region Mouse Input

		/// <inheritdoc/>
		public override bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (args.Handled) return false;

			if (args.HasFlag(Drivers.MouseFlags.MouseLeave))
			{
				_hover.Leave(args);
				return false;
			}

			// Forward mouse wheel — use hit-testing to find the child under the cursor,
			// falling back to _focusedChild. This allows scrolling without requiring
			// a prior click to establish focus.
			bool isWheel = args.HasFlag(Drivers.MouseFlags.WheeledUp) || args.HasFlag(Drivers.MouseFlags.WheeledDown);
			if (isWheel)
			{
				// Try hit-testing first (position-based routing, works without focus)
				var hitResult = HitTestChild(args.Position);
				if (hitResult.Child is IMouseAwareControl hitMouse && hitMouse.WantsMouseEvents)
				{
					if (hitMouse.ProcessMouseEvent(args.WithPosition(hitResult.ChildRelativePosition)))
						return true;
				}

				// Fall back to focused child if hit-test didn't handle it
				if (_focusedChild is IMouseAwareControl wheelTarget && wheelTarget.WantsMouseEvents
					&& wheelTarget != hitResult.Child as IMouseAwareControl)
				{
					var wheelPosition = GetChildRelativePosition(_focusedChild as IWindowControl, args.Position);
					if (wheelTarget.ProcessMouseEvent(args.WithPosition(wheelPosition)))
						return true;
				}
			}

			// Forward drag and mouse-move events to the child that owns the interaction
			// (the mouse-capture child). This is critical for scrollbar dragging — the
			// WindowEventDispatcher routes drag events via mouse capture to us, and we
			// must forward them to the child that received the initial Button1Pressed.
			if (args.HasAnyFlag(Drivers.MouseFlags.Button1Dragged, Drivers.MouseFlags.ReportMousePosition))
			{
				if (_mouseCaptureChild is IMouseAwareControl capturedMouse && capturedMouse.WantsMouseEvents)
				{
					var childPos = GetChildRelativePosition(_mouseCaptureChild as IWindowControl, args.Position);
					var childArgs = args.WithPosition(childPos);
					if (capturedMouse.ProcessMouseEvent(childArgs))
					{
						args.Handled = true;
						return true;
					}
				}
			}

			// Movement with nothing captured belongs to the control under the mouse.
			if (_mouseCaptureChild == null && !isWheel
				&& args.HasAnyFlag(Drivers.MouseFlags.ReportMousePosition, Drivers.MouseFlags.MouseEnter)
				&& !args.HasAnyFlag(Drivers.MouseFlags.Button1Pressed, Drivers.MouseFlags.Button1Dragged))
			{
				return ForwardMovement(args);
			}

			// The release goes to the child that took the press, wherever the pointer is by now, and ends the
			// capture whatever that child makes of it.
			if (args.HasFlag(Drivers.MouseFlags.Button1Released) && _mouseCaptureChild is { } releasedChild)
			{
				_mouseCaptureChild = null;
				if (!releasedChild.WantsMouseEvents) return false;

				var releasePosition = GetChildRelativePosition(releasedChild as IWindowControl, args.Position);
				if (!releasedChild.ProcessMouseEvent(args.WithPosition(releasePosition))) return false;

				args.Handled = true;
				return true;
			}

			// Handle click events
			if (args.HasAnyFlag(
				Drivers.MouseFlags.Button1Clicked, Drivers.MouseFlags.Button1Pressed, Drivers.MouseFlags.Button1Released,
				Drivers.MouseFlags.Button1DoubleClicked, Drivers.MouseFlags.Button1TripleClicked,
				Drivers.MouseFlags.Button2Clicked, Drivers.MouseFlags.Button2Pressed, Drivers.MouseFlags.Button2Released,
				Drivers.MouseFlags.Button3Clicked, Drivers.MouseFlags.Button3Pressed, Drivers.MouseFlags.Button3Released))
			{
				var hitResult = HitTestChild(args.Position);
				_hover.MoveTo(PathAt(args.Position), args);
				if (hitResult.Child != null)
				{
					// Focus clicked child if focusable
					if (hitResult.Child is IFocusableControl focusable && focusable.CanReceiveFocus &&
						hitResult.Child is IInteractiveControl interactive)
					{
						if (_focusedChild != interactive)
							PortalFocusedControl = focusable;
					}

					// Track mouse capture for drag forwarding
					if (args.HasFlag(Drivers.MouseFlags.Button1Pressed) &&
						hitResult.Child is IMouseAwareControl pressedMouse && pressedMouse.WantsMouseEvents)
					{
						_mouseCaptureChild = pressedMouse;
					}

					// Forward mouse event to child
					if (hitResult.Child is IMouseAwareControl mouseAware && mouseAware.WantsMouseEvents)
					{
						var childArgs = args.WithPosition(hitResult.ChildRelativePosition);
						if (mouseAware.ProcessMouseEvent(childArgs))
						{
							args.Handled = true;
							return true;
						}
					}
				}
				else
				{
					// Clicked on empty space - unfocus children
					PortalFocusedControl = null;
					Invalidate(Invalidation.Relayout);
					return true;
				}
			}

			return false;
		}

		/// <summary>What is painted at a position, from the innermost control out to the child of this portal.</summary>
		private List<HoverPath.Step> PathAt(Point position)
		{
			var path = new List<HoverPath.Step>();
			foreach (var child in _paintedChildren)
			{
				var node = child.HitTest(position.X + _paintedBounds.X, position.Y + _paintedBounds.Y, _paintedBounds);
				for (; node != null; node = node.Parent)
				{
					if (node.Control is { } control)
						path.Add(new HoverPath.Step(control, new Point(
							node.AbsoluteBounds.X - _paintedBounds.X, node.AbsoluteBounds.Y - _paintedBounds.Y)));
				}
				if (path.Count > 0) break;
			}
			return path;
		}

		/// <summary>Sends movement the way the window does: to the innermost control, then outwards until one uses it.</summary>
		private bool ForwardMovement(MouseEventArgs args)
		{
			var path = PathAt(args.Position);
			_hover.MoveTo(path, args);
			if (args.HasFlag(Drivers.MouseFlags.MouseEnter)) return false; // they have just been told
			foreach (var step in path)
				if (HoverPath.Send(step, args)) return true;
			return false;
		}

		private (IWindowControl? Child, Point ChildRelativePosition) HitTestChild(Point position)
		{
			int contentY = position.Y;
			int currentY = 0;

			List<IWindowControl> snapshot;
			lock (_childrenLock)
			{
				snapshot = new List<IWindowControl>(_children);
			}

			foreach (var child in snapshot)
			{
				if (!child.Visible) continue;

				int childHeight = MeasureChildHeight(child);
				if (contentY >= currentY && contentY < currentY + childHeight)
				{
					var childRelative = new Point(position.X, contentY - currentY);
					return (child, childRelative);
				}
				currentY += childHeight;
			}

			return (null, Point.Empty);
		}

		/// <summary>
		/// Translates a portal-relative position to be relative to a specific child control,
		/// accounting for the child's Y offset within the portal's content layout.
		/// </summary>
		private Point GetChildRelativePosition(IWindowControl? child, Point position)
		{
			if (child == null)
				return position;

			int currentY = 0;
			List<IWindowControl> snapshot;
			lock (_childrenLock)
			{
				snapshot = new List<IWindowControl>(_children);
			}

			foreach (var c in snapshot)
			{
				if (!c.Visible) continue;
				if (c == child)
					return new Point(position.X, position.Y - currentY);
				currentY += MeasureChildHeight(c);
			}

			return position;
		}

		private int MeasureChildHeight(IWindowControl child)
		{
			foreach (var painted in _paintedChildren)
				if (ReferenceEquals(painted.Control, child)) return painted.AbsoluteBounds.Height;

			int availableWidth = _viewportWidth > 0 ? _viewportWidth : _portalBounds.Width;
			int availableHeight = _viewportHeight > 0 ? _viewportHeight : _portalBounds.Height;
			var childNode = LayoutNodeFactory.CreateSubtree(child);
			childNode.IsVisible = true;
			var constraints = new LayoutConstraints(1, availableWidth, 1, availableHeight);
			childNode.Measure(constraints);
			return childNode.DesiredSize.Height;
		}

		#endregion

		#region Painting

		/// <inheritdoc/>
		protected override void PaintPortalContent(CharacterBuffer buffer, LayoutRect bounds,
			LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			var bgColor = BackgroundColor;
			var fgColor = ForegroundColor;

			_viewportWidth = bounds.Width;
			_viewportHeight = bounds.Height;

			// Fill background
			buffer.FillRect(bounds.Intersect(clipRect), ' ', fgColor, bgColor);

			// Get renderer for registering child bounds (needed for cursor position lookups)
			var parentWindow = ((IWindowControl)this).GetParentWindow();
			var renderer = parentWindow?.Renderer;

			List<IWindowControl> childrenSnapshot;
			lock (_childrenLock)
			{
				childrenSnapshot = new List<IWindowControl>(_children);
			}

			// Known from here on, for a child that asks while it is painted how much of it can be seen
			var painted = new List<LayoutNode>();
			_paintedChildren = painted;
			_paintedBounds = bounds;

			// A child that fills gets the rows the others leave
			var nodes = new List<(IWindowControl Child, LayoutNode Node)>();
			int taken = 0, fillCount = 0;
			foreach (var child in childrenSnapshot)
			{
				if (!child.Visible) continue;

				var node = LayoutNodeFactory.CreateSubtree(child);
				node.IsVisible = true;
				nodes.Add((child, node));
				if (child.VerticalAlignment == Layout.VerticalAlignment.Fill)
					fillCount++;
				else
					taken += node.Measure(new LayoutConstraints(1, _viewportWidth, 1, int.MaxValue)).Height;
			}
			var fill = new FillShare(_viewportHeight - taken, fillCount);

			int currentY = 0;
			foreach (var (child, childNode) in nodes)
			{
				int childHeight = childNode.DesiredSize.Height;
				if (child.VerticalAlignment == Layout.VerticalAlignment.Fill)
				{
					// All of its rows, also when it has less to show: what comes below stays where it is
					childHeight = Math.Max(1, fill.Next());
					childNode.Measure(new LayoutConstraints(1, _viewportWidth, 1, childHeight));
				}

				// Only render if in viewport
				if (currentY + childHeight > 0 && currentY < _viewportHeight)
				{
					var childBounds = new LayoutRect(
						bounds.X,
						bounds.Y + currentY,
						_viewportWidth,
						childHeight);

					childNode.Arrange(childBounds);
					painted.Add(childNode);

					// Register child bounds for cursor position lookups
					renderer?.UpdateChildBounds(child, childBounds);

					var childClipRect = clipRect.Intersect(bounds);
					childNode.Paint(buffer, childClipRect, fgColor, bgColor);
				}

				currentY += childHeight;
			}
		}

		/// <inheritdoc/>
		public new LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			var bounds = GetPortalBounds();
			return new LayoutSize(bounds.Width, bounds.Height);
		}

		#endregion
	}
}
