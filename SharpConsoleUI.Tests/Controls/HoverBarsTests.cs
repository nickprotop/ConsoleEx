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
using SharpConsoleUI.Layout;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>Tabs, bars, headers and splitters light the part that a click would act on, and only that.</summary>
public class HoverBarsTests
{
	private const int Width = 100, Height = 18;
	private static readonly Point Nowhere = new(70, 14);
	private static readonly Color Ink = new(200, 30, 90), Paper = new(20, 60, 30);

	private ConsoleWindowSystem _system = null!;
	private Window _window = null!;

	private void Show(IWindowControl control, string theme = "ModernGray")
	{
		_system = new ConsoleWindowSystem(new HeadlessConsoleDriver(Width, Height), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
		if (theme != "ModernGray") Assert.True(_system.ThemeStateService.SwitchTheme(theme));
		_window = new WindowBuilder(_system).Frameless().WithSize(Width, Height).AtPosition(0, 0).AddControl(control).Build();
		_system.AddWindow(_window);
		Render();
		Render();
		_window.FocusManager.SetFocus(null, FocusReason.Programmatic);
		Render();
	}

	private void Render() => _system.Render.UpdateDisplay();

	private void Mouse(Point at, params MouseFlags[] flags)
	{
		_system.Input.InjectMouseEvent([.. flags], at);
		Render();
		Render();
	}

	private void MoveTo(Point at) => Mouse(at, MouseFlags.ReportMousePosition);

	private Cell At(Point at) => _window.ContentBuffer!.GetCell(at.X, at.Y);

	private Cell[] Screen() =>
		[.. from y in Enumerable.Range(0, Height) from x in Enumerable.Range(0, Width) select At(new Point(x, y))];

	private Point Find(string text)
	{
		for (int y = 0; y < Height; y++)
		{
			int x = string.Concat(Enumerable.Range(0, Width).Select(i => At(new Point(i, y)).Character.ToString()))
				.IndexOf(text, StringComparison.Ordinal);
			if (x >= 0) return new Point(x, y);
		}
		throw new InvalidOperationException($"'{text}' is not on the screen");
	}

	private List<Point> Changed(Cell[] before)
	{
		var now = Screen();
		return [.. Enumerable.Range(0, now.Length).Where(i => now[i] != before[i]).Select(i => new Point(i % Width, i / Width))];
	}

	private static TabControl Tabs() => Build.TabControl()
		.AddTab("First", Build.Label("the page"))
		.AddTab("Second", Build.Label("another"))
		.AddTab("Third", Build.Label("more")).Build();

	private static StatusBarControl Bar() => Build.StatusBar()
		.AddLeft("F1", "Help", () => { }).AddLeftText("ready").AddRight("F10", "Quit", () => { }).Build();

	private static CollapsiblePanel Panel(CollapsibleHeaderStyle style)
	{
		var panel = new CollapsiblePanel { Title = "Details", HeaderStyle = style };
		panel.AddControl(Build.Label("the body"));
		return panel;
	}

	private static NavigationView Nav()
	{
		var nav = Build.NavigationView().WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build();
		nav.AddItem(new NavigationItem("Home"));
		nav.AddItem(new NavigationItem("Files"));
		nav.AddItem(new NavigationItem("Locked") { IsEnabled = false });
		return nav;
	}

	private static GridControl Grid() => Build.Grid().Columns(GridLength.Star(1), GridLength.Star(1)).Rows(GridLength.Star(1))
		.Place(Build.Label("left"), 0, 0).Place(Build.Label("right"), 0, 1)
		.ColumnSplitterAfter(0).WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build();

	private static HorizontalGridControl Columns() => Build.HorizontalGrid()
		.Column(c => c.Width(20).Add(Build.Label("one\ntwo"))).Column(c => c.Add(Build.Label("three\nfour"))).WithSplitterAfter(0).Build();

	private static ScrollbarControl Scrollbar() => new() { Maximum = 100, ViewportLength = 20, Height = 10 };

	private (IWindowControl Control, Func<Point> Target) Make(string name) => name switch
	{
		"tab" => (Tabs(), () => Find("Second")),
		"status" => (Bar(), () => Find("Help")),
		"panel" => (Panel(CollapsibleHeaderStyle.Borderless), () => Find("Details")),
		"bordered" => (Panel(CollapsibleHeaderStyle.Bordered), () => Find("Details")),
		"navigation" => (Nav(), () => Find("Files")),
		"grid" => (Grid(), () => Find("║")),
		"splitter" => (Columns(), () => Find("║")),
		"horizontal" => (new HorizontalSplitterControl(), () => new Point(5, 0)),
		_ => (Scrollbar(), () => new Point(0, 1)),
	};

	public static TheoryData<string, string> Everywhere()
	{
		var data = new TheoryData<string, string>();
		foreach (string control in new[] { "tab", "status", "panel", "bordered", "navigation", "grid", "splitter", "horizontal", "scrollbar" })
			foreach (string theme in new ThemeRegistryStateService().GetAvailableThemeNames())
				data.Add(control, theme);
		return data;
	}

	[Theory]
	[MemberData(nameof(Everywhere))]
	public void ItLights_CanBeRead_AndGoesOut(string name, string theme)
	{
		var (control, target) = Make(name);
		Show(control, theme);
		var before = Screen();
		var at = target();

		MoveTo(at);
		var changed = Changed(before);
		Assert.Contains(at, changed);
		if (name is not ("grid" or "scrollbar"))
			foreach (var point in changed)
			{
				var cell = At(point);
				var was = Color.Blend(before[point.Y * Width + point.X].Background, _window.BackgroundColor);
				var under = Color.Blend(cell.Background, _window.BackgroundColor);
				Assert.True(PaletteColors.ContrastRatio(under, was) >= ControlDefaults.HoverContrast - 0.05, $"{point} {PaletteColors.ContrastRatio(under, was):F2}");
				if (cell.Character.Value != ' ')
					Assert.True(PaletteColors.ContrastRatio(Color.Blend(cell.Foreground, under), under) >= PaletteColors.GraphicContrast - 0.05,
						$"'{cell.Character}' {PaletteColors.ContrastRatio(Color.Blend(cell.Foreground, under), under):F2}");
			}

		MoveTo(Nowhere);
		Assert.Empty(Changed(before));
	}

	[Theory]
	[InlineData("tab", "the page")]
	[InlineData("panel", "the body")]
	[InlineData("bordered", "the body")]
	[InlineData("grid", "right")]
	public void FromAContainerToWhatIsInside_ItGoesOut(string name, string inside)
	{
		var (control, target) = Make(name);
		Show(control);
		var before = Screen();
		MoveTo(target());
		Assert.NotEmpty(Changed(before));
		MoveTo(Find(inside));
		Assert.Empty(Changed(before));
	}

	[Fact]
	public void FromATabToAButtonOnThePage_TheTabGoesOut()
	{
		var tabs = Build.TabControl().AddTab("First", Build.Button("Press").Build()).AddTab("Second", Build.Label("x")).Build();
		Show(tabs);
		var tab = Find("Second");
		var normal = At(tab);
		MoveTo(tab);
		Assert.NotEqual(normal, At(tab));
		MoveTo(Find("Press"));
		Assert.Equal(normal, At(tab));
	}

	[Fact]
	public void OnlyWhatAClickActsOnLights()
	{
		Show(Tabs());
		var before = Screen();
		MoveTo(Find("First")); // open already
		Assert.Empty(Changed(before));

		Show(Bar());
		before = Screen();
		MoveTo(Find("ready")); // only text
		Assert.Empty(Changed(before));

		Show(Nav());
		before = Screen();
		MoveTo(Find("Locked"));
		Assert.Empty(Changed(before));
		MoveTo(Find("Home")); // selected
		Assert.Empty(Changed(before));

		var fixedPanel = Panel(CollapsibleHeaderStyle.Borderless);
		fixedPanel.Collapsible = false;
		Show(fixedPanel);
		before = Screen();
		MoveTo(Find("Details"));
		Assert.Empty(Changed(before));

		Show(new ScrollbarControl { Maximum = 10, ViewportLength = 20, Height = 10 }); // nothing to scroll
		before = Screen();
		MoveTo(new Point(0, 2));
		Assert.Empty(Changed(before));
	}

	[Theory]
	[InlineData("ModernGray")]
	[InlineData("Ocean")]
	[InlineData("Daylight")]
	public void ADisabledEntryOfANavigationView_LooksDisabled(string theme)
	{
		Show(Nav(), theme);
		Color On(string text) => Color.Blend(At(Find(text)).Foreground, _window.BackgroundColor);
		double Strength(string text) => PaletteColors.ContrastRatio(On(text), Color.Blend(_window.BackgroundColor, Color.Black));
		Assert.True(Strength("Locked") < Strength("Files") * 0.8, $"{Strength("Locked"):F1} against {Strength("Files"):F1}");
	}

	[Fact]
	public void TheThumbOfAScrollbar_GetsStronger()
	{
		Show(Scrollbar());
		double Strength() => PaletteColors.ContrastRatio(At(new Point(0, 1)).Foreground, Color.Blend(_window.BackgroundColor, Color.Black));
		double before = Strength();
		MoveTo(new Point(0, 1));
		Assert.True(Strength() > before);
	}

	[Fact]
	public void ACloseButtonLightsAlone_AlsoOnTheActiveTab()
	{
		var tabs = Tabs();
		foreach (var page in tabs.TabPages) page.IsClosable = true;
		Show(tabs);
		var before = Screen();
		var close = Find("×");
		MoveTo(close);
		Assert.Equal([close], Changed(before));
	}

	[Fact]
	public void AnItemOfAStatusBarLightsAsOne()
	{
		Show(Bar());
		var before = Screen();
		var start = Find("F1");
		MoveTo(Find("Help"));
		var changed = Changed(before);
		Assert.Equal(start, changed[0]);
		Assert.Single(changed.Select(point => At(point).Background).Distinct());
	}

	[Theory]
	[InlineData("tab")]
	[InlineData("panel")]
	[InlineData("navigation")]
	[InlineData("splitter")]
	[InlineData("horizontal")]
	[InlineData("scrollbar")]
	public void SwitchedOffOrDisabled_NothingLights(string name)
	{
		var (control, target) = Make(name);
		Show(control);
		IWindowControl owner = control is HorizontalGridControl columns ? columns.Splitters[0] : control;
		var hover = owner.GetType().GetProperty("HoverEnabled")!;
		hover.SetValue(owner, false);
		Render();
		var before = Screen();
		var at = target();
		MoveTo(at);
		Assert.Empty(Changed(before));

		hover.SetValue(owner, true);
		MoveTo(at with { Y = at.Y + 5 });
		MoveTo(at);
		Assert.NotEmpty(Changed(before));
		var enabled = owner.GetType().GetProperty("IsEnabled")!;
		enabled.SetValue(owner, false);
		Render();
		enabled.SetValue(owner, true);
		Render();
		Render();
		Assert.Empty(Changed(before));
	}

	[Fact]
	public void AfterDraggingASplitterAway_NothingStaysLit()
	{
		foreach (IWindowControl control in new IWindowControl[] { Grid(), Columns() })
		{
			Show(control);
			var at = Find("║");
			MoveTo(at);
			Mouse(at, MouseFlags.Button1Pressed);
			Mouse(at with { X = at.X + 4 }, MouseFlags.Button1Pressed, MouseFlags.ReportMousePosition);
			Mouse(at with { X = at.X + 4 }, MouseFlags.Button1Released);
			MoveTo(Nowhere);
			_window.FocusManager.SetFocus(null, FocusReason.Programmatic);
			Render();
			var away = At(Find("║"));
			MoveTo(Find("║"));
			Assert.NotEqual(away, At(Find("║")));
			MoveTo(Nowhere);
			Assert.Equal(away, At(Find("║")));
		}
	}

	[Fact]
	public void InTheMenuOfANarrowNavigationView_AnEntryLights_AndGoesOut()
	{
		var nav = Nav();
		nav.PaneDisplayMode = NavigationViewDisplayMode.Minimal;
		Show(nav);
		nav.OpenNavigationPortal();
		Render();
		Render();
		var before = Screen();
		var files = Find("Files");
		MoveTo(files);
		Assert.Contains(files, Changed(before));
		MoveTo(Find("Locked"));
		Assert.Empty(Changed(before));
		MoveTo(files);
		MoveTo(files with { X = Width - 2 });
		Assert.Empty(Changed(before));
	}

	[Fact]
	public void TheBuildersSetTheColors()
	{
		var tabs = Build.TabControl().AddTab("First", Build.Label("a")).AddTab("Second", Build.Label("b")).WithHoverColors(Ink, Paper).Build();
		var bar = Build.StatusBar().AddLeft("F1", "Second", () => { }).WithHoverColors(Ink, Paper).Build();
		var panel = new CollapsiblePanelBuilder().WithTitle("Second").WithHoverColors(Ink, Paper).Build();
		var nav = Build.NavigationView().AddItem("First").AddItem("Second").WithHoverColors(Ink, Paper)
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build();
		foreach (IWindowControl control in new IWindowControl[] { tabs, bar, panel, nav })
		{
			Show(control);
			var at = Find("Second");
			MoveTo(at);
			Assert.Equal((Ink, Paper), (At(at).Foreground, At(at).Background));
		}

		var grid = Build.Grid().Columns(GridLength.Star(1), GridLength.Star(1)).Rows(GridLength.Star(1)).ColumnSplitterAfter(0)
			.WithSplitterHoverForeground(Ink).WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build();
		Show(grid);
		MoveTo(Find("║"));
		Assert.Equal(Ink, At(Find("║")).Foreground);
		Assert.False(new ScrollbarBuilder().WithHoverHighlighting(false).Build().HoverEnabled);
		Assert.Equal(Ink, new ScrollbarBuilder().WithHoverThumbColor(Ink).Build().HoverThumbColor);
		Assert.Equal(Ink, new HorizontalSplitterBuilder().WithHoverForegroundColor(Ink).Build().HoverForegroundColor);
		Assert.Equal(Paper, new SplitterControlBuilder().WithHoverBackgroundColor(Paper).Build().HoverBackgroundColor);
	}
}
