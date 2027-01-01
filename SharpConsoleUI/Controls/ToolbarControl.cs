// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.IO;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;
namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A horizontal toolbar control that contains buttons, separators, and other controls.
	/// Supports Tab navigation between focusable items and Enter key activation of buttons.
	/// </summary>
	public class ToolbarControl : BaseControl, IContainer, IBackgroundFiller, IInteractiveControl, IFocusableControl, IMouseAwareControl, IContainerControl, ILogicalCursorProvider, ICursorShapeProvider, IFocusScope, IColorRoleableControl, IDisposesChildrenOnRemove
	{

		#region ColorRole

		private ColorRole _role = ColorRole.Default;
		private ThemeMode? _colorRoleMode;
		private bool _outline;

		/// <inheritdoc/>
		public ColorRole ColorRole
		{
			get => _role;
			set => SetAppearance(ref _role, value);
		}

		/// <inheritdoc/>
		public ThemeMode? ColorRoleMode
		{
			get => _colorRoleMode;
			set => SetAppearance(ref _colorRoleMode, value);
		}

		/// <inheritdoc/>
		public bool Outline
		{
			get => _outline;
			set => SetProperty(ref _outline, value);
		}

		#endregion

		private Color? _backgroundColorValue;
		private IInteractiveControl? _focusedItem;
		private readonly HoverPath _hover = new();
		private Color? _foregroundColorValue;
		private int? _height = null;
		private bool _isEnabled = true;
		private readonly List<IWindowControl> _items = new();
		private readonly object _toolbarLock = new();
		private int _itemSpacing = 0;
		private bool _wrap;
		private bool _showAboveLine;
		private bool _showBelowLine;
		private Color? _aboveLineColor;
		private Color? _belowLineColor;
		private Padding _contentPadding = new Padding(0, 0, 0, 0);

		/// <summary>
		/// Initializes a new instance of the <see cref="ToolbarControl"/> class.
		/// </summary>
		public ToolbarControl()
		{
			HorizontalAlignment = HorizontalAlignment.Stretch;
		}

		/// <inheritdoc/>
		public override int? ContentWidth => Width ?? ComputeContentWidth();

		private int? ComputeContentWidth()
		{
			if (_items.Count == 0) return null;
			int total = 0;
			foreach (var item in _items)
			{
				if (item is ButtonControl btn)
					total += btn.ContentWidth ?? 0;
				else if (item is SeparatorControl)
					total += 1;
				else
					total += item.ContentWidth ?? item.Width ?? 0;
			}
			total += Math.Max(0, _items.Count - 1) * ItemSpacing;
			total += _contentPadding.Left + _contentPadding.Right;
			total += Margin.Left + Margin.Right;
			return total;
		}

		/// <summary>The strip is filled for a color of its own or a role, not for the color of the theme.</summary>
		bool IBackgroundFiller.FillsBackground => _backgroundColorValue != null
			|| ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, CurrentRoleState, mode: ColorRoleMode) != null;

		/// <summary>
		/// Gets or sets the background color of the toolbar.
		/// When null is set, inherits from the theme or container.
		/// </summary>
		public Color BackgroundColor
		{
			// Explicit override → semantic ColorRole fill (the toolbar surface) → theme/container. For
			// ColorRole=Default the role helper returns null, keeping the no-role path byte-identical.
			get => _backgroundColorValue
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, CurrentRoleState, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.ToolbarBackgroundColor
				?? Container?.BackgroundColor
				?? Color.Black;
			set => SetAppearance(ref _backgroundColorValue, (Color?)value);
		}

		/// <inheritdoc/>
		public bool CanFocusWithMouse => IsEnabled;

		/// <inheritdoc/>
		public bool CanReceiveFocus => _isEnabled && GetFocusableItems().Any();

		/// <inheritdoc/>
		public override IContainer? Container
		{
			get => base.Container;
			set
			{
				base.Container = value;
				OnPropertyChanged();
				// Propagate container to all items - toolbar is now the container
				List<IWindowControl> snapshot;
				lock (_toolbarLock) { snapshot = _items.ToList(); }
				foreach (var item in snapshot)
				{
					item.Container = this;
				}
				base.Container?.Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public ConsoleWindowSystem? GetConsoleWindowSystem => Container?.GetConsoleWindowSystem;

		/// <summary>
		/// Gets or sets the foreground color of the toolbar.
		/// When null is set, inherits from the theme or container.
		/// </summary>
		public Color ForegroundColor
		{
			// Explicit override → readable text on the role fill → theme/container. For ColorRole=Default the
			// role helper returns null, keeping the no-role path byte-identical.
			get => _foregroundColorValue
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, CurrentRoleState, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.ToolbarForegroundColor
				?? Container?.ForegroundColor
				?? Color.White;
			set => SetAppearance(ref _foregroundColorValue, (Color?)value);
		}

		/// <inheritdoc/>
		public bool HasFocus
		{
			get => ComputeIsInFocusPath();
		}

		/// <summary>
		/// Gets or sets the height of the toolbar.
		/// When null (default), row height is auto-computed from the tallest item per row.
		/// When set explicitly, all rows use the fixed height and items may be clipped.
		/// </summary>
		public override int? Height
		{
			get => _height;
			set => SetProperty(ref _height, value);
		}

		/// <inheritdoc/>
		public bool IsEnabled
		{
			get => _isEnabled;
			set
			{
				if (!SetAppearance(ref _isEnabled, value) || value) return;
				// A disabled toolbar gets no mouse events, so it would never hear that the mouse left.
				var nowhere = new Point(-1, -1);
				_hover.Leave(new MouseEventArgs([MouseFlags.MouseLeave], nowhere, nowhere, nowhere));
			}
		}

		/// <summary>
		/// Gets the items in the toolbar.
		/// </summary>
		public IReadOnlyList<IWindowControl> Items
		{
			get { lock (_toolbarLock) { return _items.ToList().AsReadOnly(); } }
		}

		/// <summary>
		/// Gets the children of this container for Tab navigation traversal.
		/// Required by IContainerControl interface.
		/// </summary>
		public IReadOnlyList<IWindowControl> GetChildren()
		{
			lock (_toolbarLock) { return _items.ToList().AsReadOnly(); }
		}

		/// <summary>
		/// Gets or sets the spacing between items. Defaults to 0.
		/// </summary>
		public int ItemSpacing
		{
			get => _itemSpacing;
			set => SetProperty(ref _itemSpacing, value, v => Math.Max(0, v));
		}

		/// <inheritdoc/>
		public bool WantsMouseEvents => IsEnabled;

		/// <summary>
		/// Gets or sets whether toolbar items wrap to the next row when they exceed the available width.
		/// When false (default), items are laid out in a single row and may be clipped.
		/// When true, items that don't fit on the current row flow to the next row.
		/// </summary>
		public bool Wrap
		{
			get => _wrap;
			set => SetProperty(ref _wrap, value);
		}

		/// <summary>
		/// When true, renders a horizontal line above the toolbar content. Default false.
		/// </summary>
		public bool ShowAboveLine
		{
			get => _showAboveLine;
			set => SetProperty(ref _showAboveLine, value);
		}

		/// <summary>
		/// When true, renders a horizontal line below the toolbar content. Default false.
		/// </summary>
		public bool ShowBelowLine
		{
			get => _showBelowLine;
			set => SetProperty(ref _showBelowLine, value);
		}

		/// <summary>
		/// Color of the above line. Null uses the foreground color.
		/// </summary>
		public Color? AboveLineColor
		{
			get => _aboveLineColor;
			set => SetAppearance(ref _aboveLineColor, value);
		}

		/// <summary>
		/// Color of the below line. Null uses the foreground color.
		/// </summary>
		public Color? BelowLineColor
		{
			get => _belowLineColor;
			set => SetAppearance(ref _belowLineColor, value);
		}

		/// <summary>
		/// Computes the current role state from the toolbar's enabled/focus state so role colours
		/// reflect the same visual state the renderer paints.
		/// </summary>
		private ColorRoleState CurrentRoleState =>
			!_isEnabled ? ColorRoleState.Disabled : (HasFocus ? ColorRoleState.Focused : ColorRoleState.Normal);

		/// <summary>
		/// Inner padding between toolbar edge and items.
		/// </summary>
		public Padding ContentPadding
		{
			get => _contentPadding;
			set => SetProperty(ref _contentPadding, value);
		}

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseClick;

#pragma warning disable CS0067  // Event never raised (interface requirement)
		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseDoubleClick;

		/// <summary>
		/// Occurs when the control is right-clicked with the mouse.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseRightClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseEnter;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseLeave;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseMove;
#pragma warning restore CS0067

		/// <summary>
		/// Adds an item to the toolbar.
		/// </summary>
		/// <param name="item">The item to add.</param>
		public void AddItem(IWindowControl item)
		{
			lock (_toolbarLock) { _items.Add(item); }
			item.Container = this;
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Clears all items from the toolbar.
		/// </summary>
		public void Clear()
		{
			List<IWindowControl> snapshot;
			lock (_toolbarLock)
			{
				snapshot = _items.ToList();
				_items.Clear();
			}
			foreach (var item in snapshot)
			{
				this.ReleaseFocusFrom(item);
				item.Container = null;
				ControlRemoval.Release(item);
			}
			_focusedItem = null;
			_hover.Forget();
			SavedFocus = null;
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Creates a new <see cref="ToolbarBuilder"/> for fluent toolbar construction.
		/// </summary>
		/// <returns>A new toolbar builder.</returns>
		public static ToolbarBuilder Create() => new ToolbarBuilder();

		/// <summary>
		/// Gets or sets whether removing this container from its window or parent also disposes everything
		/// inside it, nested containers included. By default its children stay in it, alive.
		/// </summary>
		public bool DisposeChildrenOnRemove
		{
			get => _disposeChildrenOnRemove;
			set => SetOption(ref _disposeChildrenOnRemove, value);
		}

		private bool _disposeChildrenOnRemove;

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			if (ControlRemoval.KeepsChildren) return;

			List<IWindowControl> snapshot;
			lock (_toolbarLock)
			{
				snapshot = _items.ToList();
				_items.Clear();
			}
			foreach (var item in snapshot)
			{
				item.Dispose();
			}
		}

		/// <inheritdoc/>
		public override Size GetLogicalContentSize()
		{
			int totalWidth = 0;
			int maxHeight = _height ?? ControlDefaults.DefaultToolbarRowHeight;

			for (int i = 0; i < _items.Count; i++)
			{
				var item = _items[i];
				if (!item.Visible) continue;

				var size = item.GetLogicalContentSize();
				totalWidth += item.Width ?? size.Width;

				if (_height == null)
				{
					int itemH = item.Height ?? size.Height;
					if (itemH > maxHeight) maxHeight = itemH;
				}

				if (i < _items.Count - 1)
					totalWidth += _itemSpacing;
			}

			return new Size(totalWidth, maxHeight);
		}

		/// <summary>
		/// Inserts an item at the specified index.
		/// </summary>
		/// <param name="index">The index to insert at.</param>
		/// <param name="item">The item to insert.</param>
		public void InsertItem(int index, IWindowControl item)
		{
			lock (_toolbarLock) { _items.Insert(Math.Clamp(index, 0, _items.Count), item); }
			item.Container = this;
			Invalidate(Invalidation.Relayout);
		}

		/// <inheritdoc/>
		public void Invalidate(Invalidation work, IWindowControl? callerControl = null)
		{
			Container?.Invalidate(work, callerControl ?? this as IWindowControl);
		}

		/// <inheritdoc/>
		public int? GetVisibleHeightForControl(IWindowControl control)
		{
			if (_height.HasValue)
				return _height.Value;

			// Auto-height: find the row height for this control's row
			int contentWidth = ActualWidth - Margin.Left - Margin.Right
				- _contentPadding.Left - _contentPadding.Right;
			if (contentWidth <= 0)
				return ControlDefaults.DefaultToolbarRowHeight;

			var layout = ComputeRowLayout(contentWidth, _height, out _, out int[] rowHeights);

			foreach (var entry in layout)
			{
				if (entry.Item == control)
					return rowHeights[entry.Row];
			}

			return ControlDefaults.DefaultToolbarRowHeight;
		}

		/// <inheritdoc/>
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			if (!_isEnabled || !ComputeIsInFocusPath())
				return false;

			// Sync _focusedItem with FocusManager state.
			// When focus is set externally (e.g., Tab into toolbar via IFocusScope),
			// _focusedItem may be stale. Align it with the actual focused control.
			SyncFocusedItemFromFocusManager();

			// Let focused item handle the key first (Enter/Space for buttons,
			// arrows for PromptControl cursor movement, etc.)
			if (_focusedItem != null && !this.IsKeyBubbling() && _focusedItem.ProcessKey(key))
				return true;

			// Arrow keys: navigate between toolbar items
			if (key.Key == ConsoleKey.LeftArrow)
				return NavigateFocus(backward: true);
			if (key.Key == ConsoleKey.RightArrow)
				return NavigateFocus(backward: false);

			// Up/Down arrow navigation between rows (only when wrapping)
			if (_wrap && (key.Key == ConsoleKey.UpArrow || key.Key == ConsoleKey.DownArrow))
				return NavigateFocusVertical(key.Key == ConsoleKey.UpArrow);

			return false;
		}

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!IsEnabled || !WantsMouseEvents)
				return false;
			Helpers.MouseCrossing.Raise(this, args, MouseEnter, MouseLeave, MouseMove);

			// Handle right-click
			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				MouseRightClick?.Invoke(this, args);
				return true;
			}

			var (item, itemBounds) = args.HasFlag(MouseFlags.MouseLeave) ? (null, default) : GetItemAtPosition(args.Position);
			_hover.MoveTo(item == null ? [] : [new HoverPath.Step(item, new Point(itemBounds.X, itemBounds.Y))], args);
			if (args.HasAnyFlag(MouseFlags.MouseEnter, MouseFlags.MouseLeave))
				return item != null;

			if (item != null)
			{
				// Focus the item if it's focusable and clicked
				if (args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Clicked))
				{
					if (item is IInteractiveControl interactive)
					{
						if (_focusedItem != null && _focusedItem != interactive)
						{
							SetItemFocus(_focusedItem, false, FocusReason.Mouse);
						}
						_focusedItem = interactive;
						SetItemFocus(interactive, true, FocusReason.Mouse);
					}
				}

				// Delegate mouse event to the item
				if (item is IMouseAwareControl mouseAware && mouseAware.WantsMouseEvents)
				{
					// Translate position relative to item
					var relativePos = new Point(
						args.Position.X - itemBounds.X,
						args.Position.Y - itemBounds.Y
					);
					var itemArgs = args.WithPosition(relativePos);
					return mouseAware.ProcessMouseEvent(itemArgs);
				}

				if (args.HasAnyFlag(MouseFlags.Button1Clicked, MouseFlags.Button1Pressed))
				{
					MouseClick?.Invoke(this, args);
					return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Removes an item from the toolbar.
		/// </summary>
		/// <param name="item">The item to remove.</param>
		public void RemoveItem(IWindowControl item)
		{
			bool removed;
			lock (_toolbarLock) { removed = _items.Remove(item); }
			if (removed)
			{
				this.ReleaseFocusFrom(item);
				item.Container = null;
				_hover.Forget(item);
				if (_focusedItem == item as IInteractiveControl)
				{
					_focusedItem = null;
				}
				ControlRemoval.Release(item);
				Invalidate(Invalidation.Relayout);
			}
		}

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int availableContentWidth = constraints.MaxWidth - Margin.Left - Margin.Right
				- _contentPadding.Left - _contentPadding.Right;

			var layout = ComputeRowLayout(availableContentWidth, _height, out _, out int[] rowHeights);

			// Total width is the widest row extent plus margins and content padding
			int maxRowRight = 0;
			foreach (var item in layout)
			{
				int right = item.X + item.Width;
				if (right > maxRowRight) maxRowRight = right;
			}
			int totalWidth = maxRowRight + Margin.Left + Margin.Right
				+ _contentPadding.Left + _contentPadding.Right;

			int aboveLineHeight = _showAboveLine ? 1 : 0;
			int belowLineHeight = _showBelowLine ? 1 : 0;
			int totalHeight = rowHeights.Sum()
				+ aboveLineHeight + belowLineHeight
				+ _contentPadding.Top + _contentPadding.Bottom
				+ Margin.Top + Margin.Bottom;

			return new LayoutSize(
				Math.Clamp(totalWidth, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(totalHeight, constraints.MinHeight, constraints.MaxHeight)
			);
		}

		private Color? _disabledForegroundColor;
		private Color? _disabledBackgroundColor;

		/// <summary>
		/// Gets or sets the color of everything written in the toolbar while the control is disabled. Null, the default,
		/// takes the color of the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledForegroundColor
		{
			get => _disabledForegroundColor;
			set => SetAppearance(ref _disabledForegroundColor, value);
		}

		/// <summary>
		/// Gets or sets the background of the toolbar while the control is disabled. Null, the default, takes the color of
		/// the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledBackgroundColor
		{
			get => _disabledBackgroundColor;
			set => SetAppearance(ref _disabledBackgroundColor, value);
		}

		/// <inheritdoc/>
		/// <remarks>A color role has its own disabled colors.</remarks>
		internal override LayoutRect? DisabledArea(LayoutRect bounds) => ColorRole == ColorRole.Default || DisabledColors != default ? Inside(bounds) : null;

		/// <inheritdoc/>
		internal override (Color? Foreground, Color? Background) DisabledColors
		{
			get
			{
				var theme = Container?.GetConsoleWindowSystem?.Theme;
				return ColorResolver.ResolveChosen((_disabledForegroundColor, _disabledBackgroundColor), ColorRole,
					(theme?.ToolbarDisabledForegroundColor, theme?.ToolbarDisabledBackgroundColor));
			}
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);

			// Resolve colors with fallback chain
			var theme = Container?.GetConsoleWindowSystem?.Theme;
			ColorRoleState roleState = CurrentRoleState;

			// ColorRole-derived toolbar fill (null when ColorRole=Default); used both for the colour and to decide
			// whether the strip background is actually painted (mirrors the explicit-bg behaviour).
			Color? roleBg = ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, roleState, mode: ColorRoleMode);

			Color bgColor = _backgroundColorValue
				?? roleBg
				?? theme?.ToolbarBackgroundColor
				?? ColorResolver.InheritedBackground(Container)
				?? defaultBg;

			Color fgColor = _foregroundColorValue
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, roleState, mode: ColorRoleMode)
				?? theme?.ToolbarForegroundColor
				?? Container?.ForegroundColor
				?? defaultFg;

			// Compute content area with padding and line offsets
			int aboveLineHeight = _showAboveLine ? 1 : 0;
			int belowLineHeight = _showBelowLine ? 1 : 0;
			int outerX = bounds.X + Margin.Left;
			int outerWidth = bounds.Width - Margin.Left - Margin.Right;
			int outerY = bounds.Y + Margin.Top;
			int outerHeight = bounds.Height - Margin.Top - Margin.Bottom;

			int itemsX = outerX + _contentPadding.Left;
			int itemsY = outerY + aboveLineHeight + _contentPadding.Top;
			int itemsWidth = outerWidth - _contentPadding.Left - _contentPadding.Right;

			// Fill margins with container background
			Color containerBg = Container?.BackgroundColor ?? defaultBg;
			var effectiveBg = Color.Transparent;
			// Paint the strip fill when an explicit bg or a role fill is present; otherwise stay transparent.
			var innerEffectiveBg = (_backgroundColorValue == null && roleBg == null) ? Color.Transparent : bgColor;

			// Top margin
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, outerY, fgColor, effectiveBg);

			// Fill entire outer content area with toolbar background (includes lines and padding)
			for (int y = outerY; y < outerY + outerHeight && y < bounds.Bottom; y++)
			{
				if (y >= clipRect.Y && y < clipRect.Bottom)
				{
					if (Margin.Left > 0)
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, y, Margin.Left, 1), fgColor, effectiveBg);

					buffer.FillRect(new LayoutRect(outerX, y, outerWidth, 1), ' ', fgColor, innerEffectiveBg);

					if (Margin.Right > 0)
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.Right - Margin.Right, y, Margin.Right, 1), fgColor, effectiveBg);
				}
			}

			// Render above line
			if (_showAboveLine)
			{
				int lineY = outerY;
				if (lineY >= clipRect.Y && lineY < clipRect.Bottom)
				{
					Color lineColor = _aboveLineColor ?? fgColor;
					ControlRenderingHelpers.FillLineCharacter(buffer, new LayoutRect(outerX, lineY, outerWidth, 1),
						clipRect, ControlDefaults.ToolbarLineCharacter, lineColor, innerEffectiveBg);
				}
			}

			// Render below line
			if (_showBelowLine)
			{
				int lineY = outerY + outerHeight - belowLineHeight;
				if (lineY >= clipRect.Y && lineY < clipRect.Bottom)
				{
					Color lineColor = _belowLineColor ?? fgColor;
					ControlRenderingHelpers.FillLineCharacter(buffer, new LayoutRect(outerX, lineY, outerWidth, 1),
						clipRect, ControlDefaults.ToolbarLineCharacter, lineColor, innerEffectiveBg);
				}
			}

			// Bottom margin
			for (int y = outerY + outerHeight; y < bounds.Bottom; y++)
			{
				if (y >= clipRect.Y && y < clipRect.Bottom)
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, y, bounds.Width, 1), fgColor, effectiveBg);
			}

			// Paint items using shared layout computation
			var layoutEntries = ComputeRowLayout(itemsWidth, _height, out _, out _);

			foreach (var entry in layoutEntries)
			{
				if (entry.Item is IDOMPaintable paintable)
				{
					var itemBounds = new LayoutRect(itemsX + entry.X, itemsY + entry.Y, entry.Width, entry.Height);
					var itemClip = itemBounds.Intersect(clipRect);

					if (itemClip.Width > 0 && itemClip.Height > 0)
					{
						paintable.PaintDOM(buffer, itemBounds, itemClip, fgColor, bgColor);
						DisabledLook.Apply(entry.Item, buffer, itemBounds, itemClip);
					}
				}
			}
		}

		#endregion


		#region ILogicalCursorProvider / ICursorShapeProvider

		/// <inheritdoc/>
		public Point? GetLogicalCursorPosition()
		{
			if (_focusedItem is not ILogicalCursorProvider cursorProvider)
				return null;

			var childPosition = cursorProvider.GetLogicalCursorPosition();
			if (childPosition == null)
				return null;

			var (cx, cy, cw) = GetEffectiveContentArea();
			var layout = ComputeRowLayout(cw, _height, out _, out _);

			foreach (var entry in layout)
			{
				if (entry.Item == _focusedItem)
				{
					return new Point(
						cx + entry.X + childPosition.Value.X,
						cy + entry.Y + childPosition.Value.Y);
				}
			}

			return null;
		}

		/// <inheritdoc/>
		public void SetLogicalCursorPosition(Point position)
		{
			// Not applicable for toolbar - cursor is managed by child controls
		}

		/// <inheritdoc/>
		public CursorShape? PreferredCursorShape =>
			(_focusedItem as ICursorShapeProvider)?.PreferredCursorShape;

		#endregion

		#region IFocusScope Implementation

		/// <inheritdoc/>
		public IFocusableControl? SavedFocus { get; set; }

		/// <inheritdoc/>
		public IFocusableControl? GetInitialFocus(bool backward)
		{
			var focusable = GetScopeFocusableItems();
			var saved = SavedFocus;
			SavedFocus = null;
			if (saved != null && focusable.Contains(saved)) // it may have been removed, hidden or disabled since
				return saved;
			return backward ? focusable.LastOrDefault() : focusable.FirstOrDefault();
		}

		/// <inheritdoc/>
		/// <remarks>
		/// Always returns null — Tab always exits the toolbar immediately.
		/// Arrow key navigation within the toolbar is handled by <see cref="ProcessKey"/>.
		/// </remarks>
		public IFocusableControl? GetNextFocus(IFocusableControl current, bool backward)
		{
			return null;
		}

		private List<IFocusableControl> GetScopeFocusableItems()
		{
			List<IWindowControl> snapshot;
			lock (_toolbarLock) { snapshot = _items.ToList(); }
			var result = new List<IFocusableControl>();
			foreach (var item in snapshot)
			{
				if (!item.Visible) continue;
				if (item is IFocusableControl f && f.CanReceiveFocus)
					result.Add(f);
			}
			return result;
		}

		#endregion

		#region Private Methods

		/// <summary>
		/// Computes the effective content area accounting for margins, content padding, and separator lines.
		/// </summary>
		private (int contentX, int contentY, int contentWidth) GetEffectiveContentArea()
		{
			int aboveH = _showAboveLine ? 1 : 0;
			return (
				Margin.Left + _contentPadding.Left,
				Margin.Top + aboveH + _contentPadding.Top,
				ActualWidth - Margin.Left - Margin.Right - _contentPadding.Left - _contentPadding.Right
			);
		}

		/// <summary>
		/// Describes the position and size of a single item in the toolbar layout.
		/// </summary>
		private readonly struct ItemLayout
		{
			public readonly IWindowControl Item;
			public readonly int X;
			public readonly int Y;
			public readonly int Width;
			public readonly int Height;
			public readonly int Row;

			public ItemLayout(IWindowControl item, int x, int y, int width, int height, int row)
			{
				Item = item;
				X = x;
				Y = y;
				Width = width;
				Height = height;
				Row = row;
			}
		}

		/// <summary>
		/// Computes the layout of all visible items, handling wrapping and auto-height.
		/// This is the single source of truth for item positioning — used by
		/// MeasureDOM, PaintDOM, GetLogicalCursorPosition, and GetItemAtPosition.
		/// </summary>
		/// <param name="availableWidth">The available content width for laying out items.</param>
		/// <param name="fixedRowHeight">Fixed row height, or null for auto-height from tallest item per row.</param>
		/// <param name="rowCount">Output: the total number of rows.</param>
		/// <param name="rowHeights">Output: the height of each row.</param>
		/// <returns>List of item layouts with positions relative to content origin (0,0).</returns>
		private List<ItemLayout> ComputeRowLayout(int availableWidth, int? fixedRowHeight,
			out int rowCount, out int[] rowHeights)
		{
			List<IWindowControl> snapshot;
			lock (_toolbarLock) { snapshot = _items.ToList(); }

			// First pass: assign items to rows, measure sizes
			var entries = new List<(IWindowControl Item, int X, int Row, int Width, int MeasuredHeight)>();
			int currentX = 0;
			int currentRow = 0;

			for (int i = 0; i < snapshot.Count; i++)
			{
				var item = snapshot[i];
				if (!item.Visible) continue;

				int itemWidth;
				int itemMeasuredHeight;

				if (item is IDOMPaintable paintable)
				{
					// When auto-height, don't constrain MaxHeight so items can report their natural height
					int maxH = fixedRowHeight ?? int.MaxValue;
					var itemSize = paintable.MeasureDOM(new LayoutConstraints(0, availableWidth, 0, maxH));
					itemWidth = item.Width ?? itemSize.Width;
					itemMeasuredHeight = itemSize.Height;
				}
				else
				{
					var logicalSize = item.GetLogicalContentSize();
					itemWidth = item.Width ?? logicalSize.Width;
					itemMeasuredHeight = item.Height ?? logicalSize.Height;
				}

				// Wrap to next row if enabled and item doesn't fit
				if (_wrap && currentX > 0 && currentX + itemWidth > availableWidth)
				{
					currentRow++;
					currentX = 0;
				}

				entries.Add((item, currentX, currentRow, itemWidth, itemMeasuredHeight));
				currentX += itemWidth + _itemSpacing;
			}

			rowCount = currentRow + 1;

			// Compute per-row heights
			rowHeights = new int[rowCount];
			if (fixedRowHeight.HasValue)
			{
				Array.Fill(rowHeights, fixedRowHeight.Value);
			}
			else
			{
				Array.Fill(rowHeights, ControlDefaults.DefaultToolbarRowHeight);
				foreach (var entry in entries)
				{
					if (entry.MeasuredHeight > rowHeights[entry.Row])
						rowHeights[entry.Row] = entry.MeasuredHeight;
				}
			}

			// Compute cumulative Y offsets per row
			var rowYOffsets = new int[rowCount];
			for (int r = 1; r < rowCount; r++)
			{
				rowYOffsets[r] = rowYOffsets[r - 1] + rowHeights[r - 1];
			}

			// Second pass: compute final Y and Height using vertical alignment
			var result = new List<ItemLayout>(entries.Count);
			foreach (var entry in entries)
			{
				int rowY = rowYOffsets[entry.Row];
				int rowH = rowHeights[entry.Row];
				int measuredH = entry.MeasuredHeight;

				int itemY;
				int itemH;

				switch (entry.Item.VerticalAlignment)
				{
					case VerticalAlignment.Center:
						itemH = Math.Min(measuredH, rowH);
						itemY = rowY + (rowH - itemH) / 2;
						break;
					case VerticalAlignment.Bottom:
						itemH = Math.Min(measuredH, rowH);
						itemY = rowY + rowH - itemH;
						break;
					case VerticalAlignment.Fill:
						itemY = rowY;
						itemH = rowH;
						break;
					case VerticalAlignment.Top:
					default:
						itemY = rowY;
						itemH = Math.Min(measuredH, rowH);
						break;
				}

				result.Add(new ItemLayout(entry.Item, entry.X, itemY, entry.Width, itemH, entry.Row));
			}

			return result;
		}

		private IEnumerable<IInteractiveControl> GetFocusableItems()
		{
			List<IWindowControl> snapshot;
			lock (_toolbarLock) { snapshot = _items.ToList(); }
			foreach (var item in snapshot)
			{
				if (!item.Visible) continue;

				if (item is IFocusableControl focusable && focusable.CanReceiveFocus)
				{
					yield return item as IInteractiveControl ?? throw new InvalidCastException();
				}
				else if (item is IInteractiveControl interactive && interactive.IsEnabled)
				{
					yield return interactive;
				}
			}
		}

		internal override (IWindowControl Child, LayoutRect Bounds)? OwnChildAt(Point position) =>
			GetItemAtPosition(position) is (Item: { } item, var bounds) ? (item, bounds) : null;

		private (IWindowControl? Item, LayoutRect Bounds) GetItemAtPosition(Point position)
		{
			var (cx, cy, cw) = GetEffectiveContentArea();
			var layout = ComputeRowLayout(cw, _height, out _, out _);

			foreach (var entry in layout)
			{
				int itemX = cx + entry.X;
				int itemY = cy + entry.Y;

				if (position.X >= itemX && position.X < itemX + entry.Width &&
					position.Y >= itemY && position.Y < itemY + entry.Height)
				{
					return (entry.Item, new LayoutRect(itemX, itemY, entry.Width, entry.Height));
				}
			}

			return (null, default);
		}

		/// <summary>
		/// Moves focus to the next item, LEAVING THE ROW at either end.
		/// </summary>
		/// <remarks>
		/// EXITING IS THE POINT, not a limitation. A toolbar is a focus SCOPE: an arrow past the last
		/// item should leave it the way it leaves any other container, and the window's traversal
		/// takes over from there. `ToolbarFocusScopeTests` pins that in both directions.
		/// </remarks>
		private bool NavigateFocus(bool backward)
		{
			var focusableItems = GetFocusableItems().ToList();

			if (focusableItems.Count == 0)
				return false;

			int currentIndex = _focusedItem != null ? focusableItems.IndexOf(_focusedItem) : -1;

			int newIndex;

			if (backward)
			{
				if (currentIndex <= 0)
					return false; // Exit toolbar backward
				newIndex = currentIndex - 1;
			}
			else
			{
				if (currentIndex >= focusableItems.Count - 1)
					return false; // Exit toolbar forward
				newIndex = currentIndex + 1;
			}

			// Set new focus — SetItemFocus(newItem, true) handles the transition;
			// no need to explicitly clear the old item (avoids double-render
			// and transient null-focus state).
			_focusedItem = focusableItems[newIndex];
			SetItemFocus(_focusedItem, true);

			Invalidate(Invalidation.Repaint);
			return true;
		}

		private bool NavigateFocusVertical(bool up)
		{
			if (_focusedItem == null) return false;

			var (_, _, contentWidth) = GetEffectiveContentArea();
			if (contentWidth <= 0) return false;  // not yet laid out
			var layout = ComputeRowLayout(contentWidth, _height, out int rowCount, out _);

			if (rowCount <= 1) return false;

			// Find the current item's layout entry
			ItemLayout? currentEntry = null;
			foreach (var entry in layout)
			{
				if (entry.Item == _focusedItem)
				{
					currentEntry = entry;
					break;
				}
			}
			if (currentEntry == null) return false;

			int targetRow = currentEntry.Value.Row + (up ? -1 : 1);
			if (targetRow < 0 || targetRow >= rowCount) return false;

			// Find the closest focusable item on the target row by X overlap
			int currentMidX = currentEntry.Value.X + currentEntry.Value.Width / 2;
			IWindowControl? bestItem = null;
			int bestDistance = int.MaxValue;

			foreach (var entry in layout)
			{
				if (entry.Row != targetRow) continue;
				if (entry.Item is not IInteractiveControl interactive) continue;
				if (entry.Item is IFocusableControl fc && !fc.CanReceiveFocus) continue;
				if (!interactive.IsEnabled) continue;

				int itemMidX = entry.X + entry.Width / 2;
				int distance = Math.Abs(itemMidX - currentMidX);
				if (distance < bestDistance)
				{
					bestDistance = distance;
					bestItem = entry.Item;
				}
			}

			if (bestItem == null) return false;

			SetItemFocus(_focusedItem, false);
			_focusedItem = bestItem as IInteractiveControl;
			if (_focusedItem != null)
				SetItemFocus(_focusedItem, true);

			Invalidate(Invalidation.Repaint);
			return true;
		}

		/// <summary>
		/// Synchronizes _focusedItem with the FocusManager's actual focused control.
		/// Called at the start of ProcessKey to handle external focus changes
		/// (e.g., Tab entry via IFocusScope.GetInitialFocus).
		/// </summary>
		private void SyncFocusedItemFromFocusManager()
		{
			var window = this.GetParentWindow();
			if (window == null) return;

			var fmFocused = window.FocusManager.FocusedControl;
			if (fmFocused == null) return;

			// Check if the FocusManager's focused control is one of our items
			if (fmFocused is IInteractiveControl interactive)
			{
				List<IWindowControl> snapshot;
				lock (_toolbarLock) { snapshot = _items.ToList(); }
				foreach (var item in snapshot)
				{
					if (item == fmFocused)
					{
						_focusedItem = interactive;
						return;
					}
				}
			}
		}

		// reason defaults to Keyboard so keyboard navigation (Tab/arrow) keeps scroll-into-view; a mouse
		// click passes Mouse so it does NOT scroll — the clicked item is, by definition, already visible
		// (you cannot click what you cannot see), so a mouse-focus must never move the viewport (#66).
		private void SetItemFocus(IInteractiveControl item, bool focus, FocusReason reason = FocusReason.Keyboard)
		{
			if (item is IFocusableControl focusable)
			{
				var window = this.GetParentWindow();
				if (window != null)
				{
					if (focus)
						window.FocusManager.SetFocus(focusable, reason);
					else if (window.FocusManager.IsFocused(focusable))
						window.FocusManager.SetFocus(null, reason);
				}
				else
					(item as IWindowControl)?.Container?.Invalidate(Invalidation.Repaint);
			}
		}

		#endregion

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);
			base.DescribeState(w);

			w.Write("itemCount", _items.Count);
		}

	}
}
