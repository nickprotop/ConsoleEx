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
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// A menu used the way people use one, through the real mouse and keys: what is lit, what opens and
/// closes, and when. In a window, and with the dropdowns on the desktop.
/// </summary>
public class MenuUseTests
{
	private readonly HeadlessConsoleDriver _driver = new(90, 32);
	private readonly ConsoleWindowSystem _system;
	private Window _window = null!;
	private MenuControl _menu = null!;
	private ButtonControl _button = null!;
	private string _ran = "";

	private static readonly Point EmptyPlace = new(45, 18), Desktop = new(70, 26), OtherWindow = new(70, 7);

	public MenuUseTests()
	{
		_system = new ConsoleWindowSystem(_driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false)
		});
	}

	#region Helpers

	private MenuItem Item(string text, params MenuItem[] children)
	{
		var item = new MenuItem { Text = text };
		foreach (var child in children) item.AddChild(child);
		if (children.Length == 0) item.Action = () => _ran += text;
		return item;
	}

	private void Show(bool onDesktop = false, MenuOrientation orientation = MenuOrientation.Horizontal)
	{
		_menu = new MenuControl { Orientation = orientation, HorizontalAlignment = HorizontalAlignment.Stretch };
		_menu.AddItem(Item("File", Item("New"), Item("Open"), new MenuItem { IsSeparator = true },
			Item("Recent", Item("alpha"), Item("beta")), Item("Export", Item("pdf"), Item("png")), Item("Quit")));
		_menu.AddItem(Item("Edit", Item("Cut"), Item("Copy")));
		_menu.AddItem(Item("About"));
		_button = new ButtonControl { Text = "Press", Margin = new Margin(30, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };

		_system.AddWindow(new WindowBuilder(_system).WithTitle("Other").WithSize(25, 10).AtPosition(62, 3)
			.AddControl(new MarkupControl(["other"])).Build());
		_window = new WindowBuilder(_system).WithTitle("Main").WithSize(52, 20).AtPosition(4, 3)
			.WithDesktopPortals(onDesktop).AddControls(_menu, _button).Build();
		_system.AddWindow(_window);
		_system.SetActiveWindow(_window);
		Render();
	}

	private void Render() => _system.Render.UpdateDisplay();

	/// <summary>Time goes by and nobody touches the mouse.</summary>
	private void Rest()
	{
		for (int i = 0; i < 40; i++) _system.Animations.Update(TimeSpan.FromMilliseconds(16));
		Render();
	}

	private Point At(string text)
	{
		var lines = _driver.CaptureComposed()!.ToLines().ToList();
		int y = lines.FindIndex(line => line.Contains(text));
		return y < 0 ? new Point(-1, -1) : new Point(lines[y].IndexOf(text, StringComparison.Ordinal), y);
	}

	private void Mouse(Point at, params MouseFlags[] flags)
	{
		_system.Input.InjectMouseEvent(flags.ToList(), at);
		Render();
	}

	private void Move(Point at) => Mouse(at, MouseFlags.ReportMousePosition);
	private void Drag(Point at) => Mouse(at, MouseFlags.Button1Pressed, MouseFlags.ReportMousePosition);

	/// <summary>A click as the driver sends it: it repeats the press while the button is held.</summary>
	private void Click(Point at)
	{
		Mouse(at, MouseFlags.Button1Pressed);
		Mouse(at, MouseFlags.Button1Pressed);
		Mouse(at, MouseFlags.Button1Released);
	}

	private void Key(ConsoleKey key, char character = '\0')
	{
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo(character, key, false, false, false));
		_system.Input.ProcessInput();
		Render();
	}

	/// <summary>The open menus, told by an item only each of them has on the screen.</summary>
	private string Open() => string.Join(" ", new[] { ("File", "Quit"), ("Recent", "alpha"), ("Export", "pdf"), ("Edit", "Copy") }
		.Where(menu => At(menu.Item2).X >= 0).Select(menu => menu.Item1));

	/// <summary>The items that look different from one that is neither open nor current.</summary>
	private string Lit()
	{
		var bar = Fill("About");
		var plain = At("Quit").X >= 0 ? Fill("Quit") : Fill("Copy");
		return string.Join(" ", new[] { "File", "Edit" }.Where(text => Fill(text) != bar)
			.Concat(new[] { "New", "Open", "Recent", "Export", "alpha", "beta", "Cut" }.Where(text => At(text).X >= 0 && Fill(text) != plain)));
	}

	private Color Fill(string text)
	{
		var at = At(text);
		return _system.ComposedSurface()[at.X, at.Y].Background;
	}

	#endregion

	#region What is lit

	/// <summary>The item clicked at first lit up again whenever the mouse was on a frame.</summary>
	[Fact]
	public void OnTheFrameOfADropdown_OnlyTheOpenMenuIsLit()
	{
		Show();
		Click(At("File"));
		Move(At("Edit"));
		var onItem = At("Cut");
		Move(onItem with { Y = onItem.Y - 1 });
		Assert.Equal("Edit", Lit());
	}

	[Fact]
	public void OnASeparator_TheItemBeforeStaysLit()
	{
		Show();
		Click(At("File"));
		var open = At("Open");
		Move(open);
		var before = Lit();
		Move(open with { Y = open.Y + 1 });
		Assert.Contains("Open", before);
		Assert.Contains("Open", Lit());
	}

	[Fact]
	public void WithoutTheFocus_NothingIsLit()
	{
		Show();
		Click(At("File"));
		Click(At("Press"));
		Assert.False(_menu.HasFocus);
		Assert.Equal(Fill("About"), Fill("File"));
		Assert.Equal(Fill("About"), Fill("Edit"));
	}

	[Fact]
	public void TheKeysGoOnWhereTheMouseWas()
	{
		Show();
		Click(At("File"));
		Move(At("New"));
		Key(ConsoleKey.DownArrow);
		Key(ConsoleKey.Enter);
		Assert.Equal("Open", _ran);
	}

	#endregion

	#region What closes

	public static TheoryData<string, bool> Outside()
	{
		var data = new TheoryData<string, bool>();
		foreach (string place in new[] { "window", "button", "desktop", "other window", "title", "border", "top panel", "bottom panel" })
		{
			data.Add(place, false);
			data.Add(place, true);
		}
		return data;
	}

	private Point Place(string name) => name switch
	{
		"window" => EmptyPlace,
		"button" => At("Press"),
		"desktop" => Desktop,
		"other window" => OtherWindow,
		"title" => new Point(30, At("Main").Y),
		"border" => new Point(_window.Left, 18),
		"top panel" => new Point(60, 0),
		_ => new Point(60, 31)
	};

	[Theory]
	[MemberData(nameof(Outside))]
	public void APressAnywhereOutside_ClosesTheMenus(string place, bool onDesktop)
	{
		foreach (var button in new[] { MouseFlags.Button1Pressed, MouseFlags.Button2Pressed, MouseFlags.Button3Pressed })
		{
			if (_menu == null) Show(onDesktop);
			_system.SetActiveWindow(_window);
			Click(At("File"));
			Move(At("Recent"));
			Assert.Equal("File Recent", Open());
			Mouse(Place(place), button);
			Assert.Equal("", Open());
			Mouse(Place(place), button == MouseFlags.Button1Pressed ? MouseFlags.Button1Released
				: button == MouseFlags.Button2Pressed ? MouseFlags.Button2Released : MouseFlags.Button3Released);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void LosingItsPlace_ClosesTheMenus(bool onDesktop)
	{
		Show(onDesktop);
		void Closes(Action what, Action undo)
		{
			_system.SetActiveWindow(_window);
			Click(At("File"));
			Assert.Equal("File", Open());
			what();
			Render();
			Assert.Equal("", Open());
			undo();
			Render();
		}
		Closes(() => Key(ConsoleKey.Tab, '\t'), () => { });
		Closes(() => _window.FocusManager.SetFocus(_button, FocusReason.Programmatic), () => { });
		Closes(() => _window.State = WindowState.Maximized, () => _window.State = WindowState.Normal);
		Closes(() => _window.State = WindowState.Minimized, () => _window.State = WindowState.Normal);
		Closes(() => _menu.IsEnabled = false, () => _menu.IsEnabled = true);
		Closes(() => _menu.Visible = false, () => _menu.Visible = true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ASecondClickOnTheBar_Closes_AndAThirdOpensAgain(bool onDesktop)
	{
		Show(onDesktop);
		Click(At("File"));
		Assert.Equal("File", Open());
		Click(At("File"));
		Assert.Equal("", Open());
		Click(At("File"));
		Assert.Equal("File", Open());
	}

	[Fact]
	public void TheMenuIsClosedBeforeTheActionRuns_AlsoWhenItFails()
	{
		Show();
		bool openWhileRunning = true;
		var item = _menu.Items[0].Children[0];
		item.Action = () =>
		{
			openWhileRunning = _menu.Items[0].IsOpen;
			throw new InvalidOperationException("the action failed");
		};
		Click(At("File"));
		Assert.Throws<InvalidOperationException>(() => Click(At("New")));
		Render();
		Assert.False(openWhileRunning);
		Assert.Equal("", Open());
	}

	[Fact]
	public void AfterClosing_HoveringTheBarOpensNothing()
	{
		Show();
		Click(At("File"));
		Click(Desktop);
		_system.SetActiveWindow(_window);
		Move(At("Edit"));
		Rest();
		Assert.Equal("", Open());
	}

	#endregion

	#region What opens by hovering

	[Fact]
	public void TheMouseReachesASubmenu_AcrossAnotherItem()
	{
		Show();
		Click(At("File"));
		Move(At("Recent"));
		Move(At("Quit"));
		var beta = At("beta");
		Move(beta);
		Rest();
		Move(beta with { X = beta.X + 1 });
		Assert.Equal("File Recent", Open());
	}

	[Theory]
	[InlineData("Export", "File Export")]
	[InlineData("Quit", "File")]
	[InlineData("Edit", "Edit")]
	public void WithASubmenuOpen_RestingOnAnItemIsEnough(string item, string open)
	{
		Show();
		Click(At("File"));
		Move(At("Recent"));
		Move(At(item));
		Assert.Equal("File Recent", Open());
		Rest();
		Assert.Equal(open, Open());
	}

	[Fact]
	public void CrossingAnItemWithoutADropdown_KeepsTheBarInUse()
	{
		Show();
		Click(At("File"));
		Move(At("About"));
		Assert.Equal("", Open());
		Move(At("Edit"));
		Assert.Equal("Edit", Open());
	}

	[Fact]
	public void WithoutAnimations_TheMenusStillOpen()
	{
		Show();
		_system.Animations.IsEnabled = false;
		Click(At("File"));
		Move(At("Recent"));
		Move(At("Export"));
		Assert.Equal("File Export", Open());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void PressingTheBarAndDraggingToAnItem_RunsIt(bool onDesktop)
	{
		Show(onDesktop);
		Mouse(At("File"), MouseFlags.Button1Pressed);
		Drag(At("New"));
		var open = At("Open");
		Drag(open);
		Mouse(open, MouseFlags.Button1Pressed);
		Mouse(open, MouseFlags.Button1Released);
		Assert.Equal("Open", _ran);
		Assert.Equal("", Open());
	}

	#endregion

	#region Keys

	[Fact]
	public void DownOpensTheFirstMenuOfAWindowThatWasJustShown()
	{
		Show();
		Assert.True(_menu.HasFocus);
		Key(ConsoleKey.DownArrow);
		Assert.Equal("File", Open());
	}

	[Theory]
	[InlineData(ConsoleKey.LeftArrow)]
	[InlineData(ConsoleKey.Escape)]
	public void LeavingASubmenu_ReturnsToItsItem(ConsoleKey key)
	{
		Show();
		Click(At("File"));
		Key(ConsoleKey.R, 'r');
		Key(ConsoleKey.RightArrow);
		Assert.Equal("File Recent", Open());
		Key(key);
		Assert.Equal("File", Open());
		Assert.Contains("Recent", Lit());
	}

	[Fact]
	public void RightEntersASubmenuTheMouseOpened_AtItsFirstItem()
	{
		Show();
		Click(At("File"));
		Move(At("Recent"));
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.Enter);
		Assert.Equal("alpha", _ran);
	}

	[Fact]
	public void DownBesideASubmenuTheMouseOpened_GoesToTheNextItemAndClosesIt()
	{
		Show();
		Click(At("File"));
		Move(At("Recent"));
		Key(ConsoleKey.DownArrow);
		Assert.Equal("File", Open());
		Assert.Contains("Export", Lit());
	}

	#endregion
}
