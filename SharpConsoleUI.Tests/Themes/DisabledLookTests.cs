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
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using SharpConsoleUI.Themes;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Themes;

/// <summary>
/// A disabled control says so in every theme: it recedes, its text can still be read, and what is behind it
/// stays as it is.
/// </summary>
public class DisabledLookTests
{
	private const double MostWeakening = 0.05;

	private static readonly Dictionary<string, Func<BaseControl>> Samples = new()
	{
		["table"] = () => Build.Table().AddColumn("Name").AddColumn("State").AddRow("Ada", "ok").AddRow("Bob", "late").Interactive().WithFiltering().Build(),
		["tree"] = () => { var tree = Build.Tree().Build(); tree.AddRootNode("Shop").AddChild("src"); return tree; },
		["menu"] = () => Build.Menu().Horizontal().AddItem("File", file => file.AddItem("Open", () => { })).AddItem("Edit", () => { }).Build(),
		["tabs"] = () => Build.TabControl().AddTab("One", Build.Label("")).AddTab("Two", Build.Label("")).WithHeight(3).Build(),
		["prompt"] = () => Build.Prompt("Name: ").WithInput("Ada").WithInputWidth(12).Build(),
		["editor"] = () => { var editor = Build.MultilineEdit().Build(); editor.Content = "some text"; editor.Height = 2; return editor; },
		["page"] = () => { var page = new HtmlControl { Height = 3 }; page.SetContent("<p>some text</p>"); return page; },
		["toolbar"] = () => Build.Toolbar().AddButton("Cut", (_, _) => { }).Build(),
		["panel header"] = () => new CollapsiblePanel { Title = "Group" },
	};

	public static TheoryData<string, string> Cases()
	{
		var data = new TheoryData<string, string>();
		foreach (string control in Samples.Keys)
			foreach (string theme in new[] { "ModernGray", "Daylight", "Ocean", "Amber" })
				data.Add(control, theme);
		return data;
	}

	private static (ConsoleWindowSystem System, Window Window) Show(string theme, BaseControl control, bool focus)
	{
		var system = TestWindowSystemBuilder.CreateTestSystemWithoutDiagnostics();
		system.ThemeStateService.SwitchTheme(theme);
		// A panel without a color of its own: what is behind the control is the window.
		var panel = Build.ScrollablePanel().AddControl(control).Build();
		var window = new WindowBuilder(system).Frameless().WithSize(40, 12).AtPosition(0, 0).AddControl(panel).Build();
		system.AddWindow(window);
		system.Render.UpdateDisplay();
		window.FocusManager.SetFocus(focus ? control as IFocusableControl : null, FocusReason.Programmatic);
		system.Render.UpdateDisplay();
		return (system, window);
	}

	private static List<Cell> Cells(ConsoleWindowSystem system, Window window)
	{
		system.Render.UpdateDisplay();
		var buffer = window.ContentBuffer!;
		return Enumerable.Range(0, buffer.Height).SelectMany(y => Enumerable.Range(0, buffer.Width).Select(x => buffer.GetCell(x, y))).ToList();
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void ADisabledControl_RecedesAndCanBeRead(string name, string theme)
	{
		var control = Samples[name]();
		var (system, window) = Show(theme, control, focus: false);
		Color behind = Color.Blend(window.BackgroundColor, Color.Black);
		var enabled = Cells(system, window);
		((IInteractiveControl)control).IsEnabled = false;
		var disabled = Cells(system, window);

		double Contrast(Cell cell)
		{
			Color under = Color.Blend(cell.Background, behind);
			return PaletteColors.ContrastRatio(Color.Blend(cell.Foreground, under), under);
		}

		bool anyWeaker = false;
		for (int i = 0; i < enabled.Count; i++)
		{
			Assert.Equal(enabled[i].Character, disabled[i].Character);
			if (enabled[i].Character.Value == ' ')
			{
				if (Color.Blend(enabled[i].Background, behind) == behind) Assert.Equal(behind, Color.Blend(disabled[i].Background, behind));
				continue;
			}
			double before = Contrast(enabled[i]), after = Contrast(disabled[i]);
			anyWeaker |= after < before - MostWeakening;
			Assert.True(after >= Math.Min(before, PaletteColors.GraphicContrast) - 0.5, $"'{disabled[i].Character}' went from {before:F2} to {after:F2}");
		}
		Assert.True(anyWeaker, "it looks the same as enabled");
	}

	[Theory]
	[InlineData("prompt")]
	[InlineData("editor")]
	[InlineData("tree")]
	[InlineData("tabs")]
	[InlineData("panel header")]
	public void ADisabledControl_DoesNotLookFocused(string name)
	{
		var unfocused = Samples[name]();
		((IInteractiveControl)unfocused).IsEnabled = false;
		var (system, window) = Show("ModernGray", unfocused, focus: false);
		var expected = Cells(system, window);

		var focused = Samples[name]();
		(system, window) = Show("ModernGray", focused, focus: true);
		((IInteractiveControl)focused).IsEnabled = false;

		Assert.Equal(expected, Cells(system, window));
	}

	[Theory]
	[InlineData("Daylight")]
	[InlineData("Ocean")]
	public void ABarGraph_TakesTheColorsOfTheTheme(string theme)
	{
		var bar = Build.BarGraph().WithLabel("CPU").WithValue(50).WithMaxValue(100).Build();
		var (system, _) = Show(theme, bar, focus: false);
		Assert.Equal(system.Theme.ProgressBarFilledColor, bar.FilledColor);
		Assert.NotEqual(Color.Grey35, bar.UnfilledColor);

		bar.FilledColor = Color.Red;
		bar.UnfilledColor = Color.Blue;
		Assert.Equal((Color.Red, Color.Blue), (bar.FilledColor, bar.UnfilledColor));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AnEditor_LeavesItsBottomMarginAlone(bool enabled)
	{
		var editor = Build.MultilineEdit().Build();
		editor.Content = "text";
		editor.Height = 3;
		editor.Margin = new Margin(1, 0, 1, 1);
		editor.IsEnabled = enabled;
		var (system, window) = Show("Daylight", editor, focus: false);
		system.Render.UpdateDisplay();

		Color Row(int y) => Color.Blend(window.ContentBuffer!.GetCell(5, y).Background, window.BackgroundColor);
		Assert.NotEqual(window.BackgroundColor, Row(1));
		Assert.Equal(window.BackgroundColor, Row(2));
	}

	#region Chosen colors

	private static readonly Color Ink = new(200, 30, 90), Paper = new(20, 60, 30), OtherInk = new(90, 200, 30);

	private static readonly Dictionary<string, string> ThemeNames = new()
	{
		["table"] = "Table", ["tree"] = "Tree", ["menu"] = "Menu", ["tabs"] = "TabHeader", ["prompt"] = "Prompt",
		["editor"] = "MultilineEdit", ["page"] = "Html", ["toolbar"] = "Toolbar", ["panel header"] = "CollapsibleHeader",
	};

	public static TheoryData<string> Names() => new(ThemeNames.Keys);

	private static void Set(object target, string property, Color value) =>
		target.GetType().GetProperty(property)!.SetValue(target, value);

	private static ITheme ThemeWith(string name, Color? ink, Color? paper)
	{
		var theme = new MutableTheme().CopyFrom(new ModernGrayTheme());
		if (ink is { } text) Set(theme, $"{ThemeNames[name]}DisabledForegroundColor", text);
		if (paper is { } back) Set(theme, $"{ThemeNames[name]}DisabledBackgroundColor", back);
		return theme;
	}

	private static List<Cell> Disabled(string name, ITheme theme, Action<BaseControl>? prepare = null)
	{
		var control = Samples[name]();
		prepare?.Invoke(control);
		((IInteractiveControl)control).IsEnabled = false;
		var (system, window) = Show("ModernGray", control, focus: false);
		system.ThemeStateService.SetTheme(theme);
		return Cells(system, window).Take(window.Width * Math.Max(1, name is "tabs" or "panel header" ? 1 : control.ActualHeight)).ToList();
	}

	private static IEnumerable<Cell> Written(IEnumerable<Cell> cells) => cells.Where(cell => cell.Character.Value is not (' ' or 0));

	[Theory]
	[MemberData(nameof(Names))]
	public void TheThemeDecides_AndTheControlBeforeIt(string name)
	{
		Assert.All(Written(Disabled(name, ThemeWith(name, Ink, null))), cell => Assert.Equal(Ink, cell.Foreground));
		Assert.All(Written(Disabled(name, ThemeWith(name, Ink, null), control => Set(control, "DisabledForegroundColor", OtherInk))),
			cell => Assert.Equal(OtherInk, cell.Foreground));
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void AChosenBackground_IsBehindTheControl(string name)
	{
		var byTheme = Disabled(name, ThemeWith(name, null, Paper));
		Assert.Contains(byTheme, cell => cell.Background == Paper);
		var byControl = Disabled(name, new ModernGrayTheme(), control => Set(control, "DisabledBackgroundColor", Paper));
		Assert.Equal(byTheme, byControl);
	}

	[Fact]
	public void TheSelectedRow_StillStandsOutOnAChosenBackground()
	{
		var cells = Disabled("table", ThemeWith("table", null, Paper), control => ((TableControl)control).SelectedRowIndex = 0);
		var ada = cells.First(cell => cell.Character.Value == 'A');
		var bob = cells.First(cell => cell.Character.Value == 'B');
		Assert.Equal(Paper, bob.Background);
		Assert.NotEqual(Paper, ada.Background);
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void AColorRole_ComesBeforeTheTheme_AndTheControlBeforeTheRole(string name)
	{
		if (Samples[name]() is not IColorRoleableControl) return;
		static void Danger(BaseControl control) => ((IColorRoleableControl)control).ColorRole = ColorRole.Danger;

		Assert.DoesNotContain(Disabled(name, ThemeWith(name, Ink, Paper), Danger), cell => cell.Foreground == Ink || cell.Background == Paper);
		Assert.All(Written(Disabled(name, new ModernGrayTheme(), control => { Danger(control); Set(control, "DisabledForegroundColor", Ink); })),
			cell => Assert.Equal(Ink, cell.Foreground));
	}

	[Fact]
	public void ADisabledMenuEntry_HasTheTextColorOfADisabledMenu()
	{
		var menu = Build.Menu().Horizontal().AddItem("Open", () => { }).AddItem("Save", () => { }).Build();
		menu.Items[1].IsEnabled = false;
		var (system, window) = Show("ModernGray", menu, focus: false);
		system.ThemeStateService.SetTheme(ThemeWith("menu", Ink, null));
		var cells = Cells(system, window);
		Assert.Equal(Ink, cells.First(cell => cell.Character.Value == 'S').Foreground);
		Assert.NotEqual(Ink, cells.First(cell => cell.Character.Value == 'O').Foreground);
	}

	[Fact]
	public void TheBuildersSetThem()
	{
		BaseControl[] controls =
		[
			Build.Table().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			Build.Tree().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			Build.Menu().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			Build.Prompt("").WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			Build.MultilineEdit().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			new HtmlBuilder().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			Build.Toolbar().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			Build.TabControl().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			new CollapsiblePanelBuilder().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
			Build.Panel().WithDisabledForegroundColor(Ink).WithDisabledBackgroundColor(Paper).Build(),
		];
		Assert.All(controls, control => Assert.Equal((Ink, Paper), control.DisabledColors));
	}

	#endregion
}
