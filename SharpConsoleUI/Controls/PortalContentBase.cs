// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using Size = System.Drawing.Size;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Abstract base class for portal content controls (overlay panels used by dropdowns, menus, etc.).
	/// Provides default implementations of <see cref="IWindowControl"/>, <see cref="IDOMPaintable"/>,
	/// <see cref="IMouseAwareControl"/>, and <see cref="IHasPortalBounds"/> to eliminate boilerplate.
	/// </summary>
	public abstract class PortalContentBase : IWindowControl, IContainer, IDOMPaintable, IMouseAwareControl, IHasPortalBounds, INotifyPropertyChanged
	{
		private static readonly ConditionalWeakTable<IFocusableControl, PortalContentBase> _portalFocusRegistry = new();
		private IFocusableControl? _portalFocusedControl;

		private int _actualX;
		private int _actualY;
		private int _actualWidth;
		private int _actualHeight;

		// The border-shrunk content rect from the last PaintDOM, used for hosted-child mouse hit-testing.
		private LayoutRect _contentRect;

		/// <summary>
		/// Gets or sets the control that is focused within this portal's scope,
		/// independently of the window's FocusManager.
		/// </summary>
		public IFocusableControl? PortalFocusedControl
		{
			get => _portalFocusedControl;
			set
			{
				if (ReferenceEquals(_portalFocusedControl, value)) return;
				var old = _portalFocusedControl;
				if (old != null) _portalFocusRegistry.Remove(old);
				_portalFocusedControl = value;
				if (value != null)
				{
					_portalFocusRegistry.Remove(value);
					_portalFocusRegistry.Add(value, this);
				}
				(old as IWindowControl)?.Container?.Invalidate(Invalidation.Relayout);
				(value as IWindowControl)?.Container?.Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Attempts to find the portal that owns the specified control's portal focus.
		/// Used by controls to determine if they have portal-scoped focus.
		/// </summary>
		internal static bool TryGetPortalOwner(IFocusableControl control, out PortalContentBase? portal)
		{
			return _portalFocusRegistry.TryGetValue(control, out portal);
		}

		/// <summary>
		/// When set, PaintDOM draws a border using these characters and shrinks the
		/// inner bounds by 1 on each side before calling <see cref="PaintPortalContent"/>.
		/// Mouse coordinates are automatically adjusted by (-1,-1) for the border offset.
		/// </summary>
		public BoxChars? BorderStyle
		{
			get => _borderStyle;
			set
			{
				if (Nullable.Equals(_borderStyle, value)) return;
				_borderStyle = value;
				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}

		private BoxChars? _borderStyle;

		/// <summary>Foreground color for the border characters. Falls back to the default foreground.</summary>
		public Color? BorderColor { get; set; }

		/// <summary>Background color for the border and fill area. Falls back to the default background.</summary>
		public Color? BorderBackgroundColor { get; set; }

		private bool _showCloseButton;

		/// <summary>
		/// Gets or sets whether the border has a button at the right to close the portal with the mouse, drawn as in a
		/// window with compact title buttons. The default is false. It needs a <see cref="BorderStyle"/>.
		/// </summary>
		/// <remarks>
		/// A click on it raises <see cref="DismissRequested"/>, which closes a portal opened with <c>OpenPortal</c>. One made
		/// with <c>CreatePortal</c> is closed by the application, when it gets that event.
		/// </remarks>
		public bool ShowCloseButton
		{
			get => _showCloseButton;
			set
			{
				if (_showCloseButton == value) return;
				_showCloseButton = value;
				OnPropertyChanged();
				Invalidate(Invalidation.Repaint);
			}
		}

		private enum FrameRegion { Content, CloseButton }

		private MouseGestureCapture<FrameRegion> _frameGesture = new();

		/// <summary>Where the button begins in a portal of a width: next to the corner. Null when there is none.</summary>
		private int? CloseButtonStart(int width) =>
			_showCloseButton && BorderStyle.HasValue && width >= LayoutDefaults.TitleButtonWidth + 2
				? width - 1 - LayoutDefaults.TitleButtonWidth : null;

		private bool IsOnCloseButton(Point position) =>
			position.Y == 0 && CloseButtonStart(_actualWidth) is { } start
			&& position.X >= start && position.X < start + LayoutDefaults.TitleButtonWidth;

		/// <summary>Takes a press that began on the close button, and closes when it is let go there too.</summary>
		private bool ProcessCloseButton(MouseEventArgs args)
		{
			var route = _frameGesture.Route(args, press => IsOnCloseButton(press.Position) ? FrameRegion.CloseButton : FrameRegion.Content);
			if (route.Region != FrameRegion.CloseButton) return false;

			args.Handled = true;
			if (route.Phase == GesturePhase.Up && IsOnCloseButton(args.Position)) RaiseDismissRequested();
			return true;
		}

		private void PaintCloseButton(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color background, Color fallback)
		{
			if (CloseButtonStart(bounds.Width) is not { } start || bounds.Y < clipRect.Y || bounds.Y >= clipRect.Bottom) return;

			var color = PaletteColors.EnsureContrastRatio(Container?.GetConsoleWindowSystem?.Theme?.DangerColor ?? fallback, background);
			for (int i = 0; i < ControlDefaults.CloseButtonLabel.Length; i++)
			{
				int x = bounds.X + start + i;
				if (x >= clipRect.X && x < clipRect.Right)
					buffer.SetNarrowCell(x, bounds.Y, ControlDefaults.CloseButtonLabel[i], color, background);
			}
		}

		/// <summary>
		/// Whether it takes the theme's menu colors where it has none: on the desktop, where no window is behind it.
		/// </summary>
		internal bool HasOwnSurface { get; set; }

		private protected Color? SurfaceColor => HasOwnSurface
			? ColorResolver.ResolveStartMenuBackground(null, Container?.GetConsoleWindowSystem?.Theme) : null;

		/// <summary>Which keys the portal takes while it is open. The default is <see cref="PortalKeyMode.None"/>.</summary>
		public PortalKeyMode KeyMode { get; set; }

		/// <summary>
		/// Handles a key the portal was given because of its <see cref="KeyMode"/>. The default passes it to the
		/// control inside that has the portal's focus.
		/// </summary>
		/// <param name="key">The key that was pressed.</param>
		/// <returns>True when the key was used. Escape closes the portal when it was not.</returns>
		protected internal virtual bool ProcessPortalKey(ConsoleKeyInfo key) =>
			(PortalFocusedControl as IInteractiveControl ?? Content as IInteractiveControl)?.ProcessKey(key) ?? false;

		/// <summary>Moves the portal, where its place can be set from outside.</summary>
		internal virtual void MoveTo(Rectangle bounds) => _frameGesture = new(); // a press before it opened again is over

		#region IHasPortalBounds

		/// <summary>
		/// Returns the absolute position and size for this portal overlay.
		/// Subclasses must implement this to provide their bounds.
		/// </summary>
		public abstract Rectangle GetPortalBounds();

		/// <inheritdoc/>
		public bool DismissOnOutsideClick { get; set; }

		/// <summary>
		/// Raised when the portal is about to be dismissed due to an outside click.
		/// Consumers can use this to perform cleanup before the portal is removed.
		/// </summary>
		public event EventHandler? DismissRequested;

		/// <summary>
		/// Raises the <see cref="DismissRequested"/> event.
		/// </summary>
		internal void RaiseDismissRequested() => DismissRequested?.Invoke(this, EventArgs.Empty);

		#endregion

		#region IMouseAwareControl Implementation

		/// <inheritdoc/>
		public virtual bool WantsMouseEvents => true;

		/// <inheritdoc/>
		public virtual bool CanFocusWithMouse => false;

#pragma warning disable CS0067 // Event never raised (interface requirement)
		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseDoubleClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseRightClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseEnter;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseLeave;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseMove;
#pragma warning restore CS0067

		/// <summary>
		/// Explicit interface implementation that adjusts mouse coordinates for the border
		/// offset before delegating to the public virtual <see cref="ProcessMouseEvent"/>.
		/// </summary>
		bool IMouseAwareControl.ProcessMouseEvent(MouseEventArgs args)
		{
			if (ProcessCloseButton(args)) return true;
			if (BorderStyle.HasValue)
			{
				var adjusted = args.WithPosition(
					new System.Drawing.Point(args.Position.X - 1, args.Position.Y - 1));
				return ProcessMouseEvent(adjusted);
			}
			return ProcessMouseEvent(args);
		}

		/// <summary>
		/// Processes a mouse event. When <see cref="BorderStyle"/> is set, coordinates
		/// are already adjusted for the border offset.
		/// </summary>
		public abstract bool ProcessMouseEvent(MouseEventArgs args);

		#endregion

		#region IWindowControl Implementation

		/// <inheritdoc/>
		public int? ContentWidth => GetPortalBounds().Width;

		/// <inheritdoc/>
		public int ActualX => _actualX;

		/// <inheritdoc/>
		public int ActualY => _actualY;

		/// <inheritdoc/>
		public int ActualWidth => _actualWidth;

		/// <inheritdoc/>
		public int ActualHeight => _actualHeight;

		/// <inheritdoc/>
		public HorizontalAlignment HorizontalAlignment { get; set; } = HorizontalAlignment.Left;

		/// <inheritdoc/>
		public VerticalAlignment VerticalAlignment { get; set; } = VerticalAlignment.Top;

		/// <inheritdoc/>
		/// <remarks>
		/// This is the <b>upstream</b> container — the window that hosts this portal (set by
		/// <c>CreatePortal</c>). It is distinct from this portal acting as the container for an
		/// optional hosted <see cref="Content"/> child (see the <c>IContainer</c> implementation):
		/// a hosted child's <c>Container</c> points at this portal, and this portal's
		/// <c>Container</c> points at the window, forming the <c>child → portal → window</c> chain.
		/// </remarks>
		public IContainer? Container { get; set; }

		private PointerShape? _pointerShape;

		/// <inheritdoc/>
		public event PropertyChangedEventHandler? PropertyChanged;

		/// <summary>Notifies observers that a popup property changed.</summary>
		/// <remarks>Call after storing a new value. Skip assignments that leave the property unchanged.</remarks>
		/// <param name="name">Omit in a setter or pass the original property name from a shared helper.</param>
		private protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

		/// <summary>Gets or sets the pointer for the popup surface. Null inherits from the owner.</summary>
		public PointerShape? PointerShape
		{
			get => _pointerShape;
			set
			{
				if (_pointerShape == value) return;
				_pointerShape = value;
				OnPropertyChanged();
			}
		}

		/// <inheritdoc/>
		public virtual PointerShape? GetPointerShape(Point position) => PointerShape;

		internal virtual IWindowControl? PointerOwner => null;

		/// <summary>
		/// The part of a popup that can have a tooltip of its own at a place in the popup, and the control that opened
		/// the popup and is asked for the text. Null for a popup without such parts.
		/// </summary>
		internal virtual (BaseControl Owner, Helpers.TooltipPart Part)? TooltipAt(System.Drawing.Point position) => null;

		private IWindowControl? _content;

		/// <summary>
		/// Optional hosted child control. When set, this portal renders the child through the normal control
		/// pipeline (the child's own <see cref="IDOMPaintable.MeasureDOM"/>/<see cref="IDOMPaintable.PaintDOM"/>),
		/// inside this portal's border, and forwards mouse events to it — so the child self-invalidates via its
		/// Container and the consumer never calls Invalidate. When null, the subclass paints manually via
		/// <see cref="PaintPortalContent"/> (the legacy path), so existing subclasses are unaffected.
		/// </summary>
		public IWindowControl? Content
		{
			get => _content;
			set
			{
				if (ReferenceEquals(_content, value)) return;
				if (_content != null) _content.Container = null;
				_content = value;
				if (_content != null) _content.Container = this; // child → this(IContainer) → window
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public Margin Margin { get; set; } = new Margin(0, 0, 0, 0);

		/// <inheritdoc/>
		public StickyPosition StickyPosition
		{
			get => Dock switch
			{
				Layout.Dock.Top => StickyPosition.Top,
				Layout.Dock.Bottom => StickyPosition.Bottom,
				_ => StickyPosition.None,
			};
			set => Dock = value switch
			{
				StickyPosition.Top => Layout.Dock.Top,
				StickyPosition.Bottom => Layout.Dock.Bottom,
				_ => Layout.Dock.None,
			};
		}

		/// <inheritdoc/>
		public Layout.Dock Dock { get; set; } = Layout.Dock.None;

		/// <inheritdoc/>
		public string? Name { get; set; }

		/// <inheritdoc/>
		public object? Tag { get; set; }

		/// <inheritdoc/>
		public bool Visible { get; set; } = true;

		/// <inheritdoc/>
		public int? Width { get; set; }

		/// <inheritdoc/>
		public int? Height { get; set; }

		/// <inheritdoc/>
		public Size GetLogicalContentSize()
		{
			var bounds = GetPortalBounds();
			return new Size(bounds.Width, bounds.Height);
		}

		/// <inheritdoc/>
		public void Invalidate(Invalidation work)
		{
			Container?.Invalidate(work, this);
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			PortalFocusedControl = null;
			DisposeChildren();
		}

		/// <summary>Disposes what the portal holds: like any container, it owns its children.</summary>
		private protected virtual void DisposeChildren()
		{
			var content = _content;
			Content = null;
			content?.Dispose();
		}

		#endregion

		#region IContainer (host for an optional Content child)

		// PortalContentBase already exposes `IContainer? Container` (the window). For IContainer we expose
		// background/foreground/system resolved from that window container, and Invalidate forwards up (already
		// implemented as Invalidate(Invalidation)). The IContainer.Invalidate(work, caller) overload forwards too.

		/// <inheritdoc/>
		public Color BackgroundColor
		{
			get => BorderBackgroundColor ?? Container?.BackgroundColor ?? Color.Black;
			set => BorderBackgroundColor = value;
		}

		/// <inheritdoc/>
		public Color ForegroundColor
		{
			get => BorderColor ?? Container?.ForegroundColor ?? Color.White;
			set => BorderColor = value;
		}

		/// <inheritdoc/>
		public ConsoleWindowSystem? GetConsoleWindowSystem => Container?.GetConsoleWindowSystem;

		/// <inheritdoc/>
		void IContainer.Invalidate(Invalidation work, IWindowControl? callerControl)
			=> Container?.Invalidate(work, callerControl ?? this);

		/// <inheritdoc/>
		/// <remarks>
		/// Returns the height of the INNER content area the hosted <see cref="Content"/> is painted into —
		/// i.e. the portal height minus the border rows — NOT the portal's full <see cref="ActualHeight"/>.
		/// The hosted child uses this for its scroll/ensure-visible math, so it must match the rect the child
		/// is actually painted into (<c>_contentRect</c>), or the child believes it has the border rows too and
		/// scrolls one row late.
		/// </remarks>
		public int? GetVisibleHeightForControl(IWindowControl control)
		{
			if (Content == null) return null;
			// After a paint, _contentRect is the exact inner area. Before the first paint, derive it from the
			// portal bounds minus the border (2 rows when bordered), matching PaintDOM's inner-rect math.
			if (_contentRect.Height > 0) return _contentRect.Height;
			int borderRows = BorderStyle.HasValue ? 2 : 0;
			return Math.Max(0, GetPortalBounds().Height - borderRows);
		}

		#endregion

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			var bounds = GetPortalBounds();
			return new LayoutSize(bounds.Width, bounds.Height);
		}

		/// <inheritdoc/>
		public void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect,
			Color defaultFg, Color defaultBg)
		{
			_actualX = bounds.X;
			_actualY = bounds.Y;
			_actualWidth = bounds.Width;
			_actualHeight = bounds.Height;

			LayoutRect contentRect;
			LayoutRect contentClip;
			if (BorderStyle is { } border)
			{
				var borderBg = BorderBackgroundColor ?? SurfaceColor ?? defaultBg;
				var borderFg = BorderColor ?? (HasOwnSurface ? Container?.GetConsoleWindowSystem?.Theme?.ActiveBorderForegroundColor : null) ?? defaultFg;
				buffer.DrawBox(bounds, border, borderFg, borderBg);
				PaintCloseButton(buffer, bounds, clipRect, borderBg, borderFg);
				contentRect = new LayoutRect(bounds.X + 1, bounds.Y + 1,
					Math.Max(0, bounds.Width - 2), Math.Max(0, bounds.Height - 2));
				contentClip = contentRect.Intersect(clipRect);
			}
			else
			{
				contentRect = bounds;
				contentClip = clipRect;
			}

			// Record the content rect for hosted-child mouse hit-testing.
			_contentRect = contentRect;

			if (Content is IDOMPaintable paintable)
			{
				// Host the child: measure it to the content rect and paint via its own pipeline.
				var constraints = LayoutConstraints.Tight(contentRect.Width, contentRect.Height);
				paintable.MeasureDOM(constraints);
				paintable.PaintDOM(buffer, contentRect, contentClip,
					BorderColor ?? defaultFg, BorderBackgroundColor ?? defaultBg);
				DisabledLook.Apply(Content, buffer, contentRect, contentClip);
			}
			else
			{
				PaintPortalContent(buffer, contentRect, contentClip, defaultFg, defaultBg);
			}
		}

		/// <summary>
		/// Default mouse handling for a hosted <see cref="Content"/> child: forwards the (already border-adjusted)
		/// event to the child. Subclasses that host a child should return this from their ProcessMouseEvent
		/// override (and may inspect the result to fire higher-level events such as item-accepted).
		/// </summary>
		protected bool ProcessHostedMouseEvent(MouseEventArgs args)
		{
			if (Content is IMouseAwareControl mouse)
				return mouse.ProcessMouseEvent(args);
			return false;
		}

		/// <summary>
		/// Paints the portal content. Called by <see cref="PaintDOM"/> after setting actual bounds.
		/// </summary>
		protected abstract void PaintPortalContent(CharacterBuffer buffer, LayoutRect bounds,
			LayoutRect clipRect, Color defaultFg, Color defaultBg);

		#endregion

		#region Desktop-portal cursor (internal seam — NOT a window-visible cursor provider)

		// IMPORTANT: PortalContentBase deliberately does NOT implement ILogicalCursorProvider /
		// ICursorShapeProvider. A DESKTOP portal paints into its own off-window buffer and is not a
		// participant in the window's layout tree, so its caret is surfaced ONLY through the dedicated
		// desktop-portal seam below (ConsoleWindowSystem.TryUpdateCursorFromActivePortal), which the
		// main loop calls for the active DesktopPortal.
		//
		// A WINDOW-RENDERER portal (Window.UseDesktopPortals == false, the default) is the opposite:
		// its content IS a real window-tree node, so its focused child's caret already flows correctly
		// through the WINDOW cursor path (ControlBounds.TranslateLogicalCursorToContent). If this class
		// implemented ILogicalCursorProvider, that window path's FindSelfPaintingCursorHost would treat
		// the container as the cursor authority and double-count the child's window-absolute bounds —
		// the regression these internal-only members exist to avoid. Keep this OFF the public interface
		// surface so the window path is never poisoned.

		/// <summary>
		/// Returns the portal-focused child's caret in this portal's BUFFER coordinate space (the space
		/// a <see cref="Core.DesktopPortal"/> paints into and registers child bounds in), or <c>null</c>
		/// when there is no focused child or it reports no caret. The desktop seam adds the portal's
		/// <see cref="Core.DesktopPortal.BufferOrigin"/> to land it on screen. Only meaningful for a
		/// desktop portal; a window-renderer portal never routes its caret through here.
		/// </summary>
		internal Point? GetPortalBufferCursor()
		{
			if (PortalFocusedControl is not ILogicalCursorProvider provider)
				return null;

			var childCursor = provider.GetLogicalCursorPosition();
			if (childCursor == null)
				return null;

			// Offset the child's local caret by the child's top-left within the portal buffer. For a
			// desktop portal the child's registered node bounds are already in buffer space (the portal
			// container registers them from its buffer-space paint rect); fall back to the portal's own
			// painted content rect origin before the child node is registered.
			var origin = GetFocusedChildBufferOrigin();
			return new Point(childCursor.Value.X + origin.X, childCursor.Value.Y + origin.Y);
		}

		/// <summary>The preferred caret shape of the portal's focused child, for the desktop seam.</summary>
		internal CursorShape? PortalCursorShape =>
			(PortalFocusedControl as ICursorShapeProvider)?.PreferredCursorShape;

		/// <summary>
		/// The focused child's top-left within this portal's BUFFER coordinate space. For a desktop
		/// portal the child's registered node bounds are buffer-space, so they are used directly; before
		/// the child is registered, the portal's painted content rect (<c>_contentRect</c>, also
		/// buffer-space) is the fallback origin.
		/// </summary>
		private Point GetFocusedChildBufferOrigin()
		{
			if (PortalFocusedControl is IWindowControl childControl)
			{
				var renderer = ((IWindowControl)this).GetParentWindow()?.Renderer;
				var node = renderer?.GetLayoutNode(childControl);
				if (node != null && !node.AbsoluteBounds.IsEmpty)
					return new Point(node.AbsoluteBounds.X, node.AbsoluteBounds.Y);
			}
			return new Point(_contentRect.X, _contentRect.Y);
		}

		System.Drawing.Size IWindowControl.GetLogicalContentSize()
		{
			throw new NotImplementedException();
		}

		#endregion
	}
}
