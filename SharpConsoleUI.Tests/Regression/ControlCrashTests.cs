// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Specialized;
using System.Diagnostics;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Controls.Terminal;
using SharpConsoleUI.Imaging;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>Controls that threw, or never returned, on input an app or a user can give them.</summary>
public class ControlCrashTests : ControlAuditBase
{
	private const int HangLimitMs = 3000;
	private const int RaceMs = 1000;

	private sealed class Rows(int count) : ITableDataSource
	{
		public int RowCount => count;
		public int ColumnCount => 1;
		public string GetColumnHeader(int columnIndex) => "H";
		public string GetCellValue(int rowIndex, int columnIndex) =>
			rowIndex < count ? "row" + rowIndex : throw new ArgumentOutOfRangeException(nameof(rowIndex));
		public event NotifyCollectionChangedEventHandler? CollectionChanged { add { } remove { } }
	}

	private static TableControl EditableTable()
	{
		var table = new TableControl { ReadOnly = false, InlineEditingEnabled = true };
		table.AddColumn("A");
		table.AddRow("one");
		table.AddRow("two");
		return table;
	}

	[Fact]
	public void Table_FilterAfterSwappingTheSource_CountsTheNewRows()
	{
		var table = new TableControl { ReadOnly = false, FilteringEnabled = true, DataSource = new Rows(100) };
		Show(table);
		table.ApplyFilter("row1");

		table.DataSource = new Rows(5);
		table.ApplyFilter("row1");

		Assert.Equal(1, table.RowCount);
	}

	[Theory]
	[InlineData("navigation")]
	[InlineData("readonly")]
	[InlineData("editing")]
	public void Table_TurningEditingOffDuringAnEdit_CancelsIt(string off)
	{
		var table = EditableTable();
		Show(table);
		table.SelectedRowIndex = 0;
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.F2);
		Assert.True(table.IsEditing);
		int cancelled = 0;
		table.CellEditCancelled += (_, _) => cancelled++;

		if (off == "navigation") table.CellNavigationEnabled = false;
		else if (off == "readonly") table.ReadOnly = true;
		else table.InlineEditingEnabled = false;

		Assert.False(table.IsEditing);
		Assert.Equal(1, cancelled);
		Key(ConsoleKey.Enter, '\r');
		Assert.Equal("one", table.Rows[0].Cells[0]);
	}

	[Fact]
	public void Prompt_MinRowsAboveMaxRows_MeasuresTheMinimum()
	{
		var prompt = new PromptControl { Multiline = true, MaxRows = 4, MinRows = 8 };
		Show(prompt);
		Type("hi");
		Render();
		Assert.Equal(8, prompt.ActualHeight);
	}

	[Fact]
	public void Editor_DedentingASelection_KeepsTheCaretOnTheText()
	{
		var editor = new MultilineEditControl("    hello", 6);
		Show(editor);
		editor.IsEditing = true;
		Key(ConsoleKey.Home, control: true);
		Key(ConsoleKey.End, shift: true);
		Key(ConsoleKey.Tab, '\t', shift: true);
		Assert.Equal("hello", editor.GetSelectedText());

		editor.ClearSelection();
		Type("x");

		Assert.Equal("hellox", editor.Content);
	}

	[Fact]
	public void Editor_IndentingASelection_KeepsTheSameTextSelected()
	{
		var editor = new MultilineEditControl("one two", 6);
		Show(editor);
		editor.IsEditing = true;
		editor.SelectRange(0, 4, 0, 7);
		Key(ConsoleKey.Tab, '\t');
		Assert.Equal("two", editor.GetSelectedText());
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void Editor_NarrowerThanItsScrollbars_TakesClicks(int width)
	{
		var editor = new MultilineEditControl(string.Join("\n", Enumerable.Repeat("some long line", 200)), 6)
		{
			WrapMode = WrapMode.NoWrap,
			ShowLineNumbers = true,
			Width = width
		};
		Show(editor);
		for (int y = 0; y < 8; y++)
			for (int x = 0; x < width; x++) Click(x, y);
		Render();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void List_ClearedByItsOwnClickHandler_DoesNotThrow(bool singleClick)
	{
		var list = new ListControl { ActivateOnSingleClick = singleClick };
		list.StringItems = ["a", "b", "c"];
		int activated = 0;
		list.ItemActivated += (_, _) => activated++;
		if (singleClick) list.MouseClick += (_, _) => list.ClearItems();
		else list.MouseDoubleClick += (_, _) => list.ClearItems();
		Show(list);

		Click(2, 1);
		Click(2, 1);

		Assert.Equal(1, activated);
	}

	[Fact]
	public void List_ClickBelowTheLastRowShown_SelectsNothing()
	{
		var list = new ListControl { MaxVisibleItems = 2, VerticalAlignment = VerticalAlignment.Fill };
		list.StringItems = ["a", "b", "c", "d", "e"];
		Show(list);

		Click(2, 4);

		Assert.Equal(-1, list.SelectedIndex);
	}

	[Fact]
	public void Column_ContentWiderThanItsMaximum_IsHeldToTheMaximum()
	{
		var grid = new HorizontalGridControl();
		var column = new ColumnContainer(grid) { Width = 20, MaxWidth = 30 };
		column.AddContent(new ButtonControl { Text = "x", Width = 40 });
		grid.AddColumn(column);
		Show(grid, 80);
		Assert.Equal(30, column.ActualWidth);
	}

	[Fact]
	public void Grid_RemovingATrackWhileItAnimates_EndsTheAnimation()
	{
		var grid = new GridControl();
		grid.ColumnDefinitions.Add(GridLength.Cells(5));
		grid.ColumnDefinitions.Add(GridLength.Cells(9));
		grid.Place(new MarkupControl(["a"]), 0, 0);
		Show(grid);
		grid.AnimateColumnWidth(1, 0, TimeSpan.FromMilliseconds(300));

		grid.ColumnDefinitions.RemoveAt(1);
		System.Animations.Update(TimeSpan.FromMilliseconds(50));
		System.Animations.Update(TimeSpan.FromSeconds(1));

		Assert.Single(grid.ColumnDefinitions);
		Assert.Equal(0, System.Animations.ActiveCount);
	}

	[Fact]
	public void Grid_Disposed_StopsAnimating()
	{
		var grid = new GridControl();
		grid.ColumnDefinitions.Add(GridLength.Cells(5));
		grid.Place(new MarkupControl(["a"]), 0, 0);
		Show(grid);
		grid.AnimateColumnWidth(0, 20, TimeSpan.FromSeconds(5));

		Window.RemoveContent(grid);
		grid.Dispose();
		System.Animations.Update(TimeSpan.FromMilliseconds(50));

		Assert.Equal(0, System.Animations.ActiveCount);
	}

	[Fact]
	public void Markup_FewerLinksThanTheFocusedOne_LeftGoesToTheLastLeft()
	{
		var markup = new MarkupControl(["[link=http://a]a[/] [link=http://b]b[/] [link=http://c]c[/] [link=http://d]d[/]"]);
		string? opened = null;
		markup.LinkClicked += (_, e) => opened = e.Url;
		Show(markup);
		Click(6, 0);
		markup.SetContent(["[link=http://a]a[/] [link=http://b]b[/]"]);
		Render();

		Key(ConsoleKey.LeftArrow);
		Key(ConsoleKey.Enter, '\r');

		Assert.Equal("http://b", opened);
	}

	[Fact]
	public void Markup_ClickPastAWrappedLink_FocusesTheClickedLink()
	{
		var markup = new MarkupControl(["[link=http://a]aaaa bbbb cccc dddd eeee[/] [link=http://b]zz[/]"]) { Wrap = true };
		string? opened = null;
		markup.LinkClicked += (_, e) => opened = e.Url;
		Show(markup, 10);
		var screen = Screen();
		int row = Array.FindIndex(screen, line => line.Contains("zz"));
		Click(screen[row].IndexOf("zz", StringComparison.Ordinal), row);
		Assert.Equal("http://b", opened);

		Key(ConsoleKey.LeftArrow);
		Key(ConsoleKey.Enter, '\r');

		Assert.Equal("http://a", opened);
	}

	[Theory]
	[InlineData(0, 5)]
	[InlineData(10, 0)]
	[InlineData(0, 0)]
	public void Terminal_ResizedToNothingAndBack_StillWrites(int width, int height)
	{
		var machine = new VT100Machine(10, 5);
		machine.Resize(width, height);
		machine.Process("lost"u8);
		machine.Resize(10, 5);
		machine.Process("\x1b[Hok"u8);
		Assert.Equal('o', (char)machine.Screen.GetCell(0, 0).Character.Value);
	}

	[Theory]
	[InlineData(1000, 20)]
	[InlineData(100, 2)]
	[InlineData(10, 1000)]
	public void Image_FillingWithAnExtremeShape_CoversTheArea(int width, int height)
	{
		var source = new PixelBuffer(width, height);
		for (int y = 0; y < height; y++)
			for (int x = 0; x < width; x++) source.SetPixel(x, y, new ImagePixel(255, 0, 0));
		var image = new ImageControl { Source = source, ScaleMode = ImageScaleMode.Fill };
		var area = new LayoutRect(0, 0, 80, 50);
		var buffer = new CharacterBuffer(80, 50, Color.Black);

		image.PaintDOM(buffer, area, area, Color.White, Color.Black);

		foreach (var (x, y) in new[] { (0, 0), (79, 0), (0, 49), (79, 49), (40, 25) })
			Assert.NotEqual(' ', (char)buffer.GetCell(x, y).Character.Value);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(0)]
	public void Spectre_NarrowerThanItsMargins_Measures(int width)
	{
		var control = new SpectreRenderableControl(new Spectre.Console.Text("hello")) { Margin = new Margin(2, 0, 2, 0) };
		Assert.InRange(control.MeasureDOM(new LayoutConstraints(0, width, 0, 5)).Width, 0, width);
	}

	[Fact]
	public void Spectre_Link_ShowsOnlyItsText()
	{
		Show(new SpectreRenderableControl(new Spectre.Console.Markup("[link=http://example.com]here[/] ok")));
		Assert.Equal("here ok", Screen()[0]);
	}

	[Fact]
	public void RangeSlider_MinRangeWiderThanTheScale_SpansTheScale()
	{
		var slider = new RangeSliderControl { MinRange = 150 };
		Assert.Equal((0d, 100d), (slider.LowValue, slider.HighValue));
		Assert.Equal(150, slider.MinRange);

		var shrunk = new RangeSliderControl { MinRange = 50 };
		shrunk.MaxValue = 40;
		shrunk.LowValue = 10;
		Assert.Equal((0d, 40d), (shrunk.LowValue, shrunk.HighValue));
	}

	[Theory]
	[InlineData(ConsoleKey.DownArrow, false)]
	[InlineData(ConsoleKey.UpArrow, false)]
	[InlineData(ConsoleKey.DownArrow, true)]
	[InlineData(ConsoleKey.UpArrow, true)]
	public void Menu_WithNothingToMoveTo_ReturnsFromTheKey(ConsoleKey key, bool separatorsOnly)
	{
		var file = new MenuItem { Text = "File" };
		file.Children.Add(new MenuItem { Text = "off", IsEnabled = false, IsSeparator = separatorsOnly });
		var menu = new MenuControl();
		menu.Items.Add(file);
		Show(menu);
		Click(2, 0);
		Assert.True(file.IsOpen);

		var handled = new Thread(() => menu.ProcessKey(new ConsoleKeyInfo('\0', key, false, false, false))) { IsBackground = true };
		handled.Start();

		Assert.True(handled.Join(HangLimitMs), "the key never returned");
	}

	[Theory]
	[InlineData(ConsoleKey.RightArrow)]
	[InlineData(ConsoleKey.LeftArrow)]
	public void Menu_WithEveryTopItemOff_ReturnsFromTheKey(ConsoleKey key)
	{
		var menu = new MenuControl();
		menu.Items.Add(new MenuItem { Text = "off", IsEnabled = false });
		Show(menu);

		var handled = new Thread(() => menu.ProcessKey(new ConsoleKeyInfo('\0', key, false, false, false))) { IsBackground = true };
		handled.Start();

		Assert.True(handled.Join(HangLimitMs), "the key never returned");
	}

	[Theory]
	[InlineData(ChartAxisKind.Numeric)]
	[InlineData(ChartAxisKind.Time)]
	public void ChartAxis_StepsSmallerThanTheValuesCanHold_StillEnds(ChartAxisKind kind)
	{
		// MaxTicks only bounds the failure; without it the unfixed loop runs until memory is gone.
		var axis = new ChartAxis { Kind = kind, MaxTicks = 1000 };
		var ticks = axis.SelectTicks(6.39e17, 6.39e17 + 256, 200);
		Assert.NotEmpty(ticks);
		Assert.Equal(ticks.Count, ticks.Select(tick => tick.Value).Distinct().Count());
	}

	/// <summary>Repeats both sides at once and returns the first failure of either.</summary>
	private static Exception? Together(Action change, Action draw)
	{
		Exception? failure = null;
		using var stop = new CancellationTokenSource();
		var writer = Task.Run(() =>
		{
			try { while (!stop.IsCancellationRequested) change(); }
			catch (Exception e) { Interlocked.CompareExchange(ref failure, e, null); }
		});
		var clock = Stopwatch.StartNew();
		try { while (clock.ElapsedMilliseconds < RaceMs && Volatile.Read(ref failure) == null) draw(); }
		catch (Exception e) { Interlocked.CompareExchange(ref failure, e, null); }
		stop.Cancel();
		Assert.True(writer.Wait(HangLimitMs), "the writer is stuck");
		return failure;
	}

	private static readonly LayoutRect Area = new(0, 0, 40, 12);

	private static Action Draws(BaseControl control)
	{
		var buffer = new CharacterBuffer(Area.Width, Area.Height, Color.Black);
		return () =>
		{
			control.MeasureDOM(new LayoutConstraints(0, Area.Width, 0, Area.Height));
			control.PaintDOM(buffer, Area, Area, Color.White, Color.Black);
		};
	}

	[Fact]
	public void List_ChangedFromAnotherThread_Draws()
	{
		var list = new ListControl { VerticalAlignment = VerticalAlignment.Fill, AutoAdjustWidth = true };
		int added = 0;
		Assert.Null(Together(() => { list.AddItem("x"); if (++added % 40 == 0) list.ClearItems(); }, Draws(list)));
	}

	[Fact]
	public void Tree_ChangedFromAnotherThread_Draws()
	{
		var tree = new TreeControl();
		var root = tree.AddRootNode("root");
		root.IsExpanded = true;
		var kept = new Queue<TreeNode>();
		Assert.Null(Together(() => { kept.Enqueue(root.AddChild("kid")); if (kept.Count > 30) root.RemoveChild(kept.Dequeue()); }, Draws(tree)));
	}

	[Fact]
	public void Tree_NodeMovedDeeper_IsDrawnAtItsNewDepth()
	{
		var tree = new TreeControl();
		var top = tree.AddRootNode("top");
		var middle = top.AddChild("middle");
		var moved = top.AddChild("moved");
		Show(tree);
		int before = Screen()[2].IndexOf("moved", StringComparison.Ordinal);

		top.RemoveChild(moved);
		middle.AddChild(moved);

		int after = Screen()[2].IndexOf("moved", StringComparison.Ordinal);
		Assert.True(after > before, $"was at {before}, now at {after}");
	}

	[Theory]
	[InlineData(ChartPlotType.Line)]
	[InlineData(ChartPlotType.Gauge)]
	public void Chart_FedFromAnotherThread_Draws(ChartPlotType plot)
	{
		var chart = new ChartControl { PlotType = plot };
		var series = chart.AddSeries("feed");
		int x = 0;
		Assert.Null(Together(() => { series.AddPoint(new ChartPoint(x++, x % 7)); if (x % 50 == 0) series.Clear(); }, Draws(chart)));
	}
}
