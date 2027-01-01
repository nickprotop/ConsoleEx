// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------


using System.ComponentModel;
using DemoApp.Helpers;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace DemoApp.DemoWindows;

/// <summary>Tooltips: on every kind of control, on each side, in the colors of a role, and the switches for all of them.</summary>
internal static class TooltipDemoWindow
{
	private const int WindowWidth = 84;
	private const int WindowHeight = 31;
	private const int NoteWidth = 34;
	private const int ListRows = 5;

	public static Window Create(ConsoleWindowSystem ws)
	{
		var bar = Controls.Toolbar()
			.AddButton(Controls.Button("New").WithTooltip("Starts an empty document"))
			.AddButton(Controls.Button("Open").WithTooltip("Opens a document from the disk"))
			.AddButton(Controls.Button("Save").WithTooltip("Writes the document to the disk  [bold]Ctrl+S[/]"))
			.StickyTop().WithMargin(1, 1, 1, 0).Build();

		var page = Controls.ScrollablePanel().WithVerticalAlignment(VerticalAlignment.Fill).Build();
		var disabled = Controls.Button("Publish").WithTooltip("Save the document first").Build();
		disabled.IsEnabled = false;
		page.AddControl(Title("On any control", "rest the mouse on it, a disabled one can say why"));
		page.AddControl(Row(
			Controls.Checkbox("Send a report").WithTooltip("Once a week, without your name").Build(),
			Controls.Dropdown("Mode:").AddItems("Balanced", "Fast").SelectedIndex(0).WithTooltip("Fast uses more memory").Build(),
			disabled));

		page.AddControl(Title("The side it takes", "WithTooltipPlacement, another one when there is no room"));
		page.AddControl(Row(Enum.GetValues<TooltipPlacement>().Where(side => side != TooltipPlacement.Auto)
			.Select(side => (IWindowControl)Controls.Button($"{side}").WithTooltip($"Placement {side}", side).Build()).ToArray()));

		page.AddControl(Title("A color for its kind", "WithTooltipColorRole, WithTooltipColors"));
		page.AddControl(Row(
			Controls.Button("Info").WithTooltip("Opens the manual").WithTooltipColorRole(ColorRole.Info).Build(),
			Controls.Button("Warning").WithTooltip("Takes some minutes").WithTooltipColorRole(ColorRole.Warning).Build(),
			Controls.Button("Delete").WithTooltip("Deletes the document for good,\nwithout a copy").WithTooltipColorRole(ColorRole.Danger).Build(),
			Controls.Button("Own colors").WithTooltip("Chosen for this button").WithTooltipColors(Color.White, new Color(90, 40, 110), Color.Orange1).Build()));

		page.AddControl(Title("Write your own", "the text is bound to the button, also while it shows"));
		var note = new Note();
		page.AddControl(Row(
			Controls.Prompt("Text: ").WithInputWidth(NoteWidth).WithInput(note.Text).Build().BindTwoWay(note, n => n.Text, p => p.Input),
			Controls.Button("Rest here").Build().Bind(note, n => n.Text, b => b.Tooltip!)));

		page.AddControl(Title("A text for each row and cell", "OnTooltipRequested"));
		var chapters = Controls.List().OnTooltipRequested((_, e) =>
		{
			if (e.Part is ListItem item) e.Text = $"{item.Text}: {item.Tag} pages";
		}).Build();
		for (int i = 1; i <= ListRows; i++) chapters.AddItem(new ListItem($"Chapter {i}") { Tag = 7 * i });
		chapters.Height = ListRows;
		var cities = Controls.Table().AddColumn("City", TextJustification.Left, 12).AddColumn("People", TextJustification.Right, 10)
			.AddRow("Athens", "643 452").AddRow("Patra", "173 600").AddRow("Chania", "54 559").OnTooltipRequested((_, e) =>
			{
				if (e.Part is TableHitTestResult { Zone: TableHitZone.Cell, ColumnIndex: 1 }) e.Text = "Census of 2021";
			}).Build();
		page.AddControl(Controls.Grid().Columns(GridLength.Star(1), GridLength.Star(1)).Rows(GridLength.Auto())
			.Place(chapters, 0, 0).Place(cities, 0, 1).WithAlignment(HorizontalAlignment.Stretch).WithMargin(2, 0, 2, 0).Build());

		page.AddControl(Row(Controls.DatePicker("Open it and rest on a day:").WithSelectedDate(DateTime.Today).OnTooltipRequested((_, e) =>
		{
			if (e.Part is DateTime day) e.Text = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? $"{day:dd MMMM}: closed" : $"{day:dd MMMM}: open 9 to 17";
		}).Build()));

		page.AddControl(Title("For the whole application", "Options.Tooltips"));
		page.AddControl(Row(
			Switch("Tooltips", ws, options => options.Enabled, (options, on) => options with { Enabled = on }),
			Switch("Bar at the left", ws, options => options.ShowAccentBar, (options, on) => options with { ShowAccentBar = on })));

		var window = new WindowBuilder(ws)
			.WithTitle("Tooltips")
			.WithSize(WindowWidth, WindowHeight)
			.Centered()
			.AddControls(bar, page)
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

	/// <summary>What the text field writes and the button shows.</summary>
	private sealed class Note : INotifyPropertyChanged
	{
		private string _text = "Change me in the field";
		public event PropertyChangedEventHandler? PropertyChanged;
		public string Text
		{
			get => _text;
			set
			{
				if (_text == value) return;
				_text = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
			}
		}
	}

	private static IWindowControl Switch(string text, ConsoleWindowSystem ws, Func<TooltipOptions, bool> get, Func<TooltipOptions, bool, TooltipOptions> set)
	{
		var box = Controls.Checkbox(text).Checked(get(ws.Options.Tooltips ?? new TooltipOptions())).WithTooltip("Also for the other windows").Build();
		box.CheckedChanged += (_, on) => ws.Options = ws.Options with { Tooltips = set(ws.Options.Tooltips ?? new TooltipOptions(), on) };
		return box;
	}

	private static IWindowControl Row(params IWindowControl[] controls)
	{
		var bar = Controls.Toolbar().WithSpacing(2).WithMargin(2, 0, 2, 0);
		foreach (var control in controls) bar.Add(control);
		return bar.Build();
	}

	private static MarkupControl Title(string text, string note) =>
		Controls.Markup($"[bold underline]{text}[/]  [dim]{note}[/]").WithMargin(1, 1, 1, 0).Build();
}
