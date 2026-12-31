// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Controls.StartMenu;
using SharpConsoleUI.Core;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Panel;

namespace SharpConsoleUI.Dialogs;

/// <summary>The entries of one open Start menu, and how the keys move over them.</summary>
/// <remarks>A page is a column of sections. The keys and the mouse see it as one list with one current entry.</remarks>
internal sealed class StartMenuContent
{
	private readonly record struct Entry(string Text, Action Run);

	private readonly ConsoleWindowSystem _windowSystem;
	private readonly StartMenuElement _element;
	private readonly Action _close;
	private readonly Window? _activeWindow;
	private readonly Color _background;
	private readonly Color _foreground;
	private readonly Color _highlightBackground;
	private readonly Color _highlightForeground;

	/// <summary>The sections of the page that is showing, from top to bottom.</summary>
	private readonly List<ListControl> _sections = new();
	private ScrollablePanelControl? _page;
	private NavigationView? _sidebar;

	/// <param name="windowSystem">The window system the menu belongs to.</param>
	/// <param name="element">The Start element with the options and the actions.</param>
	/// <param name="close">Closes the menu. Called before an entry does its work.</param>
	public StartMenuContent(ConsoleWindowSystem windowSystem, StartMenuElement element, Action close)
	{
		_windowSystem = windowSystem;
		_element = element;
		_close = close;
		// Now, because the menu itself is the active window as soon as it is open.
		_activeWindow = windowSystem.WindowStateService.ActiveWindow;

		var options = element.Options;
		var theme = windowSystem.Theme;
		_background = ColorResolver.ResolveStartMenuBackground(options.BackgroundColor, theme);
		_foreground = ColorResolver.ResolveStartMenuForeground(options.ForegroundColor, theme);
		_highlightBackground = ColorResolver.ResolveStartMenuHighlightBackground(options.HighlightBackgroundColor, theme);
		_highlightForeground = ColorResolver.ResolveStartMenuHighlightForeground(options.HighlightForegroundColor, theme);
	}

	/// <summary>The background of the menu.</summary>
	public Color Background => _background;

	/// <summary>The text color of the menu.</summary>
	public Color Foreground => _foreground;

	#region Pages

	/// <summary>Builds the menu with a side bar: one page for each category.</summary>
	public IWindowControl BuildWithSidebar()
	{
		var options = _element.Options;
		var view = new NavigationView
		{
			ShowContentHeader = false,
			ContentBorderStyle = BorderStyle.None,
			ContentBackgroundColor = Color.Transparent,
			ContentPadding = new Padding(1, 0, 1, 0),
			VerticalAlignment = VerticalAlignment.Fill
		};

		if (options.SidebarStyle == StartMenuSidebarStyle.IconRail)
		{
			view.PaneDisplayMode = NavigationViewDisplayMode.Compact;
			view.CompactPaneWidth = ControlDefaults.StartMenuCompactPaneWidth;
		}
		else
		{
			view.PaneDisplayMode = NavigationViewDisplayMode.Expanded;
			view.NavPaneWidth = ControlDefaults.StartMenuExpandedPaneWidth;
		}

		bool useIcons = options.SidebarStyle != StartMenuSidebarStyle.TextLabel;
		void AddPage(string name, string? icon, Action<ScrollablePanelControl> fill)
		{
			var item = view.AddItem(name, icon: useIcons ? icon : null);
			view.SetItemContent(item, panel =>
			{
				_sections.Clear();
				_page = panel;
				fill(panel);
			});
		}

		_sidebar = view;
		AddPage("All", ControlDefaults.StartMenuAllIcon, FillAll);
		if (options.ShowWindowList && ListedWindows().Count > 0)
			AddPage("Windows", ControlDefaults.StartMenuWindowsIcon, panel => AddWindows(panel, title: null));
		if (options.ShowSystemCategory)
			AddPage("System", ControlDefaults.StartMenuSystemIcon, FillSystem);
		if (_windowSystem.PluginStateService.CurrentState.LoadedPluginCount > 0)
			AddPage("Plugins", ControlDefaults.StartMenuPluginsIcon, panel => AddSection(panel, null, PluginEntries()));
		if (_element.GetActions().Count > 0)
			AddPage("Actions", ControlDefaults.StartMenuActionsIcon, AddActions);
		foreach (var category in options.Categories.OrderBy(c => c.Order))
			AddPage(category.Name, category.Icon, panel => category.ContentFactory?.Invoke(panel));

		view.SelectedIndex = 0;
		return view;
	}

	/// <summary>Builds the menu as one column: everything, and the categories of the application below it.</summary>
	public IWindowControl BuildSingleColumn()
	{
		var panel = new ScrollablePanelControl
		{
			BorderStyle = BorderStyle.None,
			Padding = new Padding(1, 0, 1, 0),
			VerticalAlignment = VerticalAlignment.Fill
		};
		_page = panel;
		FillAll(panel);
		foreach (var category in _element.Options.Categories.OrderBy(c => c.Order))
		{
			panel.AddControl(new RuleControl { Title = category.Name, BorderStyle = BorderStyle.Single });
			category.ContentFactory?.Invoke(panel);
		}
		return panel;
	}

	private void FillAll(ScrollablePanelControl panel)
	{
		var options = _element.Options;
		if (options.ShowSystemCategory)
		{
			AddSection(panel, null, [
				new("Change Theme...", () => ThemeSelectorDialog.Show(_windowSystem)),
				new("Settings...", () => SettingsDialog.Show(_windowSystem)),
				new("About...", () => AboutDialog.Show(_windowSystem))]);
		}

		if (_windowSystem.PluginStateService.CurrentState.LoadedPluginCount > 0)
			AddSection(panel, "Plugins", PluginEntries());
		if (options.ShowWindowList)
			AddWindows(panel, "Windows");
		AddActions(panel);
	}

	private void FillSystem(ScrollablePanelControl panel)
	{
		var performance = _windowSystem.Performance;
		string OnOff(bool on) => on ? "ON" : "OFF";

		AddSection(panel, null, [
			new("Change Theme...", () => ThemeSelectorDialog.Show(_windowSystem)),
			new("Settings...", () => SettingsDialog.Show(_windowSystem))]);
		AddSection(panel, "Performance", [
			new($"Toggle Metrics [{OnOff(performance.IsPerformanceMetricsEnabled)}]",
				() => performance.SetPerformanceMetrics(!performance.IsPerformanceMetricsEnabled)),
			new($"Toggle Frame Limiting [{OnOff(performance.IsFrameRateLimitingEnabled)}]",
				() => performance.SetFrameRateLimiting(!performance.IsFrameRateLimitingEnabled)),
			new("Set Target FPS...", () => PerformanceDialog.Show(_windowSystem))]);
		AddSection(panel, "Info", [new("About...", () => AboutDialog.Show(_windowSystem))]);
	}

	/// <summary>The actions without a category first, then a section for each category.</summary>
	private void AddActions(ScrollablePanelControl panel)
	{
		var categories = _element.GetActions()
			.GroupBy(action => string.IsNullOrWhiteSpace(action.Category) ? null : action.Category)
			.OrderBy(category => category.Key != null)
			.ThenBy(category => category.Min(action => action.Order));
		foreach (var category in categories)
			AddSection(panel, category.Key ?? "User Actions", category
				.OrderBy(action => action.Order)
				.Select(action => new Entry(action.Name, action.Callback)));
	}

	private void AddWindows(ScrollablePanelControl panel, string? title)
	{
		AddSection(panel, title, ListedWindows().Select((window, index) => new Entry(
			// A title is plain text in the title bar of its window, so its brackets are no markup here either.
			StartMenuStyleHelper.FormatWindowItem(Parsing.MarkupParser.Escape(window.Title), index,
				window.State == WindowState.Minimized, ReferenceEquals(window, _activeWindow)),
			() =>
			{
				_windowSystem.SetActiveWindow(window);
				if (window.State == WindowState.Minimized)
					window.State = WindowState.Normal;
			})));
	}

	/// <summary>The windows of the task bar, in its order.</summary>
	private List<Window> ListedWindows() => _windowSystem.Windows.Values
		.Where(window => window.ParentWindow == null && window.ShowInTaskbar)
		.OrderBy(window => window.CreationOrder)
		.ToList();

	private IEnumerable<Entry> PluginEntries()
	{
		var plugins = _windowSystem.PluginStateService;
		foreach (var plugin in plugins.LoadedPlugins)
		{
			foreach (var window in plugin.GetWindows())
			{
				yield return new(window.Name, () =>
				{
					if (plugins.CreateWindow(window.Name) is not { } created) return;
					_windowSystem.AddWindow(created);
					_windowSystem.SetActiveWindow(created);
				});
			}
			foreach (var provider in plugin.GetActionProviders())
				foreach (var action in provider.GetAvailableActions())
					yield return new(action.Name, () => plugins.ExecutePluginAction(provider.ProviderName, action.Name, context: null));
		}
	}

	#endregion

	#region Sections

	private void AddSection(ScrollablePanelControl panel, string? title, IEnumerable<Entry> entries)
	{
		var section = new ListControl
		{
			ActivateOnSingleClick = true,
			BackgroundColor = Color.Transparent,
			FocusedBackgroundColor = Color.Transparent,
			ForegroundColor = _foreground,
			FocusedForegroundColor = _foreground,
			HighlightBackgroundColor = _highlightBackground,
			HighlightForegroundColor = _highlightForeground,
			Margin = new Margin(0, 0, 0, 1)
		};
		foreach (var entry in entries)
			section.AddItem(new ListItem(entry.Text) { Tag = entry.Run });
		if (section.Items.Count == 0) return;
		// The page scrolls, not each section in it.
		section.MaxVisibleItems = section.Items.Count;

		section.ItemActivated += (_, item) =>
		{
			if (item.Tag is not Action run) return;
			_close();
			run();
		};
		section.SelectedIndexChanged += (_, index) =>
		{
			if (index < 0) return;
			foreach (var other in _sections)
				if (!ReferenceEquals(other, section)) other.SelectedIndex = -1;
		};
		// A list shows hover only with the focus, and nothing gives it one until a key asks for it.
		section.ItemHovered += (_, index) =>
		{
			if (index >= 0) MoveTo(section, index, FocusReason.Mouse);
		};

		if (title != null)
			panel.AddControl(new RuleControl { Title = title, BorderStyle = BorderStyle.Single });
		panel.AddControl(section);
		_sections.Add(section);
	}

	private static void MoveTo(ListControl section, int index, FocusReason reason)
	{
		section.SelectedIndex = index;
		section.GetParentWindow()?.FocusManager.SetFocus(section, reason);
	}

	#endregion

	#region Keys

	/// <summary>Moves to the first entry, for a menu that has no side bar to start from.</summary>
	public void FocusFirstEntry()
	{
		if (_sidebar == null && _sections.Count > 0)
			MoveTo(_sections[0], 0, FocusReason.Programmatic);
	}

	/// <summary>Lights an entry as soon as its section has the focus, and none while the side bar has it.</summary>
	public void OnFocusChanged(object? sender, FocusChangedEventArgs e)
	{
		if (e.Current is ListControl section && _sections.Contains(section))
		{
			if (section.SelectedIndex < 0) section.SelectedIndex = 0;
		}
		else if (_sidebar != null && ReferenceEquals(e.Current, _sidebar.NavScrollPanel))
		{
			foreach (var other in _sections) other.SelectedIndex = -1;
		}
	}

	/// <summary>Takes the keys that cross from the side bar to the entries, and from section to section.</summary>
	/// <returns>True when the key is used up.</returns>
	public bool ProcessKey(ConsoleKeyInfo key, IWindowControl? focused)
	{
		if (key.Modifiers != 0 || _sections.Count == 0) return false;

		if (_sidebar != null && ReferenceEquals(focused, _sidebar.NavScrollPanel))
		{
			if (key.Key is not (ConsoleKey.RightArrow or ConsoleKey.Enter)) return false;
			Go(_sections[0], 0);
			return true;
		}

		if (focused is not ListControl section) return false;
		int at = _sections.IndexOf(section);
		if (at < 0) return false;
		int last = section.Items.Count - 1;

		switch (key.Key)
		{
			case ConsoleKey.DownArrow:
				if (section.SelectedIndex < last) Go(section, section.SelectedIndex + 1);
				else if (at + 1 < _sections.Count) Go(_sections[at + 1], 0);
				return true;
			case ConsoleKey.UpArrow:
				if (section.SelectedIndex > 0) Go(section, section.SelectedIndex - 1);
				else if (at > 0) Go(_sections[at - 1], _sections[at - 1].Items.Count - 1);
				return true;
			case ConsoleKey.Home:
				Go(_sections[0], 0);
				return true;
			case ConsoleKey.End:
				Go(_sections[^1], _sections[^1].Items.Count - 1);
				return true;
			case ConsoleKey.LeftArrow when _sidebar != null:
				section.GetParentWindow()?.FocusManager.SetFocus(_sidebar.NavScrollPanel, FocusReason.Keyboard);
				return true;
			default:
				return false;
		}
	}

	private void Go(ListControl section, int index)
	{
		MoveTo(section, index, FocusReason.Keyboard);
		_page?.ScrollChildRegionIntoView(section, index, 1);
	}

	#endregion
}
