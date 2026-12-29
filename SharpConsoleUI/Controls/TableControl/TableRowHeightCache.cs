// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;

namespace SharpConsoleUI.Controls;

/// <summary>
/// How many lines each row of a wrapping table needs, remembered between frames.
/// </summary>
/// <remarks>
/// <para>
/// Without a wrapping column a row is one line and nothing here is consulted. With one, the
/// height is a measurement, and a measurement on the paint path is paid per frame per row unless
/// it is kept. A table showing forty rows at sixty frames a second would otherwise wrap two
/// thousand four hundred cells a second to redraw a screen that did not change.
/// </para>
/// <para>
/// The cache is keyed by row and by the column widths that produced the answer. A width change
/// invalidates every entry rather than being tracked per row: widths change together, on a
/// resize or a reflow, so per-row bookkeeping would cost more than the rewrap it saved.
/// </para>
/// <para>
/// One byte for each row, and every row it was asked about is remembered. A table drawn at its full
/// height needs the height of all its rows in every layout, so a limit on what is kept made it wrap the
/// whole table again on each frame.
/// </para>
/// </remarks>
internal sealed class TableRowHeightCache
{
	/// <summary>The height of each data row, 0 where it is not known. Grows with the highest row asked about.</summary>
	private byte[] _heights = Array.Empty<byte>();
	private int[]? _widths;

	/// <summary>
	/// How many rows have actually been measured, cache hits excluded. Test-visible: this is what
	/// proves a large virtual source measures only what it paints.
	/// </summary>
	internal int MeasureCount { get; private set; }

	/// <summary>
	/// The lines row <paramref name="dataRow"/> needs at these column widths.
	/// </summary>
	/// <param name="dataRow">The row, in DATA order: it follows the row through a sort or filter.</param>
	/// <param name="colWidths">The widths this paint is using, one per data column.</param>
	/// <param name="cells">The row's cell values; read only on a miss.</param>
	/// <param name="cols">
	/// The columns, to read Wrap and MaxLines from. <c>null</c> in DataSource mode, which has no
	/// TableColumn objects and so no column that can wrap: every row is then one line.
	/// </param>
	/// <returns>At least 1, never more than <see cref="ControlDefaults.TableMaxWrapLines"/>.</returns>
	internal int GetHeight(int dataRow, int[] colWidths,
		IList<string> cells, IReadOnlyList<TableColumn>? cols)
	{
		if (cols == null) return 1;

		// A paint at new widths answers every question differently, so the old answers go.
		if (!SameWidths(colWidths))
		{
			Array.Clear(_heights);
			_widths = (int[])colWidths.Clone();
		}

		if (dataRow >= _heights.Length)
			Array.Resize(ref _heights, Math.Max(dataRow + 1, _heights.Length * 2));
		if (_heights[dataRow] != 0)
			return _heights[dataRow];

		int height = Measure(colWidths, cells, cols);
		MeasureCount++;

		// Fits: a height is never more than TableMaxWrapLines.
		_heights[dataRow] = (byte)height;
		return height;
	}

	/// <summary>
	/// Forgets every height, after a column resize, a cell change, or a change of what is
	/// displayed.
	/// </summary>
	/// <remarks>
	/// Entries are keyed by DATA index, so a sort, a filter or a tree expansion needs no
	/// invalidation at all: the key follows the row. What does need this is a change to the cells
	/// themselves, and a column resize, which changes the width every answer was measured at.
	/// </remarks>
	internal void InvalidateAll()
	{
		Array.Clear(_heights);
		_widths = null;
	}

	/// <summary>
	/// Forgets the heights a row inserted or removed at <paramref name="dataRow"/> puts out of step. An
	/// append moves no row, so it forgets nothing and a log that grows is not measured again each time.
	/// </summary>
	internal void InvalidateFrom(int dataRow)
	{
		if (dataRow < _heights.Length) Array.Clear(_heights, dataRow, _heights.Length - dataRow);
	}

	/// <summary>The tallest wrapped cell in the row, which is the row's height.</summary>
	private static int Measure(int[] colWidths, IList<string> cells, IReadOnlyList<TableColumn> cols)
	{
		int tallest = 1;

		for (int c = 0; c < cols.Count; c++)
		{
			if (!cols[c].Wrap) continue;

			// Mid-resize the widths can lag the columns; a column with no width cannot be
			// measured, and guessing one would wrap to a width nothing will be drawn at.
			if (c >= colWidths.Length || c >= cells.Count) continue;

			int lines = TableCellWrapper.MeasureLines(cells[c], colWidths[c], cols[c].MaxLines);
			if (lines > tallest) tallest = lines;
		}

		return Math.Min(tallest, ControlDefaults.TableMaxWrapLines);
	}

	private bool SameWidths(int[] colWidths)
	{
		if (_widths == null || _widths.Length != colWidths.Length) return false;
		for (int i = 0; i < colWidths.Length; i++)
			if (_widths[i] != colWidths[i]) return false;
		return true;
	}
}
