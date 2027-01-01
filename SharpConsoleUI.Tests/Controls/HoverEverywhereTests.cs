// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Globalization;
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

/// <summary>The mouse goes over every cell of every control: nothing stays lit, and one switch turns it all off.</summary>
public class HoverEverywhereTests
{
	private const int Width = 50, Height = 12;
	private static readonly Point Outside = new(Width + 8, Height + 4);

	private ConsoleWindowSystem _system = null!;
	private Window _window = null!;

	private void Show(IWindowControl control, bool hover = true, string theme = "ModernGray")
	{
		_system = new ConsoleWindowSystem(new HeadlessConsoleDriver(Width + 10, Height + 6), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false,
			HoverHighlighting = hover
		});
		if (theme != "ModernGray") Assert.True(_system.ThemeStateService.SwitchTheme(theme));
		_window = new WindowBuilder(_system).Frameless().WithSize(Width, Height).AtPosition(0, 0).AddControl(control).Build();
		_system.AddWindow(_window);
		Render();
		_window.FocusManager.SetFocus(null, FocusReason.Programmatic);
		Render();
	}

	private void Render()
	{
		_system.Render.UpdateDisplay();
		_system.Render.UpdateDisplay();
	}

	private void MoveTo(Point at)
	{
		_system.Input.InjectMouseEvent([MouseFlags.ReportMousePosition], at);
		Render();
	}

	private Cell At(Point at) => _window.ContentBuffer!.GetCell(at.X, at.Y);

	private Cell[] Screen() => [.. from y in Enumerable.Range(0, Height) from x in Enumerable.Range(0, Width) select At(new Point(x, y))];

	private static string Lines(int count) => string.Join("\n", Enumerable.Range(1, count).Select(i => $"Line {i} {new string('x', 70)}"));

	private static readonly Dictionary<string, Func<IWindowControl>> Samples = new()
	{
		["button"] = () => Build.Button("Press").Build(),
		["checkbox"] = () => Build.Checkbox("Quick").Build(),
		["radio"] = () => new RadioControl<int>(new RadioGroup<int>(), 1, "Quick"),
		["dropdown"] = () => Build.Dropdown("Mode:").AddItems("Quick", "Exact").SelectedIndex(0).Build(),
		["date"] = () => Build.DatePicker("Date:").WithSelectedDate(new DateTime(2027, 1, 14)).Build(),
		["time"] = () => Build.TimePicker("Time:").WithCulture(CultureInfo.InvariantCulture).WithSelectedTime(new TimeSpan(9, 30, 0)).Build(),
		["slider"] = () => new SliderControl { Value = 40 },
		["range"] = () => new RangeSliderControl { LowValue = 20, HighValue = 80 },
		["tabs"] = () =>
		{
			var tabs = Build.TabControl().AddTab("First", Build.Button("Inside").Build()).AddTab("Second", Build.Label("b")).Build();
			foreach (var page in tabs.TabPages) page.IsClosable = true;
			return tabs;
		},
		["status"] = () => Build.StatusBar().AddLeft("F1", "Help", () => { }).AddRight("F10", "Quit", () => { }).Build(),
		["panel"] = () =>
		{
			var panel = new CollapsiblePanel { Title = "Details" };
			panel.AddControl(Build.Checkbox("Inside").Build());
			return panel;
		},
		["navigation"] = () => Build.NavigationView().AddItem("Home").AddItem("Files").WithPaneDisplayMode(NavigationViewDisplayMode.Expanded)
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build(),
		["grid"] = () => Build.Grid().Columns(GridLength.Star(1), GridLength.Star(1)).Rows(GridLength.Star(1))
			.Place(Build.Button("Left").Build(), 0, 0).Place(Build.Label("right"), 0, 1).ColumnSplitterAfter(0)
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build(),
		["columns"] = () => Build.HorizontalGrid().Column(c => c.Width(20).Add(Build.Label("one\ntwo")))
			.Column(c => c.Add(Build.Label("three"))).WithSplitterAfter(0).Build(),
		["splitter"] = () => new HorizontalSplitterControl(),
		["scrollbar"] = () => new ScrollbarControl { Maximum = 100, ViewportLength = 20, Height = 10 },
		["list"] = () => new ListControl(Enumerable.Range(1, 40).Select(i => $"Item {i}")) { VerticalAlignment = VerticalAlignment.Fill },
		["tree"] = () =>
		{
			var tree = new TreeControl { VerticalAlignment = VerticalAlignment.Fill };
			for (int i = 0; i < 40; i++) tree.AddRootNode($"Node {i}");
			return tree;
		},
		["table"] = () =>
		{
			var table = Build.Table().AddColumn("Name", width: 40).AddColumn("Place", width: 40)
				.WithHorizontalScrollbar(ScrollbarVisibility.Always).Build();
			table.VerticalAlignment = VerticalAlignment.Fill;
			for (int i = 0; i < 40; i++) table.AddRow($"Row {i}", "here");
			return table;
		},
		["scrollpanel"] = () =>
		{
			var panel = Build.ScrollablePanel().Build();
			panel.VerticalAlignment = VerticalAlignment.Fill;
			for (int i = 0; i < 20; i++) panel.AddControl(Build.Checkbox($"Choice {i}").Build());
			return panel;
		},
		["editor"] = () => new MultilineEditControl(Lines(40)) { WrapMode = WrapMode.NoWrap, VerticalAlignment = VerticalAlignment.Fill },
		["html"] = () =>
		{
			var html = new HtmlControl { VerticalAlignment = VerticalAlignment.Fill };
			html.SetContent(string.Concat(Enumerable.Range(1, 40).Select(i => $"<p>Line {i}</p>")));
			return html;
		},
	};

	private static readonly string[] WithScrollbar = ["scrollbar", "list", "tree", "table", "scrollpanel", "editor", "html"];

	public static TheoryData<string> Names() => [.. Samples.Keys];

	public static TheoryData<string, string> Bars()
	{
		var data = new TheoryData<string, string>();
		foreach (string name in WithScrollbar)
			foreach (string theme in new ThemeRegistryStateService().GetAvailableThemeNames())
				data.Add(name, theme);
		return data;
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void SomethingLights_AndNothingStaysLit(string name)
	{
		Show(Samples[name]());
		var before = Screen();
		bool lit = false;
		for (int y = 0; y < Height; y++)
			for (int x = 0; x < Width; x++)
			{
				MoveTo(new Point(x, y));
				lit |= !Screen().SequenceEqual(before);
			}
		Assert.True(lit, "nothing lights");
		MoveTo(Outside);
		Assert.Equal(before, Screen());
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void SwitchedOffForTheApplication_NothingLights(string name)
	{
		Show(Samples[name](), hover: false);
		var before = Screen();
		for (int y = 0; y < Height; y++)
			for (int x = 0; x < Width; x++)
			{
				MoveTo(new Point(x, y));
				Assert.True(Screen().SequenceEqual(before), $"lit at {x},{y}");
			}
	}

	/// <summary>Every control of the library, also one that is added later.</summary>
	[Theory]
	[MemberData(nameof(PropertyContractTests.Controls), MemberType = typeof(PropertyContractTests))]
	public void OverAnyControl_NothingStaysLit(Type type)
	{
		if (PropertyContractTests.Create(type) is not { } control) return; // needs something a test has not got
		if (control is SpinnerControl) return; // moves by itself
		using (control)
		{
			Show(control);
			var before = Screen();
			for (int y = 0; y < Height; y++)
				for (int x = 0; x < Width; x += 3)
					MoveTo(new Point(x, y));
			MoveTo(Outside);
			Assert.Equal(before, Screen());
		}
	}

	[Theory]
	[MemberData(nameof(Bars))]
	public void AScrollbarLightsItsThumb(string name, string theme)
	{
		Show(Samples[name](), theme: theme);
		var before = Screen();
		int y = Enumerable.Range(0, Height).First(row => Enumerable.Range(0, Width).Any(x => At(new Point(x, row)).Character.ToString() == "█"));
		int thumb = Enumerable.Range(0, Width).First(x => At(new Point(x, y)).Character.ToString() == "█");

		MoveTo(new Point(thumb, y));
		var now = Screen();
		var changed = Enumerable.Range(0, now.Length).Where(i => now[i] != before[i]).ToList();
		Assert.NotEmpty(changed);
		Assert.All(changed, i => Assert.Equal(thumb, i % Width)); // no row with it
		Color lit = At(new Point(thumb, y)).Foreground, was = before[y * Width + thumb].Foreground;
		Assert.True(PaletteColors.ContrastRatio(Color.Blend(lit, _window.BackgroundColor), Color.Blend(was, _window.BackgroundColor)) >= 1.2);

		MoveTo(Outside);
		Assert.Equal(before, Screen());
	}

	[Theory]
	[InlineData("editor")]
	[InlineData("table")]
	public void AHorizontalScrollbarLightsToo_AndOnlyThat(string name)
	{
		Show(Samples[name]());
		var before = Screen();
		int y = Enumerable.Range(0, Height).First(row => Enumerable.Range(0, 3).Any(x => At(new Point(x, row)).Character.ToString() is "◄" or "◂"));
		MoveTo(new Point(4, y));
		var now = Screen();
		var changed = Enumerable.Range(0, now.Length).Where(i => now[i] != before[i]).ToList();
		Assert.NotEmpty(changed);
		Assert.All(changed, i => Assert.Equal(y, i / Width));
	}

	[Theory]
	[InlineData("dropdown")]
	[InlineData("calendar")]
	[InlineData("link")]
	public void OpenListsAndLinks_LightToo_UnlessSwitchedOff(string name)
	{
		foreach (bool on in new[] { true, false })
		{
			BaseControl control = name switch
			{
				"dropdown" => (BaseControl)Samples["dropdown"](),
				"calendar" => (BaseControl)Samples["date"](),
				_ => new HtmlControl { VerticalAlignment = VerticalAlignment.Fill }
			};
			(control as HtmlControl)?.SetContent("<p>to <a href='a'>somewhere</a></p>");
			Show(control, on);
			if (control is DropdownControl dropdown) dropdown.IsDropdownOpen = true;
			if (control is DatePickerControl)
			{
				_window.FocusManager.SetFocus((IFocusableControl)control, FocusReason.Programmatic);
				_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
				_system.Input.ProcessInput();
			}
			Render();
			var target = Find(name switch { "dropdown" => "Exact", "calendar" => " 13 ", _ => "somewhere" });
			var before = Screen();
			MoveTo(target with { X = target.X + 1 });
			Assert.Equal(on, !Screen().SequenceEqual(before));
		}
	}

	private Point Find(string text)
	{
		for (int y = 0; y < Height; y++)
		{
			int x = string.Concat(Enumerable.Range(0, Width).Select(i => At(new Point(i, y)).Character.ToString())).IndexOf(text, StringComparison.Ordinal);
			if (x >= 0) return new Point(x, y);
		}
		throw new InvalidOperationException($"'{text}' is not on the screen");
	}

	[Fact]
	public void TheSwitchWorksWhileRunning()
	{
		Show(Samples["checkbox"]());
		var before = Screen();
		MoveTo(new Point(2, 0));
		var lit = Screen();
		Assert.NotEqual(before, lit);

		_system.Options = _system.Options with { HoverHighlighting = false };
		Render();
		Assert.Equal(before, Screen());
		_system.Options = _system.Options with { HoverHighlighting = true };
		Render();
		Assert.Equal(lit, Screen());
	}
}
