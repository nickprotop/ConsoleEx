// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Themes;

/// <summary>The buttons in the title bar can be seen in every theme, and stay yellow and red where they can.</summary>
public class CaptionButtonColorTests
{
	private const int WindowWidth = 40;

	private static List<SurfaceCell> Buttons(string theme)
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(60, 15),
			ConsoleWindowSystemOptions.Create() with { ShowTopPanel = false, ShowBottomPanel = false });
		system.ThemeStateService.SwitchTheme(theme);
		var window = new WindowBuilder(system).WithTitle("Orders").WithSize(WindowWidth, 10).AtPosition(0, 0).Build();
		system.AddWindow(window);
		system.Render.UpdateDisplay();
		var surface = system.ComposedSurface();
		return Enumerable.Range(WindowWidth - 10, 9).Select(x => surface[x, 0]).ToList();
	}

	[Theory]
	[InlineData("ModernGray")]
	[InlineData("Daylight")]
	[InlineData("Ocean")]
	[InlineData("Amber")]
	[InlineData("Crimson")]
	public void TheyCanBeSeen(string theme)
	{
		var buttons = Buttons(theme);
		Assert.Equal("[_][+][X]", string.Concat(buttons.Select(cell => cell.Character.ToString())));
		Assert.All(buttons, cell => Assert.True(
			PaletteColors.ContrastRatio(cell.Foreground, cell.Background) >= PaletteColors.GraphicContrast - 0.01));
	}

	[Fact]
	public void OnADarkWindow_TheyAreYellowAndRedAsBefore()
	{
		var buttons = Buttons("ModernGray");
		Assert.Equal(Color.Yellow, buttons[0].Foreground);
		Assert.Equal(Color.Red, buttons[^1].Foreground);
	}
}
