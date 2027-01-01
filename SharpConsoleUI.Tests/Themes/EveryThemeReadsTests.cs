// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using SharpConsoleUI.Themes;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Themes;

/// <summary>
/// What controls draw with the colors of a theme, in every theme of the library and in themes made from a single
/// color: a usual accent, one that is nearly as dark as the window, and a background alone.
/// </summary>
public class EveryThemeReadsTests
{
	private const double Rounding = 0.05;

	private static readonly Dictionary<string, Palette> OneColor = new()
	{
		["violet"] = new() { Primary = Color.FromHex("#A855F7") },
		["navy"] = new() { Primary = Color.FromHex("#1E3A8A") },
		["cream"] = new() { Background = Color.FromHex("#FFF1D6") },
	};

	public static TheoryData<string> Names() =>
		new(new ThemeRegistryStateService().GetAvailableThemeNames().Concat(OneColor.Keys));

	private static (ConsoleWindowSystem System, Window Window) Show(string name, IWindowControl control)
	{
		var system = TestWindowSystemBuilder.CreateTestSystemWithoutDiagnostics();
		if (OneColor.TryGetValue(name, out var palette)) system.ThemeStateService.SetTheme(Theme.FromPalette(palette));
		else Assert.True(system.ThemeStateService.SwitchTheme(name) || system.Theme.Name == name);
		var window = new WindowBuilder(system).Frameless().WithSize(40, 12).AtPosition(0, 0).AddControl(control).Build();
		system.AddWindow(window);
		system.Render.UpdateDisplay();
		window.FocusManager.SetFocus(control as IFocusableControl, FocusReason.Programmatic);
		system.Render.UpdateDisplay();
		return (system, window);
	}

	private static Cell Find(Window window, char character)
	{
		var buffer = window.ContentBuffer!;
		for (int y = 0; y < buffer.Height; y++)
			for (int x = 0; x < buffer.Width; x++)
				if (buffer.GetCell(x, y) is var cell && cell.Character.Value == character) return cell;
		throw new InvalidOperationException($"'{character}' is not shown");
	}

	private static double Contrast(Cell cell, Window window)
	{
		Color under = Color.Blend(cell.Background, window.BackgroundColor);
		return PaletteColors.ContrastRatio(Color.Blend(cell.Foreground, under), under);
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void TheSelectedNodeOfATree_HasTheColorOfTheTheme_AndReads(string name)
	{
		var tree = Build.Tree().Build();
		tree.AddRootNode("Shop");
		var (system, window) = Show(name, tree);
		var cell = Find(window, 'S');
		Assert.Equal(system.Theme.TreeSelectionBackgroundColor, cell.Background);
		Assert.True(Contrast(cell, window) >= PaletteColors.TextContrast - Rounding, $"{Contrast(cell, window):F2}");
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void TheNumbersOfAnEditor_Read(string name)
	{
		var editor = Build.MultilineEdit().WithLineNumbers().Build();
		editor.Content = "a\nb\nc";
		editor.Height = 3;
		var (_, window) = Show(name, editor);
		Assert.True(Contrast(Find(window, '2'), window) >= PaletteColors.GraphicContrast - Rounding, $"{Contrast(Find(window, '2'), window):F2}");
		Assert.Equal(Find(window, '2').Foreground, editor.LineNumberColor);
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void AButtonWithARole_Reads(string name)
	{
		foreach (var role in Enum.GetValues<ColorRole>().Where(role => role != ColorRole.Default))
		{
			var (_, window) = Show(name, Build.Button("Q").WithColorRole(role).Build());
			window.FocusManager.SetFocus(null, FocusReason.Programmatic);
			double contrast = Contrast(Find(window, 'Q'), window);
			Assert.True(contrast >= PaletteColors.TextContrast - 0.5, $"{role}: {contrast:F2}");
		}
	}

	[Theory]
	[InlineData("violet")]
	[InlineData("navy")]
	[InlineData("cream")]
	public void ASelectionStandsOut_WhateverTheAccent(string name)
	{
		var theme = Theme.FromPalette(OneColor[name]);
		Assert.True(PaletteColors.ContrastRatio(theme.TableSelectionBackgroundColor!.Value, theme.WindowBackgroundColor)
			>= ControlDefaults.SelectionContrast - Rounding);
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void ADisabledSlider_FadesItsTrack(string name)
	{
		foreach (var slider in new BaseControl[] { new SliderControl { Value = 60 }, new RangeSliderControl { LowValue = 20, HighValue = 80 } })
		{
			var (system, window) = Show(name, slider);
			double before = Contrast(Find(window, ControlDefaults.SliderFilledTrackChar), window);
			((IInteractiveControl)slider).IsEnabled = false;
			system.Render.UpdateDisplay();
			Assert.True(Contrast(Find(window, ControlDefaults.SliderFilledTrackChar), window) < before);
		}
	}
}
