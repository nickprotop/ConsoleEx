// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Mouse input the controls dropped, sent to the wrong part, or undid on release.
/// </summary>
public class ControlMouseTests : ControlAuditBase
{
	private static TableControl Table(int rows, int width = 0)
	{
		var table = new TableControl { ReadOnly = false };
		foreach (string name in new[] { "A", "B" })
			table.AddColumn(width > 0 ? new TableColumn(name, TextJustification.Left, width) : new TableColumn(name));
		for (int i = 0; i < rows; i++) table.AddRow("a" + i, "b" + i);
		return table;
	}

	private const int WideColumns = 20;

	/// <summary>More columns than the window can show, so the table scrolls sideways.</summary>
	private static TableControl WideTable(int rows, bool checkboxes = false)
	{
		var table = new TableControl
		{
			ReadOnly = false,
			CheckboxMode = checkboxes,
			MultiSelectEnabled = checkboxes,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Fill
		};
		for (int c = 0; c < WideColumns; c++) table.AddColumn(new TableColumn("Head" + c, TextJustification.Left, 10) { MinWidth = 10 });
		for (int i = 0; i < rows; i++) table.AddRow(Enumerable.Range(0, WideColumns).Select(c => c == WideColumns - 1 ? "E" : i.ToString()).ToArray());
		return table;
	}

	private static Point Find(TableControl table, Func<TableHitTestResult, bool> wanted)
	{
		for (int y = 0; y < 14; y++)
			for (int x = 0; x < 60; x++)
				if (wanted(table.HitTest(x, y))) return new Point(x, y);
		throw new InvalidOperationException("The table shows no such place.");
	}

	private static MarkupControl Lines(int count) => new(Enumerable.Range(0, count).Select(i => "row" + i).ToList());

	private MouseEventArgs Args(int x, int y, params MouseFlags[] flags) =>
		new(flags.ToList(), new Point(x, y), new Point(x, y), new Point(x, y), Window);

	#region Table

	[Fact]
	public void Table_ScrollbarThumb_FollowsADrag()
	{
		var table = Table(100);
		table.VerticalAlignment = VerticalAlignment.Fill;
		Show(table);
		var bar = Find(table, hit => hit.Zone == TableHitZone.VerticalScrollbar);

		Press(bar.X, bar.Y + 1);
		for (int step = 2; step < 6; step++) Drag(bar.X, bar.Y + step);
		Release(bar.X, bar.Y + 5);

		Assert.True(table.ScrollOffset > 30, $"scrolled to {table.ScrollOffset}");
	}

	[Fact]
	public void Table_ColumnBorder_FollowsADrag()
	{
		var table = Table(5, 10);
		table.ColumnResizeEnabled = true;
		Show(table);

		Press(11, 1);
		Drag(15, 1);
		Release(15, 1);

		Assert.Equal(14, table.Columns[0].Width);
	}

	[Fact]
	public void Table_DraggingOverRows_SelectsThem()
	{
		var table = Table(8);
		table.MultiSelectEnabled = true;
		Show(table);
		var first = Find(table, hit => hit.DisplayRowIndex == 0);

		Press(first.X, first.Y);
		Drag(first.X, first.Y + 1);
		Drag(first.X, first.Y + 2);
		Release(first.X, first.Y + 2);
		Render();

		Assert.Equal(new[] { 0, 1, 2 }, table.GetSelectedIndices().Order());
	}

	[Fact]
	public void Table_HoverStillFollowsAMoveWithNoButton()
	{
		var table = Table(8);
		int moves = 0;
		table.MouseMove += (_, _) => moves++;
		Show(table);

		Mouse(3, 4, MouseFlags.ReportMousePosition);

		Assert.True(moves > 0);
	}

	[Fact]
	public void Table_DoubleClickEdit_StaysOpenAfterTheRelease()
	{
		var table = Table(5);
		table.CellNavigationEnabled = true;
		table.InlineEditingEnabled = true;
		Show(table);
		var cell = Find(table, hit => hit.Zone == TableHitZone.Cell && hit.CellOffset == 1);

		Click(cell.X, cell.Y);
		Click(cell.X, cell.Y);
		Render();

		Assert.True(table.IsEditing);
	}

	[Fact]
	public void Table_DoubleClickOnTheScrollbar_ScrollsTwiceAndActivatesNothing()
	{
		var table = Table(100);
		table.VerticalAlignment = VerticalAlignment.Fill;
		int activated = 0;
		table.RowActivated += (_, _) => activated++;
		Show(table);
		var bar = Find(table, hit => hit.Zone == TableHitZone.VerticalScrollbar);
		int bottom = Enumerable.Range(bar.Y, 12).Last(y => table.HitTest(bar.X, y).Zone == TableHitZone.VerticalScrollbar);

		Click(bar.X, bottom);
		Click(bar.X, bottom);

		Assert.Equal((0, 2), (activated, table.ScrollOffset));
	}

	[Fact]
	public void Table_AutoHorizontalScrollbar_TakesTheMouseWhereItIsDrawn()
	{
		var table = WideTable(30);
		Show(table);
		int row = Array.FindLastIndex(Screen(), line => line.Length > 0);

		Assert.Equal(TableHitZone.HorizontalScrollbar, table.HitTest(10, row).Zone);

		Press(3, row);
		Drag(20, row);
		Release(20, row);

		Assert.True(table.HorizontalScrollOffset > 0);
	}

	[Fact]
	public void Table_AutoHorizontalScrollbar_LeavesTheLastRowReachable()
	{
		var table = WideTable(30);
		Show(table);

		table.SelectedRowIndex = 29;

		int bar = Array.FindLastIndex(Screen(), line => line.Length > 0);
		Assert.True(Find(table, hit => hit.DataRowIndex == 29).Y < bar);
	}

	[Fact]
	public void Table_ScrollbarArrows_AreWhereTheyAreDrawn()
	{
		var table = Table(100);
		table.VerticalAlignment = VerticalAlignment.Fill;
		Show(table);
		string[] screen = Screen();
		var bar = Find(table, hit => hit.Zone == TableHitZone.VerticalScrollbar);
		int arrow = Array.FindLastIndex(screen, line => line.Length > bar.X && line[bar.X] != ' ');

		Click(bar.X, arrow);

		Assert.Equal(1, table.ScrollOffset);
	}

	[Fact]
	public void Table_HeaderCornerAboveTheScrollbar_IsTheHeader()
	{
		var table = Table(100);
		table.VerticalAlignment = VerticalAlignment.Fill;
		Show(table);
		var bar = Find(table, hit => hit.Zone == TableHitZone.VerticalScrollbar);
		var header = Find(table, hit => hit.Zone == TableHitZone.Header);

		Assert.True(bar.Y > header.Y);
		Assert.Equal(TableHitZone.Header, table.HitTest(bar.X, header.Y).Zone);
	}

	[Fact]
	public void Table_RightBorder_IsNotAnOffscreenColumn()
	{
		var table = WideTable(3);
		Show(table);
		var row = Find(table, hit => hit.DisplayRowIndex == 0);

		Assert.Equal(-1, table.HitTest(39, row.Y).ColumnIndex);
	}

	[Fact]
	public void Table_WithCheckboxes_HorizontalThumbReachesTheLastColumn()
	{
		var table = WideTable(3, checkboxes: true);
		Show(table);
		int row = Array.FindLastIndex(Screen(), line => line.Length > 0);

		Press(3, row);
		Drag(60, row);
		Release(60, row);

		Assert.Contains(Screen(), line => line.Contains("E│"));
	}

	#endregion

	#region Text

	[Fact]
	public void Editor_DoubleClickedWord_StaysSelectedAfterTheRelease()
	{
		var editor = new MultilineEditControl { Content = "hello world" };
		Show(editor);

		Click(7, 0);
		Click(7, 0);
		Render();

		Assert.Equal("world", editor.GetSelectedText());
	}

	[Fact]
	public void Editor_DoubleClickedWord_SurvivesAJitterBeforeTheRelease()
	{
		var editor = new MultilineEditControl { Content = "hello world" };
		Show(editor);

		Click(7, 0);
		Press(7, 0);
		Drag(8, 0);
		Release(8, 0);

		Assert.Equal("world", editor.GetSelectedText());
	}

	[Fact]
	public void Editor_AfterADoubleClick_TheNextPressStartsANewSelection()
	{
		var editor = new MultilineEditControl { Content = "hello world" };
		Show(editor);
		Click(7, 0);
		Click(7, 0);

		Press(0, 0);
		Drag(3, 0);
		Release(3, 0);

		Assert.Equal("hel", editor.GetSelectedText());
	}

	[Fact]
	public void Prompt_DoubleClickedWord_StaysSelectedAfterTheRelease()
	{
		var prompt = new PromptControl { Prompt = "", Input = "hello world" };
		Show(prompt);

		Click(7, 0);
		Click(7, 0);
		Render();

		Assert.Equal("world", prompt.SelectedText);
	}

	#endregion

	#region Trees

	[Fact]
	public void Tree_TwoQuickClicksOnTheExpander_ToggleTwice()
	{
		var tree = new TreeControl();
		var root = tree.AddRootNode("root");
		root.AddChild("child");
		root.IsExpanded = false;
		int toggles = 0;
		tree.NodeExpandCollapse += (_, _) => toggles++;
		Show(tree);

		int column = tree.GetIndicatorStartColumn(0);

		Click(column, 0);
		Click(column, 0);

		Assert.Equal((2, false), (toggles, root.IsExpanded));
	}

	[Fact]
	public void TreeTable_TwoQuickClicksOnTheExpander_EndWhereTheyBegan()
	{
		var table = new TreeTableControl();
		table.AddColumn("A");
		var root = new TreeTableRow("root");
		root.AddChild("child");
		table.AddRow(root);
		Show(table);
		bool before = table.IsRowExpanded(root);
		var expander = Find(table, hit => hit.Zone == TableHitZone.Cell && hit.DataRowIndex == 0 && hit.CellOffset == 0);

		Click(expander.X, expander.Y);
		Assert.NotEqual(before, table.IsRowExpanded(root));
		Click(expander.X, expander.Y);

		Assert.Equal(before, table.IsRowExpanded(root));
	}

	#endregion

	#region Containers

	/// <summary>Takes every event and records it, the way a slider or a scrollbar takes a drag.</summary>
	private sealed class Recorder : MarkupControl, IMouseAwareControl
	{
		public Recorder(int rows) : base(Enumerable.Repeat("x", rows).ToList()) { }
		public List<(string Kind, Point At)> Seen { get; } = new();
		bool IMouseAwareControl.WantsMouseEvents => true;
		bool IMouseAwareControl.ProcessMouseEvent(MouseEventArgs args)
		{
			string kind = args.HasFlag(MouseFlags.Button1Released) ? "up"
				: args.HasFlag(MouseFlags.WheeledDown) ? "wheel"
				: args.HasFlag(MouseFlags.ReportMousePosition) ? "move" : "down";
			Seen.Add((kind, args.Position));
			return true;
		}
	}

	private PortalContentContainer Portal(params IWindowControl[] children)
	{
		Show(Lines(1));
		var portal = new PortalContentContainer { PortalBounds = new Rectangle(0, 0, 20, 8), Container = Window };
		foreach (var child in children) portal.AddChild(child);
		return portal;
	}

	[Fact]
	public void Portal_ReleaseAwayFromTheChild_GoesToTheChildThatWasPressed()
	{
		var first = new Recorder(2);
		var second = new Recorder(2);
		var portal = Portal(first, second);

		portal.ProcessMouseEvent(Args(1, 0, MouseFlags.Button1Pressed));
		portal.ProcessMouseEvent(Args(1, 6, MouseFlags.Button1Released));

		Assert.Equal(new[] { "down", "up" }, first.Seen.Select(e => e.Kind));
	}

	[Fact]
	public void Portal_AfterAHandledRelease_MovesNoLongerGoToTheOldChild()
	{
		var first = new Recorder(2);
		var second = new Recorder(2);
		var portal = Portal(first, second);
		portal.ProcessMouseEvent(Args(1, 0, MouseFlags.Button1Pressed));
		portal.ProcessMouseEvent(Args(1, 0, MouseFlags.Button1Released, MouseFlags.Button1Clicked));

		portal.ProcessMouseEvent(Args(1, 3, MouseFlags.ReportMousePosition));

		Assert.DoesNotContain(first.Seen, e => e.Kind == "move");
	}

	[Fact]
	public void Portal_Wheel_IsGivenInTheChildsOwnCoordinates()
	{
		var second = new Recorder(2);
		var portal = Portal(new Recorder(2), second);

		portal.ProcessMouseEvent(Args(1, 3, MouseFlags.WheeledDown));

		Assert.Equal(new Point(1, 1), second.Seen.Single().At);
	}

	[Fact]
	public void Portal_ButtonInsideAScrollPanel_IsClicked()
	{
		var panel = new ScrollablePanelControl();
		int clicks = 0;
		var button = new ButtonControl { Text = "ok" };
		button.Click += (_, _) => clicks++;
		panel.AddControl(button);
		var portal = Portal(panel);

		portal.ProcessMouseEvent(Args(3, 0, MouseFlags.Button1Pressed));
		portal.ProcessMouseEvent(Args(3, 0, MouseFlags.Button1Released, MouseFlags.Button1Clicked));

		Assert.Equal(1, clicks);
	}

	private static ScrollablePanelControl LeftBarPanel()
	{
		var panel = new ScrollablePanelControl { Height = 6, ScrollbarPosition = ScrollbarPosition.Left };
		for (int i = 0; i < 30; i++) panel.AddControl(new MarkupControl(new List<string> { "row" + i }));
		return panel;
	}

	[Fact]
	public void Panel_LeftScrollbar_IsDrawnBesideTheContent()
	{
		Show(LeftBarPanel());

		string top = Screen()[0];

		Assert.Contains("row0", top);
		Assert.False(top.StartsWith("row0"), top);
	}

	[Fact]
	public void Panel_LeftScrollbar_TakesClicksAndTheRightEdgeDoesNot()
	{
		var panel = LeftBarPanel();
		Show(panel);

		Click(39, 5);
		Assert.Equal(0, panel.VerticalScrollOffset);
		Click(0, 5);

		Assert.True(panel.VerticalScrollOffset > 0);
	}

	private static ScrollablePanelControl BandedPanel(out PromptControl field, out Recorder footer)
	{
		var panel = new ScrollablePanelControl { Height = 8 };
		footer = new Recorder(2) { StickyPosition = StickyPosition.Bottom };
		panel.AddControl(footer);
		panel.AddControl(new MarkupControl(new List<string> { "HEAD", "HEAD" }) { StickyPosition = StickyPosition.Top });
		for (int i = 0; i < 20; i++) panel.AddControl(new MarkupControl(new List<string> { "row" + i }));
		field = new PromptControl { Prompt = "", Input = "last" };
		panel.AddControl(field);
		return panel;
	}

	[Fact]
	public void Panel_WithBands_RevealsAFocusedBodyControlBetweenThem()
	{
		var panel = BandedPanel(out var field, out _);
		Show(panel);

		Window.FocusManager.SetFocus(field, FocusReason.Keyboard);
		Render();
		Render();

		string[] screen = Screen();
		int row = Array.FindIndex(screen, line => line.Contains("last"));
		Assert.InRange(row, 2, 5);
		Assert.Equal(row, panel.GetLogicalCursorPosition()?.Y);
	}

	[Fact]
	public void Panel_WithBands_WheelOverTheFooterReachesTheFooter()
	{
		var panel = BandedPanel(out _, out var footer);
		Show(panel);

		panel.ProcessMouseEvent(Args(1, 7, MouseFlags.WheeledDown));

		Assert.Equal(("wheel", new Point(1, 1)), footer.Seen.Single());
	}

	#endregion

	#region Scrollbar control, splitters

	[Fact]
	public void Scrollbar_WithMargin_ArrowIsWhereItIsDrawn()
	{
		var bar = new ScrollbarControl { Height = 8, Maximum = 100, ViewportLength = 10, Value = 50, Margin = new Margin(0, 1, 0, 1) };
		Show(bar);

		Click(0, 1);

		Assert.Equal(50 - bar.SmallChange, bar.Value);
	}

	[Fact]
	public void Scrollbar_ThatIsHidden_LeavesThePressAlone()
	{
		var bar = new ScrollbarControl { Height = 8, Maximum = 5, ViewportLength = 10, AutoHideWhenContentFits = true };
		Show(bar);

		Assert.False(bar.ProcessMouseEvent(Args(0, 0, MouseFlags.Button1Pressed)));
	}

	[Fact]
	public void Scrollbar_DisabledDuringADrag_DoesNotResumeIt()
	{
		var bar = new ScrollbarControl { Height = 10, Maximum = 100, ViewportLength = 10 };
		Show(bar);
		bar.ProcessMouseEvent(Args(0, 1, MouseFlags.Button1Pressed));

		bar.IsEnabled = false;
		bar.IsEnabled = true;
		bar.ProcessMouseEvent(Args(0, 6, MouseFlags.Button1Dragged));

		Assert.Equal(0, bar.Value);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Grid_SplitterRemovedDuringADrag_LetsTheMouseGo(bool clear)
	{
		var grid = new GridControl { VerticalAlignment = VerticalAlignment.Fill };
		grid.ColumnDefinitions.Add(GridLength.Cells(10));
		grid.ColumnDefinitions.Add(GridLength.Cells(10));
		grid.RowDefinitions.Add(GridLength.Star(1));
		grid.Place(Lines(1), 0, 0);
		grid.Place(Lines(1), 0, 1);
		grid.AddColumnSplitterAfter(0);
		Show(grid);
		Screen();
		int column = grid.GetColumnSplitterScreenX(0, Window) - 1;
		Press(column, 0);
		Assert.IsType<GridSplitter>(Window.FocusManager.FocusedControl);

		if (clear) grid.ClearSplitters();
		else grid.RemoveColumnSplitterAfter(0);

		Assert.IsNotType<GridSplitter>(Window.FocusManager.FocusedControl);
		Assert.False(grid.TryHandleSplitterMouse(Args(2, 0, MouseFlags.ReportMousePosition)));
	}

	#endregion

	#region Menu, dropdown, status bar

	[Fact]
	public void Menu_ClickingAnOpenItemAgain_ClosesIt()
	{
		var menu = new MenuControl { Orientation = MenuOrientation.Horizontal };
		var file = new MenuItem { Text = "File" };
		file.AddChild(new MenuItem { Text = "Open" });
		menu.AddItem(file);
		Show(menu);

		Click(2, 0);
		Assert.True(file.IsOpen);
		Render();
		Click(2, 0);

		Assert.False(file.IsOpen);
	}

	[Fact]
	public void Menu_FirstClickFromElsewhere_LeavesItOpen()
	{
		var menu = new MenuControl { Orientation = MenuOrientation.Horizontal };
		var file = new MenuItem { Text = "File" };
		file.AddChild(new MenuItem { Text = "Open" });
		menu.AddItem(file);
		Show(menu);
		Window.FocusManager.SetFocus(null, FocusReason.Programmatic);

		Click(2, 0);

		Assert.True(file.IsOpen);
	}

	[Fact]
	public void Dropdown_ClosedByAClickElsewhere_OpensOnTheNextClick()
	{
		var dropdown = new DropdownControl("Pick");
		for (int i = 0; i < 3; i++) dropdown.AddItem("item" + i);
		Show(dropdown);
		Click(2, 0);
		Assert.True(dropdown.IsDropdownOpen);
		Render();
		Click(35, 10);
		Assert.False(dropdown.IsDropdownOpen);

		Click(2, 0);

		Assert.True(dropdown.IsDropdownOpen);
	}

	[Fact]
	public void Dropdown_ClickingItsOwnHeader_ClosesIt()
	{
		var dropdown = new DropdownControl("Pick");
		for (int i = 0; i < 3; i++) dropdown.AddItem("item" + i);
		Show(dropdown);
		Click(2, 0);
		Render();

		Click(2, 0);

		Assert.False(dropdown.IsDropdownOpen);
	}

	[Fact]
	public void StatusBar_LineAboveTheItems_IsNotAnItem()
	{
		var bar = new StatusBarControl { ShowAboveLine = true };
		int clicks = 0;
		bar.AddLeftText("LEFT", () => clicks++);
		Show(bar);

		int row = Array.FindIndex(Screen(), line => line.Contains("LEFT"));

		Click(1, row - 1);
		Assert.Equal(0, clicks);
		Click(1, row);

		Assert.Equal(1, clicks);
	}

	[Fact]
	public void StatusBar_WhereItemsOverlap_TheOneShownIsClicked()
	{
		var bar = new StatusBarControl();
		string hit = "";
		bar.AddCenterText("CENTERCENTER", () => hit += "C");
		bar.AddRightText("RIGHTRIGHT", () => hit += "R");
		Show(bar, 16);
		string[] screen = Screen();
		int row = Array.FindIndex(screen, line => line.Contains("CENTERCENTER"));
		int column = screen[row].LastIndexOf("CENTER", StringComparison.Ordinal) + 5;

		Click(column, row);

		Assert.Equal("C", hit);
	}

	#endregion

	#region Canvas, chart

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Canvas_Click_IsRaised(bool listensForTheRelease)
	{
		var canvas = new CanvasControl(20, 5);
		int clicks = 0, ups = 0;
		canvas.CanvasMouseClick += (_, _) => clicks++;
		if (listensForTheRelease) canvas.CanvasMouseUp += (_, _) => ups++;
		Show(canvas);

		Click(3, 2);

		Assert.Equal((1, listensForTheRelease ? 1 : 0), (clicks, ups));
	}

	private static ChartControl Chart()
	{
		var chart = new ChartControl { EnableSelection = true, Height = 8 };
		var series = chart.AddSeries("s");
		for (int i = 0; i < 10; i++) series.AddPoint(new ChartPoint(i, i % 3));
		return chart;
	}

	/// <summary>Which cells of the chart pick a point, by the point they pick.</summary>
	private List<string> Picks(ChartControl chart, int top)
	{
		var picks = new List<string>();
		for (int y = 0; y < 8; y++)
			for (int x = 0; x < 40; x += 2)
			{
				if (chart.SelectedPoint != null) Key(ConsoleKey.Escape);
				Click(x, y + top);
				if (chart.SelectedPoint is { } point) picks.Add($"{x},{y}:{point.X}");
			}
		return picks;
	}

	[Fact]
	public void Chart_LowerInTheWindow_PicksTheSamePoints()
	{
		var atTop = Chart();
		Show(atTop, 40, 14);
		var expected = Picks(atTop, 0);

		var chart = Chart();
		Show(Lines(4), 40, 14);
		Window.AddControl(chart);
		Screen();

		Assert.NotEmpty(expected);
		Assert.Equal(expected, Picks(chart, 4));
	}

	[Fact]
	public void Chart_WithZoomOn_StillPicksPoints()
	{
		var plain = Chart();
		Show(plain);
		var expected = Picks(plain, 0);
		var chart = Chart();
		chart.EnableZoom = true;
		Show(chart);

		Assert.Equal(expected, Picks(chart, 0));
	}

	[Fact]
	public void Chart_ThatIsDisabled_IgnoresTheMouse()
	{
		var chart = Chart();
		chart.IsEnabled = false;
		Show(chart);

		Assert.Empty(Picks(chart, 0));
	}

	#endregion
}
