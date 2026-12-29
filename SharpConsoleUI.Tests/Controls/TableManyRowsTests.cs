// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Specialized;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Rendering;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// A table must do the work of the rows on screen, however many rows there are and whichever way it is
/// laid out. These count the work rather than time it, so they say the same on every computer.
/// </summary>
public class TableManyRowsTests
{
	private const int Many = 100_000;

	/// <summary>
	/// Three auto-width columns, each sampled over a bounded number of rows, a few times while the first
	/// layout settles. Far from the 300,000 cells there are.
	/// </summary>
	private const int MostReads = ControlDefaults.TableColumnWidthMaxSampleRows * 3 * 6;

	private const string LongText = "The quick brown fox jumps over the lazy dog and keeps running onward";

	private sealed class CountingSource(int rows, Func<int, int, string>? cell = null) : ITableDataSource
	{
		public event NotifyCollectionChangedEventHandler? CollectionChanged;
		public int Reads { get; set; }
		public int RowCount { get; private set; } = rows;
		public int ColumnCount => 3;
		public bool CanSort(int c) => true;
		public string GetColumnHeader(int c) => $"H{c}";

		public string GetCellValue(int r, int c)
		{
			Assert.InRange(r, 0, RowCount - 1);
			Reads++;
			return cell?.Invoke(r, c) ?? $"r{r}c{c}";
		}

		public void Append(int count, int? announced = null)
		{
			int at = RowCount;
			RowCount += count;
			CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new object[announced ?? count], at));
		}
	}

	private static Window Show(IWindowControl control)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(100, 30);
		var window = new Window(system) { Left = 0, Top = 0, Width = 100, Height = 30 };
		system.AddWindow(window);
		window.AddControl(control);
		window.RenderAndGetVisibleContent();
		return window;
	}

	private static string Render(Window window)
	{
		window.Invalidate(true);
		return string.Join("\n", window.RenderAndGetVisibleContent());
	}

	private static TableControl WrappingTable(int rows)
	{
		var table = new TableControl();
		table.AddColumn(new TableColumn("ID", TextJustification.Left, 8));
		table.AddColumn(new TableColumn("Title", TextJustification.Left, 20) { Wrap = true });
		table.SetData(Enumerable.Range(0, rows).Select(r => new TableRow($"r{r}", r % 3 == 0 ? "short" : LongText)));
		return table;
	}

	[Theory]
	[InlineData(VerticalAlignment.Fill, false)]
	[InlineData(VerticalAlignment.Fill, true)]
	[InlineData(VerticalAlignment.Top, false)]
	[InlineData(VerticalAlignment.Top, true)]
	public void AFullSource_IsNotReadThrough_WhenItIsShown(VerticalAlignment alignment, bool readOnly)
	{
		var source = new CountingSource(Many);
		var table = new TableControl { VerticalAlignment = alignment, ReadOnly = readOnly, DataSource = source };

		var window = Show(table);
		Assert.InRange(source.Reads, 1, MostReads);

		source.Reads = 0;
		Assert.Contains("r0c0", Render(window));
		Assert.InRange(source.Reads, 1, MostReads);

		source.Reads = 0;
		source.Append(10);
		Render(window);
		Assert.InRange(source.Reads, 1, MostReads);
	}

	[Fact]
	public void AFullSource_IsNotReadThrough_WhenAHiddenTableIsShown()
	{
		var source = new CountingSource(Many);
		var table = new TableControl { VerticalAlignment = VerticalAlignment.Fill, Visible = false, DataSource = source };
		var window = Show(table);

		table.Visible = true;

		Assert.Contains("r0c0", Render(window));
		Assert.InRange(source.Reads, 1, MostReads);
	}

	[Fact]
	public void ATableTallerThanTheWindow_ShowsTheRowsTheWindowScrolledTo()
	{
		// Only one row far down is wide: it has to be read, although no sample from the top contains it.
		const int wideRow = 60_010;
		var source = new CountingSource(Many, (r, c) => r == wideRow && c == 1 ? "a value much wider than the others" : $"r{r}c{c}");
		var table = new TableControl { DataSource = source, HorizontalAlignment = HorizontalAlignment.Left };
		var window = Show(table);

		window.ScrollOffset = 60_000;
		Render(window);
		string screen = string.Join("\n", window.RenderAndGetVisibleContent()); // the layout the paint asked for
		source.Reads = 0;
		Assert.Equal(screen, Render(window));

		Assert.Contains($"r{wideRow}c0", screen);
		Assert.DoesNotContain("r0c0", screen);
		Assert.InRange(source.Reads, 1, MostReads);
		Assert.Contains("a value much wider than the others", screen);

		window.ScrollOffset = int.MaxValue;
		Assert.Contains($"r{Many - 1}c0", Render(window));
	}

	[Theory]
	[InlineData(HorizontalAlignment.Left)]
	[InlineData(HorizontalAlignment.Stretch)]
	public void ATableTallerThanTheWindow_ReadsNothing_WhenNothingChanges(HorizontalAlignment alignment)
	{
		var source = new CountingSource(Many);
		var window = Show(new TableControl { DataSource = source, HorizontalAlignment = alignment });
		var system = window.GetConsoleWindowSystem!;

		foreach (int offset in new[] { 0, Many / 2, Many })
		{
			window.ScrollOffset = offset;
			window.Invalidate(true);
			for (int frame = 0; frame < 3; frame++) system.ProcessOnce();

			source.Reads = 0;
			for (int frame = 0; frame < 5; frame++) system.ProcessOnce();
			Assert.Equal(0, source.Reads);
		}
	}

	[Theory]
	[InlineData(false, 10)]
	[InlineData(false, 5_000)]
	[InlineData(true, 10)]
	public void RowsAppendedToAFilteredSource_AreTheOnlyOnesTheFilterReads(bool sorted, int appended)
	{
		var source = new CountingSource(Many, (r, c) => r % 10 == 7 ? $"match {r}" : $"r{r}c{c}");
		var table = new TableControl
		{
			VerticalAlignment = VerticalAlignment.Fill, ReadOnly = false, FilteringEnabled = true, SortingEnabled = true, DataSource = source,
		};
		var window = Show(table);
		table.ApplyFilter("match");
		if (sorted) table.SortByColumn(1);
		Assert.Equal(Many / 10, table.RowCount);

		source.Reads = 0;
		source.Append(appended);
		int reads = source.Reads;
		Render(window);

		Assert.InRange(reads, 1, appended * 3 + 200);
		Assert.Equal((Many + appended) / 10, table.RowCount);
		var shown = Enumerable.Range(0, table.RowCount).Select(table.MapDisplayToData).ToList();
		var expected = Enumerable.Range(0, Many + appended).Where(r => r % 10 == 7);
		Assert.Equal(sorted ? expected.OrderBy(r => $"match {r}", StringComparer.OrdinalIgnoreCase) : expected, shown);
	}

	[Fact]
	public void AFilteredSource_IsReadAgain_WhenItsAnnouncementsDoNotExplainItsRows()
	{
		string word = "match";
		var source = new CountingSource(50, (r, _) => r % 10 == 7 ? word : "x");
		var table = new TableControl { ReadOnly = false, FilteringEnabled = true, DataSource = source };
		var window = Show(table);
		var filter = table.ParseCompoundFilterExpression("match")!;
		table.ApplyFilter(filter);
		Assert.Equal(5, table.RowCount);

		source.Append(50, announced: 1);
		Assert.Equal(10, table.RowCount);

		// Values that changed without a word are seen by applying the same filter again.
		word = "other";
		table.ApplyFilter(filter);
		Assert.Equal(0, table.RowCount);
		Render(window);
	}

	[Fact]
	public void UpToTheSampleLimit_EveryRowOfATallTableSetsTheWidth()
	{
		int rows = ControlDefaults.TableColumnWidthMaxSampleRows;
		const string wide = "the widest value is in the last row";
		var source = new CountingSource(rows, (r, c) => r == rows - 1 && c == 1 ? wide : "x");
		var window = Show(new TableControl { DataSource = source });

		window.ScrollOffset = int.MaxValue;

		Assert.Contains(wide, Render(window));
	}

	[Fact]
	public void AWrappingTableInAWindow_MeasuresOnlyWhatFits()
	{
		var table = WrappingTable(10_000);
		table.ReadOnly = true;
		table.VerticalAlignment = VerticalAlignment.Fill;

		var window = Show(table);
		Render(window);

		Assert.InRange(table.MeasuredRowHeightCountForTest, 1, 200);
	}

	[Fact]
	public void AWrappingTableTallerThanTheWindow_MeasuresEachRowOnce()
	{
		const int rows = 5_000;
		var table = WrappingTable(rows);
		var window = Show(table);
		int first = table.MeasuredRowHeightCountForTest;

		window.ScrollOffset = 4_000;
		Render(window);
		window.ScrollOffset = int.MaxValue;
		string end = Render(window);

		Assert.Contains($"r{rows - 1}", end);
		Assert.InRange(first, rows, rows * 2);
		Assert.Equal(first, table.MeasuredRowHeightCountForTest);
	}

	[Fact]
	public void AsManyRowsAsTheIndexAllows_CanBeShownAndScrolledToTheEnd()
	{
		var source = new CountingSource(int.MaxValue);
		var table = new TableControl { VerticalAlignment = VerticalAlignment.Fill, ReadOnly = false, DataSource = source };
		var window = Show(table);

		table.SelectedRowIndex = int.MaxValue - 1;

		Assert.Contains($"r{int.MaxValue - 1}c0", Render(window));
		Assert.InRange(source.Reads, 1, MostReads);
	}

	/// <summary>
	/// Painting through a small clip skips the rows above and below it. What is inside the clip must be
	/// what a paint of the whole table puts there, cell by cell.
	/// </summary>
	[Theory]
	[InlineData(BorderStyle.Rounded, false, false, false, false)]
	[InlineData(BorderStyle.Rounded, true, false, false, false)]
	[InlineData(BorderStyle.None, false, false, false, false)]
	[InlineData(BorderStyle.None, true, false, true, false)]
	[InlineData(BorderStyle.Rounded, false, true, false, false)]
	[InlineData(BorderStyle.Rounded, true, true, true, false)]
	[InlineData(BorderStyle.None, false, true, false, true)]
	[InlineData(BorderStyle.Rounded, true, false, true, true)]
	[InlineData(BorderStyle.Rounded, true, true, true, true)]
	public void PaintingAPartOfTheTable_DrawsWhatPaintingAllOfItDraws(
		BorderStyle border, bool separators, bool wrap, bool checkboxes, bool filter)
	{
		var table = WrappingTable(120);
		table.Columns[1].Wrap = wrap;
		table.BorderStyle = border;
		table.ShowRowSeparators = separators;
		table.CheckboxMode = checkboxes;
		table.ReadOnly = false;
		table.Title = "Title";
		table.Margin = new Margin(1, 2, 1, 1);
		if (filter)
		{
			table.FilteringEnabled = true;
			table.ApplyFilter("1");
		}
		table.SelectedRowIndex = 20;

		const int width = 60;
		int height = table.MeasureDOM(new LayoutConstraints(0, width, 0, int.MaxValue)).Height;
		var bounds = new LayoutRect(0, 0, width, height);
		CharacterBuffer Paint(LayoutRect clip)
		{
			var buffer = new CharacterBuffer(width, height);
			table.PaintDOM(buffer, bounds, clip, Color.White, Color.Black);
			return buffer;
		}

		Paint(bounds);
		var whole = Paint(bounds);
		for (int top = 0; top < height; top += 7)
		{
			var clip = new LayoutRect(0, top, width, Math.Min(11, height - top));
			var part = Paint(clip);
			for (int y = clip.Y; y < clip.Bottom; y++)
				for (int x = 0; x < width; x++)
					Assert.True(whole.GetCell(x, y).Equals(part.GetCell(x, y)),
						$"({x},{y}) in clip {clip.Y}..{clip.Bottom}: '{whole.GetCell(x, y).Character}' became '{part.GetCell(x, y).Character}'");
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Redraw_AllocatesNoMoreForManyRows(bool appendEachTime)
	{
		long few = BytesPerRedraw(1_000, appendEachTime);
		long many = BytesPerRedraw(Many, appendEachTime);

		// A copy of the row list is 800,000 bytes here.
		Assert.True(many < few + 100_000, $"1,000 rows: {few:N0} bytes a redraw, {Many:N0} rows: {many:N0}");
	}

	private static long BytesPerRedraw(int rows, bool append)
	{
		const int redraws = 20;
		var table = new TableControl { ReadOnly = false, VerticalAlignment = VerticalAlignment.Fill };
		table.AddColumn("A");
		table.SetData(Enumerable.Range(0, rows).Select(i => new TableRow($"r{i}")));
		var window = Show(table);
		// The first append makes room in the list, which is not part of a redraw.
		table.AddRow("first");
		Render(window);

		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int i = 0; i < redraws; i++)
		{
			if (append) table.AddRow("more");
			Render(window);
		}
		return (GC.GetAllocatedBytesForCurrentThread() - before) / redraws;
	}

	[Theory]
	[InlineData("add")]
	[InlineData("insert")]
	[InlineData("remove")]
	[InlineData("replace")]
	[InlineData("clear")]
	public void RowsBeingRead_StayAsTheyWere_WhenTheTableChanges(string change)
	{
		var table = new TableControl();
		table.AddColumn("A");
		table.SetData(Enumerable.Range(0, 5).Select(i => new TableRow($"r{i}")));
		string[] before = ["r0", "r1", "r2", "r3", "r4"];
		TableControl.RowReading Read() { lock (table._tableLock) return table.ReadRowsLocked(); }
		string[] Texts(IEnumerable<TableRow> rows) => rows.Select(row => row.Cells[0]).ToArray();

		var outer = Read();
		var inner = Read();
		inner.Dispose();
		switch (change)
		{
			case "add": table.AddRow("new"); break;
			case "insert": table.InsertRow(0, "new"); break;
			case "remove": table.RemoveRow(0); break;
			case "replace": table.SetData([new TableRow("new")]); break;
			case "clear": table.ClearRows(); break;
		}
		string[] after = Texts(table.Rows);

		Assert.Equal(before, Texts(outer.Rows));
		Assert.NotEqual(before, after);

		// The end of a reading that lost its list must not end the reading of the new one.
		var next = Read();
		outer.Dispose();
		table.AddRow("last");
		Assert.Equal(after, Texts(next.Rows));
		Assert.Equal([.. after, "last"], Texts(table.Rows));
		next.Dispose();

		// Nobody reads any more, so the list itself changes again.
		var reading = Read();
		var list = reading.Rows;
		reading.Dispose();
		table.AddRow("in place");
		using var last = Read();
		Assert.Same(list, last.Rows);
	}

	[Fact]
	public void Drawing_WhileAnotherThreadChangesTheRows_NeverFails()
	{
		var table = new TableControl { ReadOnly = false, VerticalAlignment = VerticalAlignment.Fill };
		table.AddColumn("A");
		table.SetData(Enumerable.Range(0, 200).Select(i => new TableRow($"r{i}")));
		const int width = 40, height = 20;
		var bounds = new LayoutRect(0, 0, width, height);
		var buffer = new CharacterBuffer(width, height);
		bool stop = false;
		var changes = Task.Run(() =>
		{
			for (int i = 0; !Volatile.Read(ref stop); i++)
			{
				table.InsertRow(0, $"n{i}");
				table.RemoveRow(table.RowCount - 1);
				if (i % 50 == 0) table.SetData(Enumerable.Range(0, 200).Select(r => new TableRow($"s{r}")));
			}
		});

		try
		{
			for (int i = 0; i < 500; i++)
			{
				table.MeasureDOM(new LayoutConstraints(0, width, 0, height));
				table.PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
			}
		}
		finally
		{
			Volatile.Write(ref stop, true);
		}
		Assert.True(changes.Wait(TimeSpan.FromSeconds(10)));

		Assert.Equal(200, table.RowCount);
	}
}
