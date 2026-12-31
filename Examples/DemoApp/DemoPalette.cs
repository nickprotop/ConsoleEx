using DemoApp.DemoWindows;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;

namespace DemoApp;

/// <summary>The palette of the demo itself, on the desktop from anywhere: every page, the themes and a few commands.</summary>
internal static class DemoPalette
{
	/// <summary>Builds the palette. The pages are those of the launcher, asked for each time it opens.</summary>
	public static CommandPalette Create(ConsoleWindowSystem ws, Action openLauncher)
	{
		var palette = Controls.CommandPalette()
			.WithPlaceholder("Find a demo page, or type # for themes")
			.WithItems(Items)
			.Build();
		AddThemes(palette, ws);
		return palette;

		IEnumerable<PaletteItem> Items()
		{
			foreach (var page in LauncherWindow.Pages)
				yield return new PaletteItem(page.Name, () => LauncherWindow.LaunchByName(ws, page.Name)) { Category = page.Group, Description = page.Description };
			yield return new PaletteItem("Launcher", openLauncher) { Category = "Demo", Shortcut = "Ctrl+L" };
			yield return new PaletteItem("Exit", () => ws.Shutdown()) { Category = "Demo", Shortcut = "Ctrl+Q", Keywords = "quit" };
		}
	}

	/// <summary>
	/// Adds the themes behind "#". Moving through them shows each one; leaving them, or closing without a choice, brings
	/// the one before back.
	/// </summary>
	public static void AddThemes(CommandPalette palette, ConsoleWindowSystem ws)
	{
		var themes = new object();
		string? before = null;

		void Switch(string name)
		{
			if (ws.Theme.Name != name) ws.ThemeStateService.SwitchTheme(name);
		}

		palette.AddSource(new PaletteSource(() => ws.ThemeRegistryService.GetAvailableThemeNames().Select(name => new PaletteItem(name) { Tag = themes }))
		{
			Prefix = "#",
			Name = "themes"
		});
		palette.SelectionChanged += (_, item) =>
		{
			if (item?.Tag == themes)
			{
				before ??= ws.Theme.Name;
				Switch(item.Text);
			}
			else if (before != null)
			{
				Switch(before);
				before = null;
			}
		};
		palette.Closed += (_, item) =>
		{
			if (before != null && item?.Tag != themes) Switch(before);
			before = null;
		};
	}
}
