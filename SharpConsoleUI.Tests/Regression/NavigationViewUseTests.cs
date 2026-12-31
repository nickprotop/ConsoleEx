// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using SharpConsoleUI.Themes;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>The navigation view used with the keys and the mouse, in each of its three widths.</summary>
public class NavigationViewUseTests
{
	private const int PaneWidth = 26;
	private readonly HeadlessConsoleDriver _driver = new(130, 40);
	private readonly ConsoleWindowSystem _system;
	private readonly List<string> _changes = new();
	private NavigationView _view = null!;
	private Window _window = null!;
	private NavigationItem _group = null!;

	public NavigationViewUseTests() =>
		_system = new ConsoleWindowSystem(_driver, new ConsoleWindowSystemOptions(
			PipedInput: new PipedInputOptions(Enabled: false), ShowTopPanel: false, ShowBottomPanel: false));

	/// <summary>Alpha, a group with Beta and Gamma (whose page is a control of its own), and Zeta.</summary>
	private void Fill(NavigationView view)
	{
		void Page(NavigationItem item) =>
			view.SetItemContent(item, panel => panel.AddControl(new MarkupControl([$"page {item.Text}"])));
		Page(view.AddItem("Alpha", icon: "a"));
		_group = view.AddHeader("Group");
		Page(view.AddItemToHeader(_group, "Beta", icon: "b"));
		view.SetItemContent(view.AddItemToHeader(_group, "Gamma", icon: "g"), new MarkupControl(["page Gamma"]));
		Page(view.AddItem("Zeta", icon: "z"));
	}

	private void Show(Action<NavigationView>? fill = null, NavigationViewDisplayMode mode = NavigationViewDisplayMode.Expanded, int height = 20)
	{
		_view = new NavigationView { AnimateTransitions = false, PaneDisplayMode = mode, VerticalAlignment = VerticalAlignment.Fill };
		(fill ?? Fill)(_view);
		_view.SelectedItemChanged += (_, e) => _changes.Add($"{e.OldItem?.Text}>{e.NewItem?.Text}");
		_window = new Window(_system) { Left = 0, Top = 0, Width = 100, Height = height };
		_window.AddControl(_view);
		_system.AddWindow(_window);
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

	private void Press(params ConsoleKey[] keys)
	{
		foreach (var key in keys)
		{
			_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, false));
			_system.Input.ProcessInput();
			Render();
		}
	}

	private void Click(Point at)
	{
		foreach (var flag in new[] { MouseFlags.Button1Pressed, MouseFlags.Button1Released })
		{
			_system.Input.InjectMouseEvent([flag], at);
			Render();
		}
	}

	private List<string> Lines() => _driver.CaptureComposed()!.ToLines().ToList();

	/// <summary>The first <see cref="PaneWidth"/> columns inside the window: the pane, or the popup.</summary>
	private List<string> Pane() => Lines().Select(line => line.Substring(1, PaneWidth)).ToList();

	private Point InPane(string text)
	{
		var pane = Pane();
		int y = pane.FindIndex(1, line => line.Contains(text));
		Assert.True(y >= 0, $"'{text}' is not in:\n{string.Join("\n", Lines().Take(14))}");
		return new Point(1 + pane[y].IndexOf(text, StringComparison.Ordinal), y);
	}

	private bool PaneShows(string text) => Pane().Skip(1).Any(line => line.Contains(text));
	private bool PageShows(string text) => Lines().Any(line => line[PaneWidth..].Contains("page " + text));
	private bool TitleShows(string text) => Lines().Any(line => line[(PaneWidth + 1)..].StartsWith(text));

	private bool IsLit(string text)
	{
		var at = InPane(text);
		return _system.ComposedSurface()[at.X, at.Y].Background.Equals(_view.SelectedItemBackground);
	}

	private void FocusPane() => Click(InPane(_view.SelectedItem!.Text));

	#region Groups

	[Fact]
	public void TheKeysStayVisibleOnAGroup()
	{
		Show();
		FocusPane();
		Press(ConsoleKey.DownArrow);
		Assert.Equal("Group", _view.SelectedItem!.Text);
		Assert.True(IsLit("Group"));
		Assert.False(IsLit("Alpha"));
	}

	[Theory]
	[InlineData("Beta")]
	[InlineData("Gamma")]
	public void OnTheWayOverAGroup_ThePageStays(string page)
	{
		Show();
		_view.SelectedIndex = page == "Beta" ? 2 : 3;
		Render();
		FocusPane();
		Press(ConsoleKey.LeftArrow);
		Assert.Equal("Group", _view.SelectedItem!.Text);
		Assert.True(PageShows(page));
		Assert.True(TitleShows(page));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ClosingTheGroupOfThePage_KeepsThePage(bool byKeys)
	{
		Show();
		_view.SelectedIndex = 3;
		Render();
		_changes.Clear();
		if (byKeys)
		{
			FocusPane();
			Press(ConsoleKey.LeftArrow, ConsoleKey.LeftArrow);
			_changes.Clear();
		}
		else Click(InPane("Group"));

		Assert.False(_group.IsExpanded);
		Assert.Empty(_changes);
		Assert.True(PageShows("Gamma"));
		Assert.True(TitleShows("Gamma"));
		Assert.True(IsLit("Group"));
	}

	[Fact]
	public void AClosedGroup_IsOneStopForTheKeys_AndOpensAgain()
	{
		Show();
		_view.SelectedIndex = 2;
		Render();
		Click(InPane("Group"));
		Press(ConsoleKey.UpArrow);
		Assert.Equal("Alpha", _view.SelectedItem!.Text);
		_view.SelectedIndex = 2;
		Press(ConsoleKey.DownArrow);
		Assert.Equal("Zeta", _view.SelectedItem!.Text);

		_view.SelectedIndex = 2;
		Press(ConsoleKey.RightArrow);
		Assert.True(_group.IsExpanded);
		Assert.True(IsLit("Beta"));
		Assert.False(IsLit("Group"));
	}

	[Fact]
	public void WithOnlyGroups_TheFirstEntryIsSelected()
	{
		Show(view =>
		{
			var group = view.AddHeader("Group");
			view.SetItemContent(view.AddItemToHeader(group, "Beta"), panel => panel.AddControl(new MarkupControl(["page Beta"])));
			view.AddItemToHeader(group, "Gamma");
		});
		Assert.Equal("Beta", _view.SelectedItem?.Text);
		Assert.True(PageShows("Beta"));
	}

	#endregion

	#region Coming and going

	[Theory]
	[InlineData(0, "Beta")] // only a header is left before it: the next entry
	[InlineData(4, "Gamma")]
	public void RemovingTheSelectedEntry_SelectsAnother_AndSaysSo(int index, string expected)
	{
		Show();
		_view.SelectedIndex = index;
		var gone = _view.SelectedItem!.Text;
		_changes.Clear();
		_view.RemoveItem(index);
		Render();
		Assert.Equal(expected, _view.SelectedItem?.Text);
		Assert.Equal([$"{gone}>{expected}"], _changes);
		Assert.True(PageShows(expected));
		Assert.True(IsLit(expected));
	}

	[Fact]
	public void RemovingTheGroupOfThePage_SelectsAnother()
	{
		Show();
		_view.SelectedIndex = 3;
		_changes.Clear();
		_view.RemoveItem(_group);
		Render();
		Assert.Equal(["Gamma>Zeta"], _changes);
		Assert.True(PageShows("Zeta"));
		Assert.Equal(["Alpha", "Zeta"], _view.Items.Select(item => item.Text));
	}

	[Fact]
	public void RemovingTheLastEntry_LeavesNothing_AndSaysSo()
	{
		Show(view => view.SetItemContent(view.AddItem("Alpha"), panel => panel.AddControl(new MarkupControl(["page Alpha"]))));
		_view.RemoveItem(0);
		Render();
		Assert.Equal(["Alpha>"], _changes);
		Assert.False(PageShows("Alpha"));
	}

	[Fact]
	public void AnEntryWithoutAPage_DoesNotShowThePageBefore()
	{
		Show();
		_view.AddItem("Empty");
		_view.SelectedIndex = 5;
		Render();
		Assert.True(TitleShows("Empty"));
		Assert.False(PageShows("Alpha"));

		// What the application puts there itself is left alone
		_view.ContentPanel.AddControl(new MarkupControl(["page Mine"]));
		_view.AddItem("Empty too");
		_view.SelectedIndex = 6;
		Render();
		Assert.True(PageShows("Mine"));
	}

	#endregion

	#region Compact

	[Fact]
	public void InCompactMode_TheKeysGoFromIconToIcon()
	{
		Show();
		_view.PaneDisplayMode = NavigationViewDisplayMode.Compact;
		Render();
		FocusCompactPane();
		var seen = new List<string>();
		for (int i = 0; i < 3; i++)
		{
			Press(ConsoleKey.DownArrow);
			seen.Add(_view.SelectedItem!.Text);
		}
		Assert.Equal(["Beta", "Gamma", "Zeta"], seen);
		Press(ConsoleKey.LeftArrow);
		Assert.Equal("Zeta", _view.SelectedItem!.Text);
	}

	private void FocusCompactPane() => Click(new Point(3, Lines().FindIndex(line => line[1..6].Contains('a'))));

	[Theory]
	[InlineData(20)]
	[InlineData(9)] // with a scrollbar
	public void InCompactMode_EveryIconIsInTheSameColumn_AlsoALaterOne(int height)
	{
		Show(mode: NavigationViewDisplayMode.Compact, height: height);
		_view.AddItem("Later", icon: "l");
		_view.AddHeader("Later group");
		Render();
		var pane = Lines().Skip(1).Take(height - 2).Select(line => line[1..6]).ToList();
		Assert.DoesNotContain(pane, line => line.Contains('['));
		int burger = pane.First(line => line.Contains('≡')).IndexOf('≡');
		var icons = pane.Where(line => line.Any(char.IsAsciiLetter)).Select(line => line.IndexOfAny([.. "abgzl"])).ToList();
		Assert.NotEmpty(icons);
		Assert.All(icons, column => Assert.Equal(burger, column));

		// And the highlight has the same room on both sides of its icon
		int y = Lines().FindIndex(line => line[1..6].Contains('a'));
		var lit = Enumerable.Range(1, 5).Where(x => _system.ComposedSurface()[x, y].Background.Equals(_view.SelectedItemBackground)).ToList();
		Assert.Equal(burger + 1 - lit[0], lit[^1] - burger - 1);
	}

	[Fact]
	public void ThePaneHeader_AndTheBurger_KeepOutOfEachOthersWay()
	{
		Show(mode: NavigationViewDisplayMode.Compact);
		_view.PaneHeader = "My app";
		Render();
		Assert.True(PaneShows("≡"));
		_view.PaneDisplayMode = NavigationViewDisplayMode.Expanded;
		Render();
		Assert.True(PaneShows("My app"));
	}

	[Fact]
	public void APaneHeaderSetAfterCompactMode_Shows()
	{
		Show(mode: NavigationViewDisplayMode.Compact);
		_view.PaneDisplayMode = NavigationViewDisplayMode.Expanded;
		Render();
		_view.PaneHeader = "My app";
		Render();
		Assert.True(PaneShows("My app"));
	}

	#endregion

	#region The popup

	private void OpenPopup(NavigationViewDisplayMode mode, Action<NavigationView>? fill = null)
	{
		Show(fill, mode);
		var lines = Lines();
		int y = lines.FindIndex(line => line.Contains('≡'));
		Click(new Point(lines[y].IndexOf('≡'), y));
		Assert.True(_view.IsPortalOpen);
	}

	[Theory]
	[InlineData(NavigationViewDisplayMode.Compact)]
	[InlineData(NavigationViewDisplayMode.Minimal)]
	public void NothingShinesThroughThePopup(NavigationViewDisplayMode mode)
	{
		OpenPopup(mode, view =>
		{
			Fill(view);
			view.SetItemContent(view.Items[0], panel =>
			{
				for (int i = 0; i < 12; i++)
					panel.AddControl(new MarkupControl([new string('x', 60)]) { BackgroundColor = Color.Red });
			});
		});
		var surface = _system.ComposedSurface();
		int top = 1, bottom = _window.Height - 2;
		for (int y = top; y <= bottom; y++)
		{
			for (int x = 1; x <= PaneWidth; x++)
			{
				Assert.NotEqual(Color.Red, surface[x, y].Background);
				Assert.NotEqual("x", surface[x, y].Character.ToString());
			}
			Assert.Equal("│", surface[PaneWidth + 1, y].Character.ToString());
		}
		// One background, but for the lit row
		var fills = Enumerable.Range(top, bottom - top + 1).Select(y => surface[1, y].Background).Distinct().ToList();
		Assert.Equal(2, fills.Count);
		Assert.True(IsLit("Alpha"));
	}

	[Fact]
	public void TheKeysChooseInThePopup()
	{
		OpenPopup(NavigationViewDisplayMode.Minimal);
		Press(ConsoleKey.DownArrow, ConsoleKey.DownArrow);
		Assert.True(IsLit("Beta"));
		Assert.Empty(_changes); // nothing is chosen yet
		Press(ConsoleKey.Enter);
		Assert.False(_view.IsPortalOpen);
		Assert.Equal(["Alpha>Beta"], _changes);
		Assert.True(Lines().Any(line => line.Contains("page Beta")));
	}

	[Theory]
	[InlineData(ConsoleKey.Escape)]
	[InlineData(ConsoleKey.Tab)]
	public void TheKeysCloseThePopup(ConsoleKey key)
	{
		OpenPopup(NavigationViewDisplayMode.Compact);
		Press(ConsoleKey.End, key);
		Assert.False(_view.IsPortalOpen);
		Assert.Empty(_changes);
	}

	[Fact]
	public void GroupsOpenAndCloseInThePopup()
	{
		OpenPopup(NavigationViewDisplayMode.Minimal);
		Click(InPane("Group"));
		Assert.True(_view.IsPortalOpen);
		Assert.True(PaneShows("[+] Group"));
		Assert.False(PaneShows("Beta"));
		Press(ConsoleKey.RightArrow);
		Assert.True(PaneShows("[-] Group"));
		Assert.True(PaneShows("Beta"));
		Press(ConsoleKey.DownArrow, ConsoleKey.LeftArrow);
		Assert.True(IsLit("Group"));

		_view.CloseNavigationPortal();
		_group.IsExpanded = false;
		_view.OpenNavigationPortal();
		Render();
		Assert.False(PaneShows("Beta"));
	}

	[Fact]
	public void EntriesMayComeAndGo_WhileThePopupIsOpen()
	{
		OpenPopup(NavigationViewDisplayMode.Minimal);
		_view.RemoveItem(0);
		_view.AddItem("Later");
		Render();
		Assert.False(PaneShows("Alpha"));
		Assert.True(PaneShows("Later"));
		Click(InPane("Zeta"));
		Assert.Equal("Zeta", _view.SelectedItem!.Text);
		Assert.False(_view.IsPortalOpen);
	}

	[Fact]
	public void ALongPopup_FollowsTheKeys()
	{
		OpenPopup(NavigationViewDisplayMode.Compact, view =>
		{
			for (int i = 0; i < 40; i++) view.AddItem($"Entry {i:00}");
		});
		Press(ConsoleKey.End);
		Assert.True(IsLit("Entry 39"));
		Press(ConsoleKey.Home);
		Assert.True(IsLit("Entry 00"));
	}

	[Theory]
	[InlineData(NavigationViewDisplayMode.Compact, null)]
	[InlineData(NavigationViewDisplayMode.Compact, "My app")]
	[InlineData(NavigationViewDisplayMode.Minimal, null)]
	[InlineData(NavigationViewDisplayMode.Minimal, "  My app")]
	public void TheSameButtonClosesThePopup_AlsoAfterScrolling(NavigationViewDisplayMode mode, string? header)
	{
		Show(view =>
		{
			view.PaneHeader = header;
			for (int i = 0; i < 40; i++) view.AddItem($"Entry {i:00}");
		}, mode);
		Point Burger()
		{
			var lines = Lines();
			int y = lines.FindIndex(line => line.Contains('≡'));
			return new Point(lines[y].IndexOf('≡'), y);
		}
		var before = Burger();
		Click(before);
		Assert.True(_view.IsPortalOpen);
		Assert.Equal(before, Burger());
		if (header != null) Assert.Contains("≡ " + header.TrimStart(), Lines()[before.Y].Replace("  ", " "));

		Press(ConsoleKey.End);
		Assert.True(IsLit("Entry 39"));
		Assert.Equal(before, Burger());

		Click(before);
		Assert.False(_view.IsPortalOpen);
		Assert.Empty(_changes);
		Click(before);
		Assert.True(_view.IsPortalOpen);
	}

	[Fact]
	public void ThePopupFollowsTheWindow()
	{
		OpenPopup(NavigationViewDisplayMode.Minimal);
		_window.Height = 12;
		Render();
		Assert.True(_view.IsPortalOpen);
		Assert.StartsWith("╚", Lines()[11]);
	}

	#endregion

	#region Invoking

	[Theory]
	[InlineData(NavigationViewDisplayMode.Expanded)]
	[InlineData(NavigationViewDisplayMode.Compact)]
	public void ADoubleClick_InvokesTheEntry(NavigationViewDisplayMode mode)
	{
		Show(mode: mode);
		var invoked = new List<string>();
		_view.ItemInvoked += (_, e) => invoked.Add(e.NewItem!.Text);
		var zeta = mode == NavigationViewDisplayMode.Compact
			? new Point(3, Lines().FindIndex(line => line[1..6].Contains('z')))
			: InPane("Zeta");

		Click(zeta);
		Assert.Empty(invoked); // one click only selects
		Click(zeta);
		Assert.Equal(["Zeta"], invoked);
		Assert.Equal(["Alpha>Zeta"], _changes);
	}

	[Fact]
	public void ADoubleClick_InvokesNothingElse()
	{
		Show();
		int invoked = 0;
		_view.ItemInvoked += (_, _) => invoked++;
		Click(InPane("Group"));
		Click(InPane("Group"));
		Assert.True(_group.IsExpanded); // closed and opened again, as two clicks do

		_view.Items[4].IsEnabled = false;
		Click(InPane("Zeta"));
		Click(InPane("Zeta"));

		_view.SelectedItemChanging += (_, e) => e.Cancel = true;
		Click(InPane("Beta"));
		Click(InPane("Beta"));
		Assert.Equal(0, invoked);
	}

	#endregion

	#region Looks

	[Fact]
	public void ARoleAndEveryTheme_ReachTheLitRow()
	{
		Show();
		_view.ColorRole = ColorRole.Danger;
		Render();
		Assert.True(IsLit("Alpha"));
		_view.ColorRole = ColorRole.Default;
		foreach (var theme in _system.ThemeRegistryService.GetAvailableThemeNames())
		{
			_system.ThemeStateService.SwitchTheme(theme);
			Render();
			Assert.True(IsLit("Alpha"), theme);
		}
	}

	[Fact]
	public void ADisabledEntry_LooksDisabled()
	{
		Show();
		Color Text(string text)
		{
			var at = InPane(text);
			return _system.ComposedSurface()[at.X, at.Y].Foreground;
		}
		_view.Items[4].IsEnabled = false;
		Render();
		Assert.NotEqual(Text("Beta"), Text("Zeta"));
	}

	[Fact]
	public void ADisabledView_TakesNoClick()
	{
		Show();
		_view.IsEnabled = false;
		Render();
		Click(InPane("Zeta"));
		Click(InPane("Group"));
		Assert.Empty(_changes);
		Assert.True(_group.IsExpanded);
		_view.IsEnabled = true;
		Render();
		Click(InPane("Zeta"));
		Assert.Equal(["Alpha>Zeta"], _changes);
	}

	[Fact]
	public void TheTitleIsRight_AfterTheHeaderWasHidden()
	{
		Show();
		_view.ShowContentHeader = false;
		_view.SelectedIndex = 4;
		_view.ShowContentHeader = true;
		Render();
		Assert.True(TitleShows("Zeta"));
	}

	[Fact]
	public void TheHighlightHasItsFullWidth_AlsoWithMarkupInTheName()
	{
		Show(view =>
		{
			view.AddItem("[red]Alpha[/]");
			view.AddItem("Beta");
		});
		int Width(string text)
		{
			int y = InPane(text).Y;
			var surface = _system.ComposedSurface();
			return Enumerable.Range(1, PaneWidth).Count(x => surface[x, y].Background.Equals(_view.SelectedItemBackground));
		}
		int markup = Width("Alpha");
		_view.SelectedIndex = 1;
		Render();
		Assert.Equal(Width("Beta"), markup);
	}

	#endregion
}
