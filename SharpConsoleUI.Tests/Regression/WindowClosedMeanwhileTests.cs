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
using SharpConsoleUI.Drivers;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>The active window is gone by the time something else asks about it.</summary>
public class WindowClosedMeanwhileTests
{
	private static ConsoleWindowSystem System() => new(new HeadlessConsoleDriver(60, 20),
		ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false,
			EnableFrameRateLimiting = false
		});

	private static Window Editor(ConsoleWindowSystem system) => new WindowBuilder(system).WithSize(30, 8).AtPosition(1, 1)
		.AddControl(new PromptControl { Prompt = "Name: " }).Build();

	[Theory]
	[InlineData(ConsoleModifiers.Shift)]
	[InlineData(ConsoleModifiers.Control)]
	public void AKeyThatClosesTheLastWindow_IsNotAnError(ConsoleModifiers modifiers)
	{
		var system = System();
		var window = Editor(system);
		system.AddWindow(window);
		system.Render.UpdateDisplay();
		window.PreviewKeyPressed += (_, _) => system.CloseWindow(window, force: true);

		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', ConsoleKey.F5,
			modifiers == ConsoleModifiers.Shift, false, modifiers == ConsoleModifiers.Control));
		system.Input.ProcessInput();

		Assert.Null(system.WindowStateService.ActiveWindow);
	}

	[Fact]
	public void AWindowClosedFromAnotherThread_DoesNotStopTheLoop()
	{
		var system = System();
		using var session = system.RunInBackground();

		for (int i = 0; i < 1500 && session.Fault == null; i++)
		{
			var window = Editor(system);
			system.AddWindow(window);
			Thread.SpinWait(200 * (i % 100));
			system.CloseWindow(window, force: true);
		}

		Assert.Null(session.Fault);
	}
}
