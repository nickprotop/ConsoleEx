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
using SharpConsoleUI.Layout;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>Keys, pastes and clicks while a portal is open, on a window and on the desktop.</summary>
public class PortalInputTests
{
	private readonly HeadlessConsoleDriver _driver = new(70, 24);
	private readonly ConsoleWindowSystem _system;
	private readonly Window _window;
	private readonly PromptControl _behind = new() { Prompt = "Behind: " };
	private readonly ButtonControl _button = new() { Text = "Open" };
	private readonly List<ConsoleKey> _previewed = new();

	public PortalInputTests()
	{
		_system = new ConsoleWindowSystem(_driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false,
			EnableAnimations = false
		});
		_window = new WindowBuilder(_system).WithSize(70, 24).AtPosition(0, 0).AddControl(_behind).AddControl(_button).Build();
		_window.PreviewKeyPressed += (_, e) => _previewed.Add(e.KeyInfo.Key);
		_system.AddWindow(_window);
		_window.FocusManager.SetFocus(_behind, FocusReason.Programmatic);
		Render();
	}

	private void Render()
	{
		for (int i = 0; i < 3; i++)
		{
			_system.ProcessOnce();
			_system.Render.UpdateDisplay();
		}
	}

	private void Press(ConsoleKey key, char character = '\0', bool control = false)
	{
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo(character, key, false, false, control));
		_system.Input.ProcessInput();
		Render();
	}

	private void Type(string text)
	{
		foreach (char c in text) Press((ConsoleKey)char.ToUpperInvariant(c), c);
	}

	private void Mouse(int x, int y, MouseFlags flag)
	{
		_system.Input.InjectMouseEvent(new List<MouseFlags> { flag }, new Point(x, y));
		Render();
	}

	private void Click(int x, int y)
	{
		Mouse(x, y, MouseFlags.Button1Pressed);
		Mouse(x, y, MouseFlags.Button1Pressed); // a driver repeats it while the button is held
		Mouse(x, y, MouseFlags.Button1Released);
	}

	private void ClickOpenButton()
	{
		var at = _window.GetLayoutNode(_button)!.AbsoluteBounds;
		Click(at.X + 3, at.Y + 1);
	}

	private static Rectangle Place(Size size) => new(size.Width - 32, 4, 30, 8);

	private static (PortalContentContainer Popup, PromptControl Box, ListControl List) Popup(PortalKeyMode mode)
	{
		var popup = new PortalContentContainer { KeyMode = mode, DismissOnOutsideClick = true };
		var box = new PromptControl { Prompt = "Find: " };
		var list = new ListControl(new[] { "one", "two", "three" });
		popup.AddChild(box);
		popup.AddChild(list);
		popup.SetFocusOnFirstChild();
		return (popup, box, list);
	}

	[Fact]
	public void ByDefault_AnOpenPortalTakesNoKey()
	{
		var (popup, box, _) = Popup(PortalKeyMode.None);
		var open = _window.OpenPortal(popup, Place);

		Type("ab");

		Assert.Equal(("ab", ""), (_behind.Input, box.Input));
		Assert.True(open.IsOpen);
	}

	[Fact]
	public void All_TakesEveryKey_EvenFromTheWindowsOwnHandlers()
	{
		var (popup, box, list) = Popup(PortalKeyMode.All);
		_window.OpenPortal(popup, Place);

		Type("ab");
		Press(ConsoleKey.F5);
		Press(ConsoleKey.Tab, '\t');
		Assert.Same(list, popup.PortalFocusedControl);
		Press(ConsoleKey.Tab, '\t');
		Assert.Same(box, popup.PortalFocusedControl);

		Assert.Equal(("", "ab"), (_behind.Input, box.Input));
		Assert.Empty(_previewed);
		Assert.True(_behind.HasFocus);
	}

	[Fact]
	public void First_IsAskedFirst_AndTheRestIsTheWindows()
	{
		var popup = new PortalContentContainer { KeyMode = PortalKeyMode.First };
		var list = new ListControl(new[] { "one", "two", "three" }) { SelectedIndex = 0 };
		popup.AddChild(new ArrowsOnly(list));
		popup.SetFocusOnFirstChild();
		var open = _window.OpenPortal(popup, Place);

		Press(ConsoleKey.DownArrow);
		Type("ab");
		Assert.Equal((1, "ab"), (list.SelectedIndex, _behind.Input));
		Assert.Equal(new[] { ConsoleKey.A, ConsoleKey.B }, _previewed);

		Press(ConsoleKey.Escape);
		Assert.False(open.IsOpen);
		Assert.True(_behind.HasFocus);
	}

	/// <summary>A list as a completion popup has it: it wants the arrows and nothing else.</summary>
	private sealed class ArrowsOnly : MarkupControl, IInteractiveControl, IFocusableControl
	{
		private readonly ListControl _list;
		public ArrowsOnly(ListControl list) : base(new List<string> { "list" }) => _list = list;
		public new bool ProcessKey(ConsoleKeyInfo key)
		{
			if (key.Key != ConsoleKey.DownArrow) return false;
			_list.SelectedIndex++;
			return true;
		}
		bool IInteractiveControl.ProcessKey(ConsoleKeyInfo key) => ProcessKey(key);
		bool IInteractiveControl.IsEnabled { get; set; } = true;
		bool IFocusableControl.CanReceiveFocus => true;
	}

	[Fact]
	public void Escape_ClosesThePortal_AlsoFromAPrompt_AndTheWindowKeepsItsFocus()
	{
		var (popup, _, _) = Popup(PortalKeyMode.All);
		var open = _window.OpenPortal(popup, Place);
		int closed = 0;
		open.Closed += (_, _) => closed++;

		Press(ConsoleKey.Escape);
		open.Close();
		Type("x");

		Assert.Equal((false, 1, "x"), (open.IsOpen, closed, _behind.Input));
	}

	public static TheoryData<string> Contents() => new()
	{
		"prompt", "list", "tree", "table", "menu", "dropdown", "date", "time", "slider", "checkbox", "button", "panel", "tabs", "html"
	};

	[Theory]
	[MemberData(nameof(Contents))]
	public void Escape_ClosesThePortal_WhateverIsInIt(string kind)
	{
		IWindowControl content = kind switch
		{
			"prompt" => new PromptControl(),
			"list" => new ListControl(new[] { "one" }),
			"tree" => Ctl.Tree().AddRootNodes(new TreeNode("one")).Build(),
			"table" => Ctl.Table().WithColumns("Name").AddRow("one").Interactive().Build(),
			"menu" => Ctl.Menu().Vertical().AddItem("One", () => { }).Build(),
			"dropdown" => Ctl.Dropdown("Pick:").AddItems("one").Build(),
			"date" => Ctl.DatePicker("Date:").Build(),
			"time" => Ctl.TimePicker("Time:").Build(),
			"slider" => Ctl.Slider().Build(),
			"checkbox" => Ctl.Checkbox("Check").Build(),
			"button" => new ButtonControl { Text = "One" },
			"panel" => Ctl.ScrollablePanel().AddControl(new ButtonControl { Text = "One" }).Build(),
			"tabs" => Ctl.TabControl().AddTab("One", new ButtonControl { Text = "One" }).Build(),
			_ => new HtmlControl()
		};
		var popup = new PortalContentContainer { KeyMode = PortalKeyMode.All };
		popup.AddChild(content);
		popup.SetFocusOnFirstChild();
		var open = _window.OpenPortal(popup, Place);

		Press(ConsoleKey.Escape);

		Assert.False(open.IsOpen);
		Assert.True(_behind.HasFocus);
	}

	[Fact]
	public void EnterInThePortalsPrompt_LeavesTheWindowsFocusAlone()
	{
		var (popup, box, _) = Popup(PortalKeyMode.All);
		string? entered = null;
		box.Entered += (_, text) => entered = text;
		_window.OpenPortal(popup, Place);

		Type("ab");
		Press(ConsoleKey.Enter, '\r');

		Assert.Equal("ab", entered);
		Assert.True(_behind.HasFocus);
		Assert.True(box.HasFocus);
	}

	[Fact]
	public void APaste_GoesToThePortalsPrompt()
	{
		var (popup, box, list) = Popup(PortalKeyMode.All);
		_window.OpenPortal(popup, Place);

		_window.EventDispatcher!.ProcessPaste("text");
		popup.PortalFocusedControl = list; // nothing here takes a paste, and it must not land behind
		_window.EventDispatcher!.ProcessPaste("lost");

		Assert.Equal(("text", ""), (box.Input, _behind.Input));
	}

	[Fact]
	public void TheCaret_IsInThePortal()
	{
		var (popup, box, _) = Popup(PortalKeyMode.All);
		_window.OpenPortal(popup, Place);
		Type("abc");

		Assert.True(_window.EventDispatcher!.HasInteractiveContent(out var caret));
		var bounds = _window.GetCursorScreenPosition(box);
		Assert.Equal(bounds, caret);
		Assert.True(caret.X > 36);
	}

	[Fact]
	public void AClickOutside_ClosesIt_AndDoesNothingElse()
	{
		OpenPortal? open = null;
		int opened = 0;
		_button.Click += (_, _) =>
		{
			opened++;
			open = _window.OpenPortal(Popup(PortalKeyMode.All).Popup, Place);
		};

		ClickOpenButton();
		Assert.True(open!.IsOpen);

		ClickOpenButton();
		Assert.Equal((false, 1), (open.IsOpen, opened));

		ClickOpenButton();
		Assert.Equal((true, 2), (open.IsOpen, opened));
	}

	[Fact]
	public void AClickInside_SelectsAndFocuses()
	{
		var (popup, _, list) = Popup(PortalKeyMode.All);
		var open = _window.OpenPortal(popup, Place);
		var at = popup.PortalBounds;

		Click(at.X + 1 + 4, at.Y + 1 + 2);

		Assert.True(open.IsOpen);
		Assert.Same(list, popup.PortalFocusedControl);
		Assert.Equal(1, list.SelectedIndex);
	}

	[Fact]
	public void AWindowOfAnotherSize_MovesIt()
	{
		var (popup, _, _) = Popup(PortalKeyMode.All);
		_window.OpenPortal(popup, Place);
		Render();

		_window.SetSize(50, 20);
		Render();

		Assert.Equal(48 - 32, popup.PortalBounds.X);
		Assert.Equal(48 - 32, _window.GetLayoutNode(popup)!.AbsoluteBounds.X);
	}

	[Fact]
	public void ClosingTheWindow_ClosesItsPortals()
	{
		int closed = 0;
		foreach (var mode in new[] { PortalKeyMode.All, PortalKeyMode.First })
			_window.OpenPortal(Popup(mode).Popup, Place).Closed += (_, _) => closed++;

		_system.CloseWindow(_window, force: true);

		Assert.Equal(2, closed);
	}

	[Fact]
	public void TheTopmostPortal_HasTheKeys()
	{
		var (below, belowBox, _) = Popup(PortalKeyMode.All);
		var (above, aboveBox, _) = Popup(PortalKeyMode.All);
		_window.OpenPortal(below, Place);
		_window.OpenPortal(above, Place);

		Type("a");
		Press(ConsoleKey.Escape);
		Type("b");

		Assert.Equal(("b", "a"), (belowBox.Input, aboveBox.Input));
	}

	#region Opened on the desktop

	public enum Host { Window, WindowOnDesktop, Desktop }

	private OpenPortal Open(Host host, PortalContentContainer popup)
	{
		_window.UseDesktopPortals = host == Host.WindowOnDesktop;
		var open = host == Host.Desktop ? _system.OpenPortal(popup, Place) : _window.OpenPortal(popup, Place);
		Render();
		Thread.Sleep(SystemDefaults.PortalDismissDebounceMs + 50);
		return open;
	}

	private bool IsShown(string text) => string.Join("\n", _driver.CaptureComposed()!.ToLines()).Contains(text);

	[Theory]
	[InlineData(Host.Window, "escape")]
	[InlineData(Host.Window, "outside")]
	[InlineData(Host.Window, "close")]
	[InlineData(Host.WindowOnDesktop, "escape")]
	[InlineData(Host.WindowOnDesktop, "outside")]
	[InlineData(Host.WindowOnDesktop, "close")]
	[InlineData(Host.Desktop, "escape")]
	[InlineData(Host.Desktop, "outside")]
	[InlineData(Host.Desktop, "close")]
	public void WhereverItIsShown_ItClosesTheSame(Host host, string how)
	{
		var (popup, box, _) = Popup(PortalKeyMode.All);
		var open = Open(host, popup);
		int closed = 0;
		open.Closed += (_, _) => closed++;
		Type("ab");
		Assert.True(IsShown("Find: ab"));

		switch (how)
		{
			case "escape": Press(ConsoleKey.Escape); break;
			case "outside": Click(4, 18); break;
			default: open.Close(); Render(); break;
		}
		Type("x");

		Assert.Equal((false, 1, "ab", "x"), (open.IsOpen, closed, box.Input, _behind.Input));
		Assert.False(IsShown("Find:"));
		Assert.False(_system.DesktopPortalService.HasPortals);
	}

	[Theory]
	[InlineData(Host.Window)]
	[InlineData(Host.WindowOnDesktop)]
	[InlineData(Host.Desktop)]
	public void WhereverItIsShown_ItFollowsTheSize(Host host)
	{
		var (popup, _, _) = Popup(PortalKeyMode.All);
		Open(host, popup);

		_driver.SimulateScreenResize(54, 20);
		_window.SetSize(54, 20);
		Render();

		var lines = _driver.CaptureComposed()!.ToLines().ToList();
		int width = host == Host.Desktop ? 54 : 52, inset = host == Host.Desktop ? 0 : 1;
		var line = Assert.Single(lines, l => l.Contains("Find:"));
		Assert.Equal(inset + width - 32, line.IndexOf("Find:", StringComparison.Ordinal));
	}

	[Fact]
	public void AWindowsPortalOnTheDesktop_MovesWithTheWindow()
	{
		_window.SetSize(50, 18);
		var (popup, _, _) = Popup(PortalKeyMode.All);
		Open(Host.WindowOnDesktop, popup);

		_window.Left = 10;
		_window.Top = 3;
		_window.Invalidate(Invalidation.Relayout);
		Render();

		var lines = _driver.CaptureComposed()!.ToLines().ToList();
		int row = lines.FindIndex(l => l.Contains("Find:"));
		Assert.Equal((3 + 1 + 4, 10 + 1 + 48 - 32), (row, lines[row].IndexOf("Find:", StringComparison.Ordinal)));
		Assert.Single(lines, l => l.Contains("Find:"));
	}

	[Fact]
	public void APortalThatStaysOnAClickOutside_KeepsTheClickFromTheWindow()
	{
		int clicks = 0;
		_button.Click += (_, _) => clicks++;
		var (popup, _, _) = Popup(PortalKeyMode.All);
		popup.DismissOnOutsideClick = false;
		var open = Open(Host.Desktop, popup);

		ClickOpenButton();

		Assert.Equal((true, 0), (open.IsOpen, clicks));
	}

	[Fact]
	public void ItIsAboveEveryWindow_AndLargerThanASmallOne()
	{
		_window.SetSize(24, 8);
		var (popup, _, list) = Popup(PortalKeyMode.All);
		_system.OpenPortal(popup, size => new Rectangle(2, 1, size.Width - 4, 10));
		Render();

		Click(2 + 5, 1 + 3);

		Assert.Equal(2, list.SelectedIndex);
		Assert.Contains(_driver.CaptureComposed()!.ToLines(), l => l.IndexOf("Find:", StringComparison.Ordinal) == 2);
		Assert.Equal(66, popup.ActualWidth); // the window is 24 wide
	}

	#endregion

	#region On the desktop, created by hand

	private DesktopPortal OnDesktop(PortalContentContainer popup)
	{
		popup.PortalBounds = new Rectangle(0, 0, 30, 8);
		var portal = _system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(popup, new Rectangle(36, 6, 30, 8)));
		Render();
		return portal;
	}

	[Theory]
	[InlineData(PortalKeyMode.None, "ab", "")]
	[InlineData(PortalKeyMode.First, "", "ab")]
	[InlineData(PortalKeyMode.All, "", "ab")]
	public void ADesktopPortal_FollowsItsKeyMode(PortalKeyMode mode, string behind, string inside)
	{
		var (popup, box, _) = Popup(mode);
		OnDesktop(popup);

		Type("ab");

		Assert.Equal((behind, inside), (_behind.Input, box.Input));
	}

	[Fact]
	public void ADesktopPortalThatIsOnlyAskedFirst_LeavesTheRest()
	{
		var popup = new PortalContentContainer { KeyMode = PortalKeyMode.First };
		popup.AddChild(new MarkupControl(new List<string> { "hint" }));
		OnDesktop(popup);

		Type("ab");
		Assert.Equal("ab", _behind.Input);

		Press(ConsoleKey.Escape);
		Assert.False(_system.DesktopPortalService.HasPortals);
	}

	[Fact]
	public void AClickThatClosesADesktopPortal_DoesNotOpenItAgain()
	{
		int opened = 0;
		_button.Click += (_, _) =>
		{
			opened++;
			OnDesktop(Popup(PortalKeyMode.All).Popup);
		};

		ClickOpenButton();
		Assert.True(_system.DesktopPortalService.HasPortals);
		Thread.Sleep(SystemDefaults.PortalDismissDebounceMs + 50);

		ClickOpenButton();

		Assert.Equal((1, false), (opened, _system.DesktopPortalService.HasPortals));
	}

	#endregion

	private (string Foreground, string Background) ColorsAt(string text, int left = 0)
	{
		var screen = _driver.CaptureComposed()!;
		var lines = screen.ToLines();
		int y = lines.FindIndex(l => l.Contains(text));
		string escape = screen.GetFront(lines[y].IndexOf(text, StringComparison.Ordinal) - left, y).AnsiEscape;
		string Part(string which) => System.Text.RegularExpressions.Regex.Match(escape, which + @";2;(\d+;\d+;\d+)").Groups[1].Value;
		return (Part("38"), Part("48"));
	}

	[Theory]
	[InlineData("Slate")]
	[InlineData("Daylight")]
	public void WithoutColors_ADesktopPopupHasTheThemesMenuColors_BehindItsBorderToo(string theme)
	{
		_system.ThemeStateService.SwitchTheme(theme);
		var popup = new PortalContentContainer { BorderStyle = SharpConsoleUI.Drawing.BoxChars.Rounded };
		popup.AddChild(new MarkupControl(new List<string> { "Hello" }));
		_system.OpenPortal(popup, Place);
		Render();

		string Rgb(Color? c) => $"{c!.Value.R};{c.Value.G};{c.Value.B}";
		var hello = ColorsAt("Hello");
		Assert.Equal(Rgb(_system.Theme.MenuDropdownBackgroundColor), hello.Background);
		Assert.Equal(Rgb(_system.Theme.MenuDropdownForegroundColor), hello.Foreground);
		Assert.Equal(hello.Background, ColorsAt("Hello", left: 1).Background);
	}

	[Fact]
	public void WithoutColors_APopupInAWindowHasItsTextColor()
	{
		_system.ThemeStateService.SwitchTheme("Daylight");
		var popup = new PortalContentContainer();
		popup.AddChild(new MarkupControl(new List<string> { "Hello" }));
		_window.OpenPortal(popup, Place);
		Render();
		Assert.Equal(ColorsAt("Behind").Foreground, ColorsAt("Hello").Foreground);
	}

	private Point CloseButton()
	{
		var lines = _driver.CaptureComposed()!.ToLines();
		int y = lines.FindIndex(l => l.Contains(" × ╮"));
		Assert.NotEqual(-1, y);
		return new Point(lines[y].IndexOf(" × ╮", StringComparison.Ordinal) + 1, y);
	}

	[Theory]
	[InlineData(true, PortalKeyMode.All)]
	[InlineData(false, PortalKeyMode.All)]
	[InlineData(true, PortalKeyMode.None)]
	[InlineData(false, PortalKeyMode.None)]
	public void TheCloseButtonClosesAPortalThatStaysOtherwise(bool onDesktop, PortalKeyMode mode)
	{
		var (popup, _, _) = Popup(mode);
		popup.DismissOnOutsideClick = false;
		popup.BorderStyle = SharpConsoleUI.Drawing.BoxChars.Rounded;
		popup.ShowCloseButton = true;
		var open = onDesktop ? _system.OpenPortal(popup, Place) : _window.OpenPortal(popup, Place);
		Render();
		var button = CloseButton();

		// Let go somewhere else: not a click on it
		Mouse(button.X, button.Y, MouseFlags.Button1Pressed);
		Mouse(button.X - 8, button.Y + 2, MouseFlags.Button1Released);
		Assert.True(open.IsOpen);

		// Pressed in the content and let go on it: not one either
		Mouse(button.X - 8, button.Y + 2, MouseFlags.Button1Pressed);
		Mouse(button.X, button.Y, MouseFlags.Button1Released);
		Assert.True(open.IsOpen);

		Click(button.X, button.Y);
		Assert.False(open.IsOpen);
		Assert.DoesNotContain(_driver.CaptureComposed()!.ToLines(), l => l.Contains(" × ╮"));
	}

	[Fact]
	public void TheCloseButtonHasToBeAskedFor_AndNeedsABorder()
	{
		var (popup, _, _) = Popup(PortalKeyMode.All);
		popup.BorderStyle = SharpConsoleUI.Drawing.BoxChars.Rounded;
		_window.OpenPortal(popup, Place);
		Render();
		Assert.False(IsShown("×"));
		popup.ShowCloseButton = true;
		Render();
		Assert.True(IsShown("×"));
		popup.BorderStyle = null;
		Render();
		Assert.False(IsShown("×"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void InAPortalTheApplicationClosesItself_TheCloseButtonAsksForIt(bool onDesktop)
	{
		var (popup, _, _) = Popup(PortalKeyMode.None);
		popup.BorderStyle = SharpConsoleUI.Drawing.BoxChars.Rounded;
		popup.PortalBounds = Place(new Size(70, 24));
		int asked = 0;
		popup.DismissRequested += (_, _) => asked++;
		if (onDesktop) _system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(popup, popup.PortalBounds));
		else _window.CreatePortal(_behind, popup);
		Render();
		Assert.False(IsShown("×"));

		popup.ShowCloseButton = true;
		Render();
		var button = CloseButton();
		Click(button.X, button.Y);
		Assert.Equal(1, asked);
	}

	[Fact]
	public void WithTheCloseButtonHidden_AClickOnMaximizeMaximizes()
	{
		var window = new WindowBuilder(_system).WithSize(40, 10).AtPosition(5, 5).HideCloseButton().Build();
		_system.AddWindow(window);
		Render();
		var lines = _driver.CaptureComposed()!.ToLines();
		int y = lines.FindIndex(l => l.IndexOf("[+]", 5, StringComparison.Ordinal) is > 0 and < 45);
		Click(lines[y].IndexOf("[+]", 5, StringComparison.Ordinal) + 1, y);

		Assert.Contains(window, _system.Windows.Values);
		Assert.Equal(WindowState.Maximized, window.State);
	}

	[Theory]
	[InlineData(true, PortalKeyMode.All)]
	[InlineData(false, PortalKeyMode.All)]
	[InlineData(true, PortalKeyMode.First)]
	[InlineData(false, PortalKeyMode.First)]
	public void AGlobalShortcutComesFirst_AlsoWithAKeyThePortalUses(bool onDesktop, PortalKeyMode mode)
	{
		int ran = 0;
		bool takes = true;
		_system.RegisterGlobalShortcut(ConsoleModifiers.Control, ConsoleKey.K, () => { ran++; return takes; });
		var (popup, box, _) = Popup(mode);
		if (onDesktop) _system.OpenPortal(popup, Place); else _window.OpenPortal(popup, Place);
		Type("abc");
		Press(ConsoleKey.Home);

		Press(ConsoleKey.K, '\u000b', control: true);
		Assert.Equal((1, "abc"), (ran, box.Input));

		takes = false; // it declines, so the box deletes to the end of its line
		Press(ConsoleKey.K, '\u000b', control: true);
		Assert.Equal((2, ""), (ran, box.Input));
	}
}
