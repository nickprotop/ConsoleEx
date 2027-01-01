// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Layout;

/// <summary>
/// A WinUI-<c>&lt;Grid&gt;</c>-style 2D layout algorithm. Sizes its row and column tracks from the
/// <see cref="IGridSource"/> seam (fixed, auto-to-content, or proportional star) and places each
/// cell into its assigned tracks. Auto tracks are sized to the largest desired size of the cells
/// that occupy them; spanning cells contribute their desired size spread evenly across the auto
/// tracks they cover.
/// </summary>
/// <remarks>
/// This type implements the measure and arrange passes, and clips each cell child to its track
/// rectangle in <see cref="GetPaintClipRect"/>.
/// </remarks>
public sealed class GridLayout : ILayoutContainer, IRegionClippingLayout
{
	private readonly IGridSource _source;

	/// <summary>
	/// Per-child cell rectangles in node-local coordinates, captured during the most recent arrange
	/// pass (pre-alignment, pre-child-margin). Keyed by child <see cref="LayoutNode"/>. Task 5's
	/// <see cref="GetPaintClipRect"/> uses this to clip each cell to its track rectangle.
	/// </summary>
	private readonly Dictionary<LayoutNode, LayoutRect> _cellRects = new();

	/// <summary>The least widths of the Star columns, for a source whose columns follow their content.</summary>
	private readonly ContentWidthColumns? _contentWidths;

	/// <summary>
	/// Per-cell OUTER rectangles in node-local coordinates, keyed by the cell's start (row, col). Captured
	/// during the most recent arrange pass for EVERY styled cell — content-bearing and content-less
	/// styled-empty cells alike — so <see cref="Controls.GridControl.PaintDOM"/> can paint per-cell chrome
	/// (background fill and border) over the right region. Unlike <see cref="_cellRects"/> (inner, for
	/// child clipping) these are the full cell rectangle including any border/padding inset.
	/// </summary>
	private readonly Dictionary<(int Row, int Col), LayoutRect> _cellRectsByCoord = new();

	// Per-track arranged sizes/offsets from the last ArrangeChildren pass. Read by GridControl's splitter
	// logic to render handles and translate a cell-drag into a track resize. Window-content relative offsets.
	private int[] _lastColSizes = System.Array.Empty<int>();
	private int[] _lastRowSizes = System.Array.Empty<int>();
	private int[] _lastColOffsets = System.Array.Empty<int>();
	private int[] _lastRowOffsets = System.Array.Empty<int>();
	private int _lastColumnGap;
	private int _lastRowGap;

	/// <summary>Per-track arranged metrics from the last arrange, for GridControl splitter hit-testing/resize.</summary>
	internal (int[] ColSizes, int[] RowSizes, int[] ColOffsets, int[] RowOffsets, int ColumnGap, int RowGap) LastArrangeMetrics
		=> (_lastColSizes, _lastRowSizes, _lastColOffsets, _lastRowOffsets, _lastColumnGap, _lastRowGap);

	/// <summary>
	/// Initializes a new <see cref="GridLayout"/> backed by the given source.
	/// </summary>
	/// <param name="source">The grid source exposing track definitions, gaps, margin/padding, and cells.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is null.</exception>
	public GridLayout(IGridSource source)
	{
		_source = source ?? throw new ArgumentNullException(nameof(source));
		_contentWidths = source is IContentWidthColumns ? new ContentWidthColumns() : null;
	}

	/// <summary>
	/// The docked children's layout nodes, which the factory appends AFTER the cell nodes.
	/// </summary>
	private IReadOnlyList<LayoutNode> DockedNodes(LayoutNode node)
	{
		int dockedCount = _source.DockedChildren.Count;
		if (dockedCount == 0)
			return System.Array.Empty<LayoutNode>();

		var children = node.Children;
		int start = children.Count - dockedCount;
		if (start < 0)
			return System.Array.Empty<LayoutNode>();

		var result = new List<LayoutNode>(dockedCount);
		for (int i = start; i < children.Count; i++)
			result.Add(children[i]);
		return result;
	}

	/// <summary>
	/// Measures the docked children and returns the area the tracks are left with.
	/// </summary>
	/// <remarks>
	/// Docks are allocated OUTSIDE the tracks: each claims a strip off the grid's rectangle, in
	/// the order <see cref="DockAllocation.Order"/> gives, and the track algorithm then
	/// runs on what remains. This is what keeps cell coordinates stable - a docked child takes no
	/// row and no column, so <c>grid[1, 0]</c> is the same cell however many children are docked.
	/// </remarks>
	private (int W, int H) MeasureDocks(LayoutNode node, int availW, int availH)
	{
		var docked = DockedNodes(node);
		if (docked.Count == 0)
			return (availW, availH);

		int remainingW = availW, remainingH = availH;

		foreach (var child in DockAllocation.Order(docked))
		{
			if (!child.IsVisible || child.Control == null)
			{
				child.Measure(LayoutConstraints.Fixed(0, 0));
				continue;
			}

			var size = child.Measure(new LayoutConstraints(0, remainingW, 0, remainingH));

			switch (child.Control.Dock)
			{
				case Dock.Left:
				case Dock.Right:
					remainingW = Math.Max(0, remainingW - size.Width);
					break;
				case Dock.Top:
				case Dock.Bottom:
					remainingH = Math.Max(0, remainingH - size.Height);
					break;
			}
		}

		return (remainingW, remainingH);
	}

	/// <summary>The size of an area once the already measured docks are put back around it.</summary>
	private LayoutSize SurroundWithDocks(LayoutNode node, int width, int height)
	{
		// Outwards from the middle: the last dock allocated is the innermost.
		foreach (var child in Enumerable.Reverse(DockAllocation.Order(DockedNodes(node))))
		{
			if (!child.IsVisible || child.Control == null)
				continue;

			var size = child.DesiredSize;
			if (child.Control.Dock is Dock.Left or Dock.Right)
			{
				width += size.Width;
				height = Math.Max(height, size.Height);
			}
			else
			{
				width = Math.Max(width, size.Width);
				height += size.Height;
			}
		}

		return new LayoutSize(width, height);
	}

	/// <summary>The columns and rows a cell's own border and padding take from its track.</summary>
	private static LayoutSize CellChrome(GridPlacement placement)
	{
		int border = placement.Border != BorderStyle.None ? 2 : 0;
		Padding padding = placement.CellPadding;
		return new LayoutSize(border + padding.Left + padding.Right, border + padding.Top + padding.Bottom);
	}

	/// <summary>
	/// Arranges the docked children against a shrinking rectangle and returns the rectangle the
	/// tracks are left with, in the same node-local coordinates.
	/// </summary>
	private LayoutRect ArrangeDocks(LayoutNode node, LayoutRect area)
	{
		var docked = DockedNodes(node);
		if (docked.Count == 0)
			return area;

		int x = area.X, y = area.Y, w = area.Width, h = area.Height;

		foreach (var child in DockAllocation.Order(docked))
		{
			if (!child.IsVisible || child.Control == null)
			{
				child.Arrange(LayoutRect.Empty);
				continue;
			}

			int cw = Math.Min(child.DesiredSize.Width, w);
			int ch = Math.Min(child.DesiredSize.Height, h);

			switch (child.Control.Dock)
			{
				case Dock.Left:
					child.Arrange(new LayoutRect(x, y, cw, h));
					x += cw; w -= cw;
					break;
				case Dock.Right:
					child.Arrange(new LayoutRect(x + w - cw, y, cw, h));
					w -= cw;
					break;
				case Dock.Top:
					child.Arrange(new LayoutRect(x, y, w, ch));
					y += ch; h -= ch;
					break;
				case Dock.Bottom:
					child.Arrange(new LayoutRect(x, y + h - ch, w, ch));
					h -= ch;
					break;
			}
		}

		return new LayoutRect(x, y, w, h);
	}

	/// <summary>
	/// Measures the grid's cells, sizes the row and column tracks, and returns the grid's desired
	/// size (track totals plus gaps, margin, and padding, clamped to the incoming constraints).
	/// </summary>
	public LayoutSize MeasureChildren(LayoutNode node, LayoutConstraints constraints)
	{
		IReadOnlyList<GridLength> colDefs = _source.ColumnDefinitions;
		IReadOnlyList<GridLength> rowDefs = _source.RowDefinitions;

		int colCount = colDefs.Count;
		int rowCount = rowDefs.Count;

		Margin margin = _source.Margin;
		Padding padding = _source.Padding;

		int horizontalInset = margin.Left + margin.Right + padding.Left + padding.Right;
		int verticalInset = margin.Top + margin.Bottom + padding.Top + padding.Bottom;

		// Empty grid: no tracks or no cells means no TRACK area to size. Docked children are
		// outside the tracks, so a grid that is nothing but docks still measures them.
		bool hasCells = _source.OrderedCells.Count > 0
			|| (_source is Controls.GridControl { } styled && styled.AllOrderedCells().Count > 0);
		if (colCount == 0 || rowCount == 0 || !hasCells)
		{
			if (_source.DockedChildren.Count == 0)
				return LayoutSize.Zero;

			MeasureDocks(node, Math.Max(0, constraints.MaxWidth - horizontalInset), Math.Max(0, constraints.MaxHeight - verticalInset));

			// Bounded, the grid takes what it is offered. Unbounded there is nothing to take, and
			// reporting the bound itself pushed whatever came next two billion rows away.
			var docksOnly = SurroundWithDocks(node, 0, 0);
			return new LayoutSize(
				constraints.IsWidthEffectivelyUnbounded ? docksOnly.Width + horizontalInset : constraints.MaxWidth,
				constraints.IsHeightEffectivelyUnbounded ? docksOnly.Height + verticalInset : constraints.MaxHeight);
		}

		int availW = Math.Max(0, constraints.MaxWidth - horizontalInset);
		int availH = Math.Max(0, constraints.MaxHeight - verticalInset);

		// Docks first: they claim their strips, and the tracks size against what is left.
		(availW, availH) = MeasureDocks(node, availW, availH);

		if (_contentWidths != null)
		{
			int offered = constraints.IsWidthEffectivelyUnbounded ? LayoutDefaults.MaxSafeRenderWidth : availW;
			_contentWidths.Measure(colDefs, _source.OrderedCells, node.Children, offered, availH);
			colDefs = _contentWidths.Within(colDefs, NonStarWidths(node, colDefs, offered, availH), offered, _source.ColumnGap);
		}

		// Measure each cell's content and accumulate the content-driven size of the Auto tracks it
		// spans. This also primes each child's DesiredSize, which the arrange pass reads back.
		(int[] autoContentColSizes, int[] autoContentRowSizes) =
			MeasureCellsAndCollectAutoContent(node, colDefs, rowDefs, availW, availH,
				starsHaveWidth: !constraints.IsWidthEffectivelyUnbounded, starsHaveHeight: !constraints.IsHeightEffectivelyUnbounded);

		// When an axis is effectively unbounded (e.g. a Star-track grid measured for vertical
		// stacking), there is no finite extent for Star tracks to divide. Dividing ~int.MaxValue
		// among the stars would push later cells billions of cells off-screen (silent content
		// loss). Following the WinUI contract, Star-in-unbounded collapses to 0: pass 0 as the
		// track-sizer available so Stars get no remainder, while Fixed/Auto tracks (which size from
		// their own definitions, independent of available) are unaffected.
		int starAvailW = constraints.IsWidthEffectivelyUnbounded ? 0 : availW;
		int starAvailH = constraints.IsHeightEffectivelyUnbounded ? 0 : availH;

		int columnGap = Math.Max(0, _source.ColumnGap);
		int rowGap = Math.Max(0, _source.RowGap);

		// Opt-in (ContentSizedStars): a Star track on an effectively-unbounded axis normally collapses to 0
		// (WinUI contract, above). When the source opts in, instead give each single-track Star cell a content
		// FLOOR so the track self-sizes to the child that was already measured at its provisional allocation:
		//   - the child's DesiredSize on this axis WAS measured above (at the estimated per-track width, and at
		//     the unbounded extent along this axis — a stable content measure that does NOT depend on any Star
		//     division, so it is a fixed point across re-renders);
		//   - the floor is fed as the Star track's Min while starAvail stays 0, so GridTrackSizer clamps the
		//     Star track up to exactly that content (no division of ~int.MaxValue, no oscillation).
		// ARRANGE (below) still distributes Star across the real, bounded extent. The bounded axis is untouched
		// (its existing Star split already sizes correctly), so this branch is measure-only and unbounded-only.
		IReadOnlyList<GridLength> measureColDefs = colDefs;
		IReadOnlyList<GridLength> measureRowDefs = rowDefs;
		if (_source.StarTracksSelfSizeToContentInMeasure)
		{
			// Report the content-PACKED size on both axes (mirroring master's HorizontalGridControl.MeasureDOM,
			// which always sums column content regardless of alignment or the parent's finite width) so a
			// content-tight parent - the window root for a Left/Center/Right grid - packs the cluster, while a
			// wider parent (a Stretch slot or a ScrollablePanel viewport) still lets the flex columns fan out at
			// ARRANGE. Each single-track Star cell gets a content FLOOR (its already-measured DesiredSize, a
			// stable fixed point that does not depend on any Star division) AND the Star pool is forced to 0
			// below, so GridTrackSizer pins every Star to exactly its floor. This runs on the bounded axis too
			// (needed for the window-root Left case), not only the unbounded axis of the original WinUI
			// contract. ARRANGE is untouched and still fans Star out across the real arranged extent.
			measureColDefs = ApplyStarContentFloor(colDefs, node, availW, columnGap, isColumn: true);
			measureRowDefs = ApplyStarContentFloor(rowDefs, node, availH, rowGap, isColumn: false);
			starAvailW = 0;
			starAvailH = 0;
		}

		int[] colSizes = GridTrackSizer.Size(measureColDefs, autoContentColSizes, starAvailW, _source.ColumnGap);
		int[] rowSizes = GridTrackSizer.Size(measureRowDefs, autoContentRowSizes, starAvailH, _source.RowGap);

		// PASS 2: re-measure each content cell against its REAL cell extent (the actual column width
		// computed in pass 1) so wrapping controls reflow to their column rather than reporting a single
		// no-wrap line that later gets clipped. Re-priming each child's DesiredSize against the narrower
		// inner width makes a Wrap=true control report a taller height; the Auto row sizes are then
		// recomputed from those wrapped heights below. Column widths drove the wrap, so they are not
		// re-derived (wrapping does not change how wide a column is, only how tall the cell becomes).
		void Reflow()
		{
			if (!RemeasureCellsAgainstCellExtent(node, colDefs, rowDefs, colSizes, rowSizes, columnGap, rowGap)) return;

			// Recompute ROW auto-content from the NEW (wrapped) DesiredSize heights so Auto rows grow to
			// fit the reflowed text. Columns are unaffected, so colSizes is reused as-is.
			int[] wrappedRowSizes = AutoContentSizes(node, measureRowDefs, isColumn: false, starsHaveSize: !constraints.IsHeightEffectivelyUnbounded);

			rowSizes = GridTrackSizer.Size(measureRowDefs, wrappedRowSizes, starAvailH, _source.RowGap);
		}

		int? starHeight = constraints.IsHeightEffectivelyUnbounded ? null : availH;
		bool MeasureTallCells() =>
			MeasureCellsTallerThanTheirRows(node, colDefs, rowDefs, colSizes, rowSizes, columnGap, rowGap, availW, starHeight);

		Reflow();

		// PASS 3: a cell taller than its row learns the height it gets. When that made it wider, for a
		// scrollbar, its Auto column grows and the others reflow once more in what is left.
		if (MeasureTallCells() && GrowAutoColumns(node, measureColDefs, autoContentColSizes, starsHaveWidth: !constraints.IsWidthEffectivelyUnbounded))
		{
			colSizes = GridTrackSizer.Size(measureColDefs, autoContentColSizes, starAvailW, _source.ColumnGap);
			Reflow();
			MeasureTallCells();
		}

		int colGaps = colCount > 1 ? (colCount - 1) * Math.Max(0, _source.ColumnGap) : 0;
		int rowGaps = rowCount > 1 ? (rowCount - 1) * Math.Max(0, _source.RowGap) : 0;

		var withDocks = SurroundWithDocks(node, Sum(colSizes) + colGaps, Sum(rowSizes) + rowGaps);
		int totalWidth = withDocks.Width + horizontalInset;
		int totalHeight = withDocks.Height + verticalInset;

		return new LayoutSize(
			Math.Min(totalWidth, constraints.MaxWidth),
			Math.Min(totalHeight, constraints.MaxHeight)
		);
	}

	/// <summary>
	/// Measure-pass helper: measures every visible cell against the loose available content area and
	/// accumulates, per axis, the content-driven size of the Auto tracks each cell spans. The arrange
	/// pass does not call this — it must not re-measure, so it rebuilds the Auto content sizes from each
	/// child's already-set <see cref="LayoutNode.DesiredSize"/>. The per-cell distribution itself
	/// (<see cref="AutoContentSizes"/>) is shared by both passes.
	/// </summary>
	/// <returns>A tuple of the per-column and per-row Auto content sizes (non-Auto entries stay 0).</returns>
	private (int[] AutoContentColSizes, int[] AutoContentRowSizes) MeasureCellsAndCollectAutoContent(
		LayoutNode node,
		IReadOnlyList<GridLength> colDefs,
		IReadOnlyList<GridLength> rowDefs,
		int availW,
		int availH,
		bool starsHaveWidth,
		bool starsHaveHeight)
	{
		var cells = _source.OrderedCells;
		IReadOnlyList<LayoutNode> children = node.Children;

		// Correlate child node to placement by index; tolerate a count mismatch defensively.
		int pairCount = Math.Min(children.Count, cells.Count);

		// Pre-estimate each column's width so a cell is measured at (close to) its real column width rather
		// than the full grid width. Measuring a wrapping/scrolling cell at the full width makes it report a
		// no-wrap content size that is wrong for its narrow column AND pollutes the child's cached metrics
		// (e.g. a ScrollablePanel caches a too-small content height, capping its scroll). Auto columns have
		// no width yet (they size FROM this measure), so an Auto cell is still measured at the full available
		// width — correct, since Auto means "size to content". Fixed columns use their exact width; Star
		// columns use their proportional share of the space left after Fixed/Auto.
		// Columns that follow their content know their minimums already, and so their real widths, which leaves
		// nothing to correct afterwards: the reflow pass asks the same question and finds it answered.
		int[] estColWidths = _contentWidths != null && starsHaveWidth
			? ContentColumnWidths(node, colDefs, availW)
			: EstimateColumnWidths(colDefs, availW, columnGapForMeasure: _source.ColumnGap);

		for (int i = 0; i < pairCount; i++)
		{
			LayoutNode child = children[i];
			if (!child.IsVisible)
			{
				continue;
			}

			GridPlacement placement = cells[i].Placement;
			if (_contentWidths != null && placement.ColSpan == 1 && _contentWidths.HasItsWidth(placement.Col, colDefs[placement.Col]))
				continue;

			// Width to measure this cell at: the sum of its spanned columns' estimated widths (+ crossed
			// gaps), or the full available width if any spanned column is Auto (Auto must measure at content
			// width). Height is always loose-available (rows are sized after).
			int measureW = EstimatedCellMeasureWidth(placement, colDefs, estColWidths, availW, _source.ColumnGap);

			// The reflow pass leaves the height open. Asked the same way here, it has nothing left to measure.
			// An Auto column still needs the real height, to be wide enough for a scrollbar.
			bool asReflow = _contentWidths != null && !CoversAuto(colDefs, placement.Col, placement.ColSpan);
			child.Measure(LayoutConstraints.Loose(measureW, asReflow ? int.MaxValue : availH));

			// A control that only divides height (a grid of Star rows) has none to report when it is left open,
			// and the row would then be as low as its neighbors. It takes what there is.
			if (asReflow && starsHaveHeight && child.DesiredSize.Height == 0)
				child.Measure(LayoutConstraints.Loose(measureW, availH));
		}

		return (AutoContentSizes(node, colDefs, isColumn: true, starsHaveWidth), AutoContentSizes(node, rowDefs, isColumn: false, starsHaveHeight));
	}

	/// <summary>
	/// Pass-1 estimate of each column's width, used only to measure cells at (close to) their real column
	/// width instead of the full grid width. Fixed columns get their exact value; Star columns split the
	/// space left after Fixed (and after reserving gaps) by weight; Auto columns return -1 (unknown — an
	/// Auto cell is measured at the full available width, since Auto sizes to content).
	/// </summary>
	private static int[] EstimateColumnWidths(IReadOnlyList<GridLength> colDefs, int availW, int columnGapForMeasure)
	{
		int count = colDefs.Count;
		int[] widths = new int[count];
		int gap = Math.Max(0, columnGapForMeasure);
		int totalGap = count > 1 ? (count - 1) * gap : 0;

		int fixedSum = 0;
		double starWeight = 0;
		bool anyAuto = false;
		for (int c = 0; c < count; c++)
		{
			switch (colDefs[c].Type)
			{
				case GridUnitType.Fixed:
					fixedSum += colDefs[c].Value;
					break;
				case GridUnitType.Star:
					starWeight += colDefs[c].Weight;
					break;
				default:
					anyAuto = true;
					break;
			}
		}

		// Space available to Star columns after fixed tracks and gaps. Auto columns are unknown here; if
		// any exist we cannot estimate Star precisely, so we leave a conservative remainder.
		int starPool = Math.Max(0, availW - totalGap - fixedSum);
		for (int c = 0; c < count; c++)
		{
			switch (colDefs[c].Type)
			{
				case GridUnitType.Fixed:
					widths[c] = colDefs[c].Value;
					break;
				case GridUnitType.Star:
					widths[c] = starWeight > 0
						? (int)System.Math.Round(starPool * (colDefs[c].Weight / starWeight))
						: 0;
					break;
				default:
					widths[c] = -1; // Auto: measure at content width
					break;
			}
		}

		_ = anyAuto; // estimate is best-effort; an Auto neighbour just makes Star slightly generous
		return widths;
	}

	/// <summary>
	/// The width to measure a cell at in pass 1: the sum of its spanned columns' estimated widths plus the
	/// gaps it crosses. Returns the full available width if any spanned column is Auto (Auto must measure at
	/// content width) or if the estimate is non-positive.
	/// </summary>
	private static int EstimatedCellMeasureWidth(
		GridPlacement placement, IReadOnlyList<GridLength> colDefs, int[] estColWidths, int availW, int columnGap)
	{
		int count = colDefs.Count;
		int start = placement.Col;
		if (start < 0 || start >= count)
		{
			return availW;
		}

		int span = Math.Clamp(placement.ColSpan, 1, count - start);
		int gap = Math.Max(0, columnGap);
		int width = 0;
		int traversed = 0;
		for (int c = start; c < start + span && c < count; c++)
		{
			if (estColWidths[c] < 0)
			{
				return availW; // spans an Auto column → measure at content width
			}
			width += estColWidths[c];
			traversed++;
		}
		if (traversed > 1)
		{
			width += (traversed - 1) * gap;
		}

		return width > 0 ? width : availW;
	}

	/// <summary>
	/// Pass-2 measure helper: re-measures each visible content cell against the inner extent of the cell
	/// it was placed in (the column width resolved by pass 1) so wrapping controls reflow to their column.
	/// Re-measuring is a measure-pass operation and is both cheap and correct for non-wrapping controls
	/// (they report the same size). A cell with no finite inner width (e.g. a Star column collapsed to 0 in
	/// an unbounded axis) is skipped: wrapping to width 0 is degenerate, so its pass-1 DesiredSize is kept.
	/// </summary>
	/// <returns><c>true</c> if at least one cell was re-measured against a finite inner extent; otherwise <c>false</c>.</returns>
	private bool RemeasureCellsAgainstCellExtent(
		LayoutNode node,
		IReadOnlyList<GridLength> colDefs,
		IReadOnlyList<GridLength> rowDefs,
		int[] colSizes,
		int[] rowSizes,
		int columnGap,
		int rowGap)
	{
		var cells = _source.OrderedCells;
		IReadOnlyList<LayoutNode> children = node.Children;
		int pairCount = Math.Min(children.Count, cells.Count);

		bool anyReflow = false;
		for (int i = 0; i < pairCount; i++)
		{
			LayoutNode child = children[i];
			if (!child.IsVisible)
			{
				continue;
			}

			(int innerW, int innerH) = CellInnerExtent(
				cells[i].Placement, colSizes, rowSizes, colDefs.Count, rowDefs.Count, columnGap, rowGap, child);

			// No meaningful width to wrap into (e.g. Star collapsed to 0 in an unbounded axis): keep the
			// pass-1 DesiredSize rather than reflowing to width 0.
			if (innerW <= 0)
			{
				continue;
			}

			// Add the child's own margin back onto the measure width. CellInnerExtent already subtracted
			// the child margin (it is the alignment box used by arrange), but a control's MeasureDOM treats
			// constraints.MaxWidth as its TOTAL allocation and subtracts its margin again internally. Passing
			// innerW directly would double-subtract the margin, starving the content by 2*margin and forcing
			// a single-line label (e.g. "Animation" in an Auto column) to wrap. Re-add it so the control's
			// content gets exactly cellWidth - border - cellPadding - margin, matching pass 1 and arrange.
			Margin childMargin = child.Control?.Margin ?? default;
			int measureW = innerW + childMargin.Left + childMargin.Right;

			// Constrain WIDTH to the cell's inner width so a wrapping control reflows to its column, but
			// leave HEIGHT unbounded: the goal is to discover the wrapped height. Clamping height to the
			// pass-1 row size would cap the reported height at the single-line measure and prevent an Auto
			// row from growing. Fixed/Star rows ignore the reported height (only Auto rows size to content),
			// and arrange clips each cell to its track, so an over-tall report is harmless for those rows.
			child.Measure(LayoutConstraints.Loose(measureW, int.MaxValue));

			// A control that only DIVIDES height (a grid of Star rows) has none to report unbounded, and
			// a top-aligned one would then be arranged at 0 rows. The row it sits in does have a height.
			if (child.DesiredSize.Height == 0 && innerH > 0)
				child.Measure(LayoutConstraints.Loose(measureW, innerH + childMargin.Top + childMargin.Bottom));
			anyReflow = true;
		}

		return anyReflow;
	}

	/// <summary>
	/// Pass-3 measure helper: measures the cells that asked for more height than their row has once more,
	/// at the height they get. Pass 2 leaves the height open so that text can wrap into an Auto row, and a
	/// control that scrolls then thinks that all of it fits and keeps no room for its scrollbar.
	/// </summary>
	/// <remarks>
	/// Only where the row does not size to its cells: Fixed and Star rows. Where a Star row reports its
	/// content (<see cref="IGridSource.StarTracksSelfSizeToContentInMeasure"/>), its real height comes with
	/// the arrange, and all there is to know now is that it is at most <paramref name="starHeight"/>.
	/// That is null when the height is open, and then only Fixed rows have one.
	/// </remarks>
	/// <returns><c>true</c> if at least one cell was measured again.</returns>
	private bool MeasureCellsTallerThanTheirRows(
		LayoutNode node,
		IReadOnlyList<GridLength> colDefs,
		IReadOnlyList<GridLength> rowDefs,
		int[] colSizes,
		int[] rowSizes,
		int columnGap,
		int rowGap,
		int availW,
		int? starHeight)
	{
		var cells = _source.OrderedCells;
		int pairCount = Math.Min(node.Children.Count, cells.Count);

		bool any = false;
		for (int i = 0; i < pairCount; i++)
		{
			LayoutNode child = node.Children[i];
			if (!child.IsVisible) continue;

			GridPlacement placement = cells[i].Placement;
			int first = Math.Clamp(placement.Row, 0, rowDefs.Count - 1);
			int last = Math.Min(rowDefs.Count, first + Math.Max(1, placement.RowSpan)) - 1;
			bool coversAuto = false, coversStar = false;
			for (int r = first; r <= last; r++)
			{
				coversAuto |= rowDefs[r].Type == GridUnitType.Auto;
				coversStar |= rowDefs[r].Type == GridUnitType.Star;
			}
			if (coversAuto || (coversStar && starHeight == null)) continue;

			(int innerW, int innerH) = CellInnerExtent(
				placement, colSizes, rowSizes, colDefs.Count, rowDefs.Count, columnGap, rowGap, child);
			Margin margin = child.Control?.Margin ?? default;
			int height = coversStar && _source.StarTracksSelfSizeToContentInMeasure
				? starHeight!.Value - CellChrome(placement).Height
				: innerH + margin.Top + margin.Bottom;
			if (innerW <= 0 || innerH <= 0 || height <= 0 || child.DesiredSize.Height <= height) continue;

			// An Auto column is as wide as its cells were before the scrollbar was known, so it may grow,
			// but not past the grid.
			int width = innerW + margin.Left + margin.Right;
			if (CoversAuto(colDefs, placement.Col, placement.ColSpan))
				width = Math.Max(width, Math.Min(width + ScrollbarColumn, availW - CellChrome(placement).Width));
			child.Measure(LayoutConstraints.Loose(width, height));
			any = true;
		}

		return any;
	}

	/// <summary>The column a vertical scrollbar takes.</summary>
	private const int ScrollbarColumn = 1;

	private static bool CoversAuto(IReadOnlyList<GridLength> defs, int start, int span)
	{
		for (int t = Math.Max(0, start); t < Math.Min(defs.Count, start + Math.Max(1, span)); t++)
			if (defs[t].Type == GridUnitType.Auto) return true;
		return false;
	}

	/// <summary>
	/// Raises the content size of each Auto column to what its cells ask for now, and never lowers it.
	/// </summary>
	/// <returns><c>true</c> if a column grew.</returns>
	private bool GrowAutoColumns(LayoutNode node, IReadOnlyList<GridLength> colDefs, int[] contentSizes, bool starsHaveWidth)
	{
		int[] now = AutoContentSizes(node, colDefs, isColumn: true, starsHaveWidth);
		bool grew = false;
		for (int c = 0; c < contentSizes.Length; c++)
		{
			if (now[c] <= contentSizes[c]) continue;
			contentSizes[c] = now[c];
			grew = true;
		}
		return grew;
	}

	/// <summary>
	/// Computes the inner content extent (width and height available to the child) of the cell at the given
	/// placement, mirroring the exact inset order the arrange pass uses: the spanned track extent, minus the
	/// cell border (1 each side when bordered), minus the cell padding, minus the child's own margin, floored
	/// at 0. Shared by the pass-2 re-measure and <see cref="ArrangeChildren"/> so the wrap width a control is
	/// measured against is identical to the box it is later arranged into.
	/// </summary>
	private static (int InnerW, int InnerH) CellInnerExtent(
		GridPlacement placement,
		int[] colSizes,
		int[] rowSizes,
		int colCount,
		int rowCount,
		int columnGap,
		int rowGap,
		LayoutNode child)
	{
		int col = Math.Clamp(placement.Col, 0, colCount - 1);
		int row = Math.Clamp(placement.Row, 0, rowCount - 1);
		int colSpan = Math.Clamp(placement.ColSpan, 1, colCount - col);
		int rowSpan = Math.Clamp(placement.RowSpan, 1, rowCount - row);

		int cellW = SpanExtent(colSizes, col, colSpan, columnGap);
		int cellH = SpanExtent(rowSizes, row, rowSpan, rowGap);

		int border = placement.Border != BorderStyle.None ? 1 : 0;
		Padding cellPadding = placement.CellPadding;
		Margin childMargin = child.Control?.Margin ?? default;

		int innerW = Math.Max(0, cellW - 2 * border - cellPadding.Left - cellPadding.Right - childMargin.Left - childMargin.Right);
		int innerH = Math.Max(0, cellH - 2 * border - cellPadding.Top - cellPadding.Bottom - childMargin.Top - childMargin.Bottom);

		return (innerW, innerH);
	}

	/// <summary>
	/// The size the measured content gives each Auto track (other tracks stay 0). Cells in a single track
	/// set it first; a cell across several then adds only what the tracks and the gaps it covers are short
	/// of, shared among its Auto tracks. Placements that start outside the tracks give nothing.
	/// </summary>
	/// <param name="node"></param>
	/// <param name="defs"></param>
	/// <param name="isColumn"></param>
	/// <param name="starsHaveSize">
	/// Whether Star tracks have space to share. A cell that covers one then has room of its own, and asks
	/// nothing of the Auto tracks beside it: a heading over a form does not widen the column of labels.
	/// </param>
	private int[] AutoContentSizes(LayoutNode node, IReadOnlyList<GridLength> defs, bool isColumn, bool starsHaveSize)
	{
		var sizes = new int[defs.Count];
		int gap = Math.Max(0, isColumn ? _source.ColumnGap : _source.RowGap);
		List<(int Start, int End, int Content)>? spanning = null;

		var cells = _source.OrderedCells;
		int pairCount = Math.Min(node.Children.Count, cells.Count);
		for (int i = 0; i < pairCount; i++)
		{
			LayoutNode child = node.Children[i];
			if (!child.IsVisible) continue;

			GridPlacement p = cells[i].Placement;
			int start = isColumn ? p.Col : p.Row;
			if (start < 0 || start >= defs.Count) continue;

			var chrome = CellChrome(p);
			int content = isColumn ? child.DesiredSize.Width + chrome.Width : child.DesiredSize.Height + chrome.Height;
			int end = Math.Min(defs.Count, start + (isColumn ? p.ColSpan : p.RowSpan));

			if (end - start > 1)
				(spanning ??= new()).Add((start, end, content));
			else if (defs[start].Type == GridUnitType.Auto)
				sizes[start] = Math.Max(sizes[start], content);
		}

		if (spanning == null) return sizes;

		foreach (var (start, end, content) in spanning.OrderBy(cell => cell.End - cell.Start))
		{
			int autoTracks = 0;
			bool coversStar = false;
			int missing = content - gap * (end - start - 1);
			for (int t = start; t < end; t++)
			{
				if (defs[t].Type == GridUnitType.Star) coversStar = true;
				else if (defs[t].Type == GridUnitType.Fixed) missing -= ClampTrack(defs[t].Value, defs[t].Min, defs[t].Max);
				else
				{
					autoTracks++;
					missing -= ClampTrack(sizes[t], defs[t].Min, defs[t].Max);
				}
			}

			if (autoTracks == 0 || missing <= 0 || (coversStar && starsHaveSize)) continue;

			var share = new FillShare(missing, autoTracks);
			for (int t = start; t < end; t++)
				if (defs[t].Type == GridUnitType.Auto)
					sizes[t] = ClampTrack(sizes[t], defs[t].Min, defs[t].Max) + share.Next();
		}

		return sizes;
	}

	private static int[] FixedAndAutoWidths(IReadOnlyList<GridLength> colDefs, int[] autoContentSizes) =>
		GridTrackSizer.Size(colDefs, autoContentSizes, 0, 0);

	/// <summary>The width each column gets, or -1 for an Auto one, which is measured at its content.</summary>
	private int[] ContentColumnWidths(LayoutNode node, IReadOnlyList<GridLength> colDefs, int availW)
	{
		var widths = GridTrackSizer.Size(colDefs, AutoContentSizes(node, colDefs, isColumn: true, starsHaveSize: true), availW, _source.ColumnGap);
		for (int c = 0; c < widths.Length; c++)
			if (colDefs[c].Type == GridUnitType.Auto) widths[c] = -1;
		return widths;
	}

	/// <summary>The widths of the Fixed and Auto columns, before anything else has been measured.</summary>
	private int[] NonStarWidths(LayoutNode node, IReadOnlyList<GridLength> colDefs, int availW, int availH)
	{
		var cells = _source.OrderedCells;
		for (int i = 0; i < Math.Min(node.Children.Count, cells.Count); i++)
			if (node.Children[i].IsVisible && CoversAuto(colDefs, cells[i].Placement.Col, cells[i].Placement.ColSpan))
				node.Children[i].Measure(LayoutConstraints.Loose(availW, availH));

		return FixedAndAutoWidths(colDefs, AutoContentSizes(node, colDefs, isColumn: true, starsHaveSize: true));
	}

	private static int Sum(int[] values)
	{
		int total = 0;
		for (int i = 0; i < values.Length; i++)
		{
			total += values[i];
		}
		return total;
	}

	/// <summary>
	/// Measure-pass helper for the <see cref="IGridSource.StarTracksSelfSizeToContentInMeasure"/> opt-in on an
	/// effectively-unbounded axis. Returns a copy of <paramref name="defs"/> in which each single-track
	/// <see cref="GridUnitType.Star"/> track's <see cref="GridLength.Min"/> is raised to its cell's already-measured
	/// content size along the given axis. Because the caller passes <c>starAvail = 0</c> to
	/// <see cref="GridTrackSizer"/> on an unbounded axis, the floor is what actually sizes the Star track: the
	/// track-sizer clamps it up from 0 to exactly the content size — so the grid reports a content-based desired
	/// size instead of collapsing the Star track to 0, WITHOUT dividing ~int.MaxValue among the stars.
	/// <para>
	/// The content size is read from each child's <see cref="LayoutNode.DesiredSize"/>, which the measure pass
	/// already computed at the child's provisional per-track allocation and at the axis's unbounded extent. That
	/// measure does not depend on any Star division, so it is a stable fixed point: measure width/height equals
	/// the width/height the child is later arranged at, so a content-dependent child (e.g. a table) converges
	/// across re-renders rather than oscillating.
	/// </para>
	/// <para>
	/// Over-subscription guard: if the Star content floors plus the Fixed/gap consumption on this axis would
	/// exceed <paramref name="available"/>, the original (un-floored) defs are returned so the plain even Star
	/// split runs instead. Only single-track (non-spanning) Star cells contribute a floor, since a spanning
	/// cell's content is shared across its tracks and must not pin any one of them.
	/// </para>
	/// </summary>
	private IReadOnlyList<GridLength> ApplyStarContentFloor(
		IReadOnlyList<GridLength> defs,
		LayoutNode node,
		int available,
		int gap,
		bool isColumn)
	{
		int count = defs.Count;
		int[] floor = new int[count];

		var cells = _source.OrderedCells;
		IReadOnlyList<LayoutNode> children = node.Children;
		int pairCount = Math.Min(children.Count, cells.Count);

		for (int i = 0; i < pairCount; i++)
		{
			LayoutNode child = children[i];
			if (!child.IsVisible)
			{
				continue;
			}

			GridPlacement p = cells[i].Placement;
			int start = isColumn ? p.Col : p.Row;
			int span = isColumn ? p.ColSpan : p.RowSpan;
			// Only single-track cells contribute a per-track floor; a spanning cell's content is shared across
			// its tracks and must not pin any one of them to the whole content size.
			if (span != 1 || start < 0 || start >= count || defs[start].Type != GridUnitType.Star)
			{
				continue;
			}

			var chrome = CellChrome(p);
			int content = isColumn ? child.DesiredSize.Width + chrome.Width : child.DesiredSize.Height + chrome.Height;
			if (content > floor[start])
			{
				floor[start] = content;
			}
		}

		// Over-subscription guard: sum Fixed consumption + gaps + Star floors. If they exceed the available
		// extent, the floors cannot all be honoured inside the allocation, so keep the plain even Star split.
		int gapTotal = count > 1 ? (count - 1) * Math.Max(0, gap) : 0;
		int consumedPlusFloors = gapTotal;
		for (int i = 0; i < count; i++)
		{
			GridLength def = defs[i];
			if (def.Type == GridUnitType.Star)
			{
				consumedPlusFloors += floor[i];
			}
			else if (def.Type == GridUnitType.Fixed)
			{
				consumedPlusFloors += ClampTrack(def.Value, def.Min, def.Max);
			}
		}
		if (consumedPlusFloors > available)
		{
			return defs;
		}

		var result = new GridLength[count];
		for (int i = 0; i < count; i++)
		{
			GridLength def = defs[i];
			if (def.Type == GridUnitType.Star && floor[i] > 0)
			{
				int min = def.Min.HasValue ? Math.Max(def.Min.Value, floor[i]) : floor[i];
				// The caller's Max wins over content: a floor above it is not a valid track.
				if (def.Max.HasValue) min = Math.Min(min, def.Max.Value);
				result[i] = GridLength.Star(def.Weight, min, def.Max);
			}
			else
			{
				result[i] = def;
			}
		}
		return result;
	}

	/// <summary>Clamps a track size to its optional Min/Max and floors it at 0.</summary>
	private static int ClampTrack(int value, int? min, int? max)
	{
		if (min.HasValue && value < min.Value) value = min.Value;
		if (max.HasValue && value > max.Value) value = max.Value;
		return Math.Max(0, value);
	}

	/// <summary>
	/// Arranges the grid's cells into their assigned track rectangles. The local area is inset by the
	/// grid's margin then padding to form the track area; tracks are sized exactly as in the measure
	/// pass; each cell is positioned at its track offset, inset by the child's own margin, then aligned
	/// within the resulting inner box per the child's horizontal and vertical alignment (mirroring
	/// <c>HorizontalLayout.ArrangeChildren</c>). Invisible children are skipped.
	/// </summary>
	/// <remarks>
	/// <paramref name="finalRect"/> is node-local (origin 0,0); cell rectangles are therefore computed
	/// in local coordinates. Each cell's pre-alignment, pre-child-margin rectangle is cached in
	/// <see cref="_cellRects"/> for the paint-clip pass.
	/// </remarks>
	public void ArrangeChildren(LayoutNode node, LayoutRect finalRect)
	{
		_cellRects.Clear();
		_cellRectsByCoord.Clear();

		IReadOnlyList<GridLength> colDefs = _source.ColumnDefinitions;
		IReadOnlyList<GridLength> rowDefs = _source.RowDefinitions;

		int colCount = colDefs.Count;
		int rowCount = rowDefs.Count;

		IReadOnlyList<LayoutNode> children = node.Children;
		// A grid with no content children can still have content-less
		// styled cells whose chrome rectangles must be recorded, so an empty child list does NOT short-circuit.
		Margin margin = _source.Margin;
		Padding padding = _source.Padding;

		int originX = margin.Left + padding.Left;
		int originY = margin.Top + padding.Top;

		int trackAreaW = Math.Max(0, finalRect.Width - margin.Left - margin.Right - padding.Left - padding.Right);
		int trackAreaH = Math.Max(0, finalRect.Height - margin.Top - margin.Bottom - padding.Top - padding.Bottom);

		// Docks claim their strips off the inner box; the tracks get the rest. The origin moves
		// with it, so a left or top dock pushes the whole track area across rather than being
		// painted over by it.
		var trackArea = ArrangeDocks(node, new LayoutRect(originX, originY, trackAreaW, trackAreaH));
		if (colCount == 0 || rowCount == 0)
		{
			// Docks live outside the tracks, so they are arranged even with no tracks at all.
			return;
		}

		originX = trackArea.X;
		originY = trackArea.Y;
		trackAreaW = trackArea.Width;
		trackAreaH = trackArea.Height;

		var cells = _source.OrderedCells;
		int pairCount = Math.Min(children.Count, cells.Count);

		// Rebuild the Auto-track content sizes from each visible child's already-set DesiredSize. The
		// measure pass has already measured every child, so arrange must NOT re-measure here.
		int[] autoContentColSizes = AutoContentSizes(node, colDefs, isColumn: true, starsHaveSize: true);
		int[] autoContentRowSizes = AutoContentSizes(node, rowDefs, isColumn: false, starsHaveSize: true);

		int columnGap = Math.Max(0, _source.ColumnGap);
		int rowGap = Math.Max(0, _source.RowGap);

		if (_contentWidths != null)
			colDefs = _contentWidths.Within(colDefs, FixedAndAutoWidths(colDefs, autoContentColSizes), trackAreaW, columnGap);

		int[] colSizes = GridTrackSizer.Size(colDefs, autoContentColSizes, trackAreaW, columnGap);
		int[] rowSizes = GridTrackSizer.Size(rowDefs, autoContentRowSizes, trackAreaH, rowGap);

		int[] colOffsets = ComputeOffsets(colSizes, originX, columnGap);
		int[] rowOffsets = ComputeOffsets(rowSizes, originY, rowGap);

		_lastColSizes = colSizes;
		_lastRowSizes = rowSizes;
		_lastColOffsets = colOffsets;
		_lastRowOffsets = rowOffsets;
		_lastColumnGap = columnGap;
		_lastRowGap = rowGap;

		for (int i = 0; i < pairCount; i++)
		{
			LayoutNode child = children[i];
			if (!child.IsVisible)
			{
				continue;
			}

			GridPlacement placement = cells[i].Placement;

			// Clamp the start indices and spans so a placement can never read outside the track arrays.
			int col = Math.Clamp(placement.Col, 0, colCount - 1);
			int row = Math.Clamp(placement.Row, 0, rowCount - 1);
			int colSpan = Math.Clamp(placement.ColSpan, 1, colCount - col);
			int rowSpan = Math.Clamp(placement.RowSpan, 1, rowCount - row);

			int cellX = colOffsets[col];
			int cellY = rowOffsets[row];
			int cellW = SpanExtent(colSizes, col, colSpan, columnGap);
			int cellH = SpanExtent(rowSizes, row, rowSpan, rowGap);

			// OUTER cell rectangle (full cell, including any border + padding): recorded by coordinate
			// for the grid's per-cell chrome painting.
			var outerRect = new LayoutRect(cellX, cellY, cellW, cellH);
			_cellRectsByCoord[(placement.Row, placement.Col)] = outerRect;

			// Inset the content area by the cell's border (1 on each side when bordered) then its padding,
			// so content sits inside the border and padding. The remaining rectangle is the INNER cell
			// area: it is both the child clip (stored in _cellRects) and the box the child aligns within.
			int border = placement.Border != BorderStyle.None ? 1 : 0;
			Padding cellPadding = placement.CellPadding;
			int contentX = cellX + border + cellPadding.Left;
			int contentY = cellY + border + cellPadding.Top;
			int contentW = Math.Max(0, cellW - 2 * border - cellPadding.Left - cellPadding.Right);
			int contentH = Math.Max(0, cellH - 2 * border - cellPadding.Top - cellPadding.Bottom);

			var cellRect = new LayoutRect(contentX, contentY, contentW, contentH);
			_cellRects[child] = cellRect;

			// Align the child within the cell's CONTENT box (border + cell-padding already removed). Do NOT
			// pre-subtract the child's own margin here: the control's own paint (its leftInset/topInset)
			// already accounts for its margin, and its DesiredSize already includes it. Subtracting the
			// margin to form the alignment box AND letting the control subtract it again in paint would
			// double-subtract — starving the content by 2*margin and truncating a tight Auto-cell label
			// (e.g. "Animation" -> "Animati"). The grid reserves border + cell-padding; the control owns
			// its margin.
			HorizontalAlignment hAlign = child.Control?.HorizontalAlignment ?? HorizontalAlignment.Stretch;
			VerticalAlignment vAlign = child.Control?.VerticalAlignment ?? VerticalAlignment.Fill;

			(int childX, int childW) = AlignHorizontal(hAlign, contentX, contentW, child.DesiredSize.Width);
			(int childY, int childH) = AlignVertical(vAlign, contentY, contentH, child.DesiredSize.Height);

			child.Arrange(new LayoutRect(childX, childY, childW, childH));
		}

		// Record OUTER rectangles for content-less styled cells (styled empty cells). They have no child
		// node to arrange, so their geometry is derived directly from the track offsets/sizes; the grid's
		// PaintDOM reads these to paint their chrome. Only GridControl exposes these; other IGridSource
		// implementations (if any) simply contribute no content-less cells.
		if (_source is Controls.GridControl gridControl)
		{
			var allCells = gridControl.AllOrderedCells();
			for (int i = 0; i < allCells.Count; i++)
			{
				if (allCells[i].Control != null)
				{
					continue; // content cells already recorded in the loop above
				}

				GridPlacement placement = allCells[i].Placement;
				int col = Math.Clamp(placement.Col, 0, colCount - 1);
				int row = Math.Clamp(placement.Row, 0, rowCount - 1);
				int colSpan = Math.Clamp(placement.ColSpan, 1, colCount - col);
				int rowSpan = Math.Clamp(placement.RowSpan, 1, rowCount - row);

				int cellX = colOffsets[col];
				int cellY = rowOffsets[row];
				int cellW = SpanExtent(colSizes, col, colSpan, columnGap);
				int cellH = SpanExtent(rowSizes, row, rowSpan, rowGap);
				_cellRectsByCoord[(placement.Row, placement.Col)] = new LayoutRect(cellX, cellY, cellW, cellH);
			}
		}
	}

	/// <summary>
	/// Returns the OUTER (full) cell rectangle in node-local coordinates for the cell whose top-left is
	/// <paramref name="row"/>/<paramref name="col"/>, as recorded by the most recent arrange pass. Used by
	/// <see cref="Controls.GridControl.PaintDOM"/> to paint per-cell chrome (background and border).
	/// </summary>
	/// <param name="row">The zero-based row index of the cell's top-left corner.</param>
	/// <param name="col">The zero-based column index of the cell's top-left corner.</param>
	/// <param name="localRect">The cell's local outer rectangle when found.</param>
	/// <returns><c>true</c> when a rectangle was recorded for the cell; otherwise <c>false</c>.</returns>
	internal bool TryGetCellRect(int row, int col, out LayoutRect localRect) =>
		_cellRectsByCoord.TryGetValue((row, col), out localRect);

	/// <summary>
	/// Computes the running start offset of each track: <c>origin + Σ(sizes before it) + (index * gap)</c>.
	/// </summary>
	private static int[] ComputeOffsets(int[] sizes, int origin, int gap)
	{
		int[] offsets = new int[sizes.Length];
		int running = origin;
		for (int i = 0; i < sizes.Length; i++)
		{
			offsets[i] = running;
			running += sizes[i] + gap;
		}
		return offsets;
	}

	/// <summary>
	/// Sums the sizes of the tracks a cell spans, plus the inter-track gaps the span crosses, so a
	/// spanning cell absorbs the gaps between the tracks it covers.
	/// </summary>
	private static int SpanExtent(int[] sizes, int start, int span, int gap)
	{
		int extent = 0;
		int traversed = 0;
		for (int t = start; t < start + span && t < sizes.Length; t++)
		{
			extent += sizes[t];
			traversed++;
		}

		// Only count gaps between tracks actually traversed, so a span clipped by the array bound
		// doesn't add phantom gaps.
		if (traversed > 1)
		{
			extent += (traversed - 1) * gap;
		}
		return extent;
	}

	/// <summary>
	/// The three ways an aligned (non-stretch) child can sit within its track: pinned to the start,
	/// centred, or pinned to the end. Both axes map their alignment enum onto this shared positioning.
	/// </summary>
	private enum AxisAnchor
	{
		Start,
		Center,
		End,
		Stretch
	}

	/// <summary>
	/// Positions a child along one axis within its inner (margin-inset) box. Stretch fills the box;
	/// Start/Center/End use the child's desired extent and float it within the box. Shared by both
	/// axes so the positioning logic exists once.
	/// </summary>
	private static (int Start, int Extent) AlignAxis(AxisAnchor anchor, int innerStart, int innerExtent, int desiredExtent)
	{
		// A non-stretch child is never arranged LARGER than its cell: a child whose desired size exceeds
		// the cell is clamped to the cell extent (and the cell clip trims any overflow). This is essential
		// for scroll-capable children (e.g. a ScrollablePanel in a cell) — if the child were arranged at
		// its full content height, its node bounds would equal its content and it would believe it has
		// nothing to scroll. Clamping gives it a bounded viewport so it can scroll inside the cell.
		int extent = Math.Min(desiredExtent, innerExtent);
		switch (anchor)
		{
			case AxisAnchor.Start:
				return (innerStart, extent);
			case AxisAnchor.Center:
				// Clamp so an oversized child never starts before the cell's inner edge.
				return (Math.Max(innerStart, innerStart + (innerExtent - extent) / 2), extent);
			case AxisAnchor.End:
				return (Math.Max(innerStart, innerStart + innerExtent - extent), extent);
			case AxisAnchor.Stretch:
			default:
				return (innerStart, innerExtent);
		}
	}

	/// <summary>
	/// Resolves a child's horizontal start and extent, mirroring the switch shape in
	/// <c>HorizontalLayout.ArrangeChildren</c> (Stretch fills; Left/Center/Right float).
	/// </summary>
	private static (int Start, int Extent) AlignHorizontal(HorizontalAlignment alignment, int innerStart, int innerExtent, int desiredExtent)
	{
		AxisAnchor anchor = alignment switch
		{
			HorizontalAlignment.Left => AxisAnchor.Start,
			HorizontalAlignment.Center => AxisAnchor.Center,
			HorizontalAlignment.Right => AxisAnchor.End,
			_ => AxisAnchor.Stretch,
		};
		return AlignAxis(anchor, innerStart, innerExtent, desiredExtent);
	}

	/// <summary>
	/// Resolves a child's vertical start and extent, mirroring the switch shape in
	/// <c>HorizontalLayout.ArrangeChildren</c> (Fill fills; Top/Center/Bottom float).
	/// </summary>
	private static (int Start, int Extent) AlignVertical(VerticalAlignment alignment, int innerStart, int innerExtent, int desiredExtent)
	{
		AxisAnchor anchor = alignment switch
		{
			VerticalAlignment.Top => AxisAnchor.Start,
			VerticalAlignment.Center => AxisAnchor.Center,
			VerticalAlignment.Bottom => AxisAnchor.End,
			_ => AxisAnchor.Stretch,
		};
		return AlignAxis(anchor, innerStart, innerExtent, desiredExtent);
	}

	/// <summary>
	/// Restricts a cell child's paint area to its track rectangle, intersected with the parent clip,
	/// so a child can never paint outside the cell it was placed in. The cell rectangle cached during
	/// arrange (<see cref="_cellRects"/>) is node-local, so it is offset by the grid node's absolute
	/// origin to reach screen space before intersecting.
	/// </summary>
	/// <param name="child">The cell child whose paint clip is being resolved.</param>
	/// <param name="parentClipRect">The parent's visible bounds, in absolute/screen coordinates.</param>
	/// <returns>
	/// The cell rectangle (in absolute coordinates) intersected with <paramref name="parentClipRect"/>,
	/// or the parent clip unchanged when no cell rectangle is recorded for the child (e.g. arrange has
	/// not run yet, or the child was removed between arrange and paint) so the child is never over-clipped.
	/// </returns>
	public LayoutRect GetPaintClipRect(LayoutNode child, LayoutRect parentClipRect)
	{
		if (child.Parent == null || !_cellRects.TryGetValue(child, out var localCell))
		{
			return parentClipRect;
		}

		LayoutNode parent = child.Parent;
		var absoluteCell = new LayoutRect(
			parent.AbsoluteBounds.X + localCell.X,
			parent.AbsoluteBounds.Y + localCell.Y,
			localCell.Width,
			localCell.Height);

		return parentClipRect.Intersect(absoluteCell);
	}
}
