// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;

var driver = new PointerDriver();
var system = new ConsoleWindowSystem(driver, new ConsoleWindowSystemOptions(
	ShowTopPanel: false, ShowBottomPanel: false));
var desktop = system.DesktopDimensions;
var window = new WindowBuilder(system)
	.WithTitle("Pointer demo")
	.WithSize(Math.Min(80, desktop.Width - 2), Math.Min(24, desktop.Height - 2))
	.WithMinimumSize(66, 20)
	.Centered()
	.WithBorderStyle(BorderStyle.Rounded)
	.WithColors(Palette.Text, Palette.Page)
	.Minimizable(false)
	.Resizable(true)
	.Build();
window.TitleButtonPointerShape = PointerShape.Hand;
window.ResizePointersEnabled = true;

var status = Line("Try the window edges, corners and title buttons too.");
var request = Line(RequestText(null));
request.BackgroundColor = Palette.Strip;
request.Dock = Dock.Bottom;
status.Dock = Dock.Bottom;
driver.Requested += shape => request.Text = RequestText(shape);

var hand = Button("Hand", PointerShape.Hand);
var menu = Menu();
var colours = ColourList();
var tabs = new TabControl
{
	VerticalAlignment = VerticalAlignment.Fill,
	HeaderPointerShape = PointerShape.Hand,
	ActiveFocusedBackgroundColor = Palette.Accent,
	ActiveUnfocusedBackgroundColor = Palette.Accent,
	ActiveFocusedForegroundColor = Palette.Page,
	ActiveUnfocusedForegroundColor = Palette.Page,
	InactiveFocusedBackgroundColor = Palette.Strip,
	InactiveUnfocusedBackgroundColor = Palette.Strip,
};
tabs.AddTab("Buttons", ButtonsPage());
tabs.AddTab("Links & lists", LinksPage());
tabs.AddTab("Resize", ResizePage());

window.AddControl(menu);
window.AddControl(tabs);
window.AddControl(status);
window.AddControl(request);
window.PreviewKeyPressed += (_, e) =>
{
	if (e.KeyInfo.Key != ConsoleKey.Escape) return;
	if (colours.IsDropdownOpen || menu.Items.Any(item => item.IsOpen)) return;
	e.Handled = true;
	system.RequestExit(0);
};
window.OnClosed += (_, _) => system.RequestExit(0);
system.AddWindow(window);
system.Run();

MenuControl Menu()
{
	var menu = new MenuControl
	{
		Orientation = MenuOrientation.Horizontal,
		Dock = Dock.Top,
		ItemPointerShape = PointerShape.Hand,
		MenuBarBackgroundColor = Palette.Page,
		MenuBarForegroundColor = Palette.Text
	};
	var actions = new MenuItem("Actions");
	actions.AddChild(new MenuItem("Toggle Hand button") { Action = ToggleButton });
	actions.AddChild(new MenuItem("Unavailable") { IsEnabled = false });
	actions.AddChild(new MenuItem { IsSeparator = true });
	actions.AddChild(new MenuItem("Quit") { Shortcut = "Esc", Action = () => system.RequestExit(0) });
	menu.AddItem(actions);
	var popups = new MenuItem("Popup host");
	popups.AddChild(new MenuItem("Window") { Action = () => SetPopupHost(false) });
	popups.AddChild(new MenuItem("Desktop") { Action = () => SetPopupHost(true) });
	menu.AddItem(popups);
	return menu;
}

void ToggleButton()
{
	hand.IsEnabled = !hand.IsEnabled;
	status.Text = hand.IsEnabled ? "Hand button enabled." : "Hand button disabled. Use Actions to enable it again.";
}

void SetPopupHost(bool desktopHost)
{
	// Let the menu close in the host that opened it before switching hosts.
	system.EnqueueOnUIThread(() =>
	{
		window.UseDesktopPortals = desktopHost;
		status.Text = desktopHost ? "Popups now open on the desktop." : "Popups now open inside the window.";
	}, "Switch popup host");
}

ScrollablePanelControl ButtonsPage()
{
	var page = Page();
	page.PointerShape = PointerShape.Text;
	page.AddControl(Heading("Button pointers"));
	page.AddControl(Line("This panel requests a text cursor. Compare the three buttons."));
	var buttons = new GridControl { Height = 5, Margin = new Margin(1, 1, 1, 1) };
	foreach (var button in new[] { hand, Button("Inherit", null), Button("Arrow", PointerShape.Default) })
	{
		buttons.ColumnDefinitions.Add(GridLength.Star(1));
		buttons.AddControl(button);
	}
	page.AddControl(buttons);
	page.AddControl(Line("[bold]Hand[/]       Requests a pointing hand."));
	page.AddControl(Line("[bold]Inherit[/]    Keeps the text cursor from the panel."));
	page.AddControl(Line("[bold]Arrow[/]      Overrides the panel with the normal arrow."));
	page.AddControl(Heading("Try it"));
	page.AddControl(Line("Press Hand, drag outside it and release to cancel the click."));
	page.AddControl(Line("Open Actions to disable the button, then hover over it again."));
	return page;
}

ButtonControl Button(string text, PointerShape? shape)
{
	var button = new ButtonControl
	{
		Text = text,
		PointerShape = shape,
		ButtonBorder = ButtonBorderStyle.Rounded,
		HorizontalAlignment = HorizontalAlignment.Center,
		Width = 16,
		BackgroundColor = Palette.Button,
		ForegroundColor = Color.White,
		HoverEnabled = true
	};
	int clicks = 0;
	button.Click += (_, _) => status.Text = $"{text} clicks   [bold]{++clicks}[/]";
	return button;
}

ScrollablePanelControl LinksPage()
{
	var page = Page();
	page.AddControl(Heading("Links"));
	page.AddControl(Line("Hold the mouse still over a link. Press F2 to switch hand and text."));
	var markup = Line("Move from plain text to the [cyan underline][link=sample]markup link[/][/] and back.");
	markup.Margin = new Margin(2, 1, 2, 0);
	markup.PointerShape = PointerShape.Text;
	markup.LinkClicked += (_, _) => status.Text = "Markup link clicked.";
	page.AddControl(markup);
	var html = HtmlBuilder.Create()
		.WithContent("<p>Move from plain text to the <a href='sample'>HTML link</a> and back.</p>")
		.WithBackgroundColor(Palette.Page)
		.WithScrollbarVisibility(ScrollbarVisibility.Never)
		.WithHeight(2).Build();
	html.Margin = new Margin(2, 1, 2, 0);
	html.PointerShape = PointerShape.Text;
	html.LinkClicked += (_, _) => status.Text = "HTML link clicked.";
	page.AddControl(html);
	window.PreviewKeyPressed += (_, e) =>
	{
		if (e.KeyInfo.Key != ConsoleKey.F2 || tabs.ActiveTab?.Content != page) return;
		e.Handled = true;
		ToggleLinkPointers(markup, html);
	};
	page.AddControl(Heading("Dropdown"));
	page.AddControl(Line("Open the list. Compare the enabled items with Unavailable."));
	page.AddControl(Line("Use Popup host to switch between window and desktop popups."));
	page.AddControl(colours);
	return page;
}

void ToggleLinkPointers(MarkupControl markup, HtmlControl html)
{
	PointerShape? shape = markup.LinkPointerShape == null ? PointerShape.Hand : null;
	markup.LinkPointerShape = shape;
	html.LinkPointerShape = shape;
	status.Text = shape == null ? "Links inherit the text cursor." : "Links request a hand.";
}

DropdownControl ColourList()
{
	var list = new DropdownControl("Colour")
	{
		Width = 32,
		Margin = new Margin(2, 1, 0, 0),
		ItemPointerShape = PointerShape.Hand
	};
	list.AddItem("Blue");
	list.AddItem(new DropdownItem("Unavailable") { IsEnabled = false });
	list.AddItem("Green");
	list.SelectedItemChanged += (_, item) => status.Text = $"Selected   {item?.Text}";
	return list;
}

static ScrollablePanelControl ResizePage()
{
	var page = Page();
	page.AddControl(Heading("Grid splitters"));
	page.AddControl(Line("Drag the vertical and horizontal lines between the cells."));
	var grid = new GridControl
	{
		Height = 5,
		Margin = new Margin(2, 0, 2, 0),
		ColumnGap = 1,
		RowGap = 1,
		ColumnSplitterPointerShape = PointerShape.ColumnResize,
		RowSplitterPointerShape = PointerShape.RowResize
	};
	grid.ColumnDefinitions.Add(GridLength.Star(1));
	grid.ColumnDefinitions.Add(GridLength.Star(1));
	grid.RowDefinitions.Add(GridLength.Star(1));
	grid.RowDefinitions.Add(GridLength.Star(1));
	grid.AddColumnSplitterAfter(0);
	grid.AddRowSplitterAfter(0);
	foreach (var name in new[] { "Northwest", "Northeast", "Southwest", "Southeast" })
		grid.AddControl(Line(name));
	page.AddControl(grid);
	page.AddControl(Heading("Table columns", top: 0));
	page.AddControl(Line("Drag a header divider down into a row. Release to reset the cursor."));
	var table = new TableControl
	{
		Height = 6,
		Margin = new Margin(2, 0, 2, 0),
		ColumnResizeEnabled = true,
		ReadOnly = false,
		ShowHeader = true,
		ColumnResizePointerShape = PointerShape.ColumnResize
	};
	table.AddColumn(new TableColumn("Region", TextJustification.Left, 19));
	table.AddColumn(new TableColumn("City", TextJustification.Left, 17));
	table.AddColumn(new TableColumn("Airport", TextJustification.Left, 15));
	table.AddRow("Ireland", "Dublin", "DUB");
	table.AddRow("Portugal", "Porto", "OPO");
	page.AddControl(table);
	return page;
}

static ScrollablePanelControl Page() => new()
{
	VerticalAlignment = VerticalAlignment.Fill,
	BackgroundColor = Palette.Page,
	ForegroundColor = Palette.Text
};

static MarkupControl Heading(string text, int top = 1) => new(new List<string> { $"[bold]{text}[/]" })
{
	Margin = new Margin(2, top, 2, 0),
	ForegroundColor = Palette.Accent
};

static MarkupControl Line(string text) => new(new List<string> { text })
{
	Margin = new Margin(2, 0, 2, 0),
	ForegroundColor = Palette.Text
};

static string RequestText(string? shape) => $"[bold]OSC 22[/]    {shape ?? "reset (terminal default)",-29}   Esc  Quit";

static class Palette
{
	internal static readonly Color Page = new(18, 27, 44);
	internal static readonly Color Strip = new(37, 52, 75);
	internal static readonly Color Text = new(222, 231, 245);
	internal static readonly Color Button = new(41, 81, 148);
	internal static readonly Color Accent = new(104, 222, 198);
}

// Observe the actual driver request, including resets, without guessing from the mouse position.
sealed class PointerDriver() : NetConsoleDriver(RenderMode.Buffer), IConsoleDriver
{
	internal event Action<string?>? Requested;

	/// <inheritdoc/>
	void IConsoleDriver.SetPointerShape(string? shape)
	{
		base.SetPointerShape(shape);
		Requested?.Invoke(shape);
	}
}
