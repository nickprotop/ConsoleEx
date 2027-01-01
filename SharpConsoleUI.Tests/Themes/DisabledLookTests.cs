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
}
