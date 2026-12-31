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
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Themes;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>The command palette as someone uses it: keys and clicks through the real input, and the screen read back.</summary>
public class CommandPaletteTests
{
	private const int Width = 80, Height = 24;

	private readonly HeadlessConsoleDriver _driver = new(Width, Height);
	private readonly ConsoleWindowSystem _system;
	private readonly Window _window;
	private readonly PromptControl _behind = new() { Prompt = "Behind: " };
	private readonly List<string> _ran = new();

	public CommandPaletteTests()
	{
		_system = new ConsoleWindowSystem(_driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false,
			EnableAnimations = false
		});
		_window = new WindowBuilder(_system).WithSize(Width, Height).AtPosition(0, 0).AddControl(_behind).Build();
		_system.AddWindow(_window);
		_window.FocusManager.SetFocus(_behind, FocusReason.Programmatic);
		Render();
	}

	#region Helpers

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
		foreach (char c in text) Press(char.IsAsciiLetterOrDigit(c) ? (ConsoleKey)char.ToUpperInvariant(c) : ConsoleKey.NoName, c);
	}

	private void Click(int x, int y)
	{
		foreach (var flag in new[] { MouseFlags.Button1Pressed, MouseFlags.Button1Released })
		{
			_system.Input.InjectMouseEvent(new List<MouseFlags> { flag }, new Point(x, y));
			Render();
		}
	}

	private string[] Screen() => _driver.CaptureComposed()!.ToLines().ToArray();

	private int RowOf(string text) => Array.FindIndex(Screen(), row => row.Contains(text));

	private PaletteItem Item(string text, string? category = null) => new(text, () => _ran.Add(text)) { Category = category };

	private CommandPalette Palette(params string[] texts) => new() { Items = texts.Select(t => Item(t)).ToList() };

	private void Open(CommandPalette palette)
	{
		palette.Open(_system);
		Render();
	}

	private void WaitFor(Func<bool> done)
	{
		for (int i = 0; i < 300 && !done(); i++)
		{
			Thread.Sleep(10);
			Render();
		}
		Assert.True(done());
	}

	#endregion

	[Fact]
	public void TypingFindsAndEnterRuns_AfterItHasClosed()
	{
		bool wasOpen = true;
		CommandPalette palette = null!;
		palette = Ctl.CommandPalette().AddItem("Open file", () => _ran.Add("open")).AddItem("Save", () => { wasOpen = palette.IsOpen; _ran.Add("save"); }).Build();
		Open(palette);

		Type("sav");
		Assert.Equal("Save", palette.SelectedItem?.Text);
		Assert.Equal(-1, RowOf("Open file"));
		Press(ConsoleKey.Enter);

		Assert.Equal(new[] { "save" }, _ran);
		Assert.False(wasOpen);
		Assert.False(palette.IsOpen);
		Assert.Equal(string.Empty, _behind.Input);
	}

	[Fact]
	public void ArrowsMoveTheListWhileTheBoxKeepsTheTyping()
	{
		var palette = Palette("Alpha one", "Alpha two", "Beta");
		Open(palette);

		Type("al");
		Press(ConsoleKey.DownArrow);
		Assert.Equal("Alpha two", palette.SelectedItem?.Text);
		Press(ConsoleKey.DownArrow);
		Assert.Equal("Alpha one", palette.SelectedItem?.Text); // around the end
		Press(ConsoleKey.UpArrow);
		Assert.Equal("Alpha two", palette.SelectedItem?.Text);
		Type("p");
		Assert.Equal("alp", palette.SearchText);
	}

	[Fact]
	public void PagesAndEndsReachAllOfALongList()
	{
		var palette = Palette(Enumerable.Range(0, 100).Select(i => $"Item {i:00}").ToArray());
		Open(palette);

		Press(ConsoleKey.End, control: true);
		Assert.Equal("Item 99", palette.SelectedItem?.Text);
		Assert.NotEqual(-1, RowOf("Item 99"));
		Press(ConsoleKey.PageUp);
		Assert.True(string.CompareOrdinal(palette.SelectedItem?.Text, "Item 95") < 0);
		Press(ConsoleKey.Home, control: true);
		Assert.Equal("Item 00", palette.SelectedItem?.Text);
		Assert.NotEqual(-1, RowOf("Item 00"));
	}

	[Fact]
	public void EscapeAndAClickOutsideCloseItWithoutAChoice()
	{
		var closed = new List<PaletteItem?>();
		var palette = Palette("One", "Two");
		palette.Closed += (_, item) => closed.Add(item);

		Open(palette);
		Type("x");
		Press(ConsoleKey.Escape);
		Assert.False(palette.IsOpen);

		Open(palette);
		Assert.Equal(string.Empty, palette.SearchText); // starts afresh
		Thread.Sleep(SystemDefaults.PortalDismissDebounceMs + 50); // the click that opened it does not close it
		Click(1, Height - 2);
		Assert.False(palette.IsOpen);

		Assert.Equal(new PaletteItem?[] { null, null }, closed);
		Assert.Empty(_ran);
		Type("y");
		Assert.Equal("y", _behind.Input);
	}

	[Fact]
	public void AClickChoosesARow_AndOneOnTheBoxOrTheFooterKeepsTheTyping()
	{
		var palette = Palette("One", "Two", "Three");
		Open(palette);

		Click(20, RowOf("3 items"));
		Type("t");
		Assert.Equal("t", palette.SearchText);
		Click(20, RowOf("Three"));
		Assert.Equal(new[] { "Three" }, _ran);
	}

	[Fact]
	public void InAWindowItStaysWithinIt()
	{
		var small = new WindowBuilder(_system).WithSize(50, 14).AtPosition(20, 6).AddControl(new MarkupControl(new List<string> { "x" })).Build();
		_system.AddWindow(small);
		Render();
		var palette = Palette("One", "Two");
		palette.Open(small);
		Render();

		int row = RowOf("> ");
		Assert.InRange(row, 7, 18);
		Assert.InRange(Screen()[row].IndexOf("> ", StringComparison.Ordinal), 21, 68);
		Type("tw");
		Press(ConsoleKey.Enter);
		Assert.Equal(new[] { "Two" }, _ran);
	}

	[Fact]
	public void WhatWasChosenComesFirstNextTime()
	{
		var palette = Palette("One", "Two", "Three");
		Open(palette);
		Type("thr");
		Press(ConsoleKey.Enter);

		Open(palette);
		Assert.Equal("Three", palette.SelectedItem?.Text);
		Assert.Equal(new[] { "Three" }, palette.RecentItems);
	}

	[Theory]
	[InlineData(PaletteStart.RecentFirst, "Two")]
	[InlineData(PaletteStart.All, "One")]
	[InlineData(PaletteStart.RecentOnly, "Two")]
	[InlineData(PaletteStart.Nothing, null)]
	public void StartsWithWhatWasAskedFor_AndTypingFindsEverything(PaletteStart start, string? first)
	{
		var palette = Ctl.CommandPalette().AddItems(new[] { Item("One"), Item("Two"), Item("Three") })
			.StartWith(start).WithRecentItems(new[] { "Two" }).Build();
		Open(palette);

		Assert.Equal(first, palette.SelectedItem?.Text);
		Assert.Equal(start is PaletteStart.RecentFirst or PaletteStart.All, RowOf("Three") >= 0);
		Type("three");
		Assert.Equal("Three", palette.SelectedItem?.Text);
	}

	[Fact]
	public void ADisabledItemSaysWhyAndDoesNotRun()
	{
		var palette = new CommandPalette
		{
			Items = new[] { new PaletteItem("Merge", () => _ran.Add("merge")) { IsEnabled = false, DisabledReason = "Commit first" } }
		};
		Open(palette);
		Press(ConsoleKey.Enter);

		Assert.True(palette.IsOpen);
		Assert.Empty(_ran);
		Assert.NotEqual(-1, RowOf("Commit first"));
	}

	[Fact]
	public void APrefixAsksItsSource_OnceEachOpening()
	{
		int asked = 0;
		var palette = Ctl.CommandPalette().AddItems(new[] { Item("Readme command") })
			.AddSource("/", "files", () => { asked++; return new[] { Item("readme.md"), Item("other.cs") }; }).Build();
		Open(palette);
		Assert.Equal(0, asked);

		Type("/read");
		Assert.Equal("readme.md", palette.SelectedItem?.Text);
		Assert.NotEqual(-1, RowOf("1 of 2 files"));
		Assert.Equal(1, asked);

		Press(ConsoleKey.Escape);
		Open(palette);
		Type("/");
		Assert.Equal(2, asked);
	}

	[Fact]
	public void ASlowSourceShowsThatItLoads_ThenItsItems()
	{
		var items = new TaskCompletionSource<IReadOnlyList<PaletteItem>>();
		var palette = Ctl.CommandPalette().AddSource("/", "files", _ => items.Task).Build();
		Open(palette);
		Type("/");
		Assert.NotEqual(-1, RowOf("Loading"));

		items.SetResult(new[] { Item("late.txt") });
		WaitFor(() => RowOf("late.txt") >= 0);
		Assert.Equal(-1, RowOf("Loading"));
	}

	[Fact]
	public void ClosingCancelsALoad_AndItsLateItemsDoNotAppearInTheNextOpening()
	{
		var tokens = new List<CancellationToken>();
		var loads = new List<TaskCompletionSource<IReadOnlyList<PaletteItem>>>();
		var palette = Ctl.CommandPalette().AddSource("/", "files", token =>
		{
			tokens.Add(token);
			loads.Add(new TaskCompletionSource<IReadOnlyList<PaletteItem>>());
			return loads[^1].Task;
		}).Build();
		Open(palette);
		Type("/");
		Press(ConsoleKey.Escape);
		Assert.True(tokens[0].IsCancellationRequested);

		Open(palette);
		Type("/");
		loads[0].SetResult(new[] { Item("stale") });
		loads[1].SetResult(new[] { Item("fresh") });
		WaitFor(() => RowOf("fresh") >= 0);
		Assert.Equal(-1, RowOf("stale"));
	}

	[Fact]
	public void AFailedSourceSaysSo_AndTheOthersStillWork()
	{
		var palette = Ctl.CommandPalette().AddItems(new[] { Item("One") })
			.AddSource("/", "files", () => throw new InvalidOperationException("No such folder"))
			.AddSource("#", "tags", () => new[] { Item("tag") }).Build();
		Open(palette);

		Type("/");
		Assert.NotEqual(-1, RowOf("No such folder"));
		Press(ConsoleKey.Backspace);
		Assert.Equal(-1, RowOf("No such folder"));
		Assert.Equal("One", palette.SelectedItem?.Text);
		Type("#");
		Assert.Equal("tag", palette.SelectedItem?.Text);
		Press(ConsoleKey.Backspace);
		Type("/");
		Assert.NotEqual(-1, RowOf("No such folder"));
	}

	[Fact]
	public void SelectionChangedTellsEachItemOnce()
	{
		var seen = new List<string?>();
		var palette = Palette("One", "Two");
		palette.SelectionChanged += (_, item) => seen.Add(item?.Text);
		Open(palette);
		Press(ConsoleKey.DownArrow);
		Type("tw");
		Type("zz");

		Assert.Equal("One", seen[0]);
		Assert.Contains("Two", seen);
		Assert.Null(seen[^1]);
		Assert.All(seen.Zip(seen.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
	}

	[Fact]
	public async Task PickAsyncGivesTheChoice_OrNull()
	{
		var palette = Palette("One", "Two");
		var picked = palette.PickAsync(_system);
		Render();
		Type("two");
		Press(ConsoleKey.Enter);
		Assert.Equal("Two", (await picked.WaitAsync(TimeSpan.FromSeconds(5)))?.Text);

		picked = palette.PickAsync(_system);
		Render();
		Press(ConsoleKey.Escape);
		Assert.Null(await picked.WaitAsync(TimeSpan.FromSeconds(5)));
	}

	[Fact]
	public void AnItemThatFailsLaterIsLogged()
	{
		var palette = new CommandPalette { Items = new[] { new PaletteItem("Bad", async () => { await Task.Yield(); throw new InvalidOperationException("Broken item"); }) } };
		Open(palette);
		Press(ConsoleKey.Enter);
		WaitFor(() => _system.LogService.GetRecentLogs(50).Any(l => l.Message.Contains("Broken item")));
	}

	[Fact]
	public void AGlobalShortcutOpensAndClosesIt()
	{
		var palette = Palette("One");
		_system.RegisterGlobalShortcut(ConsoleModifiers.Control, ConsoleKey.P, () => palette.Toggle(_system));
		Press(ConsoleKey.P, '\u0010', control: true);
		Assert.True(palette.IsOpen);
		Press(ConsoleKey.P, '\u0010', control: true);
		Assert.False(palette.IsOpen);
	}

	[Fact]
	public void PropertiesShowWhileItIsOpen()
	{
		var palette = Palette("One", "Two");
		Open(palette);

		palette.Placeholder = "Find something";
		Render();
		Assert.NotEqual(-1, RowOf("Find something"));
		palette.Items = new[] { Item("New one") };
		Render();
		Assert.NotEqual(-1, RowOf("New one"));
		Assert.NotEqual(-1, RowOf("Esc close"));
		palette.ShowFooter = false;
		Render();
		Assert.Equal(-1, RowOf("Esc close"));
		palette.ItemFormatter = (item, _) => $"<{item.Text}>";
		Render();
		Assert.NotEqual(-1, RowOf("<New one>"));
		palette.MaxSize = new System.Drawing.Size(40, 10);
		Render();
		Assert.Equal(40, palette.PortalBounds.Width);
	}

	[Fact]
	public void ItFollowsTheThemeAndTheRoleWhileOpen()
	{
		var palette = Palette("One");
		Open(palette);
		var before = BackgroundAt("> ");
		_system.ThemeStateService.SwitchTheme("Daylight");
		WaitFor(() => BackgroundAt("> ") != before);

		var selected = BackgroundAt("One");
		palette.ColorRole = ColorRole.Danger;
		Render();
		Assert.NotEqual(selected, BackgroundAt("One"));
	}

	/// <summary>The colors of the first letter of a text on the screen, as they are sent to the terminal.</summary>
	private (Color Foreground, Color Background) CellAt(string text)
	{
		int row = RowOf(text);
		string escape = _driver.CaptureComposed()!.GetFront(Screen()[row].IndexOf(text, StringComparison.Ordinal), row).AnsiEscape;
		return (Part("38"), Part("48"));

		Color Part(string which)
		{
			var rgb = System.Text.RegularExpressions.Regex.Match(escape, which + @";2;(\d+);(\d+);(\d+)").Groups;
			return new Color(byte.Parse(rgb[1].Value), byte.Parse(rgb[2].Value), byte.Parse(rgb[3].Value));
		}
	}

	private Color BackgroundAt(string text) => CellAt(text).Background;

	[Fact]
	public void AColorThatIsSetWins_AlsoOverARoleAndAnotherTheme_AndNullGivesItBack()
	{
		var palette = Palette("One", "Other");
		Open(palette);
		Type("o");
		var derived = (Surface: BackgroundAt("> "), Row: BackgroundAt("One"), Match: CellAt("Other").Foreground);

		palette.BackgroundColor = new Color(1, 2, 3);
		palette.HighlightBackgroundColor = new Color(90, 0, 90);
		palette.MatchColor = new Color(250, 200, 10);
		palette.BorderColor = new Color(9, 8, 7);
		palette.DimColor = new Color(70, 80, 90);
		palette.ColorRole = ColorRole.Danger;
		Render();
		void AssertMine()
		{
			Assert.Equal(new Color(1, 2, 3), BackgroundAt("> "));
			Assert.Equal(new Color(90, 0, 90), BackgroundAt("One"));
			Assert.Equal(new Color(250, 200, 10), CellAt("Other").Foreground);
			Assert.Equal(new Color(9, 8, 7), CellAt("╭").Foreground);
			Assert.Equal(new Color(70, 80, 90), CellAt("2 items").Foreground);
		}
		AssertMine();

		var theme = _system.Theme.Name;
		_system.ThemeStateService.SwitchTheme("Daylight");
		Render();
		AssertMine();

		_system.ThemeStateService.SwitchTheme(theme);
		palette.ColorRole = ColorRole.Default;
		palette.BackgroundColor = palette.HighlightBackgroundColor = palette.MatchColor = palette.BorderColor = palette.DimColor = null;
		Render();
		Assert.Equal(derived, (BackgroundAt("> "), BackgroundAt("One"), CellAt("Other").Foreground));
	}

	[Theory]
	[InlineData(255, 255, 255)]
	[InlineData(0, 0, 0)]
	[InlineData(200, 180, 40)]
	public void WhatIsNotSetIsReadableOnWhatIs(byte r, byte g, byte b)
	{
		var color = new Color(r, g, b);
		Open(Ctl.CommandPalette().AddItems(new[] { Item("One"), Item("Two") }).WithBackgroundColor(color).WithHighlightColors(color).Build());

		Assert.Equal(color, BackgroundAt("Two"));
		Assert.True(PaletteColors.ContrastRatio(CellAt("Two").Foreground, color) >= PaletteColors.TextContrast);
		Assert.True(PaletteColors.ContrastRatio(CellAt("One").Foreground, color) >= PaletteColors.TextContrast);
	}

	[Fact]
	public void LongAndWideTextsStayInTheirRow()
	{
		var palette = new CommandPalette
		{
			Items = new[]
			{
				new PaletteItem("日本語のとても長いコマンド" + new string('長', 60)) { Icon = "📦", Category = "とても長いカテゴリの名前", Shortcut = "Ctrl+J" },
				new PaletteItem("Has [brackets] and [red]no markup[/]") { Shortcut = "F1" }
			}
		};
		Open(palette);

		int row = RowOf("Ctrl+J");
		Assert.NotEqual(-1, row);
		Assert.Contains("…", Screen()[row]);
		Assert.NotEqual(-1, RowOf("Has [brackets] and [red]no markup[/]"));
		Type("[br");
		Assert.Equal("Has [brackets] and [red]no markup[/]", palette.SelectedItem?.Text);
	}

	[Theory]
	[InlineData("εναρξη", "Έναρξη ξενάγησης")]
	[InlineData("CAFE", "Open café")]
	[InlineData("gco", "Git check out")]
	[InlineData("git push", "Git push")]
	public void FindsWithoutAccentsCaseOrAllTheLetters(string typed, string expected)
	{
		var palette = Palette("Magic color", "Git push", "Git check out", "Open café", "Έναρξη ξενάγησης");
		Open(palette);
		palette.SearchText = typed;
		Assert.Equal(expected, palette.SelectedItem?.Text);
	}

	[Theory]
	[InlineData(20, 8)]
	[InlineData(8, 4)]
	[InlineData(3, 2)]
	public void ATinyScreenDoesNotBreakIt(int width, int height)
	{
		var palette = Palette("One", "Two", "Three");
		Open(palette);
		_driver.SimulateScreenResize(width, height);
		Render();
		Type("t");
		Press(ConsoleKey.DownArrow);
		Assert.True(palette.IsOpen);
		_driver.SimulateScreenResize(Width, Height);
		Render();
		Assert.NotEqual(-1, RowOf("Three"));
	}

	[Fact]
	public void ItsCloseButtonClosesIt_AndCanBeHidden()
	{
		var palette = Palette("One");
		Open(palette);
		int row = RowOf(" × ");
		Click(Screen()[row].IndexOf('×'), row);
		Assert.False(palette.IsOpen);
		Assert.Empty(_ran);

		Open(Ctl.CommandPalette().WithCloseButton(false).Build());
		Assert.Equal(-1, RowOf("×"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AClickOutsideClosesItOnlyWhenAskedTo(bool closes)
	{
		var palette = Ctl.CommandPalette().AddItems(new[] { Item("One") }).WithDismissOnOutsideClick(closes).Build();
		Open(palette);
		Thread.Sleep(SystemDefaults.PortalDismissDebounceMs + 50);
		Click(1, Height - 2);
		Assert.Equal(!closes, palette.IsOpen);

		if (closes) return;
		Type("on");
		Assert.Equal("on", palette.SearchText); // it keeps the typing
	}

	[Theory]
	[InlineData(null, "╭")]
	[InlineData(BorderStyle.Single, "┌")]
	[InlineData(BorderStyle.DoubleLine, "╔")]
	public void TheBorderIsRoundedUnlessAnotherIsSet(BorderStyle? style, string corner)
	{
		var builder = Ctl.CommandPalette().AddItems(new[] { Item("One") });
		if (style is { } set) builder.WithBorderStyle(set);
		Open(builder.Build());
		Assert.Contains(corner, Screen()[RowOf("> ") - 1]);
	}

	[Fact]
	public void WithoutABorderEverythingStillFits_AlsoWhenItIsTakenAwayWhileOpen()
	{
		var palette = Palette(Enumerable.Range(1, 6).Select(i => $"Item {i}").ToArray());
		Open(palette);
		int height = palette.PortalBounds.Height;
		palette.BorderStyle = null;
		Render();

		Assert.Equal(height - 2, palette.PortalBounds.Height);
		Assert.Equal(-1, RowOf("×"));
		Assert.NotEqual(-1, RowOf("Item 6"));
		Assert.NotEqual(-1, RowOf("Esc close"));
		Click(20, RowOf("Item 3"));
		Assert.Equal(new[] { "Item 3" }, _ran);
	}
}
