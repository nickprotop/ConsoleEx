// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------


using System.Drawing;
using System.Reflection;
using Size = System.Drawing.Size;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Surfaces;
using SharpConsoleUI.Themes;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>When a tooltip shows, where, in which colors, and that it is never in the way.</summary>
public class TooltipTests
{
	private const int Width = 70, Height = 20;
	private static readonly Color Ink = new(1, 2, 3), Paper = new(200, 201, 202), Bar = new(90, 10, 10);

	/// <summary>A clock that moves when told, with its timers.</summary>
	private sealed class Clock : TimeProvider
	{
		private sealed class Timer(Clock clock, TimerCallback callback, object? state) : ITimer
		{
			public long? Due;
			public bool Change(TimeSpan dueTime, TimeSpan period) { Due = dueTime == Timeout.InfiniteTimeSpan ? null : clock._now + dueTime.Ticks; return true; }
			public void Fire() { Due = null; callback(state); }
			public void Dispose() => Due = null;
			public ValueTask DisposeAsync() { Dispose(); return default; }
		}

		private readonly List<Timer> _timers = [];
		private long _now;
		public override long TimestampFrequency => TimeSpan.TicksPerSecond;
		public override long GetTimestamp() => _now;
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			var timer = new Timer(this, callback, state);
			timer.Change(dueTime, period);
			_timers.Add(timer);
			return timer;
		}
		public void Advance(int milliseconds)
		{
			_now += TimeSpan.FromMilliseconds(milliseconds).Ticks;
			foreach (var timer in _timers.Where(timer => timer.Due <= _now).ToList()) timer.Fire();
		}
	}

	private readonly Clock _clock = new();
	private ConsoleWindowSystem _system = null!;
	private Window _window = null!;

	private void Show(IWindowControl[] controls, string theme = "ModernGray", TooltipOptions? options = null, Rectangle? at = null, bool panels = false)
	{
		_system = new ConsoleWindowSystem(new HeadlessConsoleDriver(Width, Height), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false), ShowTopPanel = panels, ShowBottomPanel = panels,
			Time = new TimeOptions { Tooltips = _clock }, Tooltips = options
		});
		if (theme != "ModernGray") Assert.True(_system.ThemeStateService.SwitchTheme(theme));
		var place = at ?? new Rectangle(0, 0, Width, Height);
		var builder = new WindowBuilder(_system).WithSize(place.Width, place.Height).AtPosition(place.X, place.Y);
		foreach (var control in controls) builder = builder.AddControl(control);
		_window = builder.Build();
		_system.AddWindow(_window);
		Render();
	}

	private void Render()
	{
		_system.DrainPendingUIActionsForTest();
		_system.Render.UpdateDisplay();
		_system.DrainPendingUIActionsForTest();
		_system.Render.UpdateDisplay();
	}

	private void Mouse(Point at, params MouseFlags[] flags)
	{
		_system.Input.InjectMouseEvent(flags.Length > 0 ? [.. flags] : [MouseFlags.ReportMousePosition], at);
		Render();
	}

	private void Wait(int milliseconds) { _clock.Advance(milliseconds); Render(); }

	private void RestOn(string text) { Mouse(Find(text)); Wait(ControlDefaults.TooltipDelayMs); }

	private void Key(ConsoleKey key)
	{
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('a', key, false, false, false));
		_system.Input.ProcessInput();
		Render();
	}

	private string[] Screen() => _system.ComposedSurface().ToText().Split('\n');

	private Point Find(string text)
	{
		var rows = Screen();
		int y = Array.FindIndex(rows, row => row.Contains(text));
		Assert.True(y >= 0, $"'{text}' is not on the screen\n{string.Join('\n', rows)}");
		return new Point(rows[y].IndexOf(text, StringComparison.Ordinal), y);
	}

	private bool Sees(string text) => Screen().Any(row => row.Contains(text));
	private bool IsShown => _system.Tooltips.Shown != null;
	private static ButtonControl Button(string text, string? tooltip) => Build.Button(text).WithTooltip(tooltip).Build();

	[Fact]
	public void ItShowsAfterTheMouseRested_BelowTheControl_AndGoesWithTheMouse()
	{
		Show([Build.Label("\n\n"), Button("Save", "Writes the file"), Build.Label(""), Button("Plain", null)]);
		var button = Find("Save");
		Mouse(button);
		Wait(ControlDefaults.TooltipDelayMs - 100);
		Assert.False(IsShown);
		Mouse(button with { X = button.X + 1 }); // not at rest yet: it waits from here
		Wait(ControlDefaults.TooltipDelayMs - 100);
		Assert.False(IsShown);
		Wait(100);
		Assert.Equal(button.Y + 1, Find("▌ Writes the file").Y);

		Render();
		Mouse(button); // still on it
		Assert.True(Sees("Writes the file"));

		Mouse(Find("Plain") with { X = 60 });
		Assert.False(IsShown);
		Assert.False(Sees("Writes the file"));
		Assert.True(Sees("Plain"));
		Assert.Empty(_system.DesktopPortalService.Portals);
	}

	[Fact]
	public void TheNextOneOfAToolbar_ComesSooner_AndIsItsOwn()
	{
		Show([Build.Toolbar().AddButton(Button("Save", "Writes")).AddButton(Button("Open", "Reads")).Build()]);
		RestOn("Save");
		Assert.True(Sees("Writes"));
		Mouse(Find("Open"));
		Assert.False(IsShown);
		Wait(ControlDefaults.TooltipNextDelayMs);
		Assert.True(Sees("Reads"));
		Assert.False(Sees("Writes"));
	}

	[Fact]
	public void AClickGoesThroughIt_AndItStaysAway()
	{
		int clicks = 0;
		var under = Button("Under", null);
		under.Click += (_, _) => clicks++;
		Show([Button("Save", "Writes the file to disk"), under]);
		var at = Find("Under");
		RestOn("Save");
		Assert.False(Sees("Under"));
		Mouse(at, MouseFlags.Button1Pressed);
		Assert.False(IsShown);
		Mouse(at, MouseFlags.Button1Released);
		Assert.Equal(1, clicks);

		// Pressed on the control itself: quiet until the mouse has been elsewhere.
		var save = Find("Save");
		Mouse(save, MouseFlags.Button1Pressed);
		Mouse(save, MouseFlags.Button1Released);
		Mouse(save with { X = save.X + 1 });
		Wait(2000);
		Assert.False(IsShown);
		Mouse(new Point(60, 15));
		RestOn("Save");
		Assert.True(IsShown);
	}

	[Fact]
	public void TheMouseSeesWhatIsUnderIt()
	{
		Show([Button("Save", "Writes the file to disk"), Button("Under", null)]);
		var at = Find("Under");
		RestOn("Save");
		Assert.Null(_system.DesktopPortalService.HitTest(at));
		Mouse(at);
		Assert.False(IsShown);
		Assert.True(Sees("Under"));
	}

	[Fact]
	public void TypingTakesItAway_AndStillReachesTheField()
	{
		var field = Build.Prompt("Name:").WithTooltip("As on the card").Build();
		Show([field]);
		_window.FocusManager.SetFocus(field, FocusReason.Programmatic);
		RestOn("Name:");
		Assert.True(IsShown);
		Key(ConsoleKey.A);
		Assert.False(IsShown);
		Assert.Equal("a", field.Input);
		Mouse(Find("Name:") with { X = 4 });
		Wait(2000);
		Assert.False(IsShown);
	}

	[Fact]
	public void ADisabledControlShowsIt()
	{
		var button = Button("Save", "Nothing to save");
		button.IsEnabled = false;
		Show([button]);
		RestOn("Save");
		Assert.True(Sees("Nothing to save"));
	}

	[Fact]
	public void TheInnermostTextWins_AndAContainerAnswersForTheRest()
	{
		var panel = Build.ScrollablePanel().WithTooltip("The whole panel").Build();
		panel.AddControl(Button("Inner", "The button"));
		panel.AddControl(Build.Label("Words"));
		Show([panel]);
		RestOn("Inner");
		Assert.True(Sees("The button"));
		Mouse(new Point(60, 15));
		RestOn("Words");
		Assert.True(Sees("The whole panel"));
	}

	public static TheoryData<string> Hosts() => new(Holders.Keys);

	private static readonly Dictionary<string, Func<ButtonControl, IWindowControl>> Holders = new()
	{
		["toolbar"] = b => Build.Toolbar().AddButton("First", (object? _, ButtonControl _) => { }).AddButton(b).Build(),
		["panel"] = b => { var p = Build.ScrollablePanel().Build(); p.AddControl(b); return p; },
		["collapsible"] = b => { var p = new CollapsiblePanel { Title = "Title" }; p.AddControl(b); return p; },
		["tabs"] = b => Build.TabControl().AddTab("One", b).Build(),
		["grid"] = b => Build.Grid().Columns(GridLength.Star(1), GridLength.Star(1)).Rows(GridLength.Star(1)).Place(Build.Label("x"), 0, 0).Place(b, 0, 1)
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build(),
		["columns"] = b => Build.HorizontalGrid().Column(c => c.Width(20).Add(Build.Label("x"))).Column(c => c.Add(b)).Build(),
		["toolbar in panel"] = b => { var p = Build.ScrollablePanel().Build(); p.AddControl(Build.Label("x")); p.AddControl(Build.Toolbar().AddButton(b).Build()); return p; },
	};

	[Theory]
	[MemberData(nameof(Hosts))]
	public void InsideAnyContainer_ItIsBelowTheButton(string host)
	{
		Show([Holders[host](Button("Inner", "Of the button"))]);
		var at = Find("Inner");
		RestOn("Inner");
		Assert.Equal(at.Y + 1, Find("Of the button").Y);
		Render();
		Render();
		Assert.True(IsShown);
		var bounds = _system.Tooltips.Shown!.Bounds;
		Assert.InRange(at.X - bounds.X, 0, 2);
	}

	[Fact]
	public void ItGoesWhenItsControlDoes()
	{
		var button = Button("Save", "Writes the file");
		foreach (var end in new Action[]
		{
			() => button.Visible = false, () => _window.RemoveContent(button), () => _system.CloseWindow(_window),
			() => _window.Left += 12, () => button.Tooltip = null,
			() => _system.Options = _system.Options with { Tooltips = new TooltipOptions(Enabled: false) },
			() => { var other = new WindowBuilder(_system).WithSize(20, 6).AtPosition(40, 10).Build(); _system.AddWindow(other); _system.SetActiveWindow(other); },
		})
		{
			button = Button("Save", "Writes the file");
			Show([button], at: new Rectangle(0, 0, 50, 16));
			RestOn("Save");
			Assert.True(IsShown);
			end();
			Render();
			Render();
			Assert.False(IsShown);
			Assert.False(Sees("Writes"));
		}
	}

	[Fact]
	public void AnotherTextOrColor_ShowsAtOnce()
	{
		var button = Button("Save", "Writes");
		Show([button]);
		RestOn("Save");
		button.Tooltip = "Something much longer";
		Render();
		Assert.True(Sees("Something much longer"));
		button.TooltipForegroundColor = Ink;
		Render();
		var at = Find("Something");
		Assert.Equal(Ink, _system.ComposedSurface()[at.X, at.Y].Foreground);
	}

	[Fact]
	public void ScrollingTakesItAway()
	{
		var panel = Build.ScrollablePanel().WithVerticalAlignment(VerticalAlignment.Fill).Build();
		for (int i = 0; i < 40; i++) panel.AddControl(Button($"Item {i:00}", $"About {i:00}"));
		Show([panel]);
		RestOn("Item 05");
		Assert.True(Sees("About 05"));
		Mouse(Find("Item 05"), MouseFlags.WheeledDown);
		Assert.False(IsShown);
		RestOn("Item 08");
		Assert.True(Sees("About 08"));
		panel.ScrollVerticalBy(3);
		Render();
		Render();
		Assert.False(IsShown);
	}

	[Fact]
	public void UnderAnOpenListOrBehindADialog_NothingShows()
	{
		Show([Button("Save", "Writes the file")]);
		var at = Find("Save");
		var dialog = new WindowBuilder(_system).WithSize(30, 6).AtPosition(30, 10).AsModal().Build();
		_system.AddWindow(dialog);
		_system.SetActiveWindow(dialog);
		Mouse(at);
		Wait(2000);
		Assert.False(IsShown);
		_system.CloseWindow(dialog);
		Render();

		var open = _system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(Build.Label("menu"), new Rectangle(40, 10, 10, 1), CapturesInput: true));
		Mouse(at with { X = at.X + 1 });
		Wait(2000);
		Assert.False(IsShown);
		_system.DesktopPortalService.RemovePortal(open);
	}

	[Fact]
	public void SomethingTall_HasItAtTheMouse()
	{
		Show([new ListControl(Enumerable.Range(1, 12).Select(i => $"Row {i:00}")) { Tooltip = "Twelve rows" }]);
		RestOn("Row 04");
		Assert.Equal(Find("Row 04").Y + 1, Find("Twelve rows").Y);

		// It covers a row the user may want to see: the mouse on it moves it on.
		var on = Find("Twelve rows");
		Mouse(on);
		Assert.False(IsShown);
		Wait(ControlDefaults.TooltipDelayMs);
		Assert.Equal(on.Y + 1, Find("Twelve rows").Y);
	}

	[Fact]
	public void ItStaysBetweenThePanelsOfTheDesktop()
	{
		Show([Build.Button("Send").WithTooltip("To everybody").StickyBottom().Build()], at: new Rectangle(0, 0, Width, Height - 2), panels: true);
		RestOn("Send");
		Assert.Equal(Find("Send").Y + 1, Find("To everybody").Y);
		Show([Build.Button("Send").WithTooltip("One two three four five six seven eight nine").StickyBottom().Build()], at: new Rectangle(0, 0, Width, Height - 2), panels: true,
			options: new TooltipOptions(MaxWidth: 14));
		RestOn("Send");
		Assert.True(_system.Tooltips.Shown!.Bounds.Bottom <= Find("Send").Y);
		Assert.True(Sees("nine"));
	}

	[Fact]
	public void TheOptionsOfTheApplication()
	{
		Show([Button("Save", "One two three four five six")], options: new TooltipOptions(Delay: 50, MaxWidth: 12, ShowAccentBar: false));
		Mouse(Find("Save"));
		Wait(50);
		Assert.True(_system.Tooltips.Shown!.Bounds is { Width: <= 12, Height: > 1 });
		Assert.False(Sees("▌"));
		Show([Build.Button("Save").WithTooltip("One").WithTooltipAccentBar().Build()], options: new TooltipOptions(ShowAccentBar: false));
		RestOn("Save");
		Assert.True(Sees("▌ One"));
		Show([Button("Save", "One")], options: new TooltipOptions(Enabled: false));
		RestOn("Save");
		Assert.False(IsShown);
	}

	public static TheoryData<string> Themes()
	{
		var data = new TheoryData<string>();
		foreach (string name in new ThemeRegistryStateService().GetAvailableThemeNames()) data.Add(name);
		return data;
	}

	[Theory]
	[MemberData(nameof(Themes))]
	public void InEveryTheme_ItCanBeReadAndStandsOut(string theme)
	{
		var button = Button("Save", "Writes");
		Show([button], theme);
		Color window = ColorResolver.SurfaceBehind(button);
		foreach (bool bar in new[] { true, false })
			foreach (var role in Enum.GetValues<ColorRole>())
			{
				button.TooltipColorRole = role;
				var (text, back, accent) = TooltipContent.Colors(button, bar);
				Assert.True(PaletteColors.ContrastRatio(text, back) >= PaletteColors.TextContrast - 0.05, $"{role} {bar}: {text} on {back}");
				if (bar || role == ColorRole.Default) Assert.True(PaletteColors.ContrastRatio(back, window) >= ControlDefaults.HoverContrast, $"{role} {bar}: {back} on {window}");
				if (bar) Assert.True(PaletteColors.ContrastRatio(accent, back) >= ControlDefaults.HoverContrast, $"{role}: bar {accent} on {back}");
			}
	}

	[Fact]
	public void TheColorOfTheControlWins_ThenTheRole_ThenTheTheme()
	{
		var button = Button("Save", "Writes");
		Show([button]);
		_system.ThemeStateService.SetTheme(Theme.From(new ModernGrayTheme()).With(t => { t.TooltipBackgroundColor = Paper; t.TooltipForegroundColor = Ink; t.TooltipAccentColor = Bar; }).Build());
		Assert.Equal((Ink, Paper, Bar), TooltipContent.Colors(button, bar: true));

		button.TooltipColorRole = ColorRole.Danger;
		var (_, quiet, red) = TooltipContent.Colors(button, bar: true);
		Assert.Equal(Paper, quiet);
		Assert.NotEqual(Bar, red);
		Assert.Equal(ColorResolver.ColorRoleBackground(ColorRole.Danger, button.Container, false), TooltipContent.Colors(button, bar: false).Background);

		button.TooltipBackgroundColor = Color.Navy;
		button.TooltipForegroundColor = Color.White;
		button.TooltipAccentColor = Color.Lime;
		Assert.Equal((Color.White, Color.Navy, Color.Lime), TooltipContent.Colors(button, bar: true));
		Assert.Equal(Color.Navy, TooltipContent.Colors(button, bar: false).Background);
	}

	[Fact]
	public void MarkupKeepsItsColors()
	{
		Show([Button("Save", "Press [#ff0000]F5[/] now")]);
		RestOn("Save");
		var at = Find("F5");
		Assert.Equal(new Color(255, 0, 0), _system.ComposedSurface()[at.X, at.Y].Foreground);
	}

	private void Ask(BaseControl control, Func<object?, string?> text) => control.TooltipRequested += (sender, e) =>
	{
		Assert.Same(control, sender);
		_asked.Add(e.Part);
		e.Text = text(e.Part) ?? e.Text;
	};

	private readonly List<object?> _asked = [];

	private Point Shown => _system.Tooltips.Shown!.Bounds.Location;

	[Fact]
	public void EachRowOfAList_HasItsOwn_AfterItsText()
	{
		var list = new ListControl(Enumerable.Range(1, 12).Select(i => $"Row {i:00}")) { VerticalAlignment = VerticalAlignment.Fill };
		Ask(list, part => part is ListItem item ? $"About {item.Text}" : null);
		Show([list], at: new Rectangle(0, 0, 30, 9));
		Mouse(Find("Row 03"));
		Assert.Empty(_asked);
		Wait(ControlDefaults.TooltipDelayMs);
		var row = Find("Row 03");
		Assert.Equal(new Point(row.X + 7, row.Y), Shown);
		Assert.True(Sees("About Row 03"));
		Assert.True(Sees("Row 04"));

		Mouse(row with { X = row.X + 3 }); // the same row: not asked again
		Assert.True(IsShown);
		Assert.Single(_asked);

		Mouse(Find("Row 04"));
		Assert.False(IsShown);
		Wait(ControlDefaults.TooltipNextDelayMs);
		Assert.True(Sees("About Row 04"));

		Mouse(Find("Row 04"), MouseFlags.WheeledDown);
		RestOn("Row 06");
		Assert.Equal(Find("Row 06").Y, Shown.Y);
		Assert.Equal("Row 06", ((ListItem)_asked[^1]!).Text);
	}

	[Fact]
	public void WithoutRoomBesideARow_ItIsBelow()
	{
		var list = new ListControl(["One", "Two", "Three"]);
		Ask(list, _ => new string('x', 30));
		Show([list], at: new Rectangle(Width - 20, 0, 20, 9));
		RestOn("One");
		Assert.Equal(Find("One").Y + 1, Shown.Y);
	}

	[Fact]
	public void TheRowsOfATree()
	{
		var tree = new TreeControl { VerticalAlignment = VerticalAlignment.Fill };
		var root = tree.AddRootNode("Root");
		root.AddChild("Leaf");
		root.IsExpanded = true;
		Ask(tree, part => (part as TreeNode)?.Text + "!");
		Show([tree]);
		RestOn("Leaf");
		Assert.True(Sees("▌ Leaf!"));
		var leaf = Find("Leaf");
		Assert.Equal(new Point(leaf.X + 5, leaf.Y), Shown);
	}

	[Fact]
	public void TheCellsOfATable_AreBelowTheCell()
	{
		var table = Build.Table().AddColumn("Name", width: 12).AddColumn("Place", width: 20).Build();
		table.AddRow("Anna", "Chania");
		table.AddRow("Nikos", "Patra");
		Ask(table, part => part is TableHitTestResult hit ? $"{hit.Zone} {hit.DataRowIndex} {hit.ColumnIndex}" : null);
		Show([table]);
		RestOn("Chania");
		Assert.True(Sees("Cell 0 1"));
		Assert.Equal(Find("Chania").Y + 1, Shown.Y);
		Assert.InRange(Find("Chania").X - Shown.X, 0, 2);
		Mouse(Find("Chania") with { X = Find("Chania").X + 3 }); // elsewhere in the same cell
		Assert.Single(_asked);
		Assert.True(IsShown);
		RestOn("Nikos");
		Assert.True(Sees("Cell 1 0"));
		Mouse(new Point(60, 15));
		RestOn("Place");
		Assert.True(Sees("Header -1 1"));
	}

	[Fact]
	public void ATab_ShowsItsTooltip_AndThePageDoesNot()
	{
		var tabs = Build.TabControl().AddTab("First", Build.Label("The page")).AddTab("Second", Build.Label("b")).Build();
		tabs.TabPages[1].Tooltip = "The second one";
		Show([tabs]);
		RestOn("Second");
		Assert.Equal(new Point(Find("Second").X - 1, Find("Second").Y + 1), Shown);
		tabs.TabPages[1].Tooltip = "Another text";
		Render();
		Assert.True(Sees("Another text"));
		Mouse(Find("First"));
		Wait(2000);
		Assert.False(IsShown);

		tabs.Tooltip = "All the tabs";
		Mouse(new Point(60, 15));
		RestOn("First");
		Assert.True(Sees("All the tabs"));
	}

	[Fact]
	public void TheItemsOfAStatusBar()
	{
		var bar = Build.StatusBar().AddLeft("F1", "Help", () => { }).AddLeftText("ready").Build();
		Ask(bar, part => (part as StatusBarItem)?.Label + "?");
		Show([bar]);
		RestOn("ready");
		Assert.True(Sees("ready?"));
		RestOn("Help");
		Assert.True(Sees("Help?"));
	}

	[Fact]
	public void TheEntriesOfASidebar_AreBesideThePane()
	{
		var nav = Build.NavigationView().AddItem("Home").AddItem("Files").WithPaneDisplayMode(NavigationViewDisplayMode.Expanded)
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build();
		nav.NavPaneWidth = 20;
		Ask(nav, part => part is NavigationItem item ? $"{item.Text} opened" : null);
		Show([nav]);
		RestOn("Files");
		Assert.Equal(Find("Files").Y, Shown.Y);
		Assert.InRange(Shown.X, 19, 22);
		Assert.True(Sees("Files opened"));
		Assert.True(Sees("Home"));
	}

	[Fact]
	public void TheDaysOfAnOpenCalendar_AlsoThoseThatCannotBeChosen()
	{
		var picker = Build.DatePicker("Date:").WithSelectedDate(new DateTime(2027, 1, 14)).WithTooltip("When it starts").Build();
		picker.MaxDate = new DateTime(2027, 1, 20);
		picker.TooltipRequested += (_, e) => { if (e.Part is DateTime day) e.Text = day > picker.MaxDate ? $"{day:dd/MM} is too late" : $"{day:dd/MM} is free"; };
		Show([picker]);
		RestOn("Date:");
		Assert.True(Sees("When it starts"));
		_window.FocusManager.SetFocus(picker, FocusReason.Programmatic);
		Key(ConsoleKey.Enter);
		Assert.True(picker.IsCalendarOpen);
		Render();
		RestOn("12");
		Assert.True(Sees("12/01 is free"));
		Assert.Equal(Find(" 12 ").Y, Shown.Y);
		Assert.True(Sees(" 16 "));
		Mouse(Find("25"));
		Wait(ControlDefaults.TooltipDelayMs);
		Assert.True(Sees("25/01 is too late"));
	}

	[Fact]
	public void AtTheRightEdge_TheDayHasItAtTheLeftOfTheCalendar()
	{
		var picker = Build.DatePicker("D:").WithSelectedDate(new DateTime(2027, 1, 14)).OnTooltipRequested((_, e) => { if (e.Part is DateTime) e.Text = "Free"; }).Build();
		Show([picker], at: new Rectangle(Width - 36, 0, 36, Height));
		_window.FocusManager.SetFocus(picker, FocusReason.Programmatic);
		Key(ConsoleKey.Enter);
		RestOn("12");
		Assert.Equal(Find(" 12 ").Y, Shown.Y);
		Assert.True(Shown.X < Width - 36);
	}

	[Fact]
	public void AnEmptyAnswer_LeavesItToTheContainer_AndThePlacementCanBeChosen()
	{
		var panel = Build.ScrollablePanel().WithTooltip("The panel").Build();
		var list = new ListControl(["One", "Two"]);
		list.TooltipRequested += (_, e) => { if (e.Part is ListItem { Text: "Two" }) { e.Text = "Number two"; e.Placement = TooltipPlacement.Above; } };
		panel.AddControl(Build.Label("\n\n"));
		panel.AddControl(list);
		Show([panel]);
		RestOn("One");
		Assert.True(Sees("The panel"));
		Render();
		Assert.True(IsShown);
		Mouse(new Point(60, 15));
		RestOn("Two");
		Assert.Equal(Find("Two").Y - 1, Find("Number two").Y);
	}

	[Fact]
	public void TheApplicationMayCloseTheWindowWhenAsked()
	{
		var button = Build.Button("Save").OnTooltipRequested((_, e) => { _system.CloseWindow(_window); e.Text = "Too late"; }).Build();
		Show([button]);
		RestOn("Save");
		Render();
		Render();
		Assert.False(IsShown);
	}

	/// <summary>Every place and size: it is on the screen and not on what it is about.</summary>
	[Fact]
	public void WhereverTheControlIs_ItIsNotCovered()
	{
		var screen = new Rectangle(0, 1, 40, 12);
		int cut = 0;
		foreach (var wanted in Enum.GetValues<TooltipPlacement>())
			foreach (int length in new[] { 5, 60, 900 })
				for (int width = 1; width <= 40; width += 13)
					for (int height = 1; height <= 12; height += 2)
						for (int x = 0; x + width <= 40; x += 3)
							for (int y = 1; y + height <= 13; y++)
							{
								var part = new Rectangle(x, y, width, height);
								var mouse = new Point(x + width / 2, y + height / 2);
								Size Measure(int room) { int w = Math.Min(Math.Min(room, 30), length); return new Size(w, (length + w - 1) / w); }
								if (TooltipPositioner.Place(part, mouse, screen, wanted, Measure) is not { } place) continue;
								var about = height > ControlDefaults.TooltipTallControl || wanted == TooltipPlacement.Mouse ? new Rectangle(mouse, new Size(1, 1)) : part;
								string where = $"{wanted} {part} {length}: {place}";
								Assert.True(screen.Contains(place), where);
								Assert.False(place.IntersectsWith(about), where);
								if (place.Height < Measure(40).Height) cut++;
								else if (length == 5) Assert.Equal(1, place.Height);
							}
		Assert.True(cut > 0);
	}

	[Theory]
	[InlineData(TooltipPlacement.Auto, 10, 6)]
	[InlineData(TooltipPlacement.Below, 10, 6)]
	[InlineData(TooltipPlacement.Above, 10, 4)]
	[InlineData(TooltipPlacement.Right, 15, 5)]
	[InlineData(TooltipPlacement.Left, 2, 5)]
	[InlineData(TooltipPlacement.Mouse, 12, 6)]
	public void TheSideIsTheOneAskedFor(TooltipPlacement wanted, int x, int y) =>
		Assert.Equal(new Point(x, y), TooltipPositioner.Place(new Rectangle(10, 5, 4, 1), new Point(12, 5), new Rectangle(0, 0, 40, 12), wanted, _ => new Size(7, 1))!.Value.Location);

	/// <summary>A builder that forgets what was asked of it says nothing, so each is asked.</summary>
	[Fact]
	public void EveryBuilderTakesIt()
	{
		int asked = 0;
		foreach (var type in typeof(BaseControl).Assembly.GetExportedTypes().Where(type => !type.IsAbstract && typeof(IControlBuilder<BaseControl>).IsAssignableFrom(type)))
		{
			if (type.IsGenericTypeDefinition) continue;
			var constructor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).OrderBy(c => c.GetParameters().Length).First();
			var arguments = constructor.GetParameters().Select(p => p.ParameterType == typeof(ILogService) ? new LogService()
				: p.HasDefaultValue ? p.DefaultValue : p.ParameterType == typeof(string) ? "" : throw new InvalidOperationException($"{type.Name} wants a {p.ParameterType.Name}")).ToArray();
			var builder = ((IControlBuilder<BaseControl>)constructor.Invoke(arguments)).WithTooltip("Here");
			using var control = (BaseControl)type.GetMethod("Build", Type.EmptyTypes)!.Invoke(builder, null)!;
			Assert.True(control.Tooltip == "Here", type.Name);
			asked++;
		}
		Assert.True(asked > 35, $"{asked}");
	}

	private sealed class Document : System.ComponentModel.INotifyPropertyChanged
	{
		private string _help = "Nothing to save";
		private ColorRole _kind;
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string Help { get => _help; set { _help = value; PropertyChanged?.Invoke(this, new(nameof(Help))); } }
		public ColorRole Kind { get => _kind; set { _kind = value; PropertyChanged?.Invoke(this, new(nameof(Kind))); } }
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ABoundText_FollowsItsSource_AlsoWhileItShows(bool onTheBuilder)
	{
		var document = new Document();
		var button = onTheBuilder
			? Build.Button("Save").Bind<ButtonBuilder, ButtonControl, Document, string?>(document, d => d.Help, b => b.Tooltip).Build()
			: Build.Button("Save").Build().Bind(document, d => d.Help, b => b.Tooltip!);
		button.Bind(document, d => d.Kind, b => b.TooltipColorRole);
		Show([button]);
		RestOn("Save");
		Assert.True(Sees("Nothing to save"));
		document.Help = "Writes the file";
		document.Kind = ColorRole.Warning;
		Render();
		Assert.True(Sees("Writes the file"));
		Assert.False(Sees("Nothing"));
		Assert.Equal(ColorRole.Warning, button.TooltipColorRole);
	}

	[Fact]
	public void TheBuilderMethods()
	{
		var button = Build.Button("Save").WithTooltip("Writes", TooltipPlacement.Right).WithTooltipColors(Ink, Paper, Bar).WithTooltipColorRole(ColorRole.Info).WithTooltipAccentBar(false).Build();
		Assert.Equal(("Writes", TooltipPlacement.Right, Ink, Paper, Bar, ColorRole.Info, false), (button.Tooltip, button.TooltipPlacement, button.TooltipForegroundColor!.Value,
			button.TooltipBackgroundColor!.Value, button.TooltipAccentColor!.Value, button.TooltipColorRole, button.TooltipAccentBar!.Value));
		Assert.Equal(TooltipPlacement.Above, Build.Button("x").WithTooltipPlacement(TooltipPlacement.Above).WithTooltipAccentColor(Bar).Build().TooltipPlacement);
	}
}
