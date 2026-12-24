// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A vertical splitter control that allows users to resize adjacent columns in a <see cref="HorizontalGridControl"/>.
	/// Supports keyboard-based resizing with arrow keys and provides visual feedback during focus and dragging.
	/// </summary>
	public class SplitterControl : BaseControl, IInteractiveControl, IFocusableControl, IMouseAwareControl, IColorRoleableControl
	{

		#region ColorRole

		private ColorRole _role = ColorRole.Default;
		private ThemeMode? _colorRoleMode;
		private bool _outline;

		/// <inheritdoc/>
		public ColorRole ColorRole
		{
			get => _role;
			set => SetProperty(ref _role, value);
		}

		/// <inheritdoc/>
		public ThemeMode? ColorRoleMode
		{
			get => _colorRoleMode;
			set => SetProperty(ref _colorRoleMode, value);
		}

		/// <inheritdoc/>
		public bool Outline
		{
			get => _outline;
			set => SetProperty(ref _outline, value);
		}

		#endregion

		private const int DEFAULT_WIDTH = 1;
		private const float MIN_COLUMN_PERCENTAGE = 0.1f; // Minimum 10% width for any column

		private Color? _backgroundColorValue;
		private Color _borderColor = Color.White;
		private Window? _subscribedWindow;
		private Color? _draggingBackgroundColorValue;
		private Color? _draggingForegroundColorValue;
		private Color? _focusedBackgroundColorValue;
		private Color? _focusedForegroundColorValue;
		private Color? _foregroundColorValue;
		private bool _isDragging;
		private bool _isEnabled = true;
		private bool _isMouseDragging = false;
		private int _lastMouseX = 0;

		// References to the columns on either side of this splitter
		private ColumnContainer? _leftColumn;

		private HorizontalGridControl? _parentGrid;
		private IColumnGridOwner? _ownerGrid;
		private ColumnContainer? _rightColumn;

		/// <summary>
		/// Gets the parent HorizontalGridControl that contains this splitter.
		/// Used by FocusCoordinator to build the focus path through the grid.
		/// </summary>
		internal HorizontalGridControl? ParentGrid => _parentGrid;

		/// <summary>
		/// Initializes a new instance of the <see cref="SplitterControl"/> class.
		/// </summary>
		public SplitterControl()
		{
			VerticalAlignment = VerticalAlignment.Fill;
			Width = DEFAULT_WIDTH;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SplitterControl"/> class with specified adjacent columns.
		/// </summary>
		/// <param name="leftColumn">The column to the left of the splitter.</param>
		/// <param name="rightColumn">The column to the right of the splitter.</param>
		public SplitterControl(ColumnContainer leftColumn, ColumnContainer rightColumn)
		{
			VerticalAlignment = VerticalAlignment.Fill;
			Width = DEFAULT_WIDTH;
			_leftColumn = leftColumn;
			_rightColumn = rightColumn;
		}

		/// <summary>
		/// Occurs when the splitter is moved and column widths are adjusted.
		/// </summary>
		public event EventHandler<SplitterMovedEventArgs>? SplitterMoved;

		/// <summary>Async counterpart of <see cref="SplitterMoved"/>.</summary>
		public event Core.AsyncEventHandler<SplitterMovedEventArgs>? SplitterMovedAsync;

		/// <inheritdoc/>
		public override int? ContentWidth => Width;

		/// <inheritdoc/>
		public override IContainer? Container
		{
			get => base.Container;
			set
			{
				base.Container = value;
				Invalidate(Invalidation.Relayout);
				var newWindow = this.GetParentWindow();
				if (!ReferenceEquals(newWindow, _subscribedWindow))
				{
					if (_subscribedWindow != null)
						_subscribedWindow.FocusManager.FocusChanged -= OnFocusChanged;
					_subscribedWindow = newWindow;
					if (_subscribedWindow != null)
						_subscribedWindow.FocusManager.FocusChanged += OnFocusChanged;
				}
			}
		}

		private void OnFocusChanged(object? sender, FocusChangedEventArgs e)
		{
			if (ReferenceEquals(e.Previous, this) && _isDragging)
			{
				_isDragging = false;
				_isMouseDragging = false;
			}
		}

		/// <summary>
		/// Gets or sets the background color of the splitter in normal state.
		/// </summary>
		public Color? BackgroundColor
		{
			get => _backgroundColorValue;
			set
			{
				_backgroundColorValue = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the border color of the splitter.
		/// </summary>
		public Color BorderColor
		{
			get => _borderColor;
			set
			{
				_borderColor = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the background color of the splitter when being dragged.
		/// </summary>
		public Color DraggingBackgroundColor
		{
			get => _draggingBackgroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ButtonFocusedBackgroundColor ?? Color.Yellow;
			set
			{
				_draggingBackgroundColorValue = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the foreground color of the splitter when being dragged.
		/// </summary>
		public Color DraggingForegroundColor
		{
			get => _draggingForegroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ButtonFocusedForegroundColor ?? Color.Black;
			set
			{
				_draggingForegroundColorValue = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the background color of the splitter when focused.
		/// </summary>
		public Color FocusedBackgroundColor
		{
			get => _focusedBackgroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ButtonFocusedBackgroundColor ?? Color.Blue;
			set
			{
				_focusedBackgroundColorValue = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the foreground color of the splitter when focused.
		/// </summary>
		public Color FocusedForegroundColor
		{
			get => _focusedForegroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ButtonFocusedForegroundColor ?? Color.White;
			set
			{
				_focusedForegroundColorValue = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the foreground color of the splitter in normal state.
		/// </summary>
		public Color ForegroundColor
		{
			// Resolution chain: explicit → role → grid's fg → grid's parent (Container) → theme
			get => _foregroundColorValue
				?? ColorResolver.ColorRoleForeground(ColorRole, Container, Outline, mode: ColorRoleMode)
				?? _parentGrid?.ForegroundColor
				?? _ownerGrid?.ForegroundColor
				?? Container?.ForegroundColor
				?? Container?.GetConsoleWindowSystem?.Theme?.WindowForegroundColor ?? Color.White;
			set
			{
				_foregroundColorValue = value;
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <inheritdoc/>
		public bool HasFocus
		{
			get => ComputeHasFocus();
		}

		/// <summary>
		/// Gets a value indicating whether the splitter is currently being dragged.
		/// </summary>
		public bool IsDragging => _isDragging;

		/// <summary>
		/// Gets a value indicating whether the splitter is currently being dragged by the mouse.
		/// </summary>
		public bool IsMouseDragging => _isMouseDragging;

		/// <inheritdoc/>
		public bool IsEnabled
		{
			get => _isEnabled;
			set => PropertySetterHelper.SetBoolProperty(ref _isEnabled, value, Container);
		}

		/// <inheritdoc/>
		public override int? Width
		{
			get => base.Width;
			set
			{
				var validatedValue = value.HasValue ? Math.Max(1, value.Value) : value;
				base.Width = validatedValue;
			}
		}

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			if (_subscribedWindow != null)
			{
				_subscribedWindow.FocusManager.FocusChanged -= OnFocusChanged;
				_subscribedWindow = null;
			}
		}

		/// <inheritdoc/>
		public override System.Drawing.Size GetLogicalContentSize()
		{
			return new System.Drawing.Size(Width ?? 1, 1);
		}

		/// <inheritdoc/>
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			if (!_isEnabled || !(ComputeHasFocus()))
				return false;

			bool handled = false;
			int delta = 0;

			// When focused, immediately respond to arrow keys (no Enter needed)
			switch (key.Key)
			{
				case ConsoleKey.LeftArrow:
					// Allow faster movement when holding Shift
					delta = key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? -5 : -1;
					handled = true;
					break;

				case ConsoleKey.RightArrow:
					// Allow faster movement when holding Shift
					delta = key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? 5 : 1;
					handled = true;
					break;
			}

			// If we have a movement delta and both columns are set
			if (delta != 0 && _leftColumn != null && _rightColumn != null)
			{

				// Set dragging state for visual feedback
				if (!_isDragging)
				{
					_isDragging = true;
					Invalidate(Invalidation.Repaint);  // Force redraw with dragging colors
				}

				MoveSplitter(delta);
			}
			else if (delta != 0)
			{
			}

			return handled;
		}

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int splitterWidth = Width ?? 1;
			int width = splitterWidth + Margin.Left + Margin.Right;
			// Report minimal height during measurement.
			// The splitter will be given full height during arrangement.
			// This prevents integer overflow when measured with unbounded height.
			int height = 1 + Margin.Top + Margin.Bottom;

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);

			Color bgColor, fgColor;

			// Always use double vertical line - color indicates focus/dragging state
			const char splitterChar = '║';

			if (_isDragging)
			{
				// Use dragging colors when in dragging mode
				bgColor = DraggingBackgroundColor;
				fgColor = DraggingForegroundColor;
			}
			else if (ComputeHasFocus())
			{
				// Use focused colors when focused
				bgColor = FocusedBackgroundColor;
				fgColor = FocusedForegroundColor;
			}
			else
			{
				// Use normal colors
				bgColor = ColorResolver.ResolveBackground(_backgroundColorValue, Container);
				fgColor = ForegroundColor;
			}

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;
			int splitterHeight = bounds.Height - Margin.Top - Margin.Bottom;

			// Fill margins with background color
			var effectiveBg = _backgroundColorValue == null ? Color.Transparent : ColorResolver.ResolveBackground(_backgroundColorValue, Container);

			// Fill top margin
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);

			// Paint the splitter lines
			for (int y = 0; y < splitterHeight; y++)
			{
				int paintY = startY + y;
				if (paintY >= clipRect.Y && paintY < clipRect.Bottom && paintY < bounds.Bottom)
				{
					// Fill left margin
					if (Margin.Left > 0)
					{
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, paintY, Margin.Left, 1), fgColor, effectiveBg);
					}

					// Paint splitter character
					if (startX >= clipRect.X && startX < clipRect.Right)
					{
						buffer.SetNarrowCell(startX, paintY, splitterChar, fgColor, bgColor);
					}

					// Fill right margin
					if (Margin.Right > 0)
					{
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(startX + 1, paintY, Margin.Right, 1), fgColor, effectiveBg);
					}
				}
			}

			// Fill bottom margin
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, startY + splitterHeight, fgColor, effectiveBg);
		}

		#endregion

		#region IMouseAwareControl Implementation

		/// <inheritdoc/>
		public bool WantsMouseEvents => IsEnabled;

		/// <inheritdoc/>
		public bool CanFocusWithMouse => true;

#pragma warning disable CS0067
		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseClick;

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

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!IsEnabled || args.Handled) return false;

			// Handle right-click
			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				MouseRightClick?.Invoke(this, args);
				return true;
			}

			// Ignore synthetic enter/leave events — they carry the original press/drag
			// flags and would incorrectly start or process a drag.
			if (args.HasAnyFlag(MouseFlags.MouseEnter, MouseFlags.MouseLeave))
				return false;

			// Use WindowPosition for delta computation because the splitter physically
			// moves as it resizes, making control-relative Position unreliable.
			int mouseX = args.WindowPosition.X;

			// Handle drag-in-progress
			if (_isMouseDragging && args.HasAnyFlag(MouseFlags.Button1Dragged, MouseFlags.Button1Pressed))
			{
				int deltaX = mouseX - _lastMouseX;
				if (deltaX != 0 && _leftColumn != null && _rightColumn != null)
				{
					// Past a limit the pointer goes on without the splitter, which waits for it to come back.
					_lastMouseX += MoveSplitter(deltaX);
				}
				args.Handled = true;
				return true;
			}

			// Handle drag end
			if (args.HasFlag(MouseFlags.Button1Released) && _isMouseDragging)
			{
				_isMouseDragging = false;
				_isDragging = false;
				Invalidate(Invalidation.Repaint);
				args.Handled = true;
				return true;
			}

			// Handle press to start drag
			if (args.HasFlag(MouseFlags.Button1Pressed) && !_isMouseDragging)
			{
				_isMouseDragging = true;
				_lastMouseX = mouseX;
				_isDragging = true;
				Invalidate(Invalidation.Repaint);
				args.Handled = true;
				return true;
			}

			return false;
		}

		#endregion

		/// <summary>
		/// Sets the columns that this splitter will resize
		/// </summary>
		/// <param name="leftColumn">Column to the left of the splitter</param>
		/// <param name="rightColumn">Column to the right of the splitter</param>
		/// <param name="parentGrid">The parent HorizontalGridControl that contains this splitter</param>
		public void SetColumns(ColumnContainer leftColumn, ColumnContainer rightColumn, HorizontalGridControl? parentGrid = null)
		{
			_leftColumn = leftColumn;
			_rightColumn = rightColumn;
			_parentGrid = parentGrid;
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Sets the columns that this splitter will resize, with an owner-agnostic grid strip.
		/// </summary>
		/// <param name="leftColumn">Column to the left of the splitter</param>
		/// <param name="rightColumn">Column to the right of the splitter</param>
		/// <param name="owner">The grid strip that owns this splitter (may be a non-HGC <see cref="IColumnGridOwner"/>).</param>
		public void SetColumns(ColumnContainer leftColumn, ColumnContainer rightColumn, IColumnGridOwner? owner)
		{
			_leftColumn = leftColumn;
			_rightColumn = rightColumn;
			_ownerGrid = owner;
			Invalidate(Invalidation.Relayout);
		}

		/// <inheritdoc/>
		public bool CanReceiveFocus => IsEnabled;


		/// <summary>
		/// The largest width one fixed column may take without pushing the layout off-screen:
		/// the grid, less every other column, the splitters between them, and a minimum slice
		/// for the column this splitter is not resizing.
		/// </summary>
		/// <param name="minWidth">The floor a single column may not go below.</param>
		/// <returns>The ceiling, or <see cref="int.MaxValue"/> when no width is known yet.</returns>
		private int ComputeMaxColumnWidth(int minWidth)
		{
			int gridWidth = _parentGrid?.ActualWidth ?? _ownerGrid?.ActualWidth ?? 0;

			// ActualWidth is only assigned during paint, so a drag before the first frame sees 0.
			// Fall back to the window rather than dropping the ceiling altogether.
			if (gridWidth <= 0)
				gridWidth = Container?.GetConsoleWindowSystem?.DesktopDimensions.Width ?? 0;

			if (gridWidth <= 0)
				return int.MaxValue;

			var columns = _parentGrid?.Columns ?? _ownerGrid?.Columns;
			if (columns == null)
				return Math.Max(minWidth, gridWidth - minWidth);

			// Space the OTHER columns hold. The pair this splitter straddles is excluded: one of
			// them is being resized, and the other is reserved for separately below.
			int otherColumns = 0;
			int visibleColumns = 0;

			foreach (ColumnContainer column in columns)
			{
				if (!column.Visible)
					continue;

				visibleColumns++;

				if (ReferenceEquals(column, _leftColumn) || ReferenceEquals(column, _rightColumn))
					continue;

				// A flex sibling holds no committed width; reserve its floor so it stays usable.
				otherColumns += column.Width ?? minWidth;
			}

			// One splitter sits between each adjacent pair of visible columns.
			int splitters = Math.Max(0, visibleColumns - 1);

			// What is left for the pair, minus a floor for whichever of the two is not resizing.
			int available = gridWidth - otherColumns - splitters - minWidth;
			return Math.Max(minWidth, available);
		}

		/// <summary>
		/// Moves the splitter by adjusting the widths of adjacent columns.
		/// </summary>
		/// <param name="delta">The amount to move the splitter (positive = right, negative = left).</param>
		private int MoveSplitter(int delta)
		{
			if (_leftColumn == null || _rightColumn == null || delta == 0)
				return 0;

			// A column with no explicit Width is a flex column: the grid gives it whatever the fixed
			// columns leave over. Writing a Width to one would pin it permanently, so a drag adjusts
			// only the fixed column(s) and lets flex absorb the remainder.
			bool leftIsFlex = _leftColumn.Width == null;
			bool rightIsFlex = _rightColumn.Width == null;

			int leftColumnWidth = _leftColumn.Width ?? (_leftColumn.ActualWidth > 0 ? _leftColumn.ActualWidth : (_leftColumn.GetContentWidth() ?? 10));
			int rightColumnWidth = _rightColumn.Width ?? (_rightColumn.ActualWidth > 0 ? _rightColumn.ActualWidth : (_rightColumn.GetContentWidth() ?? 10));

			int newLeftWidth = leftColumnWidth + delta;
			int newRightWidth = rightColumnWidth - delta;

			int totalAvailableWidth = leftColumnWidth + rightColumnWidth;
			int minWidth = Math.Max(5, (int)((leftIsFlex || rightIsFlex ? Math.Min(leftColumnWidth, rightColumnWidth) : totalAvailableWidth) * MIN_COLUMN_PERCENTAGE));
			int maxColumnWidth = ComputeMaxColumnWidth(minWidth);

			int appliedDelta;

			if (leftIsFlex && rightIsFlex)
			{
				newLeftWidth = Math.Clamp(newLeftWidth, minWidth, maxColumnWidth);
				if (newLeftWidth == leftColumnWidth) return 0;
				appliedDelta = newLeftWidth - leftColumnWidth;
				_leftColumn.Width = newLeftWidth;
			}
			else if (!leftIsFlex && !rightIsFlex)
			{
				int maxLeftWidth = totalAvailableWidth - minWidth;
				if (maxLeftWidth < minWidth) return 0;
				newLeftWidth = Math.Clamp(newLeftWidth, minWidth, maxLeftWidth);
				if (newLeftWidth == leftColumnWidth) return 0;
				appliedDelta = newLeftWidth - leftColumnWidth;
				_leftColumn.Width = newLeftWidth;
				_rightColumn.Width = totalAvailableWidth - newLeftWidth;
			}
			else if (rightIsFlex)
			{
				newLeftWidth = Math.Clamp(newLeftWidth, minWidth, maxColumnWidth);
				if (newLeftWidth == leftColumnWidth) return 0;
				appliedDelta = newLeftWidth - leftColumnWidth;
				_leftColumn.Width = newLeftWidth;
			}
			else
			{
				newRightWidth = Math.Clamp(newRightWidth, minWidth, maxColumnWidth);
				if (newRightWidth == rightColumnWidth) return 0;
				appliedDelta = rightColumnWidth - newRightWidth;
				_rightColumn.Width = newRightWidth;
			}

			// Report the size each column now occupies. A flex column has no explicit Width, so
			// report what it renders at — never 0, which consumers cannot act on.
			int reportedLeft = _leftColumn.Width ?? (_leftColumn.ActualWidth > 0 ? _leftColumn.ActualWidth : leftColumnWidth);
			int reportedRight = _rightColumn.Width ?? (_rightColumn.ActualWidth > 0 ? _rightColumn.ActualWidth : rightColumnWidth);

			Core.AsyncEvent.Raise(SplitterMoved, SplitterMovedAsync, this,
				new SplitterMovedEventArgs(appliedDelta, reportedLeft, reportedRight),
				Container?.GetConsoleWindowSystem?.LogService);

			Invalidate(Invalidation.Relayout);
			return appliedDelta;
		}

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);
			base.DescribeState(w);

			// Whether a drag is in progress, which is the question when a splitter
			// stops responding: it may still believe it is being dragged.
			w.Write("dragging", IsDragging);
		}

	}

	/// <summary>
	/// Provides data for the <see cref="SplitterControl.SplitterMoved"/> event.
	/// </summary>
	public class SplitterMovedEventArgs : EventArgs
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="SplitterMovedEventArgs"/> class.
		/// </summary>
		/// <param name="delta">The amount the splitter was moved.</param>
		/// <param name="leftColumnWidth">The new width of the left column.</param>
		/// <param name="rightColumnWidth">The new width of the right column.</param>
		public SplitterMovedEventArgs(int delta, int leftColumnWidth, int rightColumnWidth)
		{
			Delta = delta;
			LeftColumnWidth = leftColumnWidth;
			RightColumnWidth = rightColumnWidth;
		}

		/// <summary>
		/// Gets the amount the splitter was moved (positive = right, negative = left).
		/// </summary>
		public int Delta { get; }

		/// <summary>
		/// Gets the new width of the column to the left of the splitter.
		/// </summary>
		public int LeftColumnWidth { get; }

		/// <summary>
		/// Gets the new width of the column to the right of the splitter.
		/// </summary>
		public int RightColumnWidth { get; }
	}
}
