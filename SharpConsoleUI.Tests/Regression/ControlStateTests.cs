// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Containers, menus and splitters that ended up in a state nobody asked for: a size from an old border,
/// a page that outlived its item, a splitter that moved nothing.
/// </summary>
public class ControlStateTests : ControlAuditBase
{
	private sealed class Leaf : ButtonControl
	{
		public bool Gone { get; private set; }
		protected override void OnDisposing() { Gone = true; base.OnDisposing(); }
	}

	private static MarkupControl Text(params string[] lines) => new(lines.ToList());

	private static ScrollablePanelControl Rows(int count)
	{
		var panel = new ScrollablePanelControl { Height = 6 };
		for (int i = 0; i < count; i++) panel.AddControl(Text("row" + i));
		return panel;
	}

	private static GridControl Columns(params GridLength[] columns)
	{
		var grid = new GridControl { VerticalAlignment = VerticalAlignment.Fill };
		foreach (var column in columns) grid.ColumnDefinitions.Add(column);
		grid.RowDefinitions.Add(GridLength.Star());
		return grid;
	}

	private static MenuItem Item(string text, params MenuItem[] children)
	{
		var item = new MenuItem { Text = text };
		foreach (var child in children) item.AddChild(child);
		return item;
	}

	private void TabFromNothing()
	{
		Window.FocusManager.SetFocus(null, FocusReason.Programmatic);
		Key(ConsoleKey.Tab, '\t');
	}

	#region Sizes

	[Fact]
	public void AScrollbarWithNoLimitAsksForASensibleLength()
	{
		var bar = new ScrollbarControl();
		Assert.InRange(bar.MeasureDOM(new LayoutConstraints(0, 40, 0, int.MaxValue)).Height, 1, 1000);

		bar.Orientation = ScrollbarOrientation.Horizontal;
		bar.Margin = new Margin(1, 0, 1, 0);
		Assert.InRange(bar.MeasureDOM(new LayoutConstraints(0, int.MaxValue, 0, 40)).Width, 3, 1000);
	}

	[Fact]
	public void AHorizontalSplitterWithNoLimitAsksForASensibleWidth()
	{
		var size = new HorizontalSplitterControl().MeasureDOM(new LayoutConstraints(0, int.MaxValue, 0, 10));
		Assert.InRange(size.Width, 1, 1000);
	}

	[Fact]
	public void APanelWithAMarginAndNoLimitStillHasAWidth()
	{
		var panel = new ScrollablePanelControl { Margin = new Margin(1, 0, 1, 0) };
		Assert.True(panel.MeasureDOM(new LayoutConstraints(0, int.MaxValue, 0, 10)).Width > 0);
	}

	[Fact]
	public void APanelNotDrawnYetMeasuresItsTextAtTheFullWidth()
	{
		var panel = new ScrollablePanelControl();
		panel.AddControl(Text("aaaa bbbb"));
		Assert.Equal(1, panel.MeasureContentHeight(9));
	}

	[Fact]
	public void AnOverlaidScrollbarTakesNoWidthFromTheText()
	{
		var panel = new ScrollablePanelControl { BorderStyle = BorderStyle.Single, ScrollbarOverlay = true, Height = 6 };
		for (int i = 0; i < 8; i++) panel.AddControl(Text("aaaaaaaa bbbbbbbbb"));
		Show(panel, 20);
		Assert.Equal(8, panel.MeasureContentHeight(18));
	}

	[Fact]
	public void ABorderAddedToAPanelShrinksItsViewportAtOnce()
	{
		var panel = Rows(20);
		Show(panel);
		var bounds = new LayoutRect(0, 0, 40, 6);
		Assert.Equal(6, panel.ResolveContentMetrics(bounds).Height);
		panel.BorderStyle = BorderStyle.Single;
		Assert.Equal(4, panel.ResolveContentMetrics(bounds).Height);
	}

	#endregion

	#region Collapsing

	private CollapsiblePanel Animated()
	{
		var panel = new CollapsiblePanel { AnimationMode = CollapsibleAnimationMode.Height };
		panel.AddControl(Text("body1", "body2", "body3", "body4"));
		Show(panel);
		return panel;
	}

	private void Finish()
	{
		for (int i = 0; i < 60; i++) System.Animations.Update(TimeSpan.FromMilliseconds(33));
		Screen();
	}

	[Fact]
	public void ACollapseShrinksTheBodyStepByStep()
	{
		var panel = Animated();
		int open = panel.ActualHeight;
		panel.Collapse();

		var heights = new List<int>();
		for (int i = 0; i < 60; i++)
		{
			System.Animations.Update(TimeSpan.FromMilliseconds(16));
			Screen();
			heights.Add(panel.ActualHeight);
		}

		Assert.Contains(heights, h => h < open && h > heights[^1]);
		Assert.Equal(heights.OrderByDescending(h => h), heights);
		Assert.Equal(open - 4, heights[^1]);
	}

	[Fact]
	public void TogglingFastRunsOneAnimation()
	{
		var panel = Animated();
		panel.Collapse();
		panel.Expand();
		panel.Collapse();
		panel.Expand();
		Assert.Equal(1, System.Animations.ActiveCount);
	}

	[Fact]
	public void APanelCollapsedWithAnAnimationOpensAgainWithoutOne()
	{
		var panel = Animated();
		int open = panel.ActualHeight;
		panel.Collapse();
		Finish();
		panel.AnimationMode = CollapsibleAnimationMode.None;
		panel.Expand();
		Assert.Contains(Screen(), line => line.Contains("body4"));
		Assert.Equal(open, panel.ActualHeight);
	}

	#endregion

	#region Splitters and columns

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ASplitterMovesTheEdgeBetweenAFixedAndAStarColumn(bool starFirst)
	{
		var grid = starFirst ? Columns(GridLength.Star(), GridLength.Cells(20)) : Columns(GridLength.Cells(20), GridLength.Star());
		grid.Place(Text("a"), 0, 0);
		grid.Place(Text("b"), 0, 1);
		grid.AddColumnSplitterAfter(0);
		Show(grid);
		int before = grid.LayoutAlgorithm.LastArrangeMetrics.Item1[0];
		grid.FocusColumnSplitter(0);
		Key(ConsoleKey.RightArrow);
		Render();
		Key(ConsoleKey.RightArrow);
		Render();
		var sizes = grid.LayoutAlgorithm.LastArrangeMetrics.Item1;
		Assert.Equal(before + 2, sizes[0]);
	}

	[Fact]
	public void ASplitterLeavesTheOtherStarColumnsAlone()
	{
		var grid = Columns(GridLength.Star(), GridLength.Cells(10), GridLength.Star());
		for (int i = 0; i < 3; i++) grid.Place(Text("x"), 0, i);
		grid.AddColumnSplitterAfter(0);
		Show(grid);
		var before = grid.LayoutAlgorithm.LastArrangeMetrics.Item1.ToArray();
		grid.FocusColumnSplitter(0);
		for (int i = 0; i < 4; i++) { Key(ConsoleKey.RightArrow); Render(); }
		var after = grid.LayoutAlgorithm.LastArrangeMetrics.Item1;
		Assert.Equal(new[] { before[0] + 4, before[1] - 4, before[2] }, after);
	}

	[Fact]
	public void ASplitterBetweenColumnsTooSmallForTheirMinimumsStays()
	{
		var a = GridLength.Cells(5, 10, null);
		var b = GridLength.Cells(5, 10, null);
		Assert.Equal((a, b), GridSplitterResize.ApplyResize(a, b, 1, 5, 5));
	}

	[Fact]
	public void AColumnAfterAHiddenOneCanStillBeResized()
	{
		var grid = new HorizontalGridControl();
		var columns = new[] { new ColumnContainer(grid) { Width = 5 }, new ColumnContainer(grid) { Width = 10 }, new ColumnContainer(grid) };
		foreach (var column in columns) { column.AddContent(Text("z")); grid.AddColumn(column); }
		Show(grid);
		columns[0].Visible = false;
		Screen();
		columns[1].Width = 15;
		Screen();
		Assert.Equal(15, columns[1].ActualWidth);
	}

	private HorizontalSplitterControl Split(ListControl above, ListControl below, int minimum)
	{
		var splitter = new HorizontalSplitterControl { MinHeightAbove = minimum, MinHeightBelow = minimum };
		Show(above);
		Window.AddControl(splitter);
		Window.AddControl(below);
		Screen();
		return splitter;
	}

	[Theory]
	[InlineData(1)]
	[InlineData(-1)]
	public void ASplitterNeverMovesAgainstTheKey(int delta)
	{
		var above = new ListControl { Height = 2 };
		var below = new ListControl { Height = 1 };
		var splitter = Split(above, below, 5);
		splitter.MoveSplitter(delta);
		Assert.True(above.Height >= 0 && below.Height >= 0, $"{above.Height} and {below.Height}");
		Assert.True((above.Height - 2) * delta >= 0, $"asked for {delta}, above went from 2 to {above.Height}");
	}

	#endregion

	#region Nested and docked children

	[Fact]
	public void TabGoesIntoAGridInsideAGrid()
	{
		var first = new ButtonControl { Text = "one" };
		var second = new ButtonControl { Text = "two" };
		var after = new ButtonControl { Text = "after" };
		var inner = Columns(GridLength.Star(), GridLength.Star());
		inner.Place(first, 0, 0);
		inner.Place(second, 0, 1);
		var outer = Columns(GridLength.Star(), GridLength.Star());
		outer.Place(inner, 0, 0);
		outer.Place(after, 0, 1);
		Show(outer);

		TabFromNothing();
		Assert.Same(first, Window.FocusManager.FocusedControl);
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(second, Window.FocusManager.FocusedControl);
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(after, Window.FocusManager.FocusedControl);
		Key(ConsoleKey.Tab, '\t', shift: true);
		Assert.Same(second, Window.FocusManager.FocusedControl);
	}

	private (GridControl Grid, Leaf Top, Leaf Cell, Leaf Bottom) Docked()
	{
		var top = new Leaf { Text = "top" };
		var cell = new Leaf { Text = "cell" };
		var bottom = new Leaf { Text = "bottom" };
		var grid = Columns(GridLength.Star());
		grid.DockChild(bottom, Dock.Bottom);
		grid.DockChild(top, Dock.Top);
		grid.Place(cell, 0, 0);
		Show(grid);
		return (grid, top, cell, bottom);
	}

	[Fact]
	public void TabReachesDockedChildrenInScreenOrder()
	{
		var (_, top, cell, bottom) = Docked();
		TabFromNothing();
		Assert.Same(top, Window.FocusManager.FocusedControl);
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(cell, Window.FocusManager.FocusedControl);
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(bottom, Window.FocusManager.FocusedControl);
	}

	[Fact]
	public void ADockedPromptShowsItsCursorAndTakesText()
	{
		var prompt = new PromptControl { Prompt = "" };
		var grid = Columns(GridLength.Star());
		grid.DockChild(prompt, Dock.Bottom);
		grid.Place(Text("cell"), 0, 0);
		Show(grid);
		Window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		Type("ab");
		Assert.Equal("ab", prompt.Input);
		Screen();
		Assert.Equal(new global::System.Drawing.Point(2, 11), grid.GetLogicalCursorPosition());
	}

	[Fact]
	public void ADockedChildBelongsToTheGrid()
	{
		var (grid, top, cell, bottom) = Docked();
		Assert.Contains(top, grid.GetChildren());
		Assert.Contains(bottom, grid.Children);

		Assert.True(grid.Undock(top));
		Assert.Null(top.Container);
		Assert.DoesNotContain(top, grid.GetChildren());

		grid.Dispose();
		Assert.True(cell.Gone && bottom.Gone);
		Assert.False(top.Gone);
	}

	#endregion

	#region Menus

	[Fact]
	public void EscapeFromASubmenuGoesBackToTheMenuItCameFrom()
	{
		int ran = 0;
		var leaf = Item("Leaf");
		leaf.Action = () => ran++;
		var menu = new MenuControl { Orientation = MenuOrientation.Horizontal };
		menu.AddItem(Item("File", Item("Plain"), Item("Sub", leaf)));
		Show(menu);
		Key(ConsoleKey.RightArrow);
		for (int i = 0; i < 3; i++) Key(ConsoleKey.DownArrow);
		Key(ConsoleKey.RightArrow);
		Assert.Contains(Screen(), line => line.Contains("Leaf"));
		Key(ConsoleKey.Escape);
		Assert.DoesNotContain(Screen(), line => line.Contains("Leaf"));
		Key(ConsoleKey.Enter);
		Assert.Equal(0, ran);
	}

	[Fact]
	public void AMenuTallerThanTheWindowScrollsToItsLastEntry()
	{
		var menu = new MenuControl { Orientation = MenuOrientation.Horizontal };
		menu.AddItem(Item("File", Enumerable.Range(0, 14).Select(i => Item($"entry{i}")).ToArray()));
		Show(menu, 40, 8);
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.DownArrow);
		Assert.Contains(Screen(), line => line.Contains("entry0"));
		Assert.DoesNotContain(Screen(), line => line.Contains("entry13"));
		for (int i = 0; i < 14; i++) Key(ConsoleKey.DownArrow);
		var screen = Screen();
		Assert.Contains(screen, line => line.Contains("entry13"));
		Assert.Contains(screen, line => line.Contains('╰') || line.Contains('└'));
	}

	#endregion

	#region Navigation view

	private (NavigationView View, NavigationItem Item, ButtonControl Page) DirectPage()
	{
		var page = new ButtonControl { Text = "DIRECT" };
		var view = new NavigationView { VerticalAlignment = VerticalAlignment.Fill };
		var item = view.AddItem("Page");
		view.SetItemContent(item, page);
		Show(view, 100);
		view.SelectedIndex = 0;
		Assert.Contains(Screen(), line => line.Contains("DIRECT"));
		return (view, item, page);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void APageGoesWithTheItemItBelongsTo(bool clear)
	{
		var (view, item, _) = DirectPage();
		if (clear) view.ClearItems(); else view.RemoveItem(item);
		Assert.DoesNotContain(Screen(), line => line.Contains("DIRECT"));
	}

	[Fact]
	public void TabFromTheMenuReachesADirectPage()
	{
		var (view, _, page) = DirectPage();
		Window.FocusManager.SetFocus(view.NavScrollPanel, FocusReason.Programmatic);
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(page, Window.FocusManager.FocusedControl);
		Assert.True(view.IsInContentPane(page));
		Assert.Same(page, view.GetInitialFocus(true));
	}

	[Fact]
	public void ACompactMenuStaysCompactWhenItsMarkerChanges()
	{
		var view = new NavigationView { PaneDisplayMode = NavigationViewDisplayMode.Compact };
		view.AddItem("LongName", "X");
		view.AddItem("Other", "Y");
		Show(view, 100);
		string Unselected() => Screen().Single(line => line.Contains('Y'));
		view.SelectedIndex = 0;
		string before = Unselected();
		view.SelectionIndicator = '>';
		Assert.Equal(before, Unselected());
	}

	#endregion

	#region Tabs

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void ATabHandlerCanWaitForAnotherThreadThatReadsTheTabs(int way)
	{
		var tabs = new TabControl { Height = 6 };
		tabs.AddTab("one", Text("a"));
		tabs.AddTab("two", Text("b"));
		Show(tabs);
		bool answered = false;
		tabs.TabChanged += (_, _) => answered = Task.Run(() => tabs.TabPages.Count).Wait(1000);
		if (way == 0) tabs.NextTab();
		else if (way == 1) tabs.PreviousTab();
		else if (way == 2) Key(ConsoleKey.RightArrow);
		else tabs.SwitchToTab("two");
		Assert.Equal(1, tabs.ActiveTabIndex);
		Assert.True(answered, "the tab lock was held while the handler ran");
	}

	#endregion
}
