using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace DemoApp.DemoWindows;

/// <summary>
/// A command palette with commands, disabled ones, files that take a moment to load and themes to preview, and the same
/// palette inside the window or in a color role.
/// </summary>
public static class CommandPaletteWindow
{
	private const int WindowWidth = 92;
	private const int WindowHeight = 26;
	private const int FileLoadMs = 700;

	public static Window Create(ConsoleWindowSystem ws)
	{
		var log = Controls.Markup("[dim]What you choose appears here.[/]").WithMargin(1, 0, 1, 0).Build();
		var lines = new List<string>();
		void Say(string text)
		{
			lines.Insert(0, $"[dim]{DateTime.Now:HH:mm:ss}[/]  {text}");
			log.SetContent(lines);
		}

		string themeBefore = string.Empty;
		var palette = Controls.CommandPalette()
			.WithPlaceholder("Type a command, / for files, # for themes")
			.AddItems(Commands(Say))
			.AddSource("/", "files", LoadFiles)
			.AddSource("#", "themes", () => ws.ThemeRegistryService.GetAvailableThemeNames().Select(name => new PaletteItem(name) { Tag = "theme" }))
			.OnSelectionChanged((_, item) =>
			{
				// Moving through the themes shows each one, and leaving them brings yours back
				string theme = item?.Tag is "theme" ? item.Text : themeBefore;
				if (ws.Theme.Name != theme) ws.ThemeStateService.SwitchTheme(theme);
			})
			.OnItemChosen((_, item) => Say($"Chosen: [bold]{SharpConsoleUI.Parsing.MarkupParser.Escape(item.Text)}[/]"))
			.OnClosed((_, item) =>
			{
				if (item?.Tag is not "theme" && ws.Theme.Name != themeBefore) ws.ThemeStateService.SwitchTheme(themeBefore);
				if (item == null) Say("[dim]Closed without a choice[/]");
			})
			.Build();

		Window window = null!;
		void Open(Action open, ColorRole role = ColorRole.Default, bool ownColors = false)
		{
			// Null gives a color back to the role or the theme. The text is not set: it is made readable on the background.
			palette.BackgroundColor = ownColors ? new Color(40, 16, 48) : null;
			palette.HighlightBackgroundColor = ownColors ? new Color(140, 50, 150) : null;
			palette.MatchColor = ownColors ? Color.Gold1 : null;
			palette.BorderColor = ownColors ? new Color(200, 110, 210) : null;
			themeBefore = ws.Theme.Name;
			palette.ColorRole = role;
			open();
		}

		var buttons = Controls.Toolbar().WithSpacing(1)
			.AddButton("Open (Ctrl+P)", (_, _) => Open(() => palette.Open(ws)))
			.AddButton("In this window", (_, _) => Open(() => palette.Open(window)))
			.AddButton("In a role", (_, _) => Open(() => palette.Open(ws), ColorRole.Success))
			.AddButton("Own colors", (_, _) => Open(() => palette.Open(ws), ownColors: true))
			.AddButton("Pick a branch", async (_, _) =>
			{
				var branch = await new CommandPalette
				{
					Items = new[] { "main", "release/2.18", "fix/table-rows", "feature/palette" }.Select(name => new PaletteItem(name) { Icon = "◦" }).ToList(),
					Placeholder = "Switch to branch",
					ShowFooter = false
				}.PickAsync(ws);
				ws.EnqueueOnUIThread(() => Say(branch == null ? "[dim]No branch picked[/]" : $"Branch: [bold]{branch.Text}[/]"));
			})
			.WithMargin(1, 0, 1, 1)
			.Build();

		window = new WindowBuilder(ws)
			.WithTitle("Command Palette")
			.WithSize(WindowWidth, WindowHeight)
			.Centered()
			.AddControl(Controls.Markup()
				.AddLine("One box to find a command and run it. Type a few letters of it: [bold]cob[/], [bold]git push[/], [bold]quit[/].")
				.AddLine("[dim]What you chose last comes first. The arrows move the list while you type.[/]")
				.WithMargin(1, 1, 1, 1).Build())
			.AddControl(buttons)
			.AddControl(Controls.RuleBuilder().WithTitle("Log").Build())
			.AddControl(log)
			.BuildAndShow();

		window.KeyPressed += (_, e) =>
		{
			if (e.KeyInfo is { Key: ConsoleKey.P, Modifiers: ConsoleModifiers.Control })
				Open(() => palette.Open(ws));
			else if (e.KeyInfo.Key == ConsoleKey.Escape)
				ws.CloseWindow(window);
			else return;
			e.Handled = true;
		};
		return window;
	}

	private static IEnumerable<PaletteItem> Commands(Action<string> say)
	{
		PaletteItem Item(string icon, string category, string text, string? shortcut = null, string? description = null, string? keywords = null, int priority = 0) =>
			new(text, () => say($"Ran [bold]{text}[/]"))
			{
				Icon = icon, Category = category, Shortcut = shortcut, Description = description, Keywords = keywords, Priority = priority
			};

		yield return Item("▸", "File", "New file", "Ctrl+N");
		yield return Item("▸", "File", "Open file…", "Ctrl+O");
		yield return Item("▸", "File", "Save", "Ctrl+S", priority: 10);
		yield return Item("▸", "File", "Save all", "Ctrl+Shift+S");
		yield return Item("▸", "File", "Close tab", "Ctrl+W");
		yield return Item("▸", "File", "Exit", "Ctrl+Q", keywords: "quit leave");
		yield return Item("±", "Edit", "Find in files", "Ctrl+Shift+F", "Searches the whole project", "grep search");
		yield return Item("±", "Edit", "Replace…", "Ctrl+H");
		yield return Item("±", "Edit", "Format document", "Alt+Shift+F");
		yield return Item("±", "Edit", "Toggle comment", "Ctrl+/");
		yield return Item("⌂", "View", "Toggle side panel", "Ctrl+B");
		yield return Item("⌂", "View", "Toggle word wrap", "Alt+Z");
		yield return Item("⌂", "View", "Zoom in", "Ctrl++");
		yield return Item("◆", "Git", "Commit…", "Ctrl+Enter", priority: 5);
		yield return Item("◆", "Git", "Check out branch…");
		yield return Item("◆", "Git", "Push", description: "Sends your commits to origin");
		yield return Item("◆", "Git", "Pull");
		yield return new PaletteItem("Merge…", () => { })
		{
			Icon = "◆", Category = "Git", IsEnabled = false, DisabledReason = "Commit or stash your changes first"
		};
		yield return Item("■", "Build", "Build project", "F6", priority: 8);
		yield return Item("■", "Build", "Run tests", "F7");
		yield return Item("■", "Build", "Clean");
		yield return new PaletteItem("Stop build", () => { }) { Icon = "■", Category = "Build", Shortcut = "F4", IsEnabled = false, DisabledReason = "No build is running" };
		yield return Item("○", "Help", "Έναρξη ξενάγησης", description: "Accents and case do not matter: type εναρξη");
		yield return Item("○", "Help", "About");
	}

	/// <summary>The files of the application's folder, after a moment, as from a slow disk or a server.</summary>
	private static async Task<IReadOnlyList<PaletteItem>> LoadFiles(CancellationToken token)
	{
		await Task.Delay(FileLoadMs, token);
		return Directory.EnumerateFiles(AppContext.BaseDirectory).Select(Path.GetFileName).OfType<string>().OrderBy(name => name)
			.Select(name => new PaletteItem(name) { Icon = "·", Category = Path.GetExtension(name).TrimStart('.') }).ToList();
	}
}
