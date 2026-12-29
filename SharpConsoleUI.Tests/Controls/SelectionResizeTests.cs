// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

public class SelectionResizeTests
{
	private const int Width = 40;
	private const int Tall = 25;
	private const int Short = 12;

	private static (Window Window, IMouseAwareControl Control) Show(string kind, int selected)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(60, 30);
		var window = new Window(system) { Left = 0, Top = 0, Width = Width, Height = Tall };
		IMouseAwareControl control;
		Action<int> select;
		switch (kind)
		{
			case nameof(TableControl):
				var table = new TableControl { ReadOnly = false };
				table.AddColumn("Name");
				for (int i = 0; i < 100; i++) table.AddRow($"row {i:D2}");
				control = table;
				select = i => table.SelectedRowIndex = i;
				break;
			case nameof(ListControl):
				var list = new ListControl();
				for (int i = 0; i < 100; i++) list.AddItem(new ListItem($"row {i:D2}"));
				control = list;
				select = i => list.SelectedIndex = i;
				break;
			case nameof(TreeControl):
				var tree = new TreeControl();
				for (int i = 0; i < 100; i++) tree.AddRootNode($"row {i:D2}");
				control = tree;
				select = i => tree.SelectedIndex = i;
				break;
			default:
				throw new ArgumentException(nameof(kind));
		}

		control.HorizontalAlignment = HorizontalAlignment.Stretch;
		control.VerticalAlignment = VerticalAlignment.Fill;
		window.AddControl(control);
		system.AddWindow(window);
		Render(window);
		select(selected);
		Assert.Contains($"row {selected:D2}", Render(window));
		return (window, control);
	}

	private static string Render(Window window) =>
		ContainerTestHelpers.StripAnsiCodes(window.RenderAndGetVisibleContent());

	[Theory]
	[InlineData(nameof(TableControl), 15)]
	[InlineData(nameof(TableControl), 40)]
	[InlineData(nameof(ListControl), 15)]
	[InlineData(nameof(ListControl), 40)]
	[InlineData(nameof(TreeControl), 15)]
	[InlineData(nameof(TreeControl), 40)]
	public void ShrinkingKeepsTheSelectedRowInView(string kind, int selected)
	{
		var (window, control) = Show(kind, selected);

		window.SetSize(Width, Short);

		Assert.Contains($"row {selected:D2}", Render(window));
		control.Invalidate();
		Assert.Contains($"row {selected:D2}", Render(window));
	}

	[Theory]
	[InlineData(nameof(TableControl))]
	[InlineData(nameof(ListControl))]
	[InlineData(nameof(TreeControl))]
	public void ShrinkingAfterWheelingAwayDoesNotJumpBack(string kind)
	{
		var (window, control) = Show(kind, 0);
		Assert.True(control.ProcessMouseEvent(ContainerTestHelpers.CreateWheelDown(5, 5)));
		Assert.DoesNotContain("row 00", Render(window));

		window.SetSize(Width, Short);

		Assert.DoesNotContain("row 00", Render(window));
	}

	[Fact]
	public void ShrinkingAListCountsTheLinesAboveTheSelection()
	{
		var (window, control) = Show(nameof(ListControl), 15);
		var list = (ListControl)control;
		list.Items[14].Text = "row 14\nsecond line\nthird line";
		Assert.Contains("row 15", Render(window));

		window.SetSize(Width, Short);

		Assert.Contains("row 15", Render(window));
	}

	private static (Window Window, TableControl Table) ShowWrappingTable(params string[] texts)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(80, 30);
		var window = new Window(system) { Left = 0, Top = 0, Width = 60, Height = Tall };
		var table = new TableControl
		{
			ReadOnly = false,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Fill
		};
		table.AddColumn("Name");
		table.AddColumn(new TableColumn("Text") { Wrap = true });
		for (int i = 0; i < 100; i++) table.AddRow($"q{i:D2}", texts[i % texts.Length]);
		window.AddControl(table);
		system.AddWindow(window);
		Render(window);
		return (window, table);
	}

	private const string WrappedText = "some words that are long enough to wrap in a narrow column of a table";

	[Theory]
	[InlineData(60, 12)]
	[InlineData(40, 25)]
	[InlineData(40, 20)]
	[InlineData(40, 12)]
	[InlineData(34, 24)]
	[InlineData(75, 12)]
	public void ResizingATableWithWrappedCellsKeepsTheSelectedRowInView(int width, int height)
	{
		var (window, table) = ShowWrappingTable(WrappedText, "short", WrappedText + " " + WrappedText);
		table.SelectedRowIndex = 7;
		Assert.Contains("q07", Render(window));

		window.SetSize(width, height);

		Assert.Contains("q07", Render(window));
		table.Invalidate();
		Assert.Contains("q07", Render(window));
	}

	[Fact]
	public void NarrowingATableWithWrappedCellsAfterWheelingAwayDoesNotJumpBack()
	{
		var (window, table) = ShowWrappingTable(WrappedText);
		table.SelectedRowIndex = 0;
		Assert.True(table.ProcessMouseEvent(ContainerTestHelpers.CreateWheelDown(5, 5)));
		Assert.DoesNotContain("q00", Render(window));

		window.SetSize(40, Tall);

		Assert.DoesNotContain("q00", Render(window));
	}

	[Fact]
	public void NarrowingATableWithWrappedCellsKeepsFollowingItsEnd()
	{
		var (window, table) = ShowWrappingTable(WrappedText);
		table.AutoScroll = true;
		table.AddRow("end", WrappedText);
		Assert.Contains("end", Render(window));

		window.SetSize(40, Tall);

		Assert.Contains("end", Render(window));
	}
}
