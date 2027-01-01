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
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// What the mouse is over lights up: in every theme, with or without the focus, weaker than the selection, and
/// never longer than the mouse is there.
/// </summary>
public class HoverTests
{
	private static readonly Color Ink = new(200, 30, 90), Paper = new(20, 60, 30);

	private ConsoleWindowSystem _system = null!;
	private Window _window = null!;

	/// <summary>Three rows named Ada, Bob and Cy, the first one selected, and a button that can have the focus.</summary>
	private static BaseControl Rows(string control)
	{
		switch (control)
		{
			case "list":
				var list = Build.List().AddItems("Ada", "Bob", "Cy").Build();
				list.SelectedIndex = 0;
				return list;
			case "tree":
				var tree = Build.Tree().Build();
				foreach (string name in new[] { "Ada", "Bob", "Cy" }) tree.AddRootNode(name);
				tree.SelectedIndex = 0;
				return tree;
			default:
				var table = Build.Table().AddColumn("Name").AddRow("Ada").AddRow("Bob").AddRow("Cy").Interactive().Build();
				table.SelectedRowIndex = 0;
				return table;
		}
	}

	public static TheoryData<string, string, bool> Everywhere()
	{
		var data = new TheoryData<string, string, bool>();
		foreach (string control in new[] { "list", "tree", "table" })
			foreach (string theme in new ThemeRegistryStateService().GetAvailableThemeNames())
				foreach (bool focus in new[] { true, false })
					data.Add(control, theme, focus);
		return data;
	}

	private void Show(BaseControl control, string theme = "ModernGray", bool focus = false)
	{
		_system = new ConsoleWindowSystem(new HeadlessConsoleDriver(40, 14), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
		if (theme != "ModernGray") Assert.True(_system.ThemeStateService.SwitchTheme(theme));
		var button = Build.Button("zz").Build();
		_window = new WindowBuilder(_system).Frameless().WithSize(40, 14).AtPosition(0, 0).AddControl(control).AddControl(button).Build();
		_system.AddWindow(_window);
		Render();
		_window.FocusManager.SetFocus(focus ? (IFocusableControl)control : button, FocusReason.Programmatic);
		Render();
	}

	private void Render() => _system.Render.UpdateDisplay();

	private Point Where(char letter)
	{
		var buffer = _window.ContentBuffer!;
		for (int y = 0; y < buffer.Height; y++)
			for (int x = 0; x < buffer.Width; x++)
				if (buffer.GetCell(x, y).Character.Value == letter) return new Point(x, y);
		throw new InvalidOperationException($"'{letter}' is not shown");
	}

	private Cell Row(char letter)
	{
		Render();
		var at = Where(letter);
		return _window.ContentBuffer!.GetCell(at.X, at.Y);
	}

	private void MoveTo(Point at, params MouseFlags[] more)
	{
		_system.Input.InjectMouseEvent([MouseFlags.ReportMousePosition, .. more], at);
		Render();
	}

	private double Distance(Cell cell, Color from) =>
		PaletteColors.ContrastRatio(Color.Blend(cell.Background, _window.BackgroundColor), from);

	[Theory]
	[MemberData(nameof(Everywhere))]
	public void TheRowUnderTheMouseLights_WeakerThanTheSelectedOne(string control, string theme, bool focus)
	{
		Show(Rows(control), theme, focus);
		var before = Row('B');
		Color surface = Color.Blend(before.Background, _window.BackgroundColor);

		MoveTo(Where('B'));
		var lit = Row('B');
		Assert.True(Distance(lit, surface) > 1.1, $"hover {Distance(lit, surface):F2}");
		Assert.True(Distance(Row('A'), surface) > Distance(lit, surface),
			$"selected {Distance(Row('A'), surface):F2}, hover {Distance(lit, surface):F2}");
		Assert.True(PaletteColors.ContrastRatio(lit.Foreground, Color.Blend(lit.Background, surface)) >= PaletteColors.TextContrast - 0.05);

		MoveTo(new Point(30, 12));
		Assert.Equal(before, Row('B'));
	}

	[Theory]
	[MemberData(nameof(Everywhere))]
	public void TheSelectedRow_IsStrongestWithTheFocus(string control, string theme, bool focus)
	{
		if (!focus) return;
		Show(Rows(control), theme, focus: false);
		Color surface = Color.Blend(Row('B').Background, _window.BackgroundColor);
		double without = Distance(Row('A'), surface);
		Show(Rows(control), theme, focus: true);
		Assert.True(Distance(Row('A'), surface) > without, $"{Distance(Row('A'), surface):F2} with, {without:F2} without");
	}

	[Theory]
	[InlineData("list")]
	[InlineData("tree")]
	[InlineData("table")]
	public void TheSelectedRow_StaysAsItIsUnderTheMouse(string control)
	{
		Show(Rows(control));
		var before = Row('A');
		MoveTo(Where('A'));
		Assert.Equal(before, Row('A'));
	}

	[Theory]
	[InlineData("list", "disabled")]
	[InlineData("list", "hidden")]
	[InlineData("list", "key")]
	[InlineData("tree", "disabled")]
	[InlineData("tree", "hidden")]
	[InlineData("tree", "key")]
	[InlineData("table", "disabled")]
	[InlineData("table", "key")]
	public void ItGoesOut_WhenTheMouseNoLongerDecides(string control, string why)
	{
		var rows = Rows(control);
		Show(rows, focus: true);
		var before = Row('C');
		MoveTo(Where('C'));
		Assert.NotEqual(before, Row('C'));

		switch (why)
		{
			case "disabled":
				((IInteractiveControl)rows).IsEnabled = false;
				((IInteractiveControl)rows).IsEnabled = true;
				break;
			case "hidden":
				rows.Visible = false;
				Render();
				rows.Visible = true;
				break;
			case "key":
				_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', ConsoleKey.DownArrow, false, false, false));
				_system.Input.ProcessInput();
				break;
		}

		Assert.Equal(before, Row('C'));
	}

	[Theory]
	[InlineData("list")]
	[InlineData("tree")]
	public void TheWheelTakesTheLightOffTheRowThatMovedAway(string control)
	{
		BaseControl rows;
		if (control == "list")
		{
			var list = Build.List().AddItems(Enumerable.Range(0, 20).Select(i => ((char)('a' + i)).ToString()).ToArray()).Build();
			list.MaxVisibleItems = 5;
			rows = list;
		}
		else
		{
			var tree = Build.Tree().Build();
			for (int i = 0; i < 20; i++) tree.AddRootNode($"{(char)('a' + i)}____");
			tree.MaxVisibleItems = 5;
			rows = tree;
		}
		Show(rows);
		var at = Where('d');
		var before = Row('d');
		MoveTo(at);
		Assert.NotEqual(before.Background, Row('d').Background);

		_system.Input.InjectMouseEvent([MouseFlags.WheeledDown], at);
		Render();
		Assert.Equal(before.Background, Row('d').Background);

		MoveTo(at with { X = at.X + 1 });
		var now = _window.ContentBuffer!.GetCell(at.X, at.Y);
		Assert.NotEqual(before.Background, now.Background);
	}

	[Theory]
	[InlineData("list")]
	[InlineData("tree")]
	[InlineData("table")]
	public void TheControlDecides_ThenItsRole_ThenTheTheme(string control)
	{
		var theme = new MutableTheme().CopyFrom(new ModernGrayTheme());
		typeof(MutableTheme).GetProperty(char.ToUpperInvariant(control[0]) + control[1..] + "HoverBackgroundColor")!.SetValue(theme, Paper);
		var rows = Rows(control);
		Show(rows);
		_system.ThemeStateService.SetTheme(theme);
		MoveTo(Where('B'));
		Assert.Equal(Paper, Row('B').Background);

		((IColorRoleableControl)rows).ColorRole = ColorRole.Danger;
		Assert.NotEqual(Paper, Row('B').Background);

		rows.GetType().GetProperty("HoverBackgroundColor")!.SetValue(rows, Ink);
		rows.GetType().GetProperty("HoverForegroundColor")!.SetValue(rows, Paper);
		Assert.Equal((Paper, Ink), (Row('B').Foreground, Row('B').Background));
	}

	[Fact]
	public void TheListSaysWhatTheMouseIsOver_OncePerItem()
	{
		var list = (ListControl)Rows("list");
		var said = new List<int>();
		list.ItemHovered += (_, index) => said.Add(index);
		Show(list);
		var at = Where('B');
		MoveTo(at);
		MoveTo(at with { X = at.X + 1 });
		MoveTo(new Point(30, 12));
		Assert.Equal([1, -1], said);
	}

	[Fact]
	public void TheBuildersSetIt()
	{
		var list = Build.List().WithHoverColors(Ink, Paper).Build();
		var tree = Build.Tree().WithHoverForegroundColor(Ink).WithHoverBackgroundColor(Paper).WithHoverHighlighting(false).Build();
		var table = Build.Table().WithHoverColors(Ink, Paper).WithHoverHighlighting(false).Build();
		Assert.Equal((Ink, Paper), (list.HoverForegroundColor, list.HoverBackgroundColor));
		Assert.Equal((Ink, Paper), (tree.HoverForegroundColor, tree.HoverBackgroundColor));
		Assert.Equal((Ink, Paper), (table.HoverForegroundColor, table.HoverBackgroundColor));
		Assert.False(tree.HoverEnabled || table.HoverEnabled);
	}
}
