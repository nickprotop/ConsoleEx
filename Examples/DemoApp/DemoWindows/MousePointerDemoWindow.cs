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
/// The mouse pointer over controls and over parts of them: every shape, a container's pointer and the controls
/// that keep or change it, links, menus and lists, and the edges that can be dragged.
/// </summary>
internal static class MousePointerDemoWindow
{
	private const int WindowWidth = 88;
	private const int WindowHeight = 30;
	private const int ShapeWidth = 26;
	private const int ShapesPerRow = 3;

	public static Window Create(ConsoleWindowSystem ws)
	{
		var header = Controls.Markup("[bold]Mouse pointer[/]  [dim]works in kitty, foot, Ghostty and Konsole[/]")
			.StickyTop()
			.WithMargin(1, 1, 1, 0)
			.Build();
		var hint = Controls.Markup("[dim]Try the title buttons, the edges and the corners of this window too | Esc: Close[/]")
			.StickyBottom()
			.WithMargin(1, 0, 1, 0)
			.Build();

		var tabs = Controls.TabControl()
			.AddTab("Shapes", ShapesPage())
			.AddTab("Links and lists", ListsPage())
			.AddTab("Drag", DragPage())
			.Fill()
			.Build();
		tabs.HeaderPointerShape = PointerShape.Hand;

		var window = new WindowBuilder(ws)
			.WithTitle("Mouse pointer")
			.WithSize(WindowWidth, WindowHeight)
			.Centered()
			.AddControls(header, tabs, hint)
			.OnKeyPressed((sender, e) =>
			{
				if (e.KeyInfo.Key != ConsoleKey.Escape) return;
				ws.CloseWindow((Window)sender!);
				e.Handled = true;
			})
			.Build();
		window.TitleButtonPointerShape = PointerShape.Hand;
		window.ResizePointersEnabled = true;
		ws.AddWindow(window);
		DemoTheme.ApplyThemeGradient(window, ws);
		return window;
	}

	private static ScrollablePanelControl ShapesPage()
	{
		var page = Page();
		page.AddControl(Title("Every shape", "move over a name"));
		foreach (var shapes in Enum.GetValues<PointerShape>().Chunk(ShapesPerRow))
		{
			var row = Controls.HorizontalGrid().WithAlignment(HorizontalAlignment.Left).WithMargin(2, 0, 2, 0);
			foreach (var shape in shapes)
			{
				var name = Controls.Button(shape.ToString()).WithWidth(ShapeWidth - 1).Build();
				name.PointerShape = shape;
				row.Column(col => col.Width(ShapeWidth).Add(name));
			}
			page.AddControl(row.Build());
		}

		page.AddControl(Title("From the container", "the panel below asks for the text cursor"));
		var inner = Controls.ScrollablePanel().WithMargin(2, 0, 2, 0).Build();
		inner.PointerShape = PointerShape.Text;
		inner.AddControl(Text("This text says nothing, so it has the panel's."));
		var keeps = Controls.Button("Says nothing: the panel's").WithMargin(2, 0, 0, 0).Build();
		var arrow = Controls.Button("Default: the normal arrow").WithMargin(2, 0, 0, 0).Build();
		arrow.PointerShape = PointerShape.Default;
		var hand = Controls.Button("Hand").WithMargin(2, 0, 0, 0).Build();
		hand.PointerShape = PointerShape.Hand;
		inner.AddControl(keeps);
		inner.AddControl(arrow);
		inner.AddControl(hand);
		page.AddControl(inner);
		return page;
	}

	private static ScrollablePanelControl ListsPage()
	{
		var status = Text("[dim]Nothing chosen yet.[/]");
		var page = Page();

		page.AddControl(Title("Links", "a hand by itself, nothing to set"));
		var markup = Text("The hand is only over [cyan underline][link=markup]the words of the link[/][/], not over the line.");
		markup.LinkClicked += (_, _) => status.Text = "The link in the markup was clicked.";
		page.AddControl(markup);
		var html = HtmlBuilder.Create()
			.WithContent("<p>The same in HTML, over <a href='html'>this link</a> only.</p>")
			.WithScrollbarVisibility(ScrollbarVisibility.Never)
			.WithHeight(1)
			.Build();
		html.Margin = new Margin(2, 0, 2, 0);
		html.LinkClicked += (_, _) => status.Text = "The link in the HTML was clicked.";
		page.AddControl(html);

		page.AddControl(Title("Menu", "a hand over what can be chosen"));
		var menu = Controls.Menu().Horizontal()
			.AddItem("File", file => file
				.AddItem("Open", () => status.Text = "Open was chosen.")
				.AddItem("Save", () => status.Text = "Save was chosen."))
			.AddItem("Help", () => status.Text = "Help was chosen.")
			.Build();
		menu.Margin = new Margin(2, 0, 2, 0);
		menu.ItemPointerShape = PointerShape.Hand;
		page.AddControl(menu);

		page.AddControl(Title("Dropdown", "not over the item that is disabled"));
		var dropdown = new DropdownControl("Color") { Margin = new Margin(2, 0, 2, 0), ItemPointerShape = PointerShape.Hand };
		dropdown.AddItem("Blue");
		dropdown.AddItem(new DropdownItem("Out of stock") { IsEnabled = false });
		dropdown.AddItem("Green");
		dropdown.SelectedItemChanged += (_, item) => status.Text = $"{item?.Text} was chosen.";
		page.AddControl(dropdown);

		page.AddControl(Title("Tabs"));
		page.AddControl(Text("The tab names above have a hand too."));
		status.Margin = new Margin(2, 2, 2, 0);
		page.AddControl(status);
		return page;
	}

	private static ScrollablePanelControl DragPage()
	{
		var page = Page();
		page.AddControl(Title("Splitters", "drag the lines between the cells"));
		var grid = new GridControl
		{
			Height = 7,
			Margin = new Margin(2, 0, 2, 0),
			ColumnGap = 1,
			RowGap = 1,
			ColumnSplitterPointerShape = PointerShape.ColumnResize,
			RowSplitterPointerShape = PointerShape.RowResize
		};
		for (int i = 0; i < 2; i++)
		{
			grid.ColumnDefinitions.Add(GridLength.Star(1));
			grid.RowDefinitions.Add(GridLength.Star(1));
		}
		grid.AddColumnSplitterAfter(0);
		grid.AddRowSplitterAfter(0);
		foreach (var name in new[] { "North west", "North east", "South west", "South east" })
			grid.AddControl(Text(name));
		page.AddControl(grid);

		page.AddControl(Title("Table columns", "drag an edge in the header"));
		var table = Controls.Table()
			.AddColumn("Book", TextJustification.Left, 26)
			.AddColumn("Author", TextJustification.Left, 20)
			.AddColumn("Year", TextJustification.Right, 8)
			.AddRow("Moby Dick", "Herman Melville", "1851")
			.AddRow("Dracula", "Bram Stoker", "1897")
			.AddRow("The Time Machine", "H. G. Wells", "1895")
			.Interactive()
			.WithColumnResize()
			.WithMargin(2, 0, 2, 0)
			.Build();
		table.ColumnResizePointerShape = PointerShape.ColumnResize;
		page.AddControl(table);
		return page;
	}

	private static ScrollablePanelControl Page() =>
		Controls.ScrollablePanel().WithVerticalAlignment(VerticalAlignment.Fill).Build();

	private static MarkupControl Title(string text, string? note = null) =>
		Controls.Markup($"[bold underline]{text}[/]" + (note == null ? "" : $"  [dim]{note}[/]")).WithMargin(1, 1, 1, 0).Build();

	private static MarkupControl Text(string text) =>
		Controls.Markup(text).WithMargin(2, 0, 2, 0).Build();
}
