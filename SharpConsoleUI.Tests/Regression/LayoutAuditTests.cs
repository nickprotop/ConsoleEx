// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Rendering;
using Xunit;
using HAlign = SharpConsoleUI.Layout.HorizontalAlignment;
using VAlign = SharpConsoleUI.Layout.VerticalAlignment;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>Where the containers put their children, and how tall and wide they make them.</summary>
public class LayoutAuditTests : ControlAuditBase
{
	private static MarkupControl Text(params string[] lines) => new(lines.ToList());

	private static MarkupControl Lines(int count) => Text(Enumerable.Range(0, count).Select(i => "line" + i).ToArray());

	private static ScrollablePanelControl Scroll(params IWindowControl[] children)
	{
		var panel = new ScrollablePanelControl { HorizontalAlignment = HAlign.Stretch };
		foreach (var child in children) panel.AddControl(child);
		return panel;
	}

	private static T Fill<T>(T control) where T : IWindowControl
	{
		control.VerticalAlignment = VAlign.Fill;
		return control;
	}

	private static GridControl Grid(GridLength[] columns, GridLength[] rows)
	{
		var grid = new GridControl { HorizontalAlignment = HAlign.Stretch };
		foreach (var column in columns) grid.ColumnDefinitions.Add(column);
		foreach (var row in rows) grid.RowDefinitions.Add(row);
		return grid;
	}

	private static GridControl SingleCell(IWindowControl child)
	{
		var grid = Fill(Grid(new[] { GridLength.Star() }, new[] { GridLength.Star() }));
		grid.Place(child, 0, 0);
		return grid;
	}

	private static HorizontalGridControl Column(params IWindowControl[] children) => Column(out _, children);

	private static HorizontalGridControl Column(out ColumnContainer column, params IWindowControl[] children)
	{
		var host = new HorizontalGridControl { HorizontalAlignment = HAlign.Stretch };
		column = new ColumnContainer(host);
		foreach (var child in children) column.AddContent(child);
		host.AddColumn(column);
		return host;
	}

	private static IWindowControl Host(string kind, IWindowControl child)
	{
		switch (kind)
		{
			case "tab":
				var tab = new TabControl { HorizontalAlignment = HAlign.Stretch };
				tab.AddTab("Tab", child);
				return tab;
			case "collapsible":
				var collapsible = new CollapsiblePanel { Title = "T", HorizontalAlignment = HAlign.Stretch };
				collapsible.AddControl(child);
				return collapsible;
			case "column":
				return Column(child);
			case "panel":
				return Scroll(child);
			default:
				return child;
		}
	}

	private LayoutRect Area(IWindowControl control) => Window.Renderer!.GetLayoutNode(control)!.AbsoluteBounds;

	private string[] Frame(Invalidation work)
	{
		Window.Invalidate(work);
		Render();
		return Driver.CaptureComposed()!.ToLines().Select(line => line.TrimEnd()).ToArray();
	}

	#region Filling a height nobody gave

	private static IWindowControl FillControl(string kind)
	{
		switch (kind)
		{
			case "table":
				var table = new TableControl();
				table.AddColumn("Name");
				for (int i = 0; i < 3; i++) table.AddRow("row" + i);
				return Fill(table);
			case "treetable": return Fill(new TreeTableControl());
			case "editor": return Fill(new MultilineEditControl());
			case "canvas": return Fill(new CanvasControl(10, 4));
			case "surface": return Fill(new SurfaceViewControl());
			default: return Fill(new VideoControl());
		}
	}

	[Theory]
	[InlineData("table", "tab")]
	[InlineData("table", "collapsible")]
	[InlineData("treetable", "tab")]
	[InlineData("editor", "tab")]
	[InlineData("editor", "collapsible")]
	[InlineData("canvas", "tab")]
	[InlineData("surface", "tab")]
	[InlineData("video", "tab")]
	public void AFillControlInAContainerSizedByItsContentTakesItsOwnHeight(string kind, string host)
	{
		var control = FillControl(kind);
		Assert.True(Task.Run(() => Show(Host(host, control))).Wait(TimeSpan.FromSeconds(8)), "the layout never finished");
		Assert.InRange(Area(control).Height, 0, 100);
	}

	[Fact]
	public void AFillTableInATabThatDoesNotFillShowsItsRows()
	{
		Assert.True(Task.Run(() => Show(Host("tab", FillControl("table")))).Wait(TimeSpan.FromSeconds(8)));
		Assert.Contains(Screen(), line => line.Contains("row2"));
	}

	#endregion

	#region Scroll panels hold still

	[Fact]
	public void ARepaintDoesNotMoveTheContentOfAScrollPanel()
	{
		for (int width = 16; width <= 60; width++)
		{
			var reply = new ButtonControl { Text = "Reply" };
			Show(Fill(Scroll(Text("The quick brown fox jumps over the lazy dog today"), reply, new ButtonControl { Text = "Copy" })), width);
			var before = Frame(Invalidation.Relayout);
			Assert.Equal(before, Frame(Invalidation.Repaint));
			Key(ConsoleKey.Tab, '\t');
			Render();
			Assert.Equal(before, Frame(Invalidation.Repaint));
		}
	}

	[Theory]
	[InlineData("grid")]
	[InlineData("column")]
	public void WrappedTextInANestedScrollPanelLeavesNoBlankRow(string host)
	{
		var after = Text("AFTER");
		var panel = Fill(Scroll(Text("aaaa bbbb cccc dddd"), after));
		Show(host == "grid" ? SingleCell(panel) : Fill(Column(panel)), 19, 8);
		var screen = Screen();
		Assert.Equal("aaaa bbbb cccc dddd", screen[0]);
		Assert.Equal("AFTER", screen[1]);
	}

	[Theory]
	[InlineData("tab")]
	[InlineData("collapsible")]
	public void ASelfSizedScrollPanelDrawsTheSameEveryTime(string host)
	{
		for (int width = 5; width <= 40; width++)
		{
			for (int height = 4; height <= 14; height += 5)
			{
				Show(Host(host, Scroll(Text("fffffff mmmmmmmm x aa hhhhhh dddddddd kkkkk uu ooooo kkk"))), width, height);
				var first = Frame(Invalidation.Relayout);
				Assert.Equal(first, Frame(Invalidation.Relayout));
				Assert.Equal(first, Frame(Invalidation.Repaint));
				Assert.Equal(first, Frame(Invalidation.Relayout));
			}
		}
	}

	[Fact]
	public void NestingScrollPanelsDoesNotMultiplyTheWork()
	{
		long Measures(int depth, bool grids, Invalidation work)
		{
			IWindowControl content = Text("x");
			for (int i = 0; i < depth; i++) content = grids ? SingleCell(content) : Fill(Scroll(content));
			Show(content, 60, 30);
			Frame(Invalidation.Relayout);

			// The count is shared with the tests running alongside, which can only add to it. The lowest of
			// several frames is this window's own.
			long lowest = long.MaxValue;
			for (int i = 0; i < 20; i++)
			{
				long before = LayoutNode.MeasureInvocationCount;
				Frame(work);
				lowest = Math.Min(lowest, LayoutNode.MeasureInvocationCount - before);
			}
			return lowest;
		}

		Assert.InRange(Measures(6, grids: false, Invalidation.Relayout), 0, 200);
		Assert.InRange(Measures(6, grids: false, Invalidation.Repaint), 0, 100);
		Assert.InRange(Measures(6, grids: true, Invalidation.Relayout), 0, 200);
	}

	#endregion

	#region Grid tracks

	[Fact]
	public void AHeadingAcrossAnAutoAndAStarColumnDoesNotWidenTheAutoColumn()
	{
		var grid = Grid(new[] { GridLength.Auto(), GridLength.Star() }, new[] { GridLength.Auto(), GridLength.Auto() });
		grid.Place(Text("This is a heading over all"), 0, 0, 1, 2);
		grid.Place(Text("Name"), 1, 0);
		var value = Text("VALUE");
		grid.Place(value, 1, 1);
		Show(grid);
		var screen = Screen();
		Assert.Equal("This is a heading over all", screen[0]);
		Assert.Equal("NameVALUE", screen[1]);
	}

	[Fact]
	public void ACellAcrossAutoColumnsOnlyAddsWhatTheyLack()
	{
		var grid = Grid(new[] { GridLength.Auto(), GridLength.Auto(), GridLength.Auto() }, new[] { GridLength.Auto(), GridLength.Auto(), GridLength.Auto() });
		grid.ColumnGap = 4;
		grid.Place(Text(new string('c', 22)), 1, 0, 1, 2); // placed first: the order must not matter
		grid.Place(Text(new string('a', 20)), 0, 0);
		grid.Place(Text("b"), 0, 1);
		var last = Text("Z");
		grid.Place(last, 0, 2);
		Show(grid, 60);
		Screen();
		Assert.Equal(29, Area(last).X);

		grid.Place(Text(new string('d', 28)), 2, 0, 1, 2); // three columns short: 28 - (20 + 4 + 1)
		var screen = Screen();
		Assert.Equal(new string('d', 28), screen[2]);
		Assert.Equal(32, Area(last).X);
	}

	#endregion

	#region Nothing left to fill

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AFillChildBelowContentTallerThanItsHostCanBeScrolledTo(bool inPanel)
	{
		var list = Fill(new ListControl());
		for (int i = 0; i < 3; i++) list.AddItem("item" + i);
		var panel = Fill(Scroll(Lines(14), list));
		if (inPanel) Show(panel, 30, 8);
		else
		{
			Show(Lines(14), 30, 8);
			Window.AddControl(list);
		}
		Screen();
		if (inPanel) panel.ScrollToBottom(); else Window.GoToBottom();
		Screen();
		Assert.Contains(Screen(), line => line.Contains("item2"));
	}

	[Fact]
	public void AFocusedButtonInAPanelBelowTallContentIsOnScreen()
	{
		Show(Lines(14), 30, 8);
		var button = new ButtonControl { Text = "Send" };
		Window.AddControl(Scroll(button));
		Screen();
		Window.FocusManager.SetFocus(button, FocusReason.Programmatic);
		Window.GoToBottom();
		Screen();
		Assert.Contains(Screen(), line => line.Contains("Send"));
	}

	#endregion

	#region Splitters follow the mouse

	[Fact]
	public void AGridSplitterDraggedPastItsLimitComesBackWithTheMouse()
	{
		var grid = Fill(Grid(new[] { GridLength.Star(1, 10), GridLength.Star(1, 10) }, new[] { GridLength.Star() }));
		grid.Place(Text("left"), 0, 0);
		grid.Place(Text("right"), 0, 1);
		grid.AddColumnSplitterAfter(0);
		Show(grid, 41, 8);
		Screen();
		int Handle() => grid.GetColumnSplitterScreenX(0, Window) - 1;
		int start = Handle();
		Press(start, 3);
		foreach (int pointer in new[] { 12, 2, 12, start, 38, 25 })
		{
			Drag(pointer, 3);
			Screen();
			Assert.Equal(Math.Clamp(pointer, 10, 30), Handle());
		}
		Drag(15, 3);
		Drag(22, 3); // two moves in one frame
		Screen();
		Assert.Equal(22, Handle());
	}

	[Fact]
	public void AHorizontalSplitterDraggedPastItsLimitComesBackWithTheMouse()
	{
		var splitter = new HorizontalSplitterControl();
		Show(Fill(Column(Fill(Scroll(Text("a"))), splitter, Fill(Scroll(Text("b"))))), 30, 21);
		Screen();
		int start = splitter.ActualY;
		Press(3, start);
		foreach (int pointer in new[] { 6, 0, 6, start })
		{
			Drag(3, pointer);
			Screen();
			Assert.Equal(Math.Max(3, pointer), splitter.ActualY);
		}
	}

	[Fact]
	public void AColumnSplitterDraggedPastItsLimitComesBackWithTheMouse()
	{
		var host = Fill(new HorizontalGridControl { HorizontalAlignment = HAlign.Stretch });
		var left = new ColumnContainer(host);
		var right = new ColumnContainer(host);
		left.AddContent(Text("a"));
		right.AddContent(Text("b"));
		host.AddColumn(left);
		host.AddColumnWithSplitter(right);
		var splitter = host.Splitters[0];
		Show(host, 41, 8);
		Screen();
		int start = splitter.ActualX;
		Press(start, 3);
		Drag(12, 3);
		Screen();
		Assert.Equal(12, splitter.ActualX);
		Drag(0, 3);
		Screen();
		Drag(12, 3);
		Screen();
		Assert.Equal(12, splitter.ActualX);
	}

	#endregion

	#region Explicit sizes and margins

	[Theory]
	[InlineData("window")]
	[InlineData("column")]
	[InlineData("collapsible")]
	[InlineData("panel")]
	[InlineData("tab")]
	public void AnExplicitSizeHoldsInEveryContainer(string kind)
	{
		var child = Fill(Scroll(Text("x")));
		child.Height = 4;
		child.Width = 12;
		Show(Fill(Host(kind, child)), 30, 12);
		Screen();
		Assert.Equal((12, 4), (Area(child).Width, Area(child).Height));
	}

	[Theory]
	[InlineData("collapsible")]
	[InlineData("tab")]
	public void AnExplicitWidthKeepsTheAlignment(string kind)
	{
		var child = new ScrollablePanelControl { Width = 10, HorizontalAlignment = HAlign.Right };
		child.AddControl(Text("x"));
		Show(Fill(Host(kind, child)), 30, 12);
		Screen();
		Assert.Equal((20, 10), (Area(child).X, Area(child).Width));
	}

	[Fact]
	public void AColumnKeepsItsMargin()
	{
		var host = Column(out var column, Text("text"));
		column.Margin = new Margin(5, 2, 3, 1);
		Show(host);
		Window.AddControl(Text("below"));
		var screen = Screen();
		Assert.Equal("     text", screen[2]);
		Assert.Equal("below", screen[4]);
	}

	[Fact]
	public void AGridWithOnlyDockedChildrenKeepsItsMarginAndPadding()
	{
		var grid = Fill(new GridControl { HorizontalAlignment = HAlign.Stretch, Margin = new Margin(5, 2, 0, 0), Padding = new Padding(1, 1, 0, 0) });
		grid.DockChild(Text("docked"), Dock.Top);
		Show(grid);
		Assert.Equal("      docked", Screen()[3]);
	}

	[Theory]
	[InlineData("column")]
	[InlineData("panel")]
	[InlineData("collapsible")]
	public void FillChildrenLeaveNoRowUnused(string kind)
	{
		var children = Enumerable.Range(0, 3).Select(_ => Fill(Scroll(Text("a")))).ToArray();
		IWindowControl host;
		if (kind == "collapsible")
		{
			var collapsible = new CollapsiblePanel { Title = "T", HorizontalAlignment = HAlign.Stretch };
			foreach (var child in children) collapsible.AddControl(child);
			host = collapsible;
		}
		else host = kind == "column" ? Column(children) : Scroll(children);
		Show(Fill(host), 30, 12);
		foreach (var work in new[] { Invalidation.Relayout, Invalidation.Repaint })
		{
			Frame(work);
			Assert.Equal(12, Area(children[2]).Bottom);
			Assert.Equal(Area(children[0]).Bottom, Area(children[1]).Y);
			Assert.InRange(children.Max(c => Area(c).Height) - children.Min(c => Area(c).Height), 0, 1);
		}
	}

	#endregion

	#region Taking children out

	[Fact]
	public void RemovingAndClearingReachDockedChildren()
	{
		var grid = SingleCell(Text("cell"));
		var first = Text("first");
		grid.DockChild(first, Dock.Top);
		grid.DockChild(Text("second"), Dock.Top);
		Show(grid);
		grid.RemoveControl(first);
		Assert.Equal("second", Screen()[0]);
		Assert.Null(first.Container);
		grid.ClearControls();
		Assert.Empty(grid.Children);
		Assert.All(Screen(), line => Assert.Equal("", line));
	}

	[Fact]
	public void ARebuiltHorizontalGridKeepsItsDockedChildren()
	{
		var host = Fill(Column(Text("cell")));
		host.DockChild(Text("docked"), Dock.Top);
		Show(host);
		var extra = new ColumnContainer(host);
		extra.AddContent(Text("more"));
		host.AddColumn(extra);
		Assert.Equal("docked", Screen()[0]);
	}

	[Fact]
	public void AControlTakenOutOfACellGivesUpTheFocus()
	{
		var first = new ButtonControl { Text = "A" };
		var second = new ButtonControl { Text = "B" };
		var grid = SingleCell(first);
		Show(grid);
		Window.FocusManager.SetFocus(first, FocusReason.Programmatic);
		grid.ReplaceControl(first, second);
		Assert.NotSame(first, Window.FocusManager.FocusedControl);

		Window.FocusManager.SetFocus(second, FocusReason.Programmatic);
		var cell = grid[0, 0];
		cell.Content = null;
		Assert.NotSame(second, Window.FocusManager.FocusedControl);
	}

	[Fact]
	public void AColumnForgetsTheWidthOfAChildThatLeft()
	{
		var host = new HorizontalGridControl();
		var column = new ColumnContainer(host);
		var wide = new MarkupControl(new List<string> { "x" }) { Width = 25 };
		column.AddContent(wide);
		Assert.Equal(25, column.MinWidth);
		column.AddContent(new MarkupControl(new List<string> { "y" }) { Width = 8 });
		column.RemoveContent(wide);
		Assert.Equal(8, column.MinWidth);
		column.ClearContents();
		Assert.Null(column.MinWidth);

		column.MinWidth = 12;
		column.AddContent(wide = new MarkupControl(new List<string> { "x" }) { Width = 25 });
		Assert.Equal(25, column.MinWidth);
		column.DetachContent(wide);
		Assert.Equal(12, column.MinWidth);
	}

	#endregion

	[Fact]
	public void ANestedScrollPanelDoesNotAskForWidthItDoesNotNeed()
	{
		var outer = Fill(Scroll(Scroll(Text("short"))));
		outer.HorizontalScrollMode = ScrollMode.Scroll;
		Show(outer, 30, 8);
		Screen();
		Assert.False(outer.HasHorizontalScrollbar);

		var wide = Fill(Scroll(Scroll(new MarkupControl(new List<string> { new string('w', 50) }) { Wrap = false })));
		wide.HorizontalScrollMode = ScrollMode.Scroll;
		Show(wide, 30, 8);
		Screen();
		Assert.True(wide.HasHorizontalScrollbar);
	}

	[Fact]
	public void SettingTheSameValueAgainAsksForNothing()
	{
		var host = Column(out var column, Text("x"));
		var panel = Scroll(Text("y"));
		column.AddContent(panel);
		Show(host);
		void Set()
		{
			column.BackgroundColor = Color.Red;
			column.ForegroundColor = Color.Blue;
			column.Margin = new Margin(1, 0, 0, 0);
			column.Visible = true;
			column.IsEnabled = true;
			column.HorizontalAlignment = HAlign.Stretch;
			column.VerticalAlignment = VAlign.Fill;
			panel.BackgroundColor = Color.Red;
			panel.ForegroundColor = Color.Blue;
		}
		Set();
		Render();
		Render();
		Set();
		Assert.Equal(FrameWork.None, Window.PendingWork);
	}
}
