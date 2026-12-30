// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls;

/// <summary>
/// Works out how wide each column of a <see cref="TableControl"/> is drawn.
/// </summary>
/// <remarks>
/// <para>
/// ONE ALGORITHM FOR BOTH ROW SOURCES. In-memory columns and an <see cref="ITableDataSource"/> used
/// to have a copy each, differing only in where a column's fixed width, floor, header and cells
/// come from — and copies drift. Those four questions are now an <see cref="ITableWidthSource"/>,
/// implemented by a struct per source so the generic call stays allocation-free on the paint path.
/// </para>
/// <para>
/// Only the in-memory path is cached, exactly as before: a data source may change its values
/// without telling the table, and has always been measured afresh on every paint.
/// </para>
/// </remarks>
internal sealed class TableColumnWidthCalculator
{
	private readonly TextMeasurementCache _measurementCache;

	// One object, replaced as a whole: another thread may drop it at any moment while a frame is drawn.
	private volatile CachedWidths? _cached;
	private int _invalidations;

	private sealed record CachedWidths(int[] Widths, int AvailableWidth, int ScrollBucket, int? FullHeightRow);

	/// <summary>Creates a calculator measuring text through the table's own cache.</summary>
	internal TableColumnWidthCalculator(TextMeasurementCache measurementCache)
	{
		_measurementCache = measurementCache;
	}

	/// <summary>Drops the cached widths so the next paint measures again.</summary>
	internal void Invalidate()
	{
		Interlocked.Increment(ref _invalidations);
		_cached = null;
	}

	/// <summary>
	/// Computes column widths for the given total available width.
	/// Uses sample-based measurement for auto-width columns (visible rows + small buffer).
	/// </summary>
	/// <param name="source">Where each column's width, floor, header and cells come from.</param>
	/// <param name="layout">The space available and the table settings that consume part of it.</param>
	/// <param name="useCache">Whether to reuse and remember the result for the same width and scroll bucket.</param>
	internal int[] Compute<TSource>(TSource source, in TableWidthLayout layout, bool useCache)
		where TSource : ITableWidthSource
	{
		int colCount = source.ColumnCount;
		if (colCount == 0) return Array.Empty<int>();

		// Check cache - invalidate on significant scroll change
		int scrollBucket = layout.ScrollOffset / Math.Max(1, layout.VisibleRowCount / 2);
		int invalidations = Volatile.Read(ref _invalidations);
		if (useCache && _cached is { } cached && cached.AvailableWidth == layout.AvailableWidth
			&& cached.ScrollBucket == scrollBucket && cached.FullHeightRow == layout.FullHeightRow)
			return cached.Widths;

		int separatorOverhead = layout.HasBorder ? (colCount + 1)
			: (layout.ColumnSeparator.HasValue ? Math.Max(0, colCount - 1) * layout.SeparatorWidth : 0);
		int contentWidth = layout.AvailableWidth - separatorOverhead;
		if (contentWidth < colCount) contentWidth = colCount;

		var widths = new int[colCount];
		int autoCount = 0;

		// Determine the rows sampled for auto-width columns
		Span<(int Start, int End)> sample = stackalloc (int, int)[3];
		sample = sample[..SampleRanges(source.RowCount, layout, sample)];

		for (int c = 0; c < colCount; c++)
		{
			if (source.GetFixedWidth(c) is int fixedWidth)
			{
				widths[c] = fixedWidth;
			}
			else
			{
				// Sample-based measurement: header + visible rows + buffer
				// Capped at the width a column could actually be given. A cell
				// wider than the whole content area cannot make the column wider
				// than the content area, so measuring the rest of it answers a
				// question nobody asked - and measuring it in full meant walking
				// and hashing a value that may hold a whole file.
				int maxW = _measurementCache.GetCappedLength(source.GetHeader(c), contentWidth);

				foreach (var (start, end) in sample)
				{
					for (int r = start; r < end; r++)
					{
						if (source.GetCell(r, c) is string cell)
						{
							// A prefix drawn in front of the value is part of the cell's width.
							int cellW = _measurementCache.GetCappedLength(cell, contentWidth);
							if (source.GetCellPrefix(r, c) is string prefix)
								cellW += _measurementCache.GetCachedLength(prefix);
							if (cellW > maxW) maxW = cellW;
						}
					}
				}

				widths[c] = maxW;
				autoCount++;
			}
		}

		// Distribute remaining space
		int totalNatural = 0;
		for (int c = 0; c < colCount; c++) totalNatural += widths[c];

		if (layout.Stretch && totalNatural < contentWidth)
		{
			int remaining = contentWidth - totalNatural;
			int distributeCount = autoCount > 0 ? autoCount : colCount;
			int perCol = remaining / distributeCount;
			int extraCols = remaining % distributeCount;

			for (int c = 0; c < colCount; c++)
			{
				bool isAutoCol = !source.GetFixedWidth(c).HasValue;
				if (autoCount > 0 && !isAutoCol) continue;

				widths[c] += perCol;
				if (extraCols > 0) { widths[c]++; extraCols--; }
			}
		}
		else if (totalNatural > contentWidth)
		{
			// Shrink only auto-width columns first; preserve fixed-width columns
			int fixedTotal = 0;
			int autoTotal = 0;
			for (int c = 0; c < colCount; c++)
			{
				if (source.GetFixedWidth(c).HasValue)
					fixedTotal += widths[c];
				else
					autoTotal += widths[c];
			}

			// A column's own header is its floor when nothing else sets one. Measured with the
			// same cache as the natural widths above, so a wide or combining glyph counts as the
			// columns it really occupies rather than as UTF-16 units.
			var headerFloors = new int[colCount];
			for (int c = 0; c < colCount; c++)
				headerFloors[c] = _measurementCache.GetCappedLength(source.GetHeader(c), contentWidth);

			ShrinkToFit(widths, colCount, contentWidth, fixedTotal, autoTotal, totalNatural, source, headerFloors);
		}

		if (useCache)
		{
			_cached = new CachedWidths(widths, layout.AvailableWidth, scrollBucket, layout.FullHeightRow);
			// Rows that changed meanwhile were not measured. Checked after storing, so a change that
			// comes even later drops the widths itself.
			if (Volatile.Read(ref _invalidations) != invalidations)
				_cached = null;
		}

		return widths;
	}

	/// <summary>
	/// The rows to sample, as ranges that do not overlap. Never more than two times
	/// <see cref="ControlDefaults.TableColumnWidthMaxSampleRows"/> rows, whatever the table holds.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A table that scrolls itself samples the rows on screen. One drawn at its full height calls all its
	/// rows visible, and sampling them all read a virtual source from end to end on every frame.
	/// </para>
	/// <para>
	/// So past the limit it samples its first rows, its last rows and the ones its container has scrolled
	/// to. The first and last are in every sample, which holds the widths still while it scrolls, and a
	/// numbered column is as wide as its last number from the start.
	/// </para>
	/// </remarks>
	/// <returns>How many of <paramref name="ranges"/> were filled.</returns>
	private static int SampleRanges(int rowCount, in TableWidthLayout layout, Span<(int Start, int End)> ranges)
	{
		const int most = ControlDefaults.TableColumnWidthMaxSampleRows;
		int first = Math.Clamp(layout.ScrollOffset, 0, rowCount);
		int rowsLeft = rowCount - first;

		if (layout.FullHeightRow is not { } onScreen || rowsLeft <= most)
		{
			int rows = Math.Clamp(layout.VisibleRowCount, ControlDefaults.TableColumnWidthSampleRows, most);
			ranges[0] = (first, first + Math.Min(rows, rowsLeft));
			return 1;
		}

		int firstEnd = first + most / 2;
		int lastStart = rowCount - most / 2;
		ranges[0] = (first, firstEnd);
		ranges[1] = (lastStart, rowCount);

		int start = Math.Clamp(onScreen, firstEnd, lastStart);
		int end = start + Math.Min(most, lastStart - start);
		if (start == end || onScreen <= first) return 2;
		ranges[2] = (start, end);
		return 3;
	}

	/// <summary>
	/// Shrinks natural column widths to fit <paramref name="contentWidth"/>, honouring each auto
	/// column's minimum-width floor.
	/// </summary>
	/// <remarks>
	/// <para>Fixed-width columns have no floor concept: they are already explicit, so theirs stays 1.
	/// An explicit <c>MinWidth</c> wins in either direction, above or below the header. With no
	/// <c>MinWidth</c> the floor is the column's own header width, so a header is never shown
	/// truncated to make room for a value that would itself be truncated.</para>
	///
	/// <para>When honouring every floor needs more room than there is, the total is allowed to exceed
	/// <paramref name="contentWidth"/>. The table then pans with its horizontal scrollbar rather than
	/// crushing a column below a usable width — that overflow is the point of the feature, not a bug.</para>
	/// </remarks>
	/// <param name="widths">Natural widths, shrunk in place.</param>
	/// <param name="colCount">Number of columns.</param>
	/// <param name="contentWidth">Space available for content.</param>
	/// <param name="fixedTotal">Total width of the fixed columns.</param>
	/// <param name="autoTotal">Total natural width of the auto columns.</param>
	/// <param name="totalNatural">Total natural width of every column.</param>
	/// <param name="source">Answers whether a column is fixed and what its floor is.</param>
	/// <param name="headerFloors">Each column's header width in display columns, used as its floor
	/// when it has neither a fixed width nor an explicit <c>MinWidth</c>.</param>
	private static void ShrinkToFit<TSource>(int[] widths, int colCount, int contentWidth,
		int fixedTotal, int autoTotal, int totalNatural, TSource source, int[] headerFloors)
		where TSource : ITableWidthSource
	{
		// A fixed column is already explicit, so it has no floor. An explicit MinWidth is the
		// caller's own decision and wins in either direction. With neither, the column's own
		// header is the floor: a column narrower than its header shows a truncated header above a
		// truncated value, and both read as data rather than as something cut off.
		int Floor(int c)
		{
			if (source.GetFixedWidth(c).HasValue) return 1;
			int? min = source.GetMinWidth(c);
			if (min.HasValue) return Math.Max(1, min.Value);
			return Math.Max(1, headerFloors[c]);
		}

		int autoTarget = contentWidth - fixedTotal;
		if (autoTarget > 0 && autoTotal > 0)
		{
			// Enough room for the fixed columns: distribute what is left across the auto ones.
			double ratio = (double)autoTarget / autoTotal;
			bool anyWraps = false; // a data source is measured on every paint, and none of its columns wrap
			for (int c = 0; c < colCount && !anyWraps; c++) anyWraps = source.Wraps(c);
			int[]? natural = anyWraps ? (int[])widths.Clone() : null;
			int assigned = fixedTotal;
			int lastAutoCol = -1;
			for (int c = 0; c < colCount; c++)
			{
				if (source.GetFixedWidth(c).HasValue) continue;
				widths[c] = Math.Max(Floor(c), (int)(widths[c] * ratio));
				assigned += widths[c];
				lastAutoCol = c;
			}
			// Rounding leftovers go to the last auto column so the row fills exactly.
			if (lastAutoCol >= 0)
				widths[lastAutoCol] = Math.Max(Floor(lastAutoCol), widths[lastAutoCol] + (contentWidth - assigned));

			if (natural != null) GiveBackFromWrapping(widths, natural, autoTarget, source, Floor);
		}
		else
		{
			// Not even the fixed columns fit — shrink everything proportionally, floors still applying.
			double ratio = (double)contentWidth / totalNatural;
			int assigned = 0;
			for (int c = 0; c < colCount - 1; c++)
			{
				widths[c] = Math.Max(Floor(c), (int)(widths[c] * ratio));
				assigned += widths[c];
			}
			widths[colCount - 1] = Math.Max(Floor(colCount - 1), contentWidth - assigned);
		}
	}

	/// <summary>
	/// Gives the columns that do not wrap the width they lost, from the ones that do.
	/// </summary>
	/// <remarks>
	/// One ratio for every column cut a three letter name to make room for a text that can go on in the
	/// next line. A wrapping column gives only what it has above an equal share of the space, so a long
	/// value beside it cannot squeeze it. The shortest column comes first: it is whole again soonest.
	/// </remarks>
	private static void GiveBackFromWrapping<TSource>(int[] widths, int[] natural, int autoTarget, TSource source, Func<int, int> floor)
		where TSource : ITableWidthSource
	{
		var auto = Enumerable.Range(0, widths.Length).Where(c => !source.GetFixedWidth(c).HasValue).ToList();
		int share = autoTarget / auto.Count;
		int Spare(int c) => Math.Max(0, widths[c] - Math.Max(share, floor(c)));

		foreach (int cut in auto.Where(c => !source.Wraps(c)).OrderBy(c => natural[c]))
		{
			while (widths[cut] < natural[cut])
			{
				int giver = auto.Where(source.Wraps).OrderByDescending(Spare).FirstOrDefault(-1);
				if (giver < 0 || Spare(giver) == 0) return;

				int given = Math.Min(natural[cut] - widths[cut], Spare(giver));
				widths[giver] -= given;
				widths[cut] += given;
			}
		}
	}
}

/// <summary>
/// The questions <see cref="TableColumnWidthCalculator"/> asks about the columns it sizes.
/// </summary>
/// <remarks>
/// Rows are DISPLAY rows. Sampling used to read data rows from the display scroll offset onwards,
/// so under a sort or a filter a column was measured over rows that were not on screen and a long
/// value shown at the top could be truncated to the width of values nowhere in view.
/// </remarks>
internal interface ITableWidthSource
{
	/// <summary>Number of columns.</summary>
	int ColumnCount { get; }

	/// <summary>Number of displayed rows that can be sampled.</summary>
	int RowCount { get; }

	/// <summary>The column's explicit width, or null when it is sized from its content.</summary>
	int? GetFixedWidth(int column);

	/// <summary>The auto-width column's floor, or null for none.</summary>
	int? GetMinWidth(int column);

	/// <summary>Whether the column's text goes on in the next line when it does not fit.</summary>
	bool Wraps(int column);

	/// <summary>The column's header text.</summary>
	string GetHeader(int column);

	/// <summary>The text of a displayed row's cell, or null when the row has no such cell.</summary>
	string? GetCell(int row, int column);

	/// <summary>The markup drawn in front of a displayed row's cell value, or null for none.</summary>
	string? GetCellPrefix(int row, int column);
}

/// <summary>Sizes the table's own <see cref="TableColumn"/>s from its <see cref="TableRow"/>s.</summary>
internal readonly struct TableColumnWidthSource : ITableWidthSource
{
	private readonly List<TableColumn> _columns;
	private readonly List<TableRow>? _rows;
	private readonly int[]? _displayRows;
	private readonly Func<int, int, string?> _prefixOf;

	/// <summary>Creates a source over the given column and row snapshots.</summary>
	/// <param name="columns">The columns to size.</param>
	/// <param name="rows">The data rows, or null when there are none.</param>
	/// <param name="displayRows">The display map from display row to data row, or null for data order.</param>
	/// <param name="prefixOf">The prefix markup of a data row's cell, or null for none.</param>
	internal TableColumnWidthSource(List<TableColumn> columns, List<TableRow>? rows, int[]? displayRows,
		Func<int, int, string?> prefixOf)
	{
		_columns = columns;
		_rows = rows;
		_displayRows = displayRows;
		_prefixOf = prefixOf;
	}

	/// <inheritdoc/>
	public int ColumnCount => _columns.Count;

	/// <inheritdoc/>
	public int RowCount => _rows == null ? 0 : _displayRows?.Length ?? _rows.Count;

	/// <inheritdoc/>
	public int? GetFixedWidth(int column) => _columns[column].Width;

	/// <inheritdoc/>
	public int? GetMinWidth(int column) => _columns[column].MinWidth;

	/// <inheritdoc/>
	public bool Wraps(int column) => _columns[column].Wrap;

	/// <inheritdoc/>
	public string GetHeader(int column) => _columns[column].Header;

	/// <inheritdoc/>
	public string? GetCell(int row, int column)
	{
		int dataRow = DataRowOf(row);
		if (dataRow >= _rows!.Count) return null;

		var cells = _rows[dataRow].Cells;
		return column < cells.Count ? cells[column] : null;
	}

	/// <inheritdoc/>
	public string? GetCellPrefix(int row, int column) => _prefixOf(DataRowOf(row), column);

	private int DataRowOf(int row) => _displayRows != null ? _displayRows[row] : row;
}

/// <summary>
/// Sizes the columns of an <see cref="ITableDataSource"/>, letting a column the user resized keep
/// the width it was dragged to.
/// </summary>
internal readonly struct TableDataSourceWidthSource : ITableWidthSource
{
	private readonly ITableDataSource _dataSource;
	private readonly Dictionary<int, int> _widthOverrides;
	private readonly int[]? _displayRows;
	private readonly Func<int, int, string?> _prefixOf;

	/// <summary>Creates a source over the data source and the user's resize overrides.</summary>
	/// <param name="dataSource">The source whose columns are sized.</param>
	/// <param name="widthOverrides">Widths the user dragged columns to, by column.</param>
	/// <param name="displayRows">The display map from display row to source row, or null for identity.</param>
	/// <param name="prefixOf">The prefix markup of a source row's cell, or null for none.</param>
	internal TableDataSourceWidthSource(ITableDataSource dataSource, Dictionary<int, int> widthOverrides,
		int[]? displayRows, Func<int, int, string?> prefixOf)
	{
		_dataSource = dataSource;
		_widthOverrides = widthOverrides;
		_displayRows = displayRows;
		_prefixOf = prefixOf;
	}

	/// <inheritdoc/>
	public int ColumnCount => _dataSource.ColumnCount;

	/// <inheritdoc/>
	public int RowCount => _displayRows?.Length ?? _dataSource.RowCount;

	/// <inheritdoc/>
	public int? GetFixedWidth(int column)
		=> _widthOverrides.TryGetValue(column, out int overrideWidth) ? overrideWidth : _dataSource.GetColumnWidth(column);

	/// <inheritdoc/>
	public int? GetMinWidth(int column) => _dataSource.GetColumnMinWidth(column);

	/// <inheritdoc/>
	public bool Wraps(int column) => false;

	/// <inheritdoc/>
	public string GetHeader(int column) => _dataSource.GetColumnHeader(column);

	/// <inheritdoc/>
	public string? GetCell(int row, int column) => _dataSource.GetCellValue(SourceRowOf(row), column);

	/// <inheritdoc/>
	public string? GetCellPrefix(int row, int column) => _prefixOf(SourceRowOf(row), column);

	private int SourceRowOf(int row) => _displayRows != null ? _displayRows[row] : row;
}

/// <summary>
/// The space a <see cref="TableColumnWidthCalculator"/> divides and the settings that decide how.
/// </summary>
/// <param name="AvailableWidth">Cells available to the columns and their separators.</param>
/// <param name="HasBorder">Whether vertical borders separate the columns.</param>
/// <param name="ColumnSeparator">The separator glyph drawn between columns without borders, if any.</param>
/// <param name="SeparatorWidth">Cells one such separator takes.</param>
/// <param name="Stretch">Whether spare width is handed out to the columns.</param>
/// <param name="ScrollOffset">First row on screen, where content sampling starts.</param>
/// <param name="VisibleRowCount">Rows on screen, which sets how far sampling reaches.</param>
/// <param name="FullHeightRow">
/// For a table drawn at its full height, the row its container has scrolled to. Null for one that scrolls
/// itself.
/// </param>
internal readonly record struct TableWidthLayout(
	int AvailableWidth,
	bool HasBorder,
	char? ColumnSeparator,
	int SeparatorWidth,
	bool Stretch,
	int ScrollOffset,
	int VisibleRowCount,
	int? FullHeightRow);
