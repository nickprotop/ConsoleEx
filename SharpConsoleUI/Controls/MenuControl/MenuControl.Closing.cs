// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Drawing;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;

namespace SharpConsoleUI.Controls;

/// <summary>What closes the menus. One rule: a press anywhere outside them, or the menu losing its place.</summary>
public partial class MenuControl
{
	// What is listened to while the menus are in use; null while they are not. Remembered, since a menu
	// being removed can no longer find it.
	private ConsoleWindowSystem? _watchedSystem;
	private Window? _watchedWindow;

	/// <summary>Starts listening for what closes the menus. Safe to call for every dropdown that opens.</summary>
	private void StartWatching()
	{
		var system = Container?.GetConsoleWindowSystem;
		var window = this.GetParentWindow();
		if (_isWatching && ReferenceEquals(system, _watchedSystem) && ReferenceEquals(window, _watchedWindow)) return;

		StopWatching();
		_isWatching = true;
		LostFocus += OnPlaceLost;
		PropertyChanged += OnOwnPropertyChanged;

		_watchedSystem = system;
		if (system != null) system.PreviewMouseEvent += OnAnyMouseEvent;

		_watchedWindow = window;
		if (window == null) return;
		window.PopupOwners.Add(this);
		window.UnhandledMouseClick += OnWindowUnhandledMouseClick;
		window.Deactivated += OnPlaceLost;
		window.OnResize += OnPlaceLost;
		window.StateChanged += OnPlaceLost;
	}

	private bool _isWatching;

	private void StopWatching()
	{
		if (!_isWatching) return;
		_isWatching = false;
		LostFocus -= OnPlaceLost;
		PropertyChanged -= OnOwnPropertyChanged;

		if (_watchedSystem != null) _watchedSystem.PreviewMouseEvent -= OnAnyMouseEvent;
		_watchedSystem = null;

		if (_watchedWindow == null) return;
		_watchedWindow.PopupOwners.Remove(this);
		_watchedWindow.UnhandledMouseClick -= OnWindowUnhandledMouseClick;
		_watchedWindow.Deactivated -= OnPlaceLost;
		_watchedWindow.OnResize -= OnPlaceLost;
		_watchedWindow.StateChanged -= OnPlaceLost;
		_watchedWindow = null;
	}

	void IPopupOwner.ClosePopup() => CloseAllMenus();

	private void OnPlaceLost(object? sender, EventArgs args) => CloseAllMenus();

	private void OnOwnPropertyChanged(object? sender, PropertyChangedEventArgs args)
	{
		if (!Visible || !_enabled) CloseAllMenus();
	}

	/// <summary>Sees every mouse event before anything else does, also those that never reach this window.</summary>
	private void OnAnyMouseEvent(object? sender, MouseEventArgs args)
	{
		// A drag repeats its button in every movement, and may well leave the menu on its way to an item.
		if (args.HasFlag(MouseFlags.ReportMousePosition)) return;

		bool left = args.HasFlag(MouseFlags.Button1Pressed)
			|| (args.HasFlag(MouseFlags.Button1Clicked) && !args.HasFlag(MouseFlags.Button1Released));
		if (left && _pressedItem != null) return; // the repeated press of a button held since it was on the menu
		bool other = args.HasAnyFlag(MouseFlags.Button2Pressed, MouseFlags.Button3Pressed);
		if (other || (left && !IsOnMenu(args.Position))) CloseAllMenus();
	}

	/// <summary>A click the window reports itself, for a host that has no window system to ask.</summary>
	private void OnWindowUnhandledMouseClick(object? sender, MouseEventArgs args)
	{
		// The menu answers a press on itself.
		if (!ReferenceEquals((sender as Window)?.EventDispatcher?.LeftPressTarget, this)) CloseAllMenus();
	}

	/// <summary>Whether a cell of the screen shows an item of the bar or any part of an open dropdown.</summary>
	private bool IsOnMenu(Point screen)
	{
		var origin = ScreenOrigin();
		int x = screen.X - origin.X, y = screen.Y - origin.Y;
		if (_openDropdowns.Any(dropdown => dropdown.Contains(x, y))) return true;
		lock (_menuLock) { return _items.Any(item => item.Bounds.Contains(x, y)); }
	}

	/// <summary>The screen cell that the bounds of the items and dropdowns are counted from.</summary>
	private Point ScreenOrigin()
	{
		for (object? host = Container; host != null; host = (host as IWindowControl)?.Container)
			if (host is Core.DesktopPortalContainer desktop) return desktop.Portal.BufferOrigin;
		return this.GetParentWindow()?.ContentScreenOrigin ?? Point.Empty;
	}
}
