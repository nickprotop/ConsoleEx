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
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// <see cref="Window.GoToTop"/> and <see cref="Window.GoToBottom"/> scroll a window that is on screen,
/// and nothing else that happens to a window scrolls it to the bottom on its own.
/// </summary>
public class WindowGoToTests
{
	private const int Rows = 40;

	private static (ConsoleWindowSystem System, HeadlessConsoleDriver Driver, Window Window, MarkupControl Text) Create(int rows = Rows)
	{
		var driver = new HeadlessConsoleDriver(60, 30);
		var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
		var text = new MarkupControl(Lines(rows));
		var window = new WindowBuilder(system).AtPosition(0, 0).WithSize(40, 12).AddControl(text).BuildAndShow();
		system.Render.UpdateDisplay();
		return (system, driver, window, text);
	}

	private static List<string> Lines(int count) => Enumerable.Range(1, count).Select(n => $"line {n:000}.").ToList();

	private static string Screen(ConsoleWindowSystem system, HeadlessConsoleDriver driver)
	{
		system.Render.UpdateDisplay();
		return string.Join('\n', driver.CaptureComposed()!.ToLines());
	}

	[Fact]
	public void GoToBottom_ShowsTheLastLine_AndGoToTopTheFirst()
	{
		var (system, driver, window, _) = Create();
		Assert.Contains("line 001.", Screen(system, driver));

		window.GoToBottom();
		Assert.Contains("line 040.", Screen(system, driver));
		Assert.DoesNotContain("line 001.", Screen(system, driver));

		window.GoToTop();
		Assert.Contains("line 001.", Screen(system, driver));
		Assert.DoesNotContain("line 040.", Screen(system, driver));
	}

	[Fact]
	public void GoToBottom_RightAfterTheContentGrew_ShowsTheNewLastLine()
	{
		var (system, driver, window, text) = Create();

		text.SetContent(Lines(90));
		window.GoToBottom();

		Assert.Contains("line 090.", Screen(system, driver));
	}

	[Fact]
	public void GoToBottom_WithContentThatFits_DoesNotScroll()
	{
		var (system, driver, window, _) = Create(rows: 3);

		window.GoToBottom();

		Assert.Contains("line 001.", Screen(system, driver));
		Assert.Equal(0, window.ScrollOffset);
	}

	[Fact]
	public void AddingAndRemovingControls_DoesNotScroll()
	{
		var (system, driver, window, _) = Create();

		var added = Ctl.Label("added");
		window.AddControl(added);
		Assert.Contains("line 001.", Screen(system, driver));

		window.RemoveContent(added);
		Assert.Contains("line 001.", Screen(system, driver));
	}

	[Fact]
	public void Resizing_KeepsTheScrollPosition()
	{
		var (system, driver, window, _) = Create();
		window.ScrollBy(5);
		Assert.Contains("line 006.", Screen(system, driver));

		window.SetSize(40, 20);
		Assert.Contains("line 006.", Screen(system, driver));
		window.Height = 9;
		Assert.Contains("line 006.", Screen(system, driver));
		window.SetPositionAndSize(new System.Drawing.Point(2, 2), 40, 18);
		Assert.Contains("line 006.", Screen(system, driver));
		Assert.Equal(5, window.ScrollOffset);
	}

	[Fact]
	public void GrowingAWindowScrolledToTheBottom_LeavesNoBlankRows()
	{
		var (system, driver, window, _) = Create();
		window.ScrollBy(Rows);
		Assert.Contains("line 040.", Screen(system, driver));

		window.SetSize(40, 22);

		var lines = Screen(system, driver).Split('\n');
		Assert.Contains("line 021.", lines[1]);
		Assert.Contains("line 040.", lines[20]);
	}

	[Fact]
	public void TheCaretOfAPrompt_IsShown_InAScrolledWindow()
	{
		var (system, driver, window, _) = Create();
		var prompt = Ctl.Prompt("name:").Build();
		window.AddControl(prompt);
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		window.ScrollBy(Rows * 2);

		Assert.Contains("name:", Screen(system, driver));
		Assert.True(window.EventDispatcher!.HasInteractiveContent(out var caret));
		Assert.Equal(10, caret.Y);
	}

	[Fact]
	public void TheCaret_IsStillShown_AfterEscapeAndTabBackToThePrompt()
	{
		var (system, driver, window, _) = Create();
		var prompt = Ctl.Prompt("name:").Build();
		window.AddControl(prompt);
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		void Press(ConsoleKey key) => system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, false));

		Press(ConsoleKey.Escape);
		Press(ConsoleKey.Tab);
		system.Input.ProcessInput();
		Assert.True(window.FocusManager.IsFocused(prompt));
		window.ScrollBy(Rows * 2);

		Assert.Contains("name:", Screen(system, driver));
		Assert.True(window.EventDispatcher!.HasInteractiveContent(out _));
	}

	[Fact]
	public void GoToBottom_OnAWindowThatDoesNotScroll_DoesNothing()
	{
		var (system, driver, window, _) = Create();
		window.IsScrollable = false;

		window.GoToBottom();

		Assert.Contains("line 001.", Screen(system, driver));
	}
}
