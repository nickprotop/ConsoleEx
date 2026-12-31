// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Extensions;

namespace SharpConsoleUI
{
	public partial class Window
	{
		private readonly List<OpenPortal> _openPortals = new();

		/// <summary>Opens a portal on this window that closes itself, and returns it.</summary>
		/// <param name="content">
		/// What to show. Its <see cref="PortalContentBase.KeyMode"/> decides which keys it gets, and
		/// <see cref="PortalContentBase.DismissOnOutsideClick"/> whether a click outside closes it. Escape closes it
		/// when it takes keys and does not use Escape itself.
		/// </param>
		/// <param name="owner">The control it belongs to, or null for the window's focused or first control.</param>
		/// <returns>The open portal, to close it and to learn when it has closed.</returns>
		/// <exception cref="InvalidOperationException">The window has no control to open a portal for.</exception>
		public OpenPortal OpenPortal(PortalContentBase content, IWindowControl? owner = null) => OpenPortal(content, null, owner);

		/// <summary>
		/// Opens a portal on this window at a place that follows the window's size, and returns it.
		/// </summary>
		/// <param name="content">The controls to show.</param>
		/// <param name="place">
		/// Where to put it in a content area of this size. Asked again each time the window has another size.
		/// </param>
		/// <param name="owner">The control it belongs to, or null for the window's focused or first control.</param>
		/// <returns>The open portal, to close it and to learn when it has closed.</returns>
		/// <exception cref="InvalidOperationException">The window has no control to open a portal for.</exception>
		public OpenPortal OpenPortal(PortalContentContainer content, Func<Size, Rectangle> place, IWindowControl? owner = null)
		{
			ArgumentNullException.ThrowIfNull(place);
			return OpenPortal((PortalContentBase)content, place, owner);
		}

		private OpenPortal OpenPortal(PortalContentBase content, Func<Size, Rectangle>? place, IWindowControl? owner)
		{
			ArgumentNullException.ThrowIfNull(content);
			lock (_lock)
			{
				if (_openPortals.Find(open => ReferenceEquals(open.Content, content)) is { } already)
					return already;

				owner ??= FocusManager.FocusedControl as IWindowControl ?? _controls.FirstOrDefault()
					?? throw new InvalidOperationException("A portal needs a control in the window to belong to.");

				content.HasOwnSurface = false; // it has the window behind it
				var size = new Size(ContentWidth, ContentHeight);
				if (place != null) content.MoveTo(place(size));

				var focusBefore = FocusManager.FocusedControl;
				var node = CreatePortal(owner, content)
					?? throw new InvalidOperationException("The window is not ready to open a portal.");
				var portal = new OpenPortal(content, place, size, closing =>
				{
					RemovePortal(owner, node);
					_openPortals.Remove(closing);
					GiveFocusBack(focusBefore, content);
				});
				_openPortals.Add(portal);
				return portal;
			}
		}

		/// <summary>Focuses what had the focus before a portal, if a click in the portal took it.</summary>
		private void GiveFocusBack(IFocusableControl? before, IWindowControl portal)
		{
			if (before is not IWindowControl control || ReferenceEquals(FocusManager.FocusedControl, before)) return;
			if (FocusManager.FocusedControl is IWindowControl now && !IsWithin(now, portal)) return; // the user went on

			if (ReferenceEquals(control.GetParentWindow(), this))
				FocusManager.SetFocus(before, FocusReason.Programmatic);
		}

		/// <summary>Closes the portals this window opened, newest first. Called when it closes.</summary>
		internal void CloseOpenPortals()
		{
			for (int i = _openPortals.Count - 1; i >= 0; i = Math.Min(i, _openPortals.Count) - 1)
				_openPortals[i].Close();
		}

		/// <summary>Moves the portals that follow the window's size.</summary>
		internal void PlaceOpenPortals()
		{
			if (_openPortals.Count == 0) return;
			var size = new Size(ContentWidth, ContentHeight);
			foreach (var portal in _openPortals.ToList())
				if (portal.PlaceFor(size) || UsesDesktopPortalHost)
					MoveOnDesktop(portal.Content);

		}
	}
}
