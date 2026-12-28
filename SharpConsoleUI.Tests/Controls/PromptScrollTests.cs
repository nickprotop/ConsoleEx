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
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using Xunit;
using ControlsFactory = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// A single-line prompt shows as much of its text as fits. It scrolled by the width of the paint before,
/// so a field that grows with its text hid the start of a text there was room for, and showed nothing of
/// what was typed after deleting a long one.
/// </summary>
public class PromptScrollTests
{
	private sealed class Screen
	{
		private readonly ConsoleWindowSystem _system = new(new HeadlessConsoleDriver(60, 12),
			ConsoleWindowSystemOptions.Create() with { PipedInput = new PipedInputOptions(Enabled: false), ShowTopPanel = false, ShowBottomPanel = false });

		internal Screen(PromptControl prompt, IWindowControl? content = null, int width = 50)
		{
			var window = new WindowBuilder(_system).WithTitle("W").WithSize(width, 6).AtPosition(0, 0).AddControl(content ?? prompt).BuildAndShow();
			window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
			_system.Render.UpdateDisplay();
		}

		internal void Type(string text)
		{
			foreach (char c in text) Key(new ConsoleKeyInfo(c, ConsoleKey.None, false, false, false));
		}

		internal void Press(ConsoleKey key, int times = 1)
		{
			for (int i = 0; i < times; i++) Key(new ConsoleKeyInfo('\0', key, false, false, false));
		}

		/// <summary>One key, painted before the next, as a person types.</summary>
		private void Key(ConsoleKeyInfo key)
		{
			_system.InputStateService.EnqueueKey(key);
			_system.Input.ProcessInput();
			_system.Render.UpdateDisplay();
		}

		internal string Line => _system.ComposedSurface().ToText().Split('\n')[1].Trim('║', '│', ' ', '\r');
	}

	[Theory]
	[InlineData(HorizontalAlignment.Left)]
	[InlineData(HorizontalAlignment.Center)]
	[InlineData(HorizontalAlignment.Stretch)]
	public void ATextThatFits_IsShownWhole(HorizontalAlignment alignment)
	{
		var screen = new Screen(ControlsFactory.Prompt("Filter: ").WithAlignment(alignment).Build());

		screen.Type("a fairly long text");

		Assert.Equal("Filter: a fairly long text", screen.Line);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(12)]
	public void TextTypedAfterDeletingALongOne_IsShown(int? inputWidth)
	{
		var prompt = ControlsFactory.Prompt("Filter: ").Build();
		prompt.InputWidth = inputWidth;
		var screen = new Screen(prompt);

		screen.Type("a fairly long text");
		screen.Press(ConsoleKey.Backspace, 18);
		screen.Type("half");

		Assert.Equal("Filter: half", screen.Line);
	}

	[Fact]
	public void DeletingFromTheEnd_KeepsTheFieldFull()
	{
		var prompt = ControlsFactory.Prompt("> ").Build();
		prompt.InputWidth = 10;
		var screen = new Screen(prompt);

		screen.Type("0123456789abcdef");
		Assert.Equal("> 789abcdef", screen.Line);   // the last cell is the caret's

		screen.Press(ConsoleKey.Backspace, 3);
		Assert.Equal("> 456789abc", screen.Line);
	}

	/// <summary>The real use: a filter box in a narrow grid cell, longer text than room, and back.</summary>
	[Fact]
	public void InAGridCell_LongTextScrolls_AndTheStartComesBack()
	{
		var prompt = ControlsFactory.Prompt("Find: ").Build();
		var grid = ControlsFactory.Grid().Columns(GridLength.Cells(10), GridLength.Star(1)).Rows(GridLength.Auto())
			.Place(ControlsFactory.Markup("side").Build(), 0, 0).Place(prompt, 0, 1).Build();
		var screen = new Screen(prompt, grid, width: 32);   // 20 cells for the prompt, 14 for its text

		screen.Type("0123456789abcdefghij");
		Assert.EndsWith("Find: 789abcdefghij", screen.Line);

		screen.Press(ConsoleKey.Home);
		Assert.EndsWith("Find: 0123456789abcd", screen.Line);

		screen.Press(ConsoleKey.End);
		screen.Press(ConsoleKey.Backspace, 10);
		Assert.EndsWith("Find: 0123456789", screen.Line);
	}
}
