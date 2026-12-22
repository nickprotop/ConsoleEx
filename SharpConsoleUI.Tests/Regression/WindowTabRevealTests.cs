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
using SharpConsoleUI.Layout;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Tab scrolls the window to the control it moves to. Every test presses the real key in a window 10
/// rows tall inside its frame, and looks at the screen.
/// </summary>
public class WindowTabRevealTests
{
	private readonly HeadlessConsoleDriver _driver = new(60, 30);
	private readonly ConsoleWindowSystem _system;

	public WindowTabRevealTests()
	{
		_system = new ConsoleWindowSystem(_driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
	}

	private Window Show(params IWindowControl[] controls)
	{
		var builder = new WindowBuilder(_system).AtPosition(0, 0).WithSize(40, 12);
		foreach (var control in controls) builder.AddControl(control);
		var window = builder.BuildAndShow();
		_system.Render.UpdateDisplay();
		return window;
	}

	private static MarkupControl Text(string name, int rows) =>
		new(Enumerable.Range(1, rows).Select(n => $"{name} {n:00}.").ToList());

	private static ButtonControl Button(string text) => Ctl.Button(text).Build();

	private string Screen()
	{
		_system.Render.UpdateDisplay();
		return string.Join('\n', _driver.CaptureComposed()!.ToLines());
	}

	private string Press(ConsoleKey key, bool shift = false)
	{
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo(key == ConsoleKey.Tab ? '\t' : '\0', key, shift, false, false));
		_system.Input.ProcessInput();
		return Screen();
	}

	[Fact]
	public void Tab_ScrollsDownToTheNextControl_AndShiftTabBackUp()
	{
		Show(Button("first"), Text("line", 40), Button("last"));
		Assert.DoesNotContain("last", Screen());

		Assert.Contains("last", Press(ConsoleKey.Tab));
		Assert.Contains("last", Screen());
		Assert.Contains("first", Press(ConsoleKey.Tab, shift: true));
	}

	[Fact]
	public void Tab_FromNothingFocused_ScrollsToTheFirstControl()
	{
		var window = Show(Text("line", 40), Button("last"));
		window.FocusManager.SetFocus(null, FocusReason.Programmatic);

		Assert.Contains("last", Press(ConsoleKey.Tab));
	}

	[Fact]
	public void Tab_ToAControlAlreadyInView_DoesNotScroll()
	{
		var window = Show(Text("line", 5), Button("one"), Button("two"), Text("more", 40));
		window.ScrollBy(3);

		Press(ConsoleKey.Tab);

		Assert.Equal(3, window.ScrollOffset);
	}

	[Fact]
	public void Tab_StopsAboveAStickyFooter()
	{
		var footer = Text("footer", 3);
		footer.StickyPosition = StickyPosition.Bottom;
		var header = Text("header", 2);
		header.StickyPosition = StickyPosition.Top;
		Show(header, Button("first"), Text("line", 40), Button("last"), Text("after", 10), footer);

		string screen = Press(ConsoleKey.Tab);
		Assert.Contains("last", screen);
		Assert.Contains("footer 03.", screen);

		Assert.Contains("first", Press(ConsoleKey.Tab, shift: true));
	}

	[Fact]
	public void Tab_ToAControlInAStickyFooter_DoesNotScroll()
	{
		var footer = Button("docked");
		footer.StickyPosition = StickyPosition.Bottom;
		var window = Show(Button("first"), Text("line", 40), footer);

		Press(ConsoleKey.Tab);

		Assert.True(window.FocusManager.IsFocused(footer));
		Assert.Equal(0, window.ScrollOffset);
	}

	[Fact]
	public void Tab_ReachesAControlInsideAGrid()
	{
		var grid = Ctl.HorizontalGrid()
			.Column(c => c.Add(Text("left", 30)))
			.Column(c => c.Add(Text("right", 25)).Add(Button("inner")))
			.Build();
		Show(Button("first"), Text("line", 10), grid);

		Assert.Contains("inner", Press(ConsoleKey.Tab));
	}

	[Fact]
	public void Tab_ReachesAControlDeepInsideAPanelTallerThanTheWindow()
	{
		var panel = Ctl.ScrollablePanel().AddControl(Text("inside", 30)).AddControl(Button("deep")).Build();
		panel.Height = 32;
		Show(Button("first"), Text("line", 15), panel, Text("after", 10));

		string screen = "";
		for (int i = 0; i < 3 && !screen.Contains("deep"); i++) screen = Press(ConsoleKey.Tab);

		Assert.Contains("deep", screen);
	}

	[Fact]
	public void Tab_ToAControlTallerThanTheWindow_ShowsItsTop_AndLeavesItAloneOnceInView()
	{
		var list = new ListControl(Enumerable.Range(1, 30).Select(n => $"item {n:00}.").ToArray()) { Height = 30 };
		var window = Show(Button("first"), Text("line", 20), list);

		Assert.Contains("item 01.", Press(ConsoleKey.Tab));

		window.ScrollBy(4);
		int before = window.ScrollOffset;
		Press(ConsoleKey.Escape);
		Press(ConsoleKey.Tab);
		Assert.True(window.FocusManager.IsFocused(list));
		Assert.Equal(before, window.ScrollOffset);
	}

	[Fact]
	public void EscapeThenTab_ScrollsBackToTheControl()
	{
		var window = Show(Button("first"), Text("line", 40));
		Press(ConsoleKey.Escape);
		window.ScrollBy(20);
		Assert.DoesNotContain("first", Screen());

		Assert.Contains("first", Press(ConsoleKey.Tab));
	}

	[Fact]
	public void Tab_InAWindowThatDoesNotScroll_LeavesItWhereItIs()
	{
		var window = Show(Button("first"), Text("line", 40), Button("last"));
		window.IsScrollable = false;

		Press(ConsoleKey.Tab);

		Assert.Equal(0, window.ScrollOffset);
	}

	[Fact]
	public void FocusSetByTheApplication_OrByAddingAControl_DoesNotScroll()
	{
		var last = Button("last");
		var window = Show(Text("line", 40));

		window.AddControl(last);
		Assert.True(window.FocusManager.IsFocused(last));
		Screen();
		Assert.Equal(0, window.ScrollOffset);

		window.FocusManager.SetFocus(null, FocusReason.Programmatic);
		window.FocusManager.SetFocus(last, FocusReason.Programmatic);
		Screen();
		Assert.Equal(0, window.ScrollOffset);
	}
}
