// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Layout
{
	/// <summary>
	/// Represents a change to a single cell in the buffer.
	/// </summary>
	public readonly record struct CellChange(int X, int Y, Cell Cell);

	/// <summary>
	/// Immutable snapshot of a CharacterBuffer at a point in time.
	/// </summary>
	/// <param name="Width">The width of the captured buffer.</param>
	/// <param name="Height">The height of the captured buffer.</param>
	/// <param name="Cells">The deep copy of all cells in the buffer.</param>
	public readonly record struct BufferSnapshot(int Width, int Height, Cell[,] Cells)
	{
		/// <summary>
		/// Gets the cell at the specified position.
		/// </summary>
		/// <param name="x">The X coordinate.</param>
		/// <param name="y">The Y coordinate.</param>
		/// <returns>The cell at the specified position.</returns>
		/// <exception cref="ArgumentOutOfRangeException">Thrown when position is out of bounds.</exception>
		public Cell GetCell(int x, int y)
		{
			if (x < 0 || x >= Width || y < 0 || y >= Height)
				throw new ArgumentOutOfRangeException($"Position ({x}, {y}) is out of bounds");
			return Cells[x, y];
		}
	}

	/// <summary>
	/// A 2D buffer of character cells for rendering.
	/// Supports double-buffering for efficient diff-based output.
	/// </summary>
	public class CharacterBuffer
	{
		private Cell[,] _cells;
		private Cell[,]? _previousCells;
		private readonly Color _defaultBackground;
		private LayoutRect _dirtyRegion = LayoutRect.Empty;

		// Where writes land. The whole buffer, except while a control is painting.
		private LayoutRect _writeClip;

		// Diagnostics support (optional, for testing and debugging)
		private Diagnostics.RenderingDiagnostics? _diagnostics;

		/// <summary>
		/// Gets or sets the diagnostics system for capturing rendering metrics.
		/// </summary>
		public Diagnostics.RenderingDiagnostics? Diagnostics
		{
			get => _diagnostics;
			set => _diagnostics = value;
		}

		/// <summary>
		/// Gets the width of the buffer.
		/// </summary>
		public int Width { get; private set; }

		/// <summary>
		/// Gets the height of the buffer.
		/// </summary>
		public int Height { get; private set; }

		/// <summary>
		/// Gets the bounds of this buffer as a rectangle.
		/// </summary>
		public LayoutRect Bounds => new(0, 0, Width, Height);

		/// <summary>
		/// Gets the size of this buffer.
		/// </summary>
		public LayoutSize Size => new(Width, Height);

		/// <summary>
		/// Creates a new character buffer with the specified dimensions.
		/// </summary>
		public CharacterBuffer(int width, int height, Color? defaultBackground = null)
		{
			Width = width;
			Height = height;
			_defaultBackground = defaultBackground ?? Color.Black;
			_writeClip = Bounds;
			_cells = new Cell[width, height];
			Clear(_defaultBackground);
		}

		/// <summary>
		/// Resizes the buffer, preserving content where possible.
		/// </summary>
		public void Resize(int newWidth, int newHeight)
		{
			if (newWidth == Width && newHeight == Height)
				return;

			var newCells = new Cell[newWidth, newHeight];

			// Initialize with blanks
			for (int y = 0; y < newHeight; y++)
			{
				for (int x = 0; x < newWidth; x++)
				{
					newCells[x, y] = Cell.BlankWithBackground(_defaultBackground);
					newCells[x, y].Dirty = true;
				}
			}

			// Copy existing content
			int copyWidth = Math.Min(Width, newWidth);
			int copyHeight = Math.Min(Height, newHeight);
			for (int y = 0; y < copyHeight; y++)
			{
				for (int x = 0; x < copyWidth; x++)
				{
					newCells[x, y] = _cells[x, y];
					newCells[x, y].Dirty = true;
				}

				// A glyph whose second column was cut off
				if (copyWidth < Width && _cells[copyWidth, y].IsWideContinuation)
					newCells[copyWidth - 1, y] = Blanked(newCells[copyWidth - 1, y]);
			}

			Width = newWidth;
			Height = newHeight;
			_cells = newCells;
			_previousCells = null; // Force full redraw
			_dirtyRegion = Bounds;
			_writeClip = Bounds;
		}

		/// <summary>
		/// Narrows where writes land to the part of <paramref name="area"/> inside the current
		/// limit, and returns the previous limit for <see cref="RestoreWriteClip"/>.
		/// </summary>
		internal LayoutRect NarrowWriteClip(LayoutRect area)
		{
			var previous = _writeClip;
			_writeClip = previous.Intersect(area);
			return previous;
		}

		/// <summary>Puts back a limit returned by <see cref="NarrowWriteClip"/>.</summary>
		internal void RestoreWriteClip(LayoutRect previous) => _writeClip = previous.Intersect(Bounds);

		private bool CanWrite(int x, int y) =>
			x >= _writeClip.X && x < _writeClip.Right && y >= _writeClip.Y && y < _writeClip.Bottom;

		/// <summary>
		/// True for half of a wide glyph whose other half falls outside the area being painted.
		/// </summary>
		private bool IsCutByWriteClip(int x, Cell cell) =>
			(cell.IsWideContinuation && x == _writeClip.X && x > 0)
			|| (x == _writeClip.Right - 1 && x < Width - 1 && IsWideLead(cell));

		/// <summary>
		/// Gets the cell at the specified position.
		/// </summary>
		public Cell GetCell(int x, int y)
		{
			if (x < 0 || x >= Width || y < 0 || y >= Height)
				return Cell.Blank;
			return _cells[x, y];
		}

		/// <summary>
		/// Cleans up wide character pairs when overwriting a cell.
		/// If the target cell is a continuation (right half of a wide char), clears the wide char at x-1.
		/// If the target cell is the first half of a wide char, clears the continuation at x+1.
		/// </summary>
		private void CleanupWideCharAt(int x, int y)
		{
			ref var target = ref _cells[x, y];

			// Overwriting a continuation cell: clear the wide char to the left
			if (target.IsWideContinuation && x > 0)
			{
				ref var left = ref _cells[x - 1, y];
				left.Character = new Rune(' ');
				left.IsWideContinuation = false;
				left.Dirty = true;
				ExpandDirtyRegion(x - 1, y);
			}

			// Overwriting the first half of a wide char: clear the continuation to the right
			if (!target.IsWideContinuation && x + 1 < Width && _cells[x + 1, y].IsWideContinuation)
			{
				ref var right = ref _cells[x + 1, y];
				right.Character = new Rune(' ');
				right.IsWideContinuation = false;
				right.Dirty = true;
				ExpandDirtyRegion(x + 1, y);
			}
		}

		private void ExpandDirtyRegion(int x, int y)
		{
			if (_dirtyRegion.IsEmpty)
			{
				_dirtyRegion = new LayoutRect(x, y, 1, 1);
			}
			else
			{
				int minX = Math.Min(_dirtyRegion.X, x);
				int minY = Math.Min(_dirtyRegion.Y, y);
				int maxX = Math.Max(_dirtyRegion.Right, x + 1);
				int maxY = Math.Max(_dirtyRegion.Bottom, y + 1);
				_dirtyRegion = new LayoutRect(minX, minY, maxX - minX, maxY - minY);
			}
		}

		/// <summary>
		/// Sets a narrow (width-1) cell at the specified position.
		/// Clears IsWideContinuation, Combiners, and Decorations.
		/// Do NOT use for cells from MarkupParser.Parse — use SetCell(Cell) instead to preserve flags.
		/// </summary>
		public void SetNarrowCell(int x, int y, char character, Color foreground, Color background)
			=> SetNarrowCell(x, y, char.IsSurrogate(character) ? new Rune('\uFFFD') : new Rune(character), foreground, background);

		/// <summary>
		/// Sets a narrow (width-1) cell at the specified position with a Rune character.
		/// Clears IsWideContinuation, Combiners, and Decorations.
		/// Do NOT use for cells from MarkupParser.Parse — use SetCell(Cell) instead to preserve flags.
		/// Both <paramref name="foreground"/> and <paramref name="background"/> participate in alpha blending.
		/// </summary>
		public void SetNarrowCell(int x, int y, Rune character, Color foreground, Color background)
		{
			System.Diagnostics.Debug.Assert(!TextSanitizer.IsUnsafeRune(character),
				$"Unsafe rune U+{character.Value:X4} passed to SetNarrowCell");

			if (!CanWrite(x, y))
				return;

			CleanupWideCharAt(x, y);

			background = Color.Blend(background, _cells[x, y].Background);
			foreground = Color.Blend(foreground, background);

			ref var cell = ref _cells[x, y];
			if (cell.Character != character ||
				!cell.Foreground.Equals(foreground) ||
				!cell.Background.Equals(background) ||
				cell.Decorations != TextDecoration.None ||
				cell.IsWideContinuation ||
				cell.Combiners != null)
			{
				cell.Character = character;
				cell.Foreground = foreground;
				cell.Background = background;
				cell.Decorations = TextDecoration.None;
				cell.IsWideContinuation = false;
				cell.Combiners = null;
				cell.Dirty = true;

				ExpandDirtyRegion(x, y);
			}
		}

		/// <summary>
		/// Sets a cell at the specified position, preserving all attributes including decorations.
		/// Both <see cref="Cell.Foreground"/> and <see cref="Cell.Background"/> participate in alpha blending.
		/// </summary>
		public void SetCell(int x, int y, Cell cell)
		{
			if (!CanWrite(x, y))
				return;

			if (IsCutByWriteClip(x, cell))
				cell = Blanked(cell);

			CleanupWideCharAt(x, y);

			ref var existing = ref _cells[x, y];
			var resolvedBg = Color.Blend(cell.Background, existing.Background);
			var resolvedFg = Color.Blend(cell.Foreground, resolvedBg);
			if (existing.Character != cell.Character ||
				!existing.Foreground.Equals(resolvedFg) ||
				!existing.Background.Equals(resolvedBg) ||
				existing.Decorations != cell.Decorations ||
				existing.IsWideContinuation != cell.IsWideContinuation ||
				existing.Combiners != cell.Combiners)
			{
				existing.Character = cell.Character;
				existing.Foreground = resolvedFg;
				existing.Background = resolvedBg;
				existing.Decorations = cell.Decorations;
				existing.IsWideContinuation = cell.IsWideContinuation;
				existing.Combiners = cell.Combiners;
				existing.Dirty = true;

				ExpandDirtyRegion(x, y);
			}
		}

		/// <summary>
		/// Writes a pre-composited cell directly without alpha blending or wide-character cleanup.
		/// Used by the compositor to write cells whose colors have already been resolved.
		/// </summary>
		public void SetCellDirect(int x, int y, Cell cell)
		{
			if (!CanWrite(x, y))
				return;

			ref var existing = ref _cells[x, y];
			existing.Character = cell.Character;
			existing.Foreground = cell.Foreground;
			existing.Background = cell.Background;
			existing.Decorations = cell.Decorations;
			existing.IsWideContinuation = cell.IsWideContinuation;
			existing.Combiners = cell.Combiners;
			existing.Dirty = true;
			ExpandDirtyRegion(x, y);
		}

		/// <summary>
		/// Updates only the foreground and background colors of a cell without modifying
		/// the character, decorations, wide-char flags, or combiners.
		/// Does not trigger wide-character cleanup — safe for overlay effects (flash, fade)
		/// that blend colors without changing cell content.
		/// </summary>
		public void SetCellColors(int x, int y, Color foreground, Color background)
		{
			if (!CanWrite(x, y))
				return;

			ref var existing = ref _cells[x, y];
			if (!existing.Foreground.Equals(foreground) || !existing.Background.Equals(background))
			{
				existing.Foreground = foreground;
				existing.Background = background;
				existing.Dirty = true;
				ExpandDirtyRegion(x, y);
			}
		}

		/// <summary>
		/// Writes a string at the specified position with the given colors.
		/// Wide characters occupy 2 columns with a continuation cell for the right half.
		/// When <paramref name="sanitize"/> is true (default), control characters and
		/// BiDi overrides are replaced with U+FFFD to prevent terminal escape injection.
		/// </summary>
		/// <param name="x">Column position.</param>
		/// <param name="y">Row position.</param>
		/// <param name="text">The text to write.</param>
		/// <param name="foreground">Foreground color.</param>
		/// <param name="background">Background color.</param>
		/// <param name="sanitize">
		/// When true, filters unsafe runes. Set to false only for framework-internal
		/// strings (borders, scrollbar glyphs) that are known safe. Must never be false
		/// for application-supplied text.
		/// </param>
		public void WriteString(int x, int y, string text, Color foreground, Color background, bool sanitize = true)
		{
			if (y < 0 || y >= Height || string.IsNullOrEmpty(text))
				return;

			int cx = x;
			Rune? lastBase = null;
			foreach (var rune in text.EnumerateRunes())
			{
				var current = rune;
				if (sanitize && TextSanitizer.IsUnsafeRune(current))
					current = TextSanitizer.ReplacementCharacter;

				int runeWidth = UnicodeWidth.GetRuneWidth(current);

				if (runeWidth == 0)
				{
					// Zero-width: attach to previous cell as combiner only if safe
					if (!sanitize || TextSanitizer.IsSafeCombiner(current))
						AttachZeroWidth(ref cx, y, current, ref lastBase, foreground, background, Bounds);
					continue;
				}

				lastBase = current;
				if (runeWidth == 2)
				{
					// Wide char needs 2 columns
					if (cx >= 0 && cx + 1 < Width)
					{
						SetCell(cx, y, new Cell(current, foreground, background));
						var cont = new Cell(' ', foreground, background) { IsWideContinuation = true, Dirty = true };
						SetCell(cx + 1, y, cont);
					}
					else if (cx >= 0 && cx < Width)
					{
						// No room for continuation — write space instead
						SetNarrowCell(cx, y, ' ', foreground, background);
					}
					cx += 2;
				}
				else
				{
					if (cx >= 0 && cx < Width)
					{
						SetCell(cx, y, new Cell(current, foreground, background));
					}
					cx++;
				}
			}
		}

		/// <summary>
		/// Attaches a zero-width rune to the glyph before <paramref name="cx"/>, advancing it when a
		/// variation selector widens that glyph to a second column.
		/// </summary>
		/// <param name="cx">The next column to be written.</param>
		/// <param name="y">The row, inside <paramref name="clip"/>.</param>
		/// <param name="rune">The zero-width rune.</param>
		/// <param name="lastBase">The glyph written last, whether or not it was visible.</param>
		/// <param name="foreground">Foreground color of the text.</param>
		/// <param name="background">Background color of the text.</param>
		/// <param name="clip">The columns that may be touched, inside the buffer.</param>
		private void AttachZeroWidth(ref int cx, int y, Rune rune, ref Rune? lastBase,
			Color foreground, Color background, LayoutRect clip)
		{
			// Skip past a continuation cell to find the base cell
			int baseX = cx - 1;
			if (clip.Contains(baseX, y) && _cells[baseX, y].IsWideContinuation)
				baseX--;
			bool baseVisible = clip.Contains(baseX, y);

			var glyph = lastBase ?? (baseVisible ? _cells[baseX, y].Character : new Rune(' '));

			// VS16 widens certain emoji from 1→2 columns
			if (UnicodeWidth.IsVS16(rune) && UnicodeWidth.IsVs16Widened(glyph) && !UnicodeWidth.IsWideRune(glyph))
			{
				bool secondVisible = clip.Contains(cx, y);

				// Without room for its second column the glyph stays narrow: the selector would make the
				// terminal draw it over the neighbouring cell.
				if (baseVisible && secondVisible)
				{
					AppendCombinerAt(baseX, y, rune);
					SetCell(cx, y, new Cell(' ', foreground, background) { IsWideContinuation = true });
				}
				else if (secondVisible)
				{
					SetNarrowCell(cx, y, ' ', foreground, background);
				}

				cx++;
				lastBase = new Rune(' '); // widened once; a repeated selector does not widen it again
				return;
			}

			if (baseVisible)
				AppendCombinerAt(baseX, y, rune);
		}

		internal void AppendCombinerAt(int x, int y, Rune rune)
		{
			if (!CanWrite(x, y))
				return;

			ref var cell = ref _cells[x, y];
			cell.AppendCombiner(rune);
			cell.Dirty = true;
			ExpandDirtyRegion(x, y);
		}

		/// <summary>Whether a cell is the left half of a two-column glyph.</summary>
		private static bool IsWideLead(Cell cell) =>
			!cell.IsWideContinuation
			&& (UnicodeWidth.IsWideRune(cell.Character)
				|| (cell.Combiners?.Contains('\uFE0F') == true && UnicodeWidth.IsVs16Widened(cell.Character)));

		/// <summary>A cell's colours with nothing in it, for half of a glyph that cannot be shown whole.</summary>
		private static Cell Blanked(Cell cell)
		{
			cell.Character = new Rune(' ');
			cell.IsWideContinuation = false;
			cell.Combiners = null;
			return cell;
		}

		/// <summary>
		/// Writes a string at the specified position, clipped to the specified rectangle.
		/// Wide characters that straddle clip boundaries are replaced with a space.
		/// When <paramref name="sanitize"/> is true (default), control characters and
		/// BiDi overrides are replaced with U+FFFD to prevent terminal escape injection.
		/// </summary>
		public void WriteStringClipped(int x, int y, string text, Color foreground, Color background, LayoutRect clipRect, bool sanitize = true)
		{
			// The caller's clip may reach outside the buffer; nothing below may.
			var clip = clipRect.Intersect(Bounds);
			if (clip.IsEmpty || y < clip.Y || y >= clip.Bottom || string.IsNullOrEmpty(text))
				return;

			int cx = x;
			Rune? lastBase = null;
			foreach (var rune in text.EnumerateRunes())
			{
				var current = rune;
				if (sanitize && TextSanitizer.IsUnsafeRune(current))
					current = TextSanitizer.ReplacementCharacter;

				int runeWidth = UnicodeWidth.GetRuneWidth(current);

				if (runeWidth == 0)
				{
					// Zero-width: attach to previous cell as combiner only if safe
					if (!sanitize || TextSanitizer.IsSafeCombiner(current))
						AttachZeroWidth(ref cx, y, current, ref lastBase, foreground, background, clip);
					continue;
				}

				lastBase = current;
				if (runeWidth == 2)
				{
					bool firstInClip = cx >= clipRect.X && cx < clipRect.Right && cx >= 0 && cx < Width;
					bool secondInClip = cx + 1 >= clipRect.X && cx + 1 < clipRect.Right && cx + 1 >= 0 && cx + 1 < Width;

					if (firstInClip && secondInClip)
					{
						// Both columns in clip — write wide char + continuation
						SetCell(cx, y, new Cell(current, foreground, background));
						var cont = new Cell(' ', foreground, background) { IsWideContinuation = true, Dirty = true };
						SetCell(cx + 1, y, cont);
					}
					else if (firstInClip)
					{
						// Only first column in clip — can't show half a wide char
						SetNarrowCell(cx, y, ' ', foreground, background);
					}
					else if (secondInClip)
					{
						// Only second column in clip — can't show half a wide char
						SetNarrowCell(cx + 1, y, ' ', foreground, background);
					}
					cx += 2;
				}
				else
				{
					if (cx >= clipRect.X && cx < clipRect.Right && cx >= 0 && cx < Width)
					{
						SetCell(cx, y, new Cell(current, foreground, background));
					}
					cx++;
				}
			}
		}

		/// <summary>
		/// Writes cells from an enumerable.
		/// Continuation cells (from MarkupParser) are written as-is without additional wide-char processing.
		/// </summary>
		public void WriteCells(int x, int y, IEnumerable<Cell> cells)
		{
			if (y < 0 || y >= Height)
				return;

			int cx = x;
			foreach (var cell in cells)
			{
				System.Diagnostics.Debug.Assert(
					!Helpers.TextSanitizer.IsUnsafeRune(cell.Character),
					$"Unsafe rune U+{cell.Character.Value:X4} in cell passed to WriteCells");

				if (cx >= 0 && cx < Width)
				{
					SetCell(cx, y, cell);
				}
				cx++;
			}
		}

		/// <summary>
		/// Writes cells clipped to a rectangle.
		/// Wide characters that straddle clip boundaries are replaced with a space.
		/// </summary>
		public void WriteCellsClipped(int x, int y, IEnumerable<Cell> cells, LayoutRect clipRect)
		{
			if (y < clipRect.Y || y >= clipRect.Bottom) return;
			using var iterator = cells.GetEnumerator();
			WriteCellsClippedCore(x, y, iterator, clipRect);
		}

		internal void WriteTextRowClipped(int x, int y, Parsing.PaintedTextRow row, LayoutRect clipRect)
		{
			int from = (int)Math.Clamp((long)Math.Max(0, clipRect.X) - x - 1, 0, row.Count);
			int to = (int)Math.Clamp((long)Math.Min(Width, clipRect.Right) - x + 1, from, row.Count);
			var iterator = row.GetEnumerator(from, to);
			WriteCellsClippedCore(x + from, y, iterator, clipRect);
		}

		private void WriteCellsClippedCore<TEnumerator>(int x, int y, TEnumerator iterator, LayoutRect clipRect)
			where TEnumerator : IEnumerator<Cell>
		{
			if (y < clipRect.Y || y >= clipRect.Bottom)
				return;

			int cx = x;
			Cell? pendingWideChar = null;

			while (iterator.MoveNext())
			{
				var cell = iterator.Current;
				System.Diagnostics.Debug.Assert(
					!Helpers.TextSanitizer.IsUnsafeRune(cell.Character),
					$"Unsafe rune U+{cell.Character.Value:X4} in cell passed to WriteCellsClipped");

				if (cell.IsWideContinuation && pendingWideChar.HasValue)
				{
					// This is the continuation of a wide char
					bool firstInClip = (cx - 1) >= clipRect.X && (cx - 1) < clipRect.Right && (cx - 1) >= 0 && (cx - 1) < Width;
					bool secondInClip = cx >= clipRect.X && cx < clipRect.Right && cx >= 0 && cx < Width;

					if (firstInClip && secondInClip)
					{
						SetCell(cx - 1, y, pendingWideChar.Value);
						SetCell(cx, y, cell);
					}
					else if (firstInClip)
					{
						// Only first column visible — replace with space
						SetCell(cx - 1, y, Blanked(pendingWideChar.Value));
					}
					else if (secondInClip)
					{
						// Only second column visible — replace with space
						SetCell(cx, y, Blanked(cell));
					}

					pendingWideChar = null;
					cx++;
					continue;
				}

				// If we had a pending wide char without a continuation, write it as space
				if (pendingWideChar.HasValue)
				{
					int prevCx = cx - 1;
					if (prevCx >= clipRect.X && prevCx < clipRect.Right && prevCx >= 0 && prevCx < Width)
					{
						SetCell(prevCx, y, Blanked(pendingWideChar.Value));
					}
					pendingWideChar = null;
				}

				// Check if this is a wide character (non-continuation cell with wide char)
				if (IsWideLead(cell))
				{
					pendingWideChar = cell;
					cx++;
					continue;
				}

				if (cx >= clipRect.X && cx < clipRect.Right && cx >= 0 && cx < Width && y >= 0 && y < Height)
				{
					SetCell(cx, y, cell);
				}
				cx++;
			}

			// Handle trailing pending wide char
			if (pendingWideChar.HasValue)
			{
				int prevCx = cx - 1;
				if (prevCx >= clipRect.X && prevCx < clipRect.Right && prevCx >= 0 && prevCx < Width)
				{
					SetCell(prevCx, y, Blanked(pendingWideChar.Value));
				}
			}
		}

		/// <summary>
		/// Fills a rectangle with the specified character and colors.
		/// </summary>
		public void FillRect(LayoutRect rect, char character, Color foreground, Color background)
			=> FillRect(rect, new Rune(character), foreground, background);

		/// <summary>
		/// Fills a rectangle with the specified Rune character and colors.
		/// </summary>
		public void FillRect(LayoutRect rect, Rune character, Color foreground, Color background)
		{
			var clipped = rect.Intersect(Bounds);
			if (clipped.IsEmpty)
				return;

			for (int y = clipped.Y; y < clipped.Bottom; y++)
			{
				for (int x = clipped.X; x < clipped.Right; x++)
				{
					SetNarrowCell(x, y, character, foreground, background);
				}
			}
		}

		/// <summary>
		/// Fills a rectangle with spaces using the specified background color.
		/// </summary>
		public void FillRect(LayoutRect rect, Color background)
		{
			FillRect(rect, ' ', Color.White, background);
		}


		/// <summary>
		/// Clears the entire buffer with the specified background color.
		/// </summary>
		public void Clear(Color background)
		{
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					ref var cell = ref _cells[x, y];
					cell.Character = new Rune(' ');
					cell.Foreground = Color.White;
					cell.Background = background;
					cell.Decorations = TextDecoration.None;
					cell.IsWideContinuation = false;
					cell.Combiners = null;
					cell.Dirty = true;
				}
			}

			// Mark entire buffer as dirty
			_dirtyRegion = new LayoutRect(0, 0, Width, Height);
		}

		/// <summary>
		/// Fills a rectangle with a gradient applied to cell background colors.
		/// Existing characters and foreground colors are preserved.
		/// </summary>
		/// <param name="rect">The rectangle to fill.</param>
		/// <param name="gradient">The color gradient to apply.</param>
		/// <param name="direction">The direction of the gradient.</param>
		public void FillGradient(LayoutRect rect, Helpers.ColorGradient gradient, Rendering.GradientDirection direction)
		{
			Rendering.GradientRenderer.FillGradientBackground(this, rect, gradient, direction);
		}

		/// <summary>
		/// Clears a rectangular region with the specified background color.
		/// </summary>
		public void ClearRect(LayoutRect rect, Color background)
		{
			FillRect(rect, ' ', Color.White, background);
		}

		/// <summary>
		/// Draws a horizontal line.
		/// </summary>
		public void DrawHorizontalLine(int x, int y, int length, char character, Color foreground, Color background)
		{
			for (int i = 0; i < length; i++)
			{
				SetNarrowCell(x + i, y, character, foreground, background);
			}
		}

		/// <summary>
		/// Draws a vertical line.
		/// </summary>
		public void DrawVerticalLine(int x, int y, int length, char character, Color foreground, Color background)
		{
			for (int i = 0; i < length; i++)
			{
				SetNarrowCell(x, y + i, character, foreground, background);
			}
		}

		/// <summary>
		/// Draws a box border.
		/// </summary>
		public void DrawBox(LayoutRect rect, BoxChars chars, Color foreground, Color background)
		{
			if (rect.Width < 2 || rect.Height < 2)
				return;

			// Corners
			SetNarrowCell(rect.X, rect.Y, chars.TopLeft, foreground, background);
			SetNarrowCell(rect.Right - 1, rect.Y, chars.TopRight, foreground, background);
			SetNarrowCell(rect.X, rect.Bottom - 1, chars.BottomLeft, foreground, background);
			SetNarrowCell(rect.Right - 1, rect.Bottom - 1, chars.BottomRight, foreground, background);

			// Top and bottom edges
			for (int x = rect.X + 1; x < rect.Right - 1; x++)
			{
				SetNarrowCell(x, rect.Y, chars.Horizontal, foreground, background);
				SetNarrowCell(x, rect.Bottom - 1, chars.Horizontal, foreground, background);
			}

			// Left and right edges
			for (int y = rect.Y + 1; y < rect.Bottom - 1; y++)
			{
				SetNarrowCell(rect.X, y, chars.Vertical, foreground, background);
				SetNarrowCell(rect.Right - 1, y, chars.Vertical, foreground, background);
			}
		}

		/// <summary>
		/// Gets all cells that have changed since the last commit.
		/// </summary>
		public IEnumerable<CellChange> GetChanges()
		{
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					var cell = _cells[x, y];
					if (cell.Dirty)
					{
						// If we have a previous buffer, only yield if actually changed
						if (_previousCells != null)
						{
							if (!cell.VisuallyEquals(_previousCells[x, y]))
							{
								yield return new CellChange(x, y, cell);
							}
						}
						else
						{
							yield return new CellChange(x, y, cell);
						}
					}
				}
			}
		}

		/// <summary>
		/// Gets all dirty cells regardless of whether they visually changed.
		/// </summary>
		public IEnumerable<CellChange> GetDirtyCells()
		{
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					if (_cells[x, y].Dirty)
					{
						yield return new CellChange(x, y, _cells[x, y]);
					}
				}
			}
		}

		/// <summary>
		/// Commits the current buffer state and clears dirty flags.
		/// Call this after rendering to prepare for the next frame.
		/// </summary>
		public void Commit()
		{
			// Allocate previous buffer if needed
			if (_previousCells == null || _previousCells.GetLength(0) != Width || _previousCells.GetLength(1) != Height)
			{
				_previousCells = new Cell[Width, Height];
			}

			// Only copy dirty region for efficiency
			if (!_dirtyRegion.IsEmpty)
			{
				// Copy only the dirty region
				for (int y = _dirtyRegion.Y; y < _dirtyRegion.Bottom && y < Height; y++)
				{
					for (int x = _dirtyRegion.X; x < _dirtyRegion.Right && x < Width; x++)
					{
						_previousCells[x, y] = _cells[x, y];
						_cells[x, y].Dirty = false;
					}
				}

				_dirtyRegion = LayoutRect.Empty;
			}
		}

		/// <summary>
		/// Marks all cells as dirty, forcing a full redraw on next render.
		/// </summary>
		public void InvalidateAll()
		{
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					_cells[x, y].Dirty = true;
				}
			}

			_dirtyRegion = Bounds; // Commit only looks here
		}

		/// <summary>
		/// Marks a rectangular region as dirty.
		/// </summary>
		public void InvalidateRect(LayoutRect rect)
		{
			var clipped = rect.Intersect(Bounds);
			if (clipped.IsEmpty)
				return;

			for (int y = clipped.Y; y < clipped.Bottom; y++)
			{
				for (int x = clipped.X; x < clipped.Right; x++)
				{
					_cells[x, y].Dirty = true;
				}
			}

			ExpandDirtyRegion(clipped.X, clipped.Y);
			ExpandDirtyRegion(clipped.Right - 1, clipped.Bottom - 1);
		}

		/// <summary>
		/// Copies a region from another buffer.
		/// </summary>
		public void CopyFrom(CharacterBuffer source, LayoutRect sourceRect, int destX, int destY)
		{
			var srcClipped = sourceRect.Intersect(source.Bounds);
			if (srcClipped.IsEmpty)
				return;

			for (int sy = srcClipped.Y; sy < srcClipped.Bottom; sy++)
			{
				for (int sx = srcClipped.X; sx < srcClipped.Right; sx++)
				{
					int dx = destX + (sx - sourceRect.X);
					int dy = destY + (sy - sourceRect.Y);
					if (dx >= 0 && dx < Width && dy >= 0 && dy < Height)
					{
						var cell = source.GetCell(sx, sy);
						// Defense in depth: never let an unsafe rune cross a buffer
						// boundary, regardless of where the source buffer came from.
						if (TextSanitizer.IsUnsafeRune(cell.Character))
							cell.Character = TextSanitizer.ReplacementCharacter;

						// Half a glyph at either edge of what is copied has lost its other half
						bool halfAtLeft = cell.IsWideContinuation && (sx == srcClipped.X || dx == 0);
						bool halfAtRight = source.GetCell(sx + 1, sy).IsWideContinuation && (sx == srcClipped.Right - 1 || dx == Width - 1);
						SetCell(dx, dy, halfAtLeft || halfAtRight ? Blanked(cell) : cell);
					}
				}
			}
		}

		/// <summary>
		/// Creates an immutable snapshot of the current buffer state.
		/// </summary>
		/// <returns>A BufferSnapshot containing a deep copy of all cells.</returns>
		/// <remarks>
		/// This method performs a deep copy of all cells, making the snapshot
		/// independent of the original buffer. Useful for screenshots, recording,
		/// compositing, or capturing state for diagnostics.
		/// </remarks>
		public BufferSnapshot CreateSnapshot()
		{
			var cells = new Cell[Width, Height];
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					cells[x, y] = _cells[x, y];
				}
			}
			return new BufferSnapshot(Width, Height, cells);
		}

		/// <summary>
		/// Converts the buffer to a list of ANSI-formatted strings.
		/// Each line is a row of the buffer with ANSI escape codes for colors.
		/// </summary>
		/// <param name="defaultForeground">Default foreground color for optimization.</param>
		/// <param name="defaultBackground">Default background color for optimization.</param>
		/// <returns>List of ANSI-formatted strings, one per row.</returns>
		public List<string> ToLines(Color defaultForeground, Color defaultBackground)
		{
			var lines = new List<string>(Height);
			var sb = new System.Text.StringBuilder();

			for (int y = 0; y < Height; y++)
			{
				sb.Clear();
				Color? lastFg = null;
				Color? lastBg = null;
				TextDecoration lastDec = TextDecoration.None;
				bool firstCell = true;

				for (int x = 0; x < Width; x++)
				{
					var cell = _cells[x, y];

					// Skip continuation cells — the terminal auto-advances for wide chars
					if (cell.IsWideContinuation)
					{
						// Safety: emit any combiners attached to continuation cell
						if (cell.Combiners != null)
							sb.Append(cell.Combiners);
						continue;
					}

					bool fgChanged = lastFg == null || !cell.Foreground.Equals(lastFg.Value);
					bool bgChanged = lastBg == null || !cell.Background.Equals(lastBg.Value);
					bool decChanged = !firstCell && cell.Decorations != lastDec;

					if (fgChanged || bgChanged || decChanged || (firstCell && cell.Decorations != TextDecoration.None))
					{
						// When decorations change, emit reset first to clear previous decorations,
						// then re-emit all attributes. This is simpler and more reliable than
						// tracking individual decoration on/off codes.
						if (decChanged && lastDec != TextDecoration.None)
						{
							sb.Append("\x1b[0m");
							// Full reset clears colors too - force re-emission
							lastFg = null;
							lastBg = null;
							fgChanged = true;
							bgChanged = true;
						}

						// Every code ends in its own separator and the last one is dropped. An EMPTY
						// parameter means 0, a full reset, so none may be left at the front.
						sb.Append("\x1b[");
						if (fgChanged)
							sb.Append($"38;2;{cell.Foreground.R};{cell.Foreground.G};{cell.Foreground.B};");
						if (bgChanged)
							sb.Append($"48;2;{cell.Background.R};{cell.Background.G};{cell.Background.B};");
						// Append decoration SGR codes
						if (cell.Decorations != TextDecoration.None)
						{
							if ((cell.Decorations & TextDecoration.Bold) != 0) sb.Append("1;");
							if ((cell.Decorations & TextDecoration.Dim) != 0) sb.Append("2;");
							if ((cell.Decorations & TextDecoration.Italic) != 0) sb.Append("3;");
							if ((cell.Decorations & TextDecoration.Underline) != 0) sb.Append("4;");
							if ((cell.Decorations & TextDecoration.Blink) != 0) sb.Append("5;");
							if ((cell.Decorations & TextDecoration.Invert) != 0) sb.Append("7;");
							if ((cell.Decorations & TextDecoration.Strikethrough) != 0) sb.Append("9;");
						}
						sb.Length--;
						sb.Append('m');

						lastFg = cell.Foreground;
						lastBg = cell.Background;
						lastDec = cell.Decorations;
					}

					firstCell = false;
					sb.AppendRune(cell.Character);
					if (cell.Combiners != null) sb.Append(cell.Combiners);
				}

				// Reset at end of line
				sb.Append("\x1b[0m");
				lines.Add(sb.ToString());
			}

			// Diagnostics: Capture ANSI lines snapshot
			if (_diagnostics?.IsEnabled == true && _diagnostics.EnabledLayers.HasFlag(Configuration.DiagnosticsLayers.AnsiLines))
			{
				_diagnostics.CaptureAnsiLines(lines);
			}

			return lines;
		}
	}
}
