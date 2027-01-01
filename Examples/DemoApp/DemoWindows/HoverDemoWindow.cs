// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using DemoApp.Helpers;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;

namespace DemoApp.DemoWindows;

/// <summary>
/// What lights up under the mouse: choices, the parts of a date, rows, tabs, panels and scrollbars, the same with
/// chosen colors, and the switch for the whole application.
/// </summary>
internal static class HoverDemoWindow
{
	private const int WindowWidth = 92;
	private const int WindowHeight = 30;
	private const int ListHeight = 7;
	private const int RowCount = 30;

	private static readonly Color Ink = Color.White;
	private static readonly Color Paper = new(150, 50, 90);

	public static Window Create(ConsoleWindowSystem ws)
	{
		var header = Controls.Markup("[bold]Under the mouse[/]  [dim]what a click would act on lights up, no focus needed[/]")
			.StickyTop().WithMargin(1, 1, 1, 0).Build();
		var all = Controls.Checkbox("Light up in the whole application").Checked(ws.Options.HoverHighlighting).StickyTop().WithMargin(1, 1, 1, 0).Build();
		all.CheckedChanged += (_, on) => ws.Options = ws.Options with { HoverHighlighting = on };

		var tabs = Controls.TabControl()
			.AddTab("Choices", ChoicesPage())
			.AddTab("Rows and bars", RowsPage())
			.AddTab("Own colors", ColorsPage())
			.Fill()
			.Build();
		var bar = Controls.StatusBar()
			.AddLeft("F1", "Lights", () => { })
			.AddLeftText("Only text, does not")
			.Build();

		var window = new WindowBuilder(ws)
			.WithTitle("Under the mouse")
			.WithSize(WindowWidth, WindowHeight)
			.Centered()
			.AddControls(header, all, tabs, bar)
			.OnKeyPressed((sender, e) =>
			{
				if (e.KeyInfo.Key != ConsoleKey.Escape) return;
				ws.CloseWindow((Window)sender!);
				e.Handled = true;
			})
			.Build();
		ws.AddWindow(window);
		DemoTheme.ApplyThemeGradient(window, ws);
		return window;
	}

	private static ScrollablePanelControl ChoicesPage()
	{
		var page = Page();
		page.AddControl(Title("Choices", "the whole choice"));
		page.AddControl(Indent(Controls.Checkbox("Send a report").Build()));
		page.AddControl(Indent(Controls.Dropdown("Mode:").AddItems("Balanced", "Fast", "Quiet").SelectedIndex(0).Build()));

		page.AddControl(Title("Date and time", "only the part under the mouse"));
		page.AddControl(Indent(Controls.DatePicker("Date:").WithSelectedDate(DateTime.Today).Build()));
		page.AddControl(Indent(Controls.TimePicker("Time:").WithSelectedTime(new TimeSpan(9, 30, 0)).Build()));

		page.AddControl(Title("Sliders", "the thumb that a click on the line would move"));
		page.AddControl(Indent(Controls.Slider().WithValue(40).Build()));
		page.AddControl(Indent(new RangeSliderControl { LowValue = 20, HighValue = 80 }));

		page.AddControl(Title("Disabled", "never lights"));
		var disabled = Controls.Checkbox("Not now").Build();
		disabled.IsEnabled = false;
		page.AddControl(Indent(disabled));
		return page;
	}

	private static ScrollablePanelControl RowsPage()
	{
		var page = Page();
		page.AddControl(Title("Rows and scrollbars", "what is selected stays the stronger one"));
		var list = new ListControl(Enumerable.Range(1, RowCount).Select(i => $"Item {i}")) { Height = ListHeight, SelectedIndex = 0 };
		var table = Controls.Table().AddColumn("Book", TextJustification.Left, 22).AddColumn("Year", TextJustification.Right, 6).Interactive().Build();
		table.Height = ListHeight;
		for (int i = 0; i < RowCount; i++) table.AddRow($"Volume {i + 1}", $"{1870 + i}");
		page.AddControl(Indent(Controls.Grid().Columns(GridLength.Star(1), GridLength.Star(1)).Rows(GridLength.Auto())
			.Place(list, 0, 0).Place(table, 0, 1).ColumnSplitterAfter(0).WithAlignment(HorizontalAlignment.Stretch).Build()));

		page.AddControl(Title("Panels", "the header opens and closes it"));
		var details = new CollapsiblePanel { Title = "Details" };
		details.AddControl(Text("The text in the panel does not light."));
		page.AddControl(Indent(details));
		var framed = new CollapsiblePanel { Title = "With a border", HeaderStyle = CollapsibleHeaderStyle.Bordered };
		framed.AddControl(Text("Nor does this."));
		page.AddControl(Indent(framed));
		return page;
	}

	private static ScrollablePanelControl ColorsPage()
	{
		var page = Page();
		page.AddControl(Title("Chosen in the builder", "WithHoverColors"));
		page.AddControl(Indent(Controls.Checkbox("Send a report").WithHoverColors(Ink, Paper).Build()));
		page.AddControl(Indent(Controls.DatePicker("Date:").WithSelectedDate(DateTime.Today).WithHoverColors(Ink, Paper).Build()));
		page.AddControl(Indent(Controls.Slider().WithValue(40).WithHoverThumbColor(Paper).Build()));

		page.AddControl(Title("Switched off for one control", "WithHoverHighlighting(false)"));
		page.AddControl(Indent(Controls.Checkbox("Stays as it is").WithHoverHighlighting(false).Build()));
		return page;
	}

	private static ScrollablePanelControl Page() =>
		Controls.ScrollablePanel().WithVerticalAlignment(VerticalAlignment.Fill).Build();

	private static T Indent<T>(T control) where T : IWindowControl
	{
		control.Margin = new Margin(2, 0, 2, 0);
		return control;
	}

	private static MarkupControl Title(string text, string note) =>
		Controls.Markup($"[bold underline]{text}[/]  [dim]{note}[/]").WithMargin(1, 1, 1, 0).Build();

	private static MarkupControl Text(string text) => Controls.Markup(text).Build();
}
