// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>The row the keys are on can be seen, also in a control taller than what is around it.</summary>
public class FocusRowsInViewTests
{
	private const int Rows = 30;
	private HeadlessConsoleDriver _driver = null!;
	private ConsoleWindowSystem _system = null!;
	private Window _window = null!;

	private static string Name(int row) => $"item{row:00}";
	private static MarkupControl Text(params string[] lines) => new(lines.ToList());

	private void Show(IWindowControl control, bool frameless = false, int width = 40, int height = 12)
	{
		_driver = new HeadlessConsoleDriver(Math.Max(width, 60), Math.Max(height, 30));
		_system = new ConsoleWindowSystem(_driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false,
			EnableAnimations = false
		});
		var builder = new WindowBuilder(_system).WithSize(width, height).AtPosition(0, 0).AddControl(control);
		if (frameless) builder.Frameless();
		_window = builder.Build();
		_system.AddWindow(_window);
		Settle();
	}

	private void Settle()
	{
		for (int i = 0; i < 6; i++) _system.Render.UpdateDisplay();
	}

	private string Screen() => string.Join("\n", _driver.CaptureComposed()!.ToLines().Select(line => line.TrimEnd()));

	private void Press(ConsoleKey key)
	{
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, false));
		_system.Input.ProcessInput();
		_system.Render.UpdateDisplay();
	}

	private static (IWindowControl Control, Func<int> Row) Make(string kind)
	{
		var names = Enumerable.Range(0, Rows).Select(Name).ToArray();
		switch (kind)
		{
			case "list":
				var list = new ListControl(names) { SelectedIndex = 0 };
				return (list, () => list.SelectedIndex);
			case "tree":
				var tree = Ctl.Tree().AddRootNodes(names.Select(name => new TreeNode(name)).ToArray()).Build();
				return (tree, () => tree.SelectedIndex);
			case "table":
				var builder = Ctl.Table().WithColumns("Name");
				foreach (string name in names) builder.AddRow(name);
				var table = builder.Build();
				table.ReadOnly = false;
				table.SelectedRowIndex = 0;
				return (table, () => table.SelectedRowIndex);
			default:
				var editor = Ctl.MultilineEdit(string.Join("\n", names)).Build();
				editor.IsEditing = true;
				return (editor, () => editor.CurrentLine - 1);
		}
	}

	private static ScrollablePanelControl Panel(params IWindowControl[] controls)
	{
		var builder = Ctl.ScrollablePanel().WithVerticalAlignment(VerticalAlignment.Fill);
		foreach (var control in controls) builder.AddControl(control);
		return builder.Build();
	}

	public static TheoryData<string, string> Places()
	{
		var data = new TheoryData<string, string>();
		foreach (string kind in new[] { "list", "tree", "table", "editor" })
			foreach (string place in new[] { "panel", "panel in a panel", "column in a panel" }) data.Add(kind, place);
		return data;
	}

	[Theory]
	[MemberData(nameof(Places))]
	public void InsideAScrollPanel_ThePanelFollowsTheKeys(string kind, string place)
	{
		var (control, row) = Make(kind);
		var head = Text("head1", "head2", "head3");
		Show(place switch
		{
			"panel in a panel" => Panel(Text("outer"), Ctl.ScrollablePanel().AddControl(head).AddControl(control).Build(), Text("foot")),
			"column in a panel" => Panel(head, Ctl.HorizontalGrid().Column(column => column.Add(control)).Build(), Text("foot")),
			_ => Panel(head, control, Text("foot"))
		});
		_window.FocusManager.SetFocus((IFocusableControl)control, FocusReason.Programmatic);
		Settle();

		var lost = new List<string>();
		foreach (var key in new[] { ConsoleKey.DownArrow, ConsoleKey.UpArrow })
		{
			for (int i = 0; i < Rows - 1; i++)
			{
				Press(key);
				if (!Screen().Contains(Name(row()))) lost.Add($"{key} {row()}");
			}
			if (key == ConsoleKey.DownArrow) Assert.Equal(Rows - 1, row());
		}

		Assert.Empty(lost);
	}

	[Fact]
	public void ScrollingAway_IsNotUndoneByAKeyThePanelHandles()
	{
		var button = Ctl.Button("Top").Build();
		var panel = Panel(button, Text(Enumerable.Range(0, 60).Select(Name).ToArray()));
		Show(panel);
		_window.FocusManager.SetFocus(button, FocusReason.Programmatic);

		Press(ConsoleKey.PageDown);
		Settle();

		Assert.True(panel.VerticalScrollOffset > 0);
	}

	[Fact]
	public void AListInAShortWindow_KeepsItsHeightWhenScrolled()
	{
		var list = Ctl.List("Files").AddItems("one", "two", "three", "four", "five", "six", "seven", "eight").Build();
		Show(list, height: 6);
		int height = list.ActualHeight;

		list.SelectedIndex = 7;
		_window.Invalidate(Invalidation.Relayout);
		Settle();

		Assert.Contains("eight", Screen());
		Assert.Equal(height, list.ActualHeight);
	}

	[Theory]
	[InlineData(VerticalAlignment.Top)]
	[InlineData(VerticalAlignment.Fill)]
	public void InAPopupWithOtherControls_AListHasTheRowsThatAreLeft(VerticalAlignment alignment)
	{
		var list = new ListControl(Enumerable.Range(0, Rows).Select(Name).ToArray()) { VerticalAlignment = alignment };
		var popup = new PortalContentContainer { PortalBounds = new Rectangle(0, 0, 20, 8), BorderStyle = null };
		popup.AddChild(Text("one", "two", "three"));
		popup.AddChild(list);
		var buffer = new CharacterBuffer(20, 8);
		var bounds = new LayoutRect(0, 0, 20, 8);

		string Paint()
		{
			((IDOMPaintable)popup).PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
			return string.Join("\n", buffer.ToLines(Color.White, Color.Black));
		}

		Paint();
		Assert.Equal(5, popup.GetVisibleHeightForControl(list));

		for (int i = 0; i < Rows; i++)
		{
			list.SelectedIndex = i;
			Assert.Contains(Name(i), Paint());
		}
	}

	[Fact]
	public void AutoScroll_GoesToTheEndWhenItIsSwitchedOn()
	{
		var panel = Panel(Text(Enumerable.Range(0, 60).Select(Name).ToArray()));
		Show(panel);
		Assert.DoesNotContain(Name(59), Screen());

		panel.AutoScroll = true;
		Settle();

		Assert.Contains(Name(59), Screen());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AnHtmlPage_HasItsRealWidthFromTheFirstFrame(bool shownBefore)
	{
		const string page = "<p>some text that is long enough to be wrapped in a window this narrow</p>";
		var html = new HtmlControl();
		if (!shownBefore) html.SetContent(page);
		Show(html, width: 34);
		if (shownBefore)
		{
			html.SetContent(page);
			_system.Render.UpdateDisplay();
		}

		Assert.Contains("narrow", Screen()); // the last word, cut off in a page laid out 80 wide
	}

	[Theory]
	[InlineData(80, 30)]
	[InlineData(60, 20)]
	public void AFramelessNavigationView_IsAsWideAsItsWindow(int fromWidth, int fromHeight)
	{
		IWindowControl Make() => Ctl.TabControl().AddTab("One", Ctl.NavigationView().WithPaneHeader("Nav")
			.AddItem(new NavigationItem("First"), Text("page")).AddItem(new NavigationItem("Second"), Text("other")).Build()).Build();

		Show(Make(), frameless: true, width: 23, height: 5);
		string expected = Screen();

		Show(Make(), frameless: true, width: fromWidth, height: fromHeight);
		_window.SetSize(23, 5);
		Settle();

		Assert.Equal(expected.Split('\n').Take(5), Screen().Split('\n').Take(5));
	}
}
