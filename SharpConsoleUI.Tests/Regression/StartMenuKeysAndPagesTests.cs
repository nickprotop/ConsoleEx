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
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Panel;
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>The Start button, the keys in the Start menu, and what its pages list.</summary>
public class StartMenuKeysAndPagesTests
{
	private const int MenuWidth = 47;
	private HeadlessConsoleDriver _driver = null!;
	private ConsoleWindowSystem _system = null!;
	private StartMenuElement _start = null!;
	private readonly List<string> _ran = new();
	private int _panelClicks;

	private void Start(int width = 110, int height = 40, Action<StartMenuElement>? setup = null, params string[] windows)
	{
		_driver = new(width, height);
		_system = new ConsoleWindowSystem(_driver, new ConsoleWindowSystemOptions(
			PipedInput: new PipedInputOptions(Enabled: false),
			TopPanelConfig: panel => panel.Left(Elements.StatusText("top")),
			BottomPanelConfig: panel => panel.Left(Elements.StartMenu()).Center(Elements.TaskBar())
				.Right(Elements.Custom("probe").WithFixedWidth(7)
					.WithRenderCallback((buffer, x, y, _, fg, bg) =>
					{
						for (int i = 0; i < 5; i++) buffer.SetNarrowCell(x + i, y, "probe"[i], fg, bg);
					})
					.WithClickHandler(() => _panelClicks++))));
		_start = _system.BottomPanel!.FindElement<StartMenuElement>("startmenu")!;
		setup?.Invoke(_start);
		foreach (var title in windows)
			_system.AddWindow(new WindowBuilder(_system).WithTitle(title).WithSize(30, 8).AtPosition(width - 32, 1)
				.AddControl(new MarkupControl(["work"])).Build());
		Render();
	}

	private bool IsOpen => _start.MenuWindow != null;

	private void Open()
	{
		_start.Show();
		Render();
		Assert.True(IsOpen);
	}

	private void Render()
	{
		for (int i = 0; i < 3; i++)
		{
			_system.ProcessOnce();
			_system.Render.UpdateDisplay();
		}
	}

	private void Mouse(Point at, params MouseFlags[] flags)
	{
		_system.Input.InjectMouseEvent(flags.ToList(), at);
		Render();
	}

	private void Click(Point at)
	{
		Mouse(at, MouseFlags.Button1Pressed);
		Mouse(at, MouseFlags.Button1Released);
	}

	private void Press(params ConsoleKey[] keys)
	{
		foreach (var key in keys)
		{
			_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, false));
			_system.Input.ProcessInput();
			Render();
		}
	}

	private List<string> Lines() => _driver.CaptureComposed()!.ToLines().ToList();

	private List<string> MenuLines() => Lines().Select(line => line[..Math.Min(MenuWidth, line.Length)]).ToList();

	private bool Shows(string text) => MenuLines().Any(line => line.Contains(text));

	private Point At(string text)
	{
		var lines = MenuLines();
		int y = lines.FindIndex(line => line.Contains(text));
		Assert.True(y >= 0, $"'{text}' is not in:\n{string.Join("\n", lines)}");
		return new Point(lines[y].IndexOf(text, StringComparison.Ordinal), y);
	}

	private Color Fill(string text)
	{
		var at = At(text);
		return _system.ComposedSurface()[at.X, at.Y].Background;
	}

	/// <summary>The entry the keys are on.</summary>
	private string? Current() => (_start.MenuWindow?.FocusManager.FocusedControl as ListControl)?.SelectedItem?.Text;

	private Point StartButton() => new(3, _driver.ScreenSize.Height - 1);

	#region The button

	[Fact]
	public void HoldingTheButton_OpensItOnce()
	{
		Start();
		Mouse(StartButton(), MouseFlags.Button1Pressed);
		for (int i = 0; i < 6; i++)
		{
			_start.LastToggled = DateTime.MinValue; // as if the double click interval had passed
			Mouse(StartButton(), MouseFlags.Button1Pressed);
			Assert.True(IsOpen);
		}
		_start.LastToggled = DateTime.MinValue;
		Mouse(StartButton(), MouseFlags.Button1Released);
		Assert.True(IsOpen);

		_start.LastToggled = DateTime.MinValue;
		Click(StartButton());
		Assert.False(IsOpen);
	}

	[Fact]
	public void DraggingAWindowOverThePanel_OpensNothing()
	{
		Start(windows: "Work");
		var title = new Point(_driver.ScreenSize.Width - 15, 2);
		Mouse(title, MouseFlags.Button1Pressed);
		Mouse(StartButton(), MouseFlags.Button1Pressed, MouseFlags.ReportMousePosition);
		Mouse(StartButton(), MouseFlags.Button1Pressed);
		Assert.False(IsOpen);
	}

	[Fact]
	public void AClickableElement_RunsOncePerClick_HoweverLongItTakes()
	{
		Start();
		var lines = Lines();
		var at = new Point(lines[^1].IndexOf("probe", StringComparison.Ordinal), lines.Count - 1);
		Mouse(at, MouseFlags.Button1Pressed);
		Mouse(at, MouseFlags.Button1Pressed);
		Mouse(at, MouseFlags.Button1Pressed);
		Mouse(at, MouseFlags.Button1Released);
		Assert.Equal(1, _panelClicks);
		Click(at);
		Assert.Equal(2, _panelClicks);
		Mouse(at, MouseFlags.Button1Clicked); // a client that sends only the click
		Assert.Equal(3, _panelClicks);
	}

	[Fact]
	public void OverADialog_ItStaysClosed()
	{
		Start(windows: "Work");
		var dialog = new WindowBuilder(_system).WithTitle("Ask").WithSize(30, 6).AtPosition(60, 15).AsModal()
			.AddControl(new MarkupControl(["modal"])).Build();
		_system.AddWindow(dialog);
		Render();
		_start.Show();
		Render();
		Assert.False(IsOpen);

		dialog.Close(force: true);
		_start.LastToggled = DateTime.MinValue;
		Open();
	}

	#endregion

	#region Keys

	[Fact]
	public void TheArrowsWalkThroughEverySection()
	{
		Start(setup: start => start.RegisterAction("Launcher", () => _ran.Add("Launcher")), windows: ["One", "Two"]);
		Open();
		Press(ConsoleKey.RightArrow);
		var seen = new List<string?> { Current() };
		for (int i = 0; i < 6; i++)
		{
			Press(ConsoleKey.DownArrow);
			seen.Add(Current());
		}
		Assert.Equal("Change Theme...", seen[0]);
		Assert.Equal("About...", seen[2]);
		Assert.Contains("One", seen[3]);
		Assert.Contains("Two", seen[4]);
		Assert.Equal("Launcher", seen[5]);
		Assert.Equal("Launcher", seen[6]); // the end is the end

		Press(ConsoleKey.UpArrow);
		Assert.Contains("Two", Current());
		Press(ConsoleKey.Home);
		Assert.Equal("Change Theme...", Current());
		Press(ConsoleKey.End, ConsoleKey.Enter);
		Assert.Equal(["Launcher"], _ran);
		Assert.False(IsOpen);
	}

	[Fact]
	public void EnterGoesIntoAPage_AndLeftComesBack()
	{
		Start(windows: "One");
		Open();
		var plain = Fill("Settings...");
		Press(ConsoleKey.DownArrow); // the Windows page
		Assert.False(Shows("Settings..."));
		Press(ConsoleKey.Enter);
		Assert.Contains("One", Current());
		Press(ConsoleKey.LeftArrow, ConsoleKey.DownArrow); // the System page
		Assert.Null(Current());
		Assert.Equal(plain, Fill("Settings..."));
		Press(ConsoleKey.RightArrow);
		Assert.Equal("Change Theme...", Current());
	}

	[Fact]
	public void Tab_LightsTheFirstEntry()
	{
		Start();
		Open();
		var plain = Fill("Change Theme...");
		Press(ConsoleKey.Tab);
		Assert.Equal("Change Theme...", Current());
		Assert.NotEqual(plain, Fill("Change Theme..."));
	}

	[Fact]
	public void TheEntryTheKeysAreOn_IsAlwaysInView()
	{
		Start(80, 24, start =>
		{
			for (int i = 0; i < 30; i++) start.RegisterAction($"Action {i:00}", () => { });
		});
		Open();
		Press(ConsoleKey.RightArrow);
		for (int i = 0; i < 32; i++)
		{
			Assert.True(Shows(Current()!), $"{Current()} is not in view");
			Press(ConsoleKey.DownArrow);
		}
		Assert.Equal("Action 29", Current());
		Press(ConsoleKey.Home);
		Assert.True(Shows("Change Theme..."));
	}

	#endregion

	#region What it lists

	[Fact]
	public void EveryWindowIsListed_InTheOrderOfTheTaskBar()
	{
		var titles = Enumerable.Range(0, 20).Select(i => $"Work {i:00}").ToArray();
		Start(windows: titles);
		Open();
		Click(At("Windows"));
		Press(ConsoleKey.RightArrow);
		var listed = ((ListControl)_start.MenuWindow!.FocusManager.FocusedControl!).Items.Select(item => item.Text).ToList();
		Assert.Equal(titles.Length, listed.Count);
		Assert.All(titles.Zip(listed), pair => Assert.Contains(pair.First, pair.Second));
	}

	[Fact]
	public void TheActiveWindowIsBold_OnEveryPage()
	{
		Start(windows: ["One", "Two"]);
		Open();
		string Active() => string.Join("|", Sections().SelectMany(s => s.Items).Select(i => i.Text).Where(t => t.Contains("[bold]")));
		Assert.Contains("Two", Active());
		Click(At("Windows"));
		Assert.Contains("Two", Active());
		Assert.DoesNotContain("One", Active());
	}

	private IEnumerable<ListControl> Sections()
	{
		var queue = new Queue<IWindowControl>(_start.MenuWindow!.GetControls());
		while (queue.TryDequeue(out var control))
		{
			if (control is ListControl list) yield return list;
			if (control is IContainerControl container)
				foreach (var child in container.GetChildren()) queue.Enqueue(child);
		}
	}

	[Fact]
	public void BracketsInATitle_AreText()
	{
		Start(windows: ["[red]x", "a [/] b"]);
		Open();
		Assert.True(Shows("[red]x"));
		Assert.True(Shows("a [/] b"));
		Assert.Contains("[red]x", Lines()[^1]); // and in the task bar
	}

	[Fact]
	public void ActionsWithACategory_HaveASectionOfTheirOwn()
	{
		Start(setup: start =>
		{
			start.RegisterAction("Calculator", () => { }, "Tools", 30);
			start.RegisterAction("Open File", () => { }, "File", 20);
			start.RegisterAction("New Document", () => _ran.Add("New"), "File", 10);
			start.RegisterAction("Launcher", () => { }, order: 99);
		});
		Open();
		foreach (var click in new[] { false, true })
		{
			if (click) Click(At("Actions"));
			string[] order = ["─ User Actions", "Launcher", "─ File", "New Document", "Open File", "─ Tools", "Calculator"];
			var rows = order.Select(text => At(text).Y).ToArray();
			Assert.Equal(rows.Order(), rows);
			Assert.Equal(rows.Length, rows.Distinct().Count());
		}
		Click(At("New Document"));
		Assert.Equal(["New"], _ran);
	}

	[Fact]
	public void ASingleColumn_HasNoSideBar_AndStillEverything()
	{
		Start(setup: start =>
		{
			start.Options.Layout = StartMenuLayout.SingleColumn;
			start.Options.Categories.Add(new StartMenuCategory
			{
				Name = "Mine",
				ContentFactory = panel => panel.AddControl(new MarkupControl(["my content"]))
			});
			start.RegisterAction("Launcher", () => _ran.Add("Launcher"));
		}, windows: "One");
		Open();
		Assert.False(Shows("★"));
		foreach (var text in new[] { "Change Theme...", "One", "Launcher", "─ Mine", "my content" })
			Assert.True(Shows(text), text);
		Assert.Equal("Change Theme...", Current());
		Press(ConsoleKey.End, ConsoleKey.Enter);
		Assert.Equal(["Launcher"], _ran);
	}

	#endregion

	#region Looks

	[Theory]
	[InlineData(110, 40)]
	[InlineData(80, 24)]
	[InlineData(60, 18)]
	[InlineData(40, 15)]
	public void ItsWholeFrameIsOnTheScreen(int width, int height)
	{
		Start(width, height, windows: "One");
		Open();
		var lines = Lines();
		int top = lines.FindIndex(line => line.StartsWith('╭'));
		int bottom = lines.FindIndex(line => line.StartsWith('╰'));
		Assert.True(top >= 1, string.Join("\n", lines));
		Assert.Equal(height - 2, bottom);
		Assert.Contains("Exit", lines[bottom - 1]);
	}

	[Fact]
	public void FromTheTopPanel_ItHangsRightBelow()
	{
		_driver = new(110, 40);
		_system = new ConsoleWindowSystem(_driver, new ConsoleWindowSystemOptions(
			PipedInput: new PipedInputOptions(Enabled: false),
			TopPanelConfig: panel => panel.Left(Elements.StartMenu()),
			ShowBottomPanel: false));
		_start = _system.TopPanel!.FindElement<StartMenuElement>("startmenu")!;
		Render();
		Open();
		Assert.StartsWith("╭", Lines()[1]);
	}

	[Fact]
	public void AnotherTheme_ShowsAtOnce()
	{
		Start();
		Open();
		var before = Fill("Settings...");
		_system.ThemeStateService.SwitchTheme("Daylight");

		// The change is announced on another thread, which a busy computer may start late
		Assert.True(SpinWait.SpinUntil(() =>
		{
			Render();
			return IsOpen && Shows("Settings...") && Fill("Settings...") != before;
		}, TimeSpan.FromSeconds(10)));
	}

	[Fact]
	public void ItemsOfTheBottomBar_AreThereEveryTime()
	{
		Start(setup: start => start.Options.BottomBarItems.Add(new ButtonControl { Text = "Extra" }));
		for (int i = 0; i < 3; i++)
		{
			_start.LastToggled = DateTime.MinValue;
			Open();
			Assert.True(Shows("Extra"));
			Press(ConsoleKey.Escape);
			Assert.False(IsOpen);
		}
	}

	#endregion
}
