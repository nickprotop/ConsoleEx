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
using SharpConsoleUI.Drivers;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>A centered window that is larger than the desktop is shown from its top left corner.</summary>
public class CenteredWindowTests
{
	private static (ConsoleWindowSystem System, HeadlessConsoleDriver Driver) Create(int width, int height, bool panels)
	{
		var driver = new HeadlessConsoleDriver(width, height);
		return (new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = panels,
			ShowBottomPanel = panels
		}), driver);
	}

	private static List<string> Screen(ConsoleWindowSystem system, HeadlessConsoleDriver driver)
	{
		system.Render.UpdateDisplay();
		return driver.CaptureComposed()!.ToLines().ToList();
	}

	[Theory]
	[InlineData(30, 20, false)]  // taller
	[InlineData(60, 8, false)]   // wider
	[InlineData(60, 20, false)]  // both
	[InlineData(30, 12, true)]   // fits the terminal, but not between the panels
	[InlineData(60, 20, true)]
	public void AWindowLargerThanTheDesktop_IsShown_AndCanBeUsed(int width, int height, bool panels)
	{
		var (system, driver) = Create(40, 12, panels);
		int clicks = 0;
		var button = Ctl.Button("press").OnClick((_, _) => clicks++).Build();
		var window = new WindowBuilder(system).WithTitle("Large").WithSize(width, height).Centered().AddControl(button).BuildAndShow();

		var screen = Screen(system, driver);
		Assert.Contains(screen, l => l.Contains("| Large |"));
		int row = screen.FindIndex(l => l.Contains("press"));
		Assert.True(row >= 0, string.Join('\n', screen));

		using (system.RunInBackground())
		{
			driver.SimulateClick(new Point(screen[row].IndexOf("press", StringComparison.Ordinal), row));
			Assert.True(SpinWait.SpinUntil(() => clicks == 1, TimeSpan.FromSeconds(5)), "the click never arrived");
		}
		Assert.Equal((width, height), (window.Width, window.Height));
	}

	[Fact]
	public void TheDefaultSize_IsShownOnAStandardTerminal()
	{
		var (system, driver) = Create(80, 24, panels: true);
		new WindowBuilder(system).WithTitle("Default").Centered().BuildAndShow();

		Assert.Contains(Screen(system, driver), l => l.Contains("| Default |"));
	}

	[Fact]
	public void AWindowThatFits_IsStillInTheMiddle()
	{
		var (system, _) = Create(40, 12, panels: false);
		var window = new WindowBuilder(system).WithSize(20, 6).Centered().BuildAndShow();

		Assert.Equal((10, 3), (window.Left, window.Top));
	}
}
