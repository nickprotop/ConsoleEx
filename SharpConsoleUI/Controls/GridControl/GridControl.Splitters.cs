// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	public partial class GridControl
	{
		private readonly List<GridSplitter> _splitters = new();

		private PointerShape? _columnSplitterPointerShape;

		/// <summary>Gets or sets the pointer over a column divider. Null keeps the grid pointer.</summary>
		public PointerShape? ColumnSplitterPointerShape
		{
			get => _columnSplitterPointerShape;
			set => SetPointerProperty(ref _columnSplitterPointerShape, value);
		}

		private PointerShape? _rowSplitterPointerShape;

		/// <summary>Gets or sets the pointer over a row divider. Null keeps the grid pointer.</summary>
		public PointerShape? RowSplitterPointerShape
		{
			get => _rowSplitterPointerShape;
			set => SetPointerProperty(ref _rowSplitterPointerShape, value);
		}

		/// <inheritdoc/>
		public override PointerShape? GetPointerShape(Point position)
		{
			foreach (var splitter in _splitters)
			{
				if (!HandleHitTest(splitter, position)) continue;
				return SplitterPointer(splitter.Orientation) ?? PointerShape;
			}
			return PointerShape;
		}

		private PointerShape? SplitterPointer(GridSplitterOrientation orientation) =>
			orientation == GridSplitterOrientation.Column ? ColumnSplitterPointerShape : RowSplitterPointerShape;

		// ---- Public API ----

		/// <summary>
		/// Declares a draggable COLUMN boundary in the gap after column <paramref name="afterIndex"/>
		/// (between track N and N+1). If no column gap exists, a 1-cell gap is auto-inserted so the handle
		/// has somewhere to render. Idempotent: re-adding the same boundary is a no-op.
		/// </summary>
		/// <param name="afterIndex">The zero-based column index the splitter sits after.</param>
		/// <returns>This grid, to allow fluent chaining.</returns>
		public GridControl AddColumnSplitterAfter(int afterIndex)
		{
			if (!_splitters.Any(s => s.Matches(GridSplitterOrientation.Column, afterIndex)))
			{
				_splitters.Add(new GridSplitter(GridSplitterOrientation.Column, afterIndex) { OwnerGrid = this });
				Invalidate(Invalidation.Relayout);
			}
			return this;
		}

		/// <summary>
		/// Declares a draggable ROW boundary in the gap after row <paramref name="afterIndex"/>
		/// (between track N and N+1). If no row gap exists, a 1-cell gap is auto-inserted so the handle
		/// has somewhere to render. Idempotent: re-adding the same boundary is a no-op.
		/// </summary>
		/// <param name="afterIndex">The zero-based row index the splitter sits after.</param>
		/// <returns>This grid, to allow fluent chaining.</returns>
		public GridControl AddRowSplitterAfter(int afterIndex)
		{
			if (!_splitters.Any(s => s.Matches(GridSplitterOrientation.Row, afterIndex)))
			{
				_splitters.Add(new GridSplitter(GridSplitterOrientation.Row, afterIndex) { OwnerGrid = this });
				Invalidate(Invalidation.Relayout);
			}
			return this;
		}

		/// <summary>Returns whether a column splitter is declared after <paramref name="afterIndex"/>.</summary>
		public bool HasColumnSplitterAfter(int afterIndex) => _splitters.Any(s => s.Matches(GridSplitterOrientation.Column, afterIndex));

		/// <summary>Returns whether a row splitter is declared after <paramref name="afterIndex"/>.</summary>
		public bool HasRowSplitterAfter(int afterIndex) => _splitters.Any(s => s.Matches(GridSplitterOrientation.Row, afterIndex));

		/// <summary>Removes the column splitter after <paramref name="afterIndex"/>, if present.</summary>
		/// <returns>This grid, to allow fluent chaining.</returns>
		public GridControl RemoveColumnSplitterAfter(int afterIndex) => RemoveSplitters(s => s.Matches(GridSplitterOrientation.Column, afterIndex));

		/// <summary>Removes the row splitter after <paramref name="afterIndex"/>, if present.</summary>
		/// <returns>This grid, to allow fluent chaining.</returns>
		public GridControl RemoveRowSplitterAfter(int afterIndex) => RemoveSplitters(s => s.Matches(GridSplitterOrientation.Row, afterIndex));

		/// <summary>Removes every declared splitter from this grid.</summary>
		public void ClearSplitters() => RemoveSplitters(_ => true);

		private GridControl RemoveSplitters(Predicate<GridSplitter> match)
		{
			foreach (var splitter in _splitters.FindAll(match))
			{
				// A removed splitter gets no release, and cannot keep the keyboard.
				if (ReferenceEquals(_activeDragSplitter, splitter)) EndSplitterDrag();
				if (IsSplitterFocused(splitter)) ClearActiveSplitter();
				_splitters.Remove(splitter);
				splitter.OwnerGrid = null;
			}

			Invalidate(Invalidation.Relayout);
			return this;
		}

		private void EndSplitterDrag()
		{
			if (_activeDragSplitter == null) return;
			_activeDragSplitter.IsDragging = false;
			_activeDragSplitter = null;
		}

		// ---- Keyboard nudge + real splitter focus (via FocusManager) ----

		/// <summary>Returns true if <paramref name="s"/> is the control currently focused by this grid's window.</summary>
		internal bool IsSplitterFocused(GridSplitter s)
			=> ReferenceEquals(this.GetParentWindow()?.FocusManager.FocusedControl, s);

		/// <summary>The splitter (if any) currently focused via the window's FocusManager and owned by this grid.</summary>
		private GridSplitter? FocusedSplitter
		{
			get
			{
				var s = this.GetParentWindow()?.FocusManager.FocusedControl as GridSplitter;
				return (s != null && ReferenceEquals(s.OwnerGrid, this)) ? s : null;
			}
		}

		/// <summary>Makes a column splitter the focused keyboard target (for arrow-key resize).</summary>
		public void FocusColumnSplitter(int afterIndex)
			=> FocusSplitter(_splitters.FirstOrDefault(s => s.Matches(GridSplitterOrientation.Column, afterIndex)));

		/// <summary>Makes a row splitter the focused keyboard target.</summary>
		public void FocusRowSplitter(int afterIndex)
			=> FocusSplitter(_splitters.FirstOrDefault(s => s.Matches(GridSplitterOrientation.Row, afterIndex)));

		/// <summary>Clears splitter focus (arrow keys resume normal cell navigation) when a splitter is focused.</summary>
		public void ClearActiveSplitter()
		{
			if (FocusedSplitter != null)
				this.GetParentWindow()?.FocusManager.SetFocus(null, FocusReason.Programmatic);
		}

		private void FocusSplitter(GridSplitter? s)
		{
			if (s == null) return;
			this.GetParentWindow()?.FocusManager.SetFocus(s, FocusReason.Keyboard);
			Invalidate(Invalidation.Repaint);
		}

		/// <summary>Handle an arrow key for a SPECIFIC splitter <paramref name="s"/>. Returns true if consumed.
		/// Called directly by <see cref="GridSplitter.ProcessKey"/> (real window key path, where the splitter is
		/// the focused IInteractiveControl) and indirectly by <see cref="TryHandleSplitterKey"/> (grid ProcessKey path).</summary>
		internal bool HandleSplitterKey(GridSplitter s, System.ConsoleKeyInfo key)
		{
			_hoverPart?.Clear(); // the keyboard took over, until the mouse moves
			int step = key.Modifiers.HasFlag(System.ConsoleModifiers.Shift)
				? ControlDefaults.GridSplitterKeyboardLargeStep
				: ControlDefaults.GridSplitterKeyboardStep;
			int delta = 0;
			if (s.Orientation == GridSplitterOrientation.Column)
			{
				if (key.Key == System.ConsoleKey.LeftArrow) delta = -step;
				else if (key.Key == System.ConsoleKey.RightArrow) delta = step;
			}
			else
			{
				if (key.Key == System.ConsoleKey.UpArrow) delta = -step;
				else if (key.Key == System.ConsoleKey.DownArrow) delta = step;
			}
			if (delta == 0) return false;
			ResizeSplitter(s, delta);
			Invalidate(Invalidation.Relayout);
			return true;
		}

		/// <summary>Handle an arrow key for the focused splitter. Returns true if consumed.</summary>
		internal bool TryHandleSplitterKey(System.ConsoleKeyInfo key)
		{
			var s = FocusedSplitter;
			return s != null && HandleSplitterKey(s, key);
		}

		/// <summary>Appends every not-yet-emitted COLUMN splitter whose boundary index is &lt;= <paramref name="maxBoundary"/>
		/// to the focusable Tab-stop list, in ascending boundary order, recording each in <paramref name="emitted"/>.
		/// Used during the row-0 pass to interleave column splitters right after the cell that reaches their boundary.</summary>
		internal void AppendColumnSplittersUpTo(List<IFocusableControl> result, int maxBoundary, HashSet<int> emitted)
		{
			foreach (var s in _splitters
				.Where(s => s.Orientation == GridSplitterOrientation.Column && IsSplitterTabStop(s)
					&& s.AfterIndex <= maxBoundary && !emitted.Contains(s.AfterIndex))
				.OrderBy(s => s.AfterIndex))
			{
				result.Add(s);
				emitted.Add(s.AfterIndex);
			}
		}

		/// <summary>Appends any COLUMN splitters not already emitted during the row-0 pass (ascending order),
		/// so every valid column splitter still appears exactly once even when its boundary lies past the last
		/// row-0 cell or no row-0 cells exist.</summary>
		internal void AppendRemainingColumnSplitters(List<IFocusableControl> result, HashSet<int> emitted)
		{
			foreach (var s in _splitters
				.Where(s => s.Orientation == GridSplitterOrientation.Column && IsSplitterTabStop(s)
					&& !emitted.Contains(s.AfterIndex))
				.OrderBy(s => s.AfterIndex))
			{
				result.Add(s);
				emitted.Add(s.AfterIndex);
			}
		}

		/// <summary>Appends the ROW splitter after boundary <paramref name="afterIndex"/> (if declared, visible
		/// and laid out) to the focusable Tab-stop list — once, after that row's cells.</summary>
		internal void AppendRowSplitterAfter(List<IFocusableControl> result, int afterIndex)
		{
			var s = _splitters.FirstOrDefault(s => s.Orientation == GridSplitterOrientation.Row
				&& s.AfterIndex == afterIndex && IsSplitterTabStop(s));
			if (s != null) result.Add(s);
		}

		// A splitter is a Tab stop when visible AND it has a painted handle (non-empty Bounds), which excludes
		// out-of-range / not-yet-laid-out handles. Programmatic FocusColumnSplitter does NOT use this gate.
		private static bool IsSplitterTabStop(GridSplitter s) => s.Visible && !s.Bounds.IsEmpty;

		internal bool HasAnyColumnSplitter => _splitters.Any(s => s.Orientation == GridSplitterOrientation.Column);
		internal bool HasAnyRowSplitter => _splitters.Any(s => s.Orientation == GridSplitterOrientation.Row);

		/// <summary>The effective column gap the layout uses: bumped to at least 1 when a column splitter
		/// exists so the handle has a gap to render in; otherwise the raw <see cref="ColumnGap"/>.</summary>
		internal int EffectiveColumnGap => (HasAnyColumnSplitter || ColumnGridlinesActive) ? System.Math.Max(1, ColumnGap) : ColumnGap;

		/// <summary>The effective row gap the layout uses: bumped to at least 1 when a row splitter
		/// exists so the handle has a gap to render in; otherwise the raw <see cref="RowGap"/>.</summary>
		internal int EffectiveRowGap => (HasAnyRowSplitter || RowGridlinesActive) ? System.Math.Max(1, RowGap) : RowGap;

		// AUTO-GAP SEAM: layout reads gaps via IGridSource; return effective (auto-gapped) values there.
		// The public ColumnGap/RowGap stay the raw user-set values; the layout sees the bumped ones.
		int IGridSource.ColumnGap => EffectiveColumnGap;
		int IGridSource.RowGap => EffectiveRowGap;

		// ---- Splitter colors (grid-level; null = theme/role default) ----
		private Color? _splitterColor;
		private Color? _splitterFocusedBackground;
		private Color? _splitterFocusedForeground;
		private Color? _splitterDraggingBackground;
		private Color? _splitterDraggingForeground;

		/// <summary>Idle splitter glyph colour. Null falls back to the role border colour, then the grid foreground.</summary>
		public Color? SplitterColor { get => _splitterColor; set => SetAppearance(ref _splitterColor, value); }

		/// <summary>Background highlight when a splitter is focused or hovered. Null uses the theme button-focused background.</summary>
		public Color? SplitterFocusedBackground { get => _splitterFocusedBackground; set => SetAppearance(ref _splitterFocusedBackground, value); }

		/// <summary>Glyph colour when a splitter is focused or hovered. Null uses the theme button-focused foreground.</summary>
		public Color? SplitterFocusedForeground { get => _splitterFocusedForeground; set => SetAppearance(ref _splitterFocusedForeground, value); }

		/// <summary>Background highlight while a splitter is being dragged. Null uses the theme button-focused background.</summary>
		public Color? SplitterDraggingBackground { get => _splitterDraggingBackground; set => SetAppearance(ref _splitterDraggingBackground, value); }

		/// <summary>Glyph colour while a splitter is being dragged. Null uses the theme button-focused foreground.</summary>
		public Color? SplitterDraggingForeground { get => _splitterDraggingForeground; set => SetAppearance(ref _splitterDraggingForeground, value); }

		// Splitter colours are fully THEME-DRIVEN and follow the grid's ColorRole — nothing is hardcoded.
		// The highlight is FOREGROUND-ONLY: the BACKGROUND is the SAME in every state (idle / focused / hover /
		// dragging) — only the glyph (║ / ═) colour brightens to signal focus/drag. No background swap, no inversion.
		//   * Background (all states): the idle background — Transparent by default; the public Splitter*Background
		//     properties still let a caller opt into a fixed fill, but it does NOT change between states.
		//   * Idle foreground   : the role border colour SHADED dimmer (Shade 0.25), so the resting handle reads
		//     as a quiet line in the grid's own hue.
		//   * Focused/dragging  : the FULL-BRIGHT role border (its Focused state is already tinted brighter), giving
		//     a clear dim→bright highlight on the SAME hue. When the grid has no role, idle falls to the grid
		//     foreground and focused to the theme accent (ButtonFocusedBackgroundColor — the bright accent colour
		//     itself, visible on every theme). We deliberately do NOT use ButtonFocusedForegroundColor: on most
		//     themes that is the dark text meant to sit ON the accent fill, so as a glyph on a transparent
		//     background it was invisible (only ModernGray's bright-cyan value showed it) — the original
		//     "dark on every theme except ModernGray" bug.
		// The public Splitter* overrides always win when set (caller opt-out of the theme defaults).
		private (Color fg, Color bg) ResolveSplitterColors(GridSplitter s)
		{
			var theme = Container?.GetConsoleWindowSystem?.Theme;

			// The background is constant across states (caller may pin it via either background override —
			// they are treated as one constant fill since the background never changes between states;
			// otherwise Transparent).
			Color bg = _splitterFocusedBackground ?? _splitterDraggingBackground ?? Color.Transparent;

			if (s is { IsHovered: true, IsDragging: false, HasFocus: false }
				&& (_splitterHoverForeground ?? (ColorRole == ColorRole.Default ? theme?.SplitterHoverForegroundColor : null)) is { } hoverFg)
				return (hoverFg, bg);

			if (s.IsDragging || s.HasFocus || s.IsHovered)
			{
				Color hiFg = (s.IsDragging ? _splitterDraggingForeground : _splitterFocusedForeground)
					?? ColorResolver.ColorRoleBorder(ColorRole, Container, Outline, ColorRoleState.Focused, ColorRoleMode)
					?? theme?.ButtonFocusedBackgroundColor   // the theme accent colour itself — bright on every theme
					?? ForegroundColor;
				return (hiFg, bg);
			}

			// Idle: the role border SHADED dimmer (same hue, quieter), or the grid foreground when no role.
			Color? roleBorder = ColorResolver.ColorRoleBorder(ColorRole, Container, Outline, ColorRoleState.Normal, ColorRoleMode);
			Color idleFg = _splitterColor
				?? (roleBorder.HasValue ? roleBorder.Value.Shade(ControlDefaults.GridSplitterIdleShade) : ForegroundColor);
			return (idleFg, bg);
		}

		/// <summary>True when the splitter is in a highlighted state (focused / hovered / dragging) — the glyph
		/// is drawn brighter AND bold so focus reads even when the brighten alone is subtle.</summary>
		private static bool IsSplitterHighlighted(GridSplitter s) => s.IsDragging || s.HasFocus || s.IsHovered;

		/// <summary>Writes one splitter glyph cell with the resolved colours and, when highlighted, a Bold
		/// decoration. Single writer for all three paint sites (column run, row run, crossing) — CLAUDE.md rule 1.</summary>
		private void WriteSplitterGlyph(CharacterBuffer buffer, int x, int y, char glyph, GridSplitter s, Color fg, Color bg)
		{
			var deco = IsSplitterHighlighted(s) ? TextDecoration.Bold : TextDecoration.None;
			buffer.SetCell(x, y, new Cell(glyph, fg, bg, deco));
		}

		/// <summary>
		/// Window-content-relative X (before adding bounds.X) of the boundary line after column <paramref name="n"/>:
		/// the gap's first cell plus half the gap, so a multi-cell gap CENTRES the line instead of hugging column n.
		/// Shared by splitter and gridline paint AND the splitter hit-test bounds, so the drawn glyph and the
		/// draggable rect always coincide. gap=1 → +0 (unchanged); gap=2 → +1; gap=3 → +1.
		/// </summary>
		private static int GapCentreColX(int[] colOffsets, int[] colSizes, int n, int columnGap)
			=> colOffsets[n] + colSizes[n] + columnGap / 2;

		/// <summary>Row counterpart of <see cref="GapCentreColX"/>: centred Y of the boundary line after row n.</summary>
		private static int GapCentreRowY(int[] rowOffsets, int[] rowSizes, int n, int rowGap)
			=> rowOffsets[n] + rowSizes[n] + rowGap / 2;

		// ---- Paint each splitter handle into its gap. Call from PaintDOM AFTER cells. ----
		internal void PaintSplitters(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect)
		{
			if (_splitters.Count == 0) return;
			var (colSizes, rowSizes, colOffsets, rowOffsets, _, _) = LayoutAlgorithm.LastArrangeMetrics;
			if (colSizes.Length == 0 || rowSizes.Length == 0) return;

			foreach (var s in _splitters)
			{
				if (s.Orientation == GridSplitterOrientation.Column)
					PaintColumnSplitter(buffer, bounds, clipRect, s, colSizes, rowSizes, colOffsets, rowOffsets);
				else
					PaintRowSplitter(buffer, bounds, clipRect, s, colSizes, rowSizes, colOffsets, rowOffsets);
			}

			// Resolve every crossing cell AFTER the straight runs, so whichever line wrote there last does
			// not decide what it looks like. See PaintSplitterCrossings.
			PaintSplitterCrossings(buffer, bounds, clipRect, colSizes, rowSizes, colOffsets, rowOffsets);
		}

		// FIX #3: a COLUMN splitter "after N" must NOT draw its glyph (║) at any row covered by a cell that col-spans
		// across the column-boundary N — that cell occupies the boundary and its own content/border owns it.
		private void PaintColumnSplitter(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, GridSplitter s,
			int[] colSizes, int[] rowSizes, int[] colOffsets, int[] rowOffsets)
		{
			if (s.AfterIndex < 0 || s.AfterIndex >= colSizes.Length - 1) { s.Bounds = Rectangle.Empty; return; }
			int n = s.AfterIndex;
			int columnGap = LayoutAlgorithm.LastArrangeMetrics.ColumnGap;
			int gapX = bounds.X + GapCentreColX(colOffsets, colSizes, n, columnGap);
			int topY = bounds.Y + rowOffsets[0];
			int botY = bounds.Y + rowOffsets[rowSizes.Length - 1] + rowSizes[rowSizes.Length - 1];
			var (fg, bg) = ResolveSplitterColors(s);

			bool drewAny = false;
			for (int r = 0; r < rowSizes.Length; r++)
			{
				bool blocked = ColumnBoundaryBlockedAtRow(n, r);
				// Draw the column glyph (║) across row r's y-range, and across the row gap after it ONLY
				// when a row splitter owns that gap - the junction pass then overwrites the crossing cell
				// with '╬'. Without a row splitter there is nothing to cross: running the line through the
				// gap would visually join two regions the grid does not connect, and no junction would ever
				// be drawn over it. Reported from LazyDotIDE, where hiding the bottom panel removes its row
				// splitter and the vertical ran on past the boundary.
				int rowTop = bounds.Y + rowOffsets[r];
				int rowEndExclusive = (r < rowSizes.Length - 1 && HasRowSplitterAfter(r))
					? bounds.Y + rowOffsets[r + 1]                  // include the row gap after r
					: bounds.Y + rowOffsets[r] + rowSizes[r];        // stop at the row's own edge
				if (blocked) continue;
				drewAny = true;
				for (int y = rowTop; y < rowEndExclusive && y < botY; y++)
				{
					if (gapX < clipRect.X || gapX >= clipRect.Right || y < clipRect.Y || y >= clipRect.Bottom) continue;
					WriteSplitterGlyph(buffer, gapX, y, ControlDefaults.GridColumnSplitterGlyph, s, fg, bg);
				}
			}

			// A splitter blocked across EVERY row draws no glyph at all — it is fully hidden behind a
			// col-spanning cell. Empty its Bounds so it is neither a Tab stop (IsSplitterTabStop) nor a
			// hit-target; an invisible handle must not be focusable or draggable.
			if (!drewAny) { s.Bounds = Rectangle.Empty; return; }

			// Record CONTROL-RELATIVE bounds (offsets only, no bounds.X/Y) for hit-testing. Kept as the FULL
			// boundary span even where the line was span-skipped — the whole boundary stays draggable.
			int relColX = GapCentreColX(colOffsets, colSizes, n, columnGap);
			s.Bounds = new Rectangle(relColX, rowOffsets[0], 1, System.Math.Max(0, botY - topY));
		}

		// FIX #3: a ROW splitter "after N" must NOT draw its glyph (═) in any column covered by a cell that row-spans
		// across the row-boundary N.
		private void PaintRowSplitter(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, GridSplitter s,
			int[] colSizes, int[] rowSizes, int[] colOffsets, int[] rowOffsets)
		{
			if (s.AfterIndex < 0 || s.AfterIndex >= rowSizes.Length - 1) { s.Bounds = Rectangle.Empty; return; }
			int n = s.AfterIndex;
			int rowGap = LayoutAlgorithm.LastArrangeMetrics.RowGap;
			int gapY = bounds.Y + GapCentreRowY(rowOffsets, rowSizes, n, rowGap);
			int leftX = bounds.X + colOffsets[0];
			int rightX = bounds.X + colOffsets[colSizes.Length - 1] + colSizes[colSizes.Length - 1];
			var (fg, bg) = ResolveSplitterColors(s);

			bool drewAny = false;
			for (int c = 0; c < colSizes.Length; c++)
			{
				bool blocked = RowBoundaryBlockedAtColumn(n, c);
				// Same rule as the column run, in the other axis: cross the column gap after c only when
				// a column splitter owns it, so a horizontal line never runs through a boundary that has
				// no handle and no junction.
				int colLeft = bounds.X + colOffsets[c];
				int colEndExclusive = (c < colSizes.Length - 1 && HasColumnSplitterAfter(c))
					? bounds.X + colOffsets[c + 1]                  // include the column gap after c
					: bounds.X + colOffsets[c] + colSizes[c];        // stop at the column's own edge
				if (blocked) continue;
				drewAny = true;
				for (int x = colLeft; x < colEndExclusive && x < rightX; x++)
				{
					if (gapY < clipRect.Y || gapY >= clipRect.Bottom || x < clipRect.X || x >= clipRect.Right) continue;
					WriteSplitterGlyph(buffer, x, gapY, ControlDefaults.GridRowSplitterGlyph, s, fg, bg);
				}
			}

			// A splitter blocked across EVERY column draws no glyph at all — fully hidden behind a row-spanning
			// cell. Empty its Bounds so it is neither a Tab stop nor a hit-target.
			if (!drewAny) { s.Bounds = Rectangle.Empty; return; }

			// Record CONTROL-RELATIVE bounds (offsets only, no bounds.X/Y) — FULL boundary, draggable everywhere.
			int relRowY = GapCentreRowY(rowOffsets, rowSizes, n, rowGap);
			s.Bounds = new Rectangle(colOffsets[0], relRowY, System.Math.Max(0, rightX - leftX), 1);
		}

		// A ROW boundary N is blocked at column c when some cell ROW-spans across N (Row<=N && Row+RowSpan-1>N) AND covers column c.
		private bool RowBoundaryBlockedAtColumn(int boundaryRow, int col)
		{
			foreach (var (_, p) in OrderedCells)
			{
				if (p.Row <= boundaryRow && p.Row + p.RowSpan - 1 > boundaryRow   // spans row-boundary N
					&& p.Col <= col && col < p.Col + p.ColSpan)                    // covers column col
					return true;
			}
			return false;
		}

		// A COLUMN boundary N is blocked at row r when some cell COL-spans across N (Col<=N && Col+ColSpan-1>N) AND covers row r.
		private bool ColumnBoundaryBlockedAtRow(int boundaryCol, int row)
		{
			foreach (var (_, p) in OrderedCells)
			{
				if (p.Col <= boundaryCol && p.Col + p.ColSpan - 1 > boundaryCol   // spans col-boundary N
					&& p.Row <= row && row < p.Row + p.RowSpan)                    // covers row row
					return true;
			}
			return false;
		}

		// Draw a T at every (column-splitter, row-splitter) crossing: the vertical boundary ENDS at the
		// horizontal one, so the junction is '╩', not a cross.
		//
		// '╬' was the obvious choice and was wrong in practice: it carries its vertical strokes the full
		// height of the cell while '═' sits high in its own, so the lower stroke hung below the line and
		// the vertical read as running straight through a boundary it stops at. The cells were always
		// right; the glyph was not. A T says what the layout actually does, and has no stroke below the
		// line to hang.
		private void PaintSplitterCrossings(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect,
			int[] colSizes, int[] rowSizes, int[] colOffsets, int[] rowOffsets)
		{
			foreach (var col in _splitters)
			{
				if (col.Orientation != GridSplitterOrientation.Column) continue;
				if (col.AfterIndex < 0 || col.AfterIndex >= colSizes.Length - 1) continue;
				int columnGap = LayoutAlgorithm.LastArrangeMetrics.ColumnGap;
				int gapX = bounds.X + GapCentreColX(colOffsets, colSizes, col.AfterIndex, columnGap);

				foreach (var row in _splitters)
				{
					if (row.Orientation != GridSplitterOrientation.Row) continue;
					if (row.AfterIndex < 0 || row.AfterIndex >= rowSizes.Length - 1) continue;
					int rowGap = LayoutAlgorithm.LastArrangeMetrics.RowGap;
					int gapY = bounds.Y + GapCentreRowY(rowOffsets, rowSizes, row.AfterIndex, rowGap);

					// The crossing cell sits in the column gap after col.AfterIndex and the row gap after
					// row.AfterIndex. A spanning cell only ever covers track cells, never the gap rows/cols,
					// so a real crossing in the gap is never span-blocked — draw the junction.
					if (gapX < clipRect.X || gapX >= clipRect.Right || gapY < clipRect.Y || gapY >= clipRect.Bottom) continue;
					// The crossing follows whichever handle is highlighted (so it bolds/brightens with the
					// active drag/focus), else the row handle's idle colour.
					var active = IsSplitterHighlighted(col) ? col : row;
					var (fg, bg) = ResolveSplitterColors(active);

					// Which glyph depends on which of the four arms actually carry a line here.
					// A fixed cross or a fixed T both draw arms into space: at the edge of a row
					// splitter that is blocked under a spanning cell, the horizontal runs one way
					// only, and a cross put a stub into the blocked side while a T cut the
					// vertical that carried on below.
					//
					// The row splitter is drawn in the columns it is not blocked at, so the
					// horizontal reaches LEFT from the crossing when the column before the
					// boundary is unblocked, and RIGHT when the column after it is. The column
					// splitter is drawn in the rows it is not blocked at, likewise above and below.
					bool up = !ColumnBoundaryBlockedAtRow(col.AfterIndex, row.AfterIndex);
					bool down = !ColumnBoundaryBlockedAtRow(col.AfterIndex, row.AfterIndex + 1);
					bool left = !RowBoundaryBlockedAtColumn(row.AfterIndex, col.AfterIndex);
					bool right = !RowBoundaryBlockedAtColumn(row.AfterIndex, col.AfterIndex + 1);

					// Reuses the gridline resolver, which already maps four arms onto the cross,
					// tee and corner of a BoxChars set. Splitters draw double-line, so it gets
					// BoxChars.Double; a single-line caller would get the single-line set from the
					// same table, so the two stay in step by construction.
					char glyph = ResolveJunctionGlyph(Drawing.BoxChars.Double, up, down, left, right);

					WriteSplitterGlyph(buffer, gapX, gapY, glyph, active, fg, bg);
				}
			}
		}

		// ---- Mouse drag + capture / no-focus-leak ----

		private GridSplitter? _activeDragSplitter;
		private int _dragStartCoord;
		private SplitTracks? _dragStart;
		private int _lastDragWindowCoord;

		/// <summary>
		/// Handles a mouse event for splitter drag, replicating SplitterControl's capture technique:
		/// returning <c>true</c> on Button1Pressed over a handle makes the window dispatcher capture this grid
		/// and route the whole press→drag→release here (bypassing hit-test), so a drag never bleeds focus/clicks
		/// into the cells under the cursor. While a drag is active, ALL frames are consumed without falling
		/// through to cell routing. Returns <c>false</c> only when no splitter is involved (so normal cell
		/// routing proceeds). Uses <c>args.Position</c> (control-relative) for hit-testing and
		/// <c>args.WindowPosition</c> for the resize delta (the handle moves as it resizes, so its own
		/// position is unreliable).
		/// </summary>
		internal bool TryHandleSplitterMouse(MouseEventArgs args)
		{
			UpdateSplitterHover(args);

			// Ignore synthetic enter/leave so they don't start or perturb a drag.
			if (args.HasAnyFlag(MouseFlags.MouseEnter, MouseFlags.MouseLeave))
				return false;

			int WinCoordFor(GridSplitter s) =>
				s.Orientation == GridSplitterOrientation.Column ? args.WindowPosition.X : args.WindowPosition.Y;

			// A press that is not motion starts something new: the release of the last drag went elsewhere,
			// to a dialog that opened over it for one.
			if (args.HasFlag(MouseFlags.Button1Pressed)
				&& !args.HasAnyFlag(MouseFlags.ReportMousePosition, MouseFlags.Button1Dragged)
				&& _activeDragSplitter != null)
			{
				EndSplitterDrag();
			}

			if (_activeDragSplitter != null)
			{
				if (args.HasFlag(MouseFlags.Button1Released))
				{
					EndSplitterDrag();
					Invalidate(Invalidation.Repaint);
					args.Handled = true;
					return true;
				}
				if (args.HasAnyFlag(MouseFlags.Button1Dragged, MouseFlags.Button1Pressed))
				{
					int current = WinCoordFor(_activeDragSplitter);
					if (current != _lastDragWindowCoord)
					{
						// From where the drag began, not from the last move: past a limit the pointer goes on
						// without the handle, and the handle waits for it to come back.
						if (_dragStart != null)
							ResizeTracks(_dragStart, current - _dragStartCoord);
						_lastDragWindowCoord = current;
					}
					Invalidate(Invalidation.Relayout);
					args.Handled = true;
					return true;
				}
				// Any other frame during an active drag is still consumed (no cell fall-through).
				args.Handled = true;
				return true;
			}

			if (args.HasFlag(MouseFlags.Button1Pressed))
			{
				var hit = _splitters.FirstOrDefault(s => HandleHitTest(s, args.Position));
				if (hit != null)
				{
					_activeDragSplitter = hit;
					hit.IsDragging = true;
					// Pressing a handle focuses the splitter itself (it IS focusable now), so it becomes the
					// keyboard target and shows the focused highlight. Clicking a cell/empty later moves focus
					// off it via normal focus handling, clearing the highlight automatically.
					this.GetParentWindow()?.FocusManager.SetFocus(hit, FocusReason.Mouse);
					_dragStartCoord = _lastDragWindowCoord = WinCoordFor(hit);
					_dragStart = TracksOf(hit);
					Invalidate(Invalidation.Repaint);
					args.Handled = true;
					return true;
				}
			}
			return false;
		}

		private static bool HandleHitTest(GridSplitter s, Point controlRelative)
		{
			if (s.Bounds.IsEmpty) return false;
			return controlRelative.X >= s.Bounds.X && controlRelative.X < s.Bounds.Right
				&& controlRelative.Y >= s.Bounds.Y && controlRelative.Y < s.Bounds.Bottom;
		}

		/// <summary>Applies a cell <paramref name="deltaCells"/> resize to the two tracks adjacent to splitter
		/// <paramref name="s"/> via <see cref="GridSplitterResize.ApplyResize"/>. Mutating a definition list
		/// entry auto-invalidates layout through the GridDefinitionList changed callback.</summary>
		internal bool ResizeSplitter(GridSplitter s, int deltaCells)
		{
			var tracks = TracksOf(s);
			if (tracks == null) return false;
			ResizeTracks(tracks, deltaCells);
			return true;
		}

		/// <summary>The tracks on both sides of a splitter as they are now: what a resize starts from.</summary>
		private sealed record SplitTracks(IList<GridLength> Definitions, int[] Sizes, int First, GridLength A, GridLength B);

		private SplitTracks? TracksOf(GridSplitter s)
		{
			var (colSizes, rowSizes, _, _, _, _) = LayoutAlgorithm.LastArrangeMetrics;
			bool isColumn = s.Orientation == GridSplitterOrientation.Column;
			IList<GridLength> definitions = isColumn ? ColumnDefinitions : RowDefinitions;
			int[] sizes = isColumn ? colSizes : rowSizes;

			int i = s.AfterIndex;
			if (i < 0 || i >= definitions.Count - 1 || i >= sizes.Length - 1) return null;
			return new SplitTracks(definitions, sizes, i, definitions[i], definitions[i + 1]);
		}

		private static void ResizeTracks(SplitTracks start, int deltaCells)
		{
			// Tracks removed since the drag began leave nothing to resize.
			int i = start.First;
			if (i + 1 >= start.Definitions.Count) return;

			var (a, b) = GridSplitterResize.ApplyResize(start.A, start.B, deltaCells, start.Sizes[i], start.Sizes[i + 1]);
			ApplySplit(start.Definitions, start.Sizes, i, a, b);
		}

		/// <summary>
		/// Stores a resized pair. A star track shares its space with every other star track, so when the
		/// pair's fixed track changes, its star is reweighted to take the whole difference: the others keep
		/// their size and the edge lands where it was dragged.
		/// </summary>
		private static void ApplySplit(IList<GridLength> tracks, IReadOnlyList<int> sizes, int first, GridLength a, GridLength b)
		{
			int star = a.Type == GridUnitType.Star ? first : first + 1;
			int other = star == first ? first + 1 : first;
			var (starTrack, fixedTrack) = star == first ? (a, b) : (b, a);

			if (starTrack.Type == GridUnitType.Star && fixedTrack.Type == GridUnitType.Fixed)
			{
				double otherWeight = 0;
				int otherSize = 0;
				for (int i = 0; i < tracks.Count && i < sizes.Count; i++)
				{
					if (i == star || tracks[i].Type != GridUnitType.Star) continue;
					otherWeight += tracks[i].Weight;
					otherSize += sizes[i];
				}

				double size = sizes[star] + sizes[other] - fixedTrack.Value;
				if (otherSize > 0 && otherWeight > 0 && size > 0)
					starTrack = GridLength.Star(otherWeight * size / otherSize, starTrack.Min, starTrack.Max);
			}

			tracks[star] = starTrack;
			tracks[other] = fixedTrack;
		}

		/// <summary>Test-only: absolute screen X of a column splitter handle (window border + grid origin + handle).</summary>
		internal int GetColumnSplitterScreenX(int afterIndex, Window window)
		{
			var s = _splitters.FirstOrDefault(x => x.Matches(GridSplitterOrientation.Column, afterIndex));
			return s == null ? -1 : window.Left + 1 + ActualX + s.Bounds.X;
		}

		/// <summary>Test-only: absolute screen Y of a row splitter handle.</summary>
		internal int GetRowSplitterScreenY(int afterIndex, Window window)
		{
			var s = _splitters.FirstOrDefault(x => x.Matches(GridSplitterOrientation.Row, afterIndex));
			return s == null ? -1 : window.Top + 1 + ActualY + s.Bounds.Y;
		}

		internal GridSplitter GetColumnSplitterForTest(int afterIndex)
			=> _splitters.First(s => s.Matches(GridSplitterOrientation.Column, afterIndex));

		internal GridSplitter GetRowSplitterForTest(int afterIndex)
			=> _splitters.First(s => s.Matches(GridSplitterOrientation.Row, afterIndex));

		/// <summary>Test-only: the (fg, bg) the given splitter would paint with in its current state.</summary>
		internal (Color fg, Color bg) GetSplitterColorsForTest(GridSplitter s) => ResolveSplitterColors(s);

		internal int GetColumnArrangedSizeForTest(int index)
		{
			var m = LayoutAlgorithm.LastArrangeMetrics;
			return index < m.ColSizes.Length ? m.ColSizes[index] : -1;
		}

		internal int GetRowArrangedSizeForTest(int index)
		{
			var m = LayoutAlgorithm.LastArrangeMetrics;
			return index < m.RowSizes.Length ? m.RowSizes[index] : -1;
		}
	}
}
