// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Helpers.Scrollbar;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls;

public partial class TableControl
{
	#region Scroll Properties

	/// <summary>
	/// Gets or sets whether the table keeps the newest (last) row visible.
	/// Disables automatically when the user scrolls up, re-enables when the user scrolls back to
	/// the bottom. Mirrors <see cref="ScrollablePanelControl.AutoScroll"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Defaults to <c>false</c>. Movement through the <see cref="ScrollOffset"/> setter re-derives this
	/// flag, and so does selecting a row that has to be scrolled to; filter and structural resets leave
	/// it untouched, because they are not the user's doing.
	/// </para>
	/// <para>
	/// The flag also turns on when a user scrolls a table to its end that never asked for this. Such a
	/// table does not follow: only setting this to <c>true</c> makes new rows scroll the view.
	/// </para>
	/// </remarks>
	public bool AutoScroll
	{
		get => _autoScroll;
		set
		{
			_followsNewRows = value;
			if (_autoScroll != value)
			{
				_autoScroll = value;
				OnPropertyChanged();
			}
			FollowNewRows();
		}
	}

	/// <summary>
	/// Whether this table scrolls to new rows by itself. False for a table inside a control that decides
	/// that on its own, as the log viewer does while it is paused.
	/// </summary>
	internal bool FollowsByItself { get; init; } = true;

	/// <summary>Whether the view is kept at the newest row.</summary>
	private bool IsFollowing => _autoScroll && _followsNewRows && FollowsByItself;

	/// <summary>Scrolls to the newest row, when the view is kept there.</summary>
	private void FollowNewRows()
	{
		if (!IsFollowing) return;

		int end = MaxScrollOffset();
		if (_scrollOffset == end) return;

		_scrollOffset = end;
		_hoveredRowIndex = -1;
		OnPropertyChanged(nameof(ScrollOffset));
		Invalidate(Invalidation.Relayout);
	}

	/// <summary>
	/// Gets or sets the vertical scroll offset (first visible row index).
	/// </summary>
	public int ScrollOffset
	{
		get => _scrollOffset;
		set
		{
			int maxOffset = MaxScrollOffset();
			int clamped = Math.Clamp(value, 0, maxOffset);
			if (clamped != _scrollOffset)
			{
				bool movedUp = clamped < _scrollOffset;
				_scrollOffset = clamped;

				// Tail-follow intent, re-derived from the scroll the caller just performed. Lives here
				// (not in a wrapper's input handler) so it is correct no matter who scrolls: wheel,
				// scrollbar, keyboard or programmatic. Only UPWARD movement detaches; landing on
				// maxOffset re-attaches, which is why a tail pin (ScrollOffset = maxOffset) can never
				// detach the control from itself.
				if (_autoScroll && movedUp)
					_autoScroll = false;
				else if (!_autoScroll && clamped >= maxOffset)
					_autoScroll = true;

				_hoveredRowIndex = -1;
				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}
	}

	/// <summary>
	/// Gets or sets the horizontal scroll offset (in character columns).
	/// </summary>
	public int HorizontalScrollOffset
	{
		get => _horizontalScrollOffset;
		set
		{
			_horizontalScrollOffset = Math.Max(0, value);
			OnPropertyChanged();
			Invalidate(Invalidation.Relayout);
		}
	}

	/// <summary>
	/// Gets or sets when the vertical scrollbar should be displayed.
	/// </summary>
	public ScrollbarVisibility VerticalScrollbarVisibility
	{
		get => _verticalScrollbarVisibility;
		set { _verticalScrollbarVisibility = value; OnPropertyChanged(); Invalidate(Invalidation.Relayout); }
	}

	/// <summary>
	/// Gets or sets when the horizontal scrollbar should be displayed.
	/// </summary>
	public ScrollbarVisibility HorizontalScrollbarVisibility
	{
		get => _horizontalScrollbarVisibility;
		set { _horizontalScrollbarVisibility = value; OnPropertyChanged(); Invalidate(Invalidation.Relayout); }
	}

	/// <summary>
	/// Gets or sets the minimum vertical scrollbar thumb height, in rows.
	/// </summary>
	public int MinScrollbarThumbSize
	{
		get => _minScrollbarThumbSize;
		set { if (_minScrollbarThumbSize == value) return; _minScrollbarThumbSize = value; OnPropertyChanged(); Invalidate(Invalidation.Repaint); }
	}

	/// <summary>
	/// Gets or sets the number of rows (or columns, horizontally) scrolled per mouse wheel notch.
	/// Values below 1 are clamped to 1.
	/// Default: <see cref="ControlDefaults.DefaultScrollWheelLines"/>.
	/// </summary>
	public int MouseWheelScrollSpeed
	{
		get => _mouseWheelScrollSpeed;
		set { _mouseWheelScrollSpeed = Math.Max(1, value); OnPropertyChanged(); }
	}

	#endregion

	#region Scroll State

	/// <summary>
	/// Gets the number of visible rows based on the current rendering area.
	/// </summary>
	public int GetVisibleRowCount()
	{
		// A wrapping column makes this a walk rather than a division: rows differ in height, so
		// how many fit depends on WHICH rows, starting from the current scroll offset.
		if (HasWrappingColumns)
		{
			int lines = AvailableDataLines();
			return lines <= 0 ? 1 : CountVisibleRowsFrom(_scrollOffset, lines);
		}

		// Use actual rendered height if available (set during PaintDOM)
		if (ActualHeight > 0)
			return CalculateVisibleRowsFromHeight(ActualHeight);

		// Use explicit Height property if set
		if (Height.HasValue)
			return CalculateVisibleRowsFromHeight(Height.Value);

		// Try container-provided height
		int? containerHeight = Container?.GetVisibleHeightForControl(this);
		if (containerHeight.HasValue && containerHeight.Value > 0)
			return CalculateVisibleRowsFromHeight(containerHeight.Value);

		// No height constraint - all rows are visible (no scrollbar needed)
		return RowCount;
	}

	/// <summary>
	/// The lines left for data rows after the title, borders, header, scrollbar and filter bar,
	/// at whichever height this control currently knows about.
	/// </summary>
	/// <remarks>
	/// The chrome subtraction is the half of CalculateVisibleRowsFromHeight that does not assume
	/// a uniform row height, so the wrapping path reuses it rather than keeping a second copy
	/// that would drift the first time a piece of chrome changed.
	/// </remarks>
	private int AvailableDataLines()
	{
		int totalHeight =
			ActualHeight > 0 ? ActualHeight
			: Height ?? Container?.GetVisibleHeightForControl(this) ?? 0;

		return totalHeight <= 0 ? 0 : Math.Max(0, totalHeight - ChromeHeight());
	}

	/// <summary>Lines this table spends on everything that is not a data row.</summary>
	private int ChromeHeight() => ChromeHeight(ShouldShowHorizontalScrollbar());

	private int ChromeHeight(bool horizontalScrollbar)
	{
		int usedHeight = 0;
		bool hasBorder = _borderStyle != BorderStyle.None;

		usedHeight += Margin.Top + Margin.Bottom;
		if (!string.IsNullOrEmpty(_title)) usedHeight++;
		if (hasBorder) usedHeight++;                        // top border
		if (_showHeader) usedHeight++;
		if (_showHeader && hasBorder) usedHeight++;         // header separator
		if (hasBorder) usedHeight++;                        // bottom border
		if (horizontalScrollbar) usedHeight++;
		if (_filteringEnabled && !_readOnly && hasBorder) usedHeight += 2;

		return usedHeight;
	}

	/// <summary>
	/// How many rows starting at <paramref name="firstRow"/> fit in <paramref name="availableLines"/>,
	/// counting each row's real height.
	/// </summary>
	/// <remarks>
	/// Always at least 1. A row taller than the whole viewport cannot fit, but reporting 0 rows
	/// visible would leave nothing to draw, nothing to select and no way to scroll off it; one
	/// partly shown row is the honest answer and the only usable one.
	/// </remarks>
	internal int CountVisibleRowsFrom(int firstRow, int availableLines)
	{
		int rowCount = RowCount;
		if (rowCount == 0) return 0;

		int used = 0;
		int rows = 0;
		bool separators = _showRowSeparators && _borderStyle != BorderStyle.None;
		var wrapping = WrappingColumnsAndWidths();

		for (int r = Math.Max(0, firstRow); r < rowCount; r++)
		{
			int h = GetRowHeight(r, wrapping) + (separators ? 1 : 0);
			if (used + h > availableLines) break;
			used += h;
			rows++;
		}

		return Math.Max(1, rows);
	}

	private int CalculateVisibleRowsFromHeight(int totalHeight) =>
		CalculateVisibleRowsFromHeight(totalHeight, ShouldShowHorizontalScrollbar());

	private int CalculateVisibleRowsFromHeight(int totalHeight, bool horizontalScrollbar)
	{
		bool hasBorder = _borderStyle != BorderStyle.None;
		int availableLines = Math.Max(0, totalHeight - ChromeHeight(horizontalScrollbar));

		// Account for row separators: each row except the last has a separator line
		if (_showRowSeparators && hasBorder && availableLines > 1)
			return Math.Max(1, (availableLines + 1) / 2);

		return Math.Max(1, availableLines);
	}

	/// <summary>
	/// The scroll offset that puts a row last on screen, with as much above it as there is room for.
	/// </summary>
	/// <remarks>
	/// With rows of different heights, "the row minus a row count" can land anywhere, so this walks back
	/// from the row, taking rows while they fit. A row taller than the viewport takes the offset to itself
	/// and no further, which shows its first lines rather than scrolling past it.
	/// </remarks>
	private int FirstRowShowingInFull(int row)
	{
		int lines = AvailableDataLines();
		int used = 0;
		int offset = row;
		bool separators = _showRowSeparators && _borderStyle != BorderStyle.None;
		var wrapping = WrappingColumnsAndWidths();

		for (int r = row; r >= 0; r--)
		{
			int h = GetRowHeight(r, wrapping) + (separators ? 1 : 0);
			if (r < row && used + h > lines) break;
			used += h;
			offset = r;
		}

		return offset;
	}

	/// <summary>Moves the flag without changing what the application asked for.</summary>
	private void SetAutoScroll(bool atEnd)
	{
		if (_autoScroll == atEnd) return;
		_autoScroll = atEnd;
		OnPropertyChanged(nameof(AutoScroll));
	}

	/// <summary>Brings the scroll back in range. At the top there is nothing to measure for.</summary>
	private void ClampScrollOffset()
	{
		if (_scrollOffset != 0) _scrollOffset = Math.Clamp(_scrollOffset, 0, MaxScrollOffset());
	}

	/// <summary>The furthest the rows scroll: where the last one is fully shown.</summary>
	private int MaxScrollOffset()
	{
		int byCount = Math.Max(0, RowCount - GetVisibleRowCount());

		// How many rows fit depends on which rows they are once they differ in height, so the count at the
		// current offset says nothing about the end.
		return byCount == 0 || !HasWrappingColumns ? byCount : FirstRowShowingInFull(RowCount - 1);
	}

	/// <summary>
	/// Ensures the selected row is visible by adjusting scroll offset.
	/// </summary>
	internal void EnsureSelectedRowVisible()
	{
		if (_selectedRowIndex < 0) return;

		int visibleRows = GetVisibleRowCount();
		int oldOffset = _scrollOffset;

		if (_selectedRowIndex < _scrollOffset)
		{
			_scrollOffset = _selectedRowIndex;
		}
		else if (_selectedRowIndex >= _scrollOffset + visibleRows)
		{
			if (HasWrappingColumns)
			{
				_scrollOffset = FirstRowShowingInFull(_selectedRowIndex);
			}
			else
			{
				_scrollOffset = _selectedRowIndex - visibleRows + 1;
			}
		}

		if (_scrollOffset != oldOffset)
			_hoveredRowIndex = -1;

		// Clamp
		ClampScrollOffset();

		// Walking away from the end with the keyboard is leaving it, as scrolling away is, and walking
		// back to it is coming back.
		if (_followsNewRows && _scrollOffset != oldOffset)
			SetAutoScroll(_scrollOffset > oldOffset && _scrollOffset >= MaxScrollOffset());
	}

	/// <summary>
	/// Whether the vertical scrollbar should be shown based on current state.
	/// </summary>
	internal bool ShouldShowVerticalScrollbar()
	{
		return ShouldShowVerticalScrollbar(GetVisibleRowCount());
	}

	/// <summary>
	/// Whether the horizontal scrollbar should be shown based on current state.
	/// </summary>
	/// <remarks>
	/// Under <see cref="ScrollbarVisibility.Auto"/> only a paint knows the column widths, so this answers
	/// what the last paint drew. Measuring, row counting and hit testing then agree with the screen.
	/// </remarks>
	internal bool ShouldShowHorizontalScrollbar() => _horizontalScrollbarVisibility switch
	{
		ScrollbarVisibility.Always => true,
		ScrollbarVisibility.Never => false,
		_ => _autoHorizontalScrollbarShown
	};

	/// <inheritdoc/>
	(int Top, int Height)? IFocusRows.FocusRows
	{
		get
		{
			int row = _selectedRowIndex;
			if (row < _scrollOffset || row >= RowCount) return null;

			var wrapping = WrappingColumnsAndWidths();
			int separator = _showRowSeparators && _borderStyle != BorderStyle.None ? 1 : 0;
			int top = GetVerticalScrollbarRect().y;
			if (wrapping == null)
				top += (row - _scrollOffset) * (1 + separator);
			else
				for (int r = _scrollOffset; r < row; r++) top += GetRowHeight(r, wrapping) + separator;
			int height = GetRowHeight(row, wrapping);

			// The title and the header come with the first row, the lower border with the last
			if (row == 0) (top, height) = (0, top + height);
			if (row == RowCount - 1) height = Math.Max(height, ActualHeight - top);
			return (top, height);
		}
	}

	/// <summary>
	/// How many rows a height has room for. Measuring asks with the height it is offered: the height of the
	/// last paint belongs to a window that may have had another size.
	/// </summary>
	private int RowsWithin(int height, bool horizontalScrollbar)
	{
		if (!HasWrappingColumns) return CalculateVisibleRowsFromHeight(height, horizontalScrollbar);

		int lines = height - ChromeHeight(horizontalScrollbar);
		return lines <= 0 ? 1 : CountVisibleRowsFrom(_scrollOffset, lines);
	}

	private bool ShouldShowVerticalScrollbar(int rowsThatFit) => _verticalScrollbarVisibility switch
	{
		ScrollbarVisibility.Always => true,
		ScrollbarVisibility.Never => false,
		_ => RowCount > rowsThatFit
	};

	/// <summary>Whether the last paint found the columns wider than the table.</summary>
	private bool _autoHorizontalScrollbarShown;

	/// <summary>The width the table was last offered.</summary>
	private int _measuredForWidth;

	/// <summary>Whether the last measure left a row for the horizontal scrollbar.</summary>
	private bool _reservedHorizontalScrollbar;

	/// <summary>
	/// Records whether this paint shows the horizontal scrollbar. When the table got less width than it
	/// measured for, its row was not reserved, and a bar that has just appeared needs one more layout. A bar
	/// that goes away does not ask for one: the two must not be able to alternate forever.
	/// </summary>
	private void RecordHorizontalScrollbar(bool shown)
	{
		if (_autoHorizontalScrollbarShown == shown) return;
		_autoHorizontalScrollbarShown = shown;
		if (shown && !_reservedHorizontalScrollbar && _horizontalScrollbarVisibility == ScrollbarVisibility.Auto)
			Invalidate(Invalidation.Relayout);
	}

	/// <summary>
	/// Whether the horizontal scrollbar should be shown based on actual column widths.
	/// </summary>
	internal bool ShouldShowHorizontalScrollbar(int totalColumnsWidth, int viewportWidth)
	{
		return _horizontalScrollbarVisibility switch
		{
			ScrollbarVisibility.Always => true,
			ScrollbarVisibility.Never => false,
			_ => totalColumnsWidth > viewportWidth
		};
	}

	#endregion

	#region Scrollbar Rectangle

	/// <summary>
	/// The vertical scrollbar's rectangle, control-relative: the column it paints on, the row its
	/// track starts at, and the track's height. Single source of truth for both the render path
	/// (<c>TableControl.Rendering.cs</c>) and hit testing (<c>TableControl.Mouse.cs</c>) — before this
	/// unification the two independently walked title/border/header/separator rows to derive the same
	/// numbers, which is exactly the kind of duplication that drifts into an off-by-one.
	/// </summary>
	/// <remarks>
	/// The Y math mirrors the render path's top-chrome walk (title, top border, header, header
	/// separator) exactly; the height counts the same rows the render path fills before the bottom
	/// border (including the filter status bar), reserving the horizontal scrollbar's row when shown.
	/// </remarks>
	internal (int x, int y, int height) GetVerticalScrollbarRect()
	{
		int dataStartY = Margin.Top;
		if (!string.IsNullOrEmpty(_title)) dataStartY++;
		if (_borderStyle != BorderStyle.None) dataStartY++;
		if (_showHeader) dataStartY++;
		if (_showHeader && _borderStyle != BorderStyle.None) dataStartY++;

		int height = ActualHeight - dataStartY - Margin.Bottom;
		if (_borderStyle != BorderStyle.None) height--; // bottom border
		if (ShouldShowHorizontalScrollbar()) height--;
		height = Math.Max(0, height);

		int x = ActualWidth - Margin.Right - 1;
		return (x, dataStartY, height);
	}

	/// <summary>
	/// The horizontal scrollbar's rectangle, control-relative: the row it paints on, the column its
	/// track starts at, and the track's width. Mirrors <see cref="GetVerticalScrollbarRect"/> for the
	/// horizontal axis; single source of truth for render and hit testing.
	/// </summary>
	internal (int x, int y, int width) GetHorizontalScrollbarRect()
	{
		int y = ActualHeight - Margin.Bottom - 1;

		int width = ActualWidth - Margin.Left - Margin.Right;
		if (_borderStyle != BorderStyle.None) width -= 2; // left + right border
		if (ShouldShowVerticalScrollbar()) width--;
		width = Math.Max(0, width);

		int x = Margin.Left + (_borderStyle != BorderStyle.None ? 1 : 0);
		return (x, y, width);
	}

	#endregion

	#region Scrollbar Geometry

	/// <summary>
	/// The shared engine's view of the vertical scrollbar's geometry inputs. <see cref="MinScrollbarThumbSize"/>
	/// applies to this axis only — the horizontal metrics below deliberately omit it, preserving the
	/// original asymmetry (the horizontal thumb's minimum has always been the engine default of 1).
	/// </summary>
	private ScrollbarMetrics VerticalScrollbarMetrics(int contentAreaHeight) =>
		new(contentAreaHeight, RowCount, RowCount - MaxScrollOffset(), _scrollOffset, _minScrollbarThumbSize);

	/// <summary>The shared engine's view of the horizontal scrollbar's geometry inputs.</summary>
	private ScrollbarMetrics HorizontalScrollbarMetrics(int contentAreaWidth, int totalColumnsWidth) =>
		new(contentAreaWidth, totalColumnsWidth, contentAreaWidth + (_borderStyle != BorderStyle.None ? 2 : 0), _horizontalScrollOffset);

	/// <summary>
	/// Calculates the vertical scrollbar geometry (relative to content area).
	/// </summary>
	internal (int trackTop, int trackHeight, int thumbY, int thumbHeight) GetVerticalScrollbarGeometry(int contentAreaHeight)
	{
		if (contentAreaHeight <= 0) return (0, 0, 0, 0);

		var metrics = VerticalScrollbarMetrics(contentAreaHeight);
		if (RowCount <= GetVisibleRowCount()) return (0, contentAreaHeight, 0, contentAreaHeight);

		return (0, contentAreaHeight,
			ScrollbarGeometry.ThumbPosForOffset(metrics),
			ScrollbarGeometry.ThumbLength(metrics));
	}

	/// <summary>
	/// Calculates the horizontal scrollbar geometry (relative to content area).
	/// </summary>
	internal (int trackLeft, int trackWidth, int thumbX, int thumbWidth) GetHorizontalScrollbarGeometry(int contentAreaWidth, int totalColumnsWidth)
	{
		if (contentAreaWidth <= 0 || totalColumnsWidth <= contentAreaWidth)
			return (0, contentAreaWidth, 0, contentAreaWidth);

		var metrics = HorizontalScrollbarMetrics(contentAreaWidth, totalColumnsWidth);
		return (0, contentAreaWidth,
			ScrollbarGeometry.ThumbPosForOffset(metrics),
			ScrollbarGeometry.ThumbLength(metrics));
	}

	#endregion

	#region Scrollbar Drawing

	/// <summary>
	/// Draws the vertical scrollbar.
	/// </summary>
	internal void DrawVerticalScrollbar(CharacterBuffer buffer, int x, int startY, int height, Color bgColor)
	{
		if (height <= 0) return;

		var palette = ResolveScrollbarPalette(bgColor);
		ScrollbarRenderer.Draw(buffer, ScrollbarAxis.Vertical, x, startY,
			VerticalScrollbarMetrics(height), palette);
	}

	/// <summary>
	/// Draws the horizontal scrollbar.
	/// </summary>
	internal void DrawHorizontalScrollbar(CharacterBuffer buffer, int startX, int y, int width, int totalColumnsWidth, Color bgColor)
	{
		if (width <= 0) return;

		var palette = ResolveScrollbarPalette(bgColor);
		ScrollbarRenderer.Draw(buffer, ScrollbarAxis.Horizontal, startX, y,
			HorizontalScrollbarMetrics(width, totalColumnsWidth), palette);
	}

	#endregion
}
