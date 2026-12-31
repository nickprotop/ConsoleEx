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
using SharpConsoleUI.Controls.StartMenu;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Panel;

namespace SharpConsoleUI.Dialogs;

/// <summary>
/// Provides Start menu dialog functionality using a NavigationView-based panel.
/// The Start menu is a non-movable, non-resizable window with rounded border that
/// hosts a NavigationView for category switching and closes on deactivation.
/// </summary>
public static class StartMenuDialog
{
	// Two calls right after each other are one: a double click, or the shortcut held down
	private static readonly TimeSpan DebounceInterval = TimeSpan.FromMilliseconds(ControlDefaults.DefaultDebounceMs);

	/// <summary>
	/// Shows the Start menu for the given element.
	/// If the Start menu is already open, it will be closed (toggle behavior).
	/// </summary>
	/// <param name="windowSystem">The window system to show the dialog in.</param>
	/// <param name="element">The StartMenuElement that owns this menu's configuration.</param>
	public static void Show(ConsoleWindowSystem windowSystem, StartMenuElement element)
	{
		var now = DateTime.Now;
		if (now - element.LastToggled < DebounceInterval)
		{
			return;
		}
		element.LastToggled = now;

		// Toggle: close existing start menu window if open
		var existing = element.MenuWindow;
		if (existing != null)
		{
			existing.Close(force: true);
			element.MenuWindow = null;
			return;
		}

		// Over a dialog it would be in front of it, and take neither a key nor a click
		if (windowSystem.ModalStateService.IsActivationBlocked(new Window(windowSystem))) return;

		var menuOpts = element.Options;
		var showIcons = menuOpts.ShowIcons;

		// Build header markup
		var appName = menuOpts.AppName ?? "SharpConsoleUI";
		var libVersion = typeof(ConsoleWindowSystem).Assembly.GetName().Version;
		var appVersion = menuOpts.AppVersion
			?? (libVersion != null ? $"{libVersion.Major}.{libVersion.Minor}.{libVersion.Build}" : "0.0.1");
		var headerLabel = new MarkupControl(
			StartMenuStyleHelper.FormatAppHeaderLines(appName, appVersion, showIcons, menuOpts.HeaderIcon));
		headerLabel.Margin = new Margin(1, 0, 1, 0);

		// Build header rule separator
		var headerRule = new RuleControl { BorderStyle = BorderStyle.Single };

		var content = new StartMenuContent(windowSystem, element, () => CloseStartMenu(windowSystem, element));
		bool hasSidebar = menuOpts.Layout != StartMenuLayout.SingleColumn;
		var body = hasSidebar ? content.BuildWithSidebar() : content.BuildSingleColumn();

		// Build bottom bar: exit (left) | extensions | info (right) — single line
		var bottomSeparator = new RuleControl
		{
			BorderStyle = BorderStyle.Single,
			VerticalAlignment = VerticalAlignment.Bottom
		};

		var exitIcon = showIcons ? $"{ControlDefaults.StartMenuExitIcon} " : "";
		var exitButton = new ButtonControl
		{
			Text = $"{exitIcon}Exit",
			ButtonBorder = ButtonBorderStyle.None
		};
		exitButton.Click += (_, _) =>
		{
			CloseStartMenu(windowSystem, element);
			windowSystem.DesktopPortalService.DismissAllPortals();
			windowSystem.Shutdown(0);
		};

		// Info text (right-aligned via spacer)
		var themeName = windowSystem.Theme?.Name ?? "Default";
		var windowCount = windowSystem.Windows.Values.Count(w => w.ParentWindow == null && w.ShowInTaskbar);
		var pluginCount = windowSystem.PluginStateService.CurrentState.LoadedPluginCount;
		var infoText = $"[dim]{themeName} | W:{windowCount} P:{pluginCount}[/]";

		// Append custom info items
		foreach (var extraItem in menuOpts.InfoStripItems)
			infoText += $" | {extraItem}";

		var infoLabel = new MarkupControl(new List<string> { infoText });

		// Bottom toolbar: exit left, spacer, info right
		var bottomBar = new ToolbarControl
		{
			VerticalAlignment = VerticalAlignment.Bottom,
			ShowAboveLine = false,
			ShowBelowLine = false
		};
		bottomBar.AddItem(exitButton);
		bottomBar.AddItem(new SeparatorControl());

		// Add any custom bottom bar items from extensions
		foreach (var barItem in menuOpts.BottomBarItems)
			bottomBar.AddItem(barItem);

		bottomBar.AddItem(infoLabel);

		// Compute size explicitly — NavigationView.GetLogicalContentSize() is unreliable
		// before content is laid out, so compute from sidebar + content widths directly.
		int borderOverhead = 2; // left + right window border
		int sidebarWidth = !hasSidebar ? 0
			: menuOpts.SidebarStyle == StartMenuSidebarStyle.IconRail
				? ControlDefaults.StartMenuCompactPaneWidth
				: ControlDefaults.StartMenuExpandedPaneWidth;
		int splitterWidth = hasSidebar ? 1 : 0;
		int menuWidth = sidebarWidth + splitterWidth + ControlDefaults.StartMenuContentPanelWidth + borderOverhead;
		int menuHeight = Math.Min(
			headerLabel.GetLogicalContentSize().Height
				+ 1 // header rule
				+ ControlDefaults.StartMenuMaxHeight
				+ 1 // bottom separator
				+ 1 // bottom bar (single line)
				+ borderOverhead,
			windowSystem.DesktopDimensions.Height);

		var desktopUpperLeft = windowSystem.DesktopUpperLeft;
		var desktopBottomRight = windowSystem.DesktopBottomRight;
		int availableWidth = desktopBottomRight.X + 1 - desktopUpperLeft.X;
		int availableHeight = desktopBottomRight.Y + 1 - desktopUpperLeft.Y;
		var screenBounds = new Rectangle(0, 0, availableWidth, availableHeight);

		// Get start menu element bounds from the element itself
		bool isBottom = element.IsInBottomPanel;
		var elBounds = element.GetBounds();
		var startBounds = elBounds.HasValue
			? new System.Drawing.Rectangle(elBounds.Value.x, 0, elBounds.Value.width, 1)
			: new System.Drawing.Rectangle(0, 0, 8, 1); // fallback

		var placement = isBottom
			? PortalPlacement.AboveOrBelow
			: PortalPlacement.BelowOrAbove;

		// The panel is the row just outside the desktop: below its last one, or above its first
		var anchorInDesktop = new Rectangle(
			startBounds.X, isBottom ? availableHeight : -1,
			startBounds.Width, 1);

		var posResult = PortalPositioner.Calculate(new PortalPositionRequest(
			Anchor: anchorInDesktop,
			ContentSize: new System.Drawing.Size(menuWidth, menuHeight),
			ScreenBounds: screenBounds,
			Placement: placement));

		// Build the start menu window
		var builder = new WindowBuilder(windowSystem)
			.WithName("StartMenu")
			.WithBorderStyle(BorderStyle.Rounded)
			.HideTitle()
			.HideTitleButtons()
			.Movable(false)
			.Resizable(false)
			.WithAlwaysOnTop()
			.ShowInTaskbar(false)
			.WithBounds(posResult.Bounds.X, posResult.Bounds.Y, posResult.Bounds.Width, posResult.Bounds.Height)
			.WithBackgroundColor(content.Background)
			.WithForegroundColor(content.Foreground);

		if (menuOpts.BackgroundGradient != null)
			builder.WithBackgroundGradient(menuOpts.BackgroundGradient.Gradient, menuOpts.BackgroundGradient.Direction);

		builder
			.AddControl(headerLabel)
			.AddControl(headerRule)
			.AddControl(body)
			.AddControl(bottomSeparator)
			.AddControl(bottomBar)
			.WithCloseOnDeactivate()
			.OnKeyPressed((_, e) =>
			{
				if (e.KeyInfo.Key != ConsoleKey.Escape) return;
				CloseStartMenu(windowSystem, element);
				e.Handled = true;
			});

		var window = builder.Build();
		// A left press elsewhere deactivates the menu, which closes it. The other buttons deactivate nothing.
		void CloseOnPressOutside(object? sender, Events.MouseEventArgs e)
		{
			if (element.MenuWindow is not { } open
				|| !e.HasAnyFlag(Drivers.MouseFlags.Button2Pressed, Drivers.MouseFlags.Button3Pressed)) return;
			var desktop = windowSystem.DesktopUpperLeft;
			var bounds = new Rectangle(open.Left + desktop.X, open.Top + desktop.Y, open.Width, open.Height);
			if (!bounds.Contains(e.Position)) CloseStartMenu(windowSystem, element);
		}
		windowSystem.PreviewMouseEvent += CloseOnPressOutside;

		// What the menu shows was read when it opened: with other options or another theme it opens again
		void Reopen()
		{
			if (!ReferenceEquals(element.MenuWindow, window)) return;
			CloseStartMenu(windowSystem, element);
			element.LastToggled = DateTime.MinValue;
			Show(windowSystem, element);
		}
		void OnOptionsChanged(object? sender, EventArgs e) => Reopen();
		void OnThemeChanged(object? sender, Core.ThemeChangedEventArgs e) =>
			windowSystem.EnqueueOnUIThread(Reopen, "startMenu.theme");
		menuOpts.OptionsChanged += OnOptionsChanged;
		windowSystem.ThemeStateService.ThemeChanged += OnThemeChanged;

		window.PreviewKeyPressed += (_, e) =>
			e.Handled = content.ProcessKey(e.KeyInfo, window.FocusManager.FocusedControl as IWindowControl);
		window.FocusManager.FocusChanged += content.OnFocusChanged;
		window.OnClosed += (_, _) =>
		{
			menuOpts.OptionsChanged -= OnOptionsChanged;
			windowSystem.ThemeStateService.ThemeChanged -= OnThemeChanged;
			windowSystem.PreviewMouseEvent -= CloseOnPressOutside;
			element.MenuWindow = null;
		};

		// Known before it is added, so the deactivation can find it
		element.MenuWindow = window;
		windowSystem.AddWindow(window, activateWindow: true);
		content.FocusFirstEntry();
	}

	#region Helpers

	/// <summary>
	/// Closes the start menu window if it is open.
	/// </summary>
	private static void CloseStartMenu(ConsoleWindowSystem windowSystem, StartMenuElement element)
	{
		var smw = element.MenuWindow;
		if (smw != null)
		{
			smw.Close(force: true);
			element.MenuWindow = null;
		}
	}

	#endregion
}
