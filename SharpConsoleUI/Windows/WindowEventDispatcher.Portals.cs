// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Windows;

// Keys, pastes and clicks while a portal that takes keys is open on the window.
public partial class WindowEventDispatcher
{
	/// <summary>Whether the click that closed a portal is still going on: its press was taken, and so is the rest.</summary>
	private bool _takingClick;

	/// <summary>The control whose caret is shown: the one in the portal while that takes every key.</summary>
	internal IWindowControl? CaretControl =>
		(_window._renderer?.KeyPortal is { KeyMode: PortalKeyMode.All } portal ? portal.PortalFocusedControl : _window.FocusManager.FocusedControl)
			as IWindowControl;

	/// <summary>The control to ask for the caret's shape when <see cref="CaretControl"/> has no wish.</summary>
	internal IWindowControl? CaretOwner =>
		_window._renderer?.KeyPortal is { KeyMode: PortalKeyMode.All } ? CaretControl
			: HasActiveInteractiveContent(out var content) ? content as IWindowControl : null;

	/// <summary>Gives a key to the portal. Returns whether it ends there.</summary>
	private bool ProcessPortalInput(PortalContentBase portal, ConsoleKeyInfo key)
	{
		using var _scope = new Core.UiCallbackScope(_window._windowSystem, _window, portal, Core.UiOp.Key);
		bool takesAll = portal.KeyMode == PortalKeyMode.All;
		if (takesAll) _window.FocusManager.CancelKeyPress();

		if (CopySelection(key)) return true;

		if (key.Key == ConsoleKey.V && key.Modifiers == ConsoleModifiers.Control
			&& PasteIntoPortal(portal, () => ClipboardHelper.GetTextWithTimeout() ?? string.Empty))
			return true;

		if (portal.ProcessPortalKey(key)) return true;

		if (key.Key == ConsoleKey.Escape && key.Modifiers == 0)
		{
			ClosePortal(portal);
			return true;
		}

		return takesAll;
	}

	/// <summary>
	/// Pastes into the control the portal's focus is on. Returns whether the paste ends there: one that takes every
	/// key takes the paste too, even with nowhere to put it.
	/// </summary>
	private static bool PasteIntoPortal(PortalContentBase portal, Func<string> text)
	{
		if (portal.PortalFocusedControl is not IPasteTarget target) return portal.KeyMode == PortalKeyMode.All;
		target.Paste(text());
		return true;
	}

	/// <summary>
	/// Keeps a click outside a portal that takes every key from the window behind, and closes the portal when it
	/// asked for that. All of the click: a button behind would act on its second half, and the one that opened the
	/// portal would open it again.
	/// </summary>
	private bool TakeClickOutsidePortal(MouseEventArgs args)
	{
		bool isPress = args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button2Pressed, MouseFlags.Button3Pressed)
			&& !args.HasFlag(MouseFlags.ReportMousePosition);
		if (_takingClick)
		{
			bool ends = args.HasAnyFlag(MouseFlags.Button1Released, MouseFlags.Button2Released, MouseFlags.Button3Released);
			if (ends) _takingClick = false;
			else if (isPress && !HeldFor(args)) _takingClick = false;
			if (ends || _takingClick) return true;
		}

		if (_mouseCaptureControl != null || _window._renderer?.KeyPortal is not { KeyMode: PortalKeyMode.All } portal
			|| IsPositionInsideAnyPortal(args))
			return false;

		if (isPress)
		{
			_takingClick = true;
			_takenAt = args.WindowPosition;
			if (portal.DismissOnOutsideClick) ClosePortal(portal);
		}
		return true;
	}

	private System.Drawing.Point _takenAt;

	/// <summary>Whether a press is the same one again: a driver repeats it while the button is held.</summary>
	private bool HeldFor(MouseEventArgs args) => args.WindowPosition == _takenAt;

	private void ClosePortal(PortalContentBase portal)
	{
		portal.RaiseDismissRequested();

		// Closed by whoever opened it, or else here
		if (_window.GetLayoutNode(portal) is { } node && ReferenceEquals(_window._renderer?.KeyPortal, portal))
			_window.RemovePortal(portal, node);
	}
}
