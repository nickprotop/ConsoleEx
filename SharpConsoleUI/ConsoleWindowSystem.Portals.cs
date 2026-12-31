// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------
using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;

namespace SharpConsoleUI
{
	public partial class ConsoleWindowSystem
	{
		/// <summary>
		/// Opens a portal above all windows that closes itself, and returns it. It has the whole desktop, however small
		/// the windows are.
		/// </summary>
		/// <param name="content">
		/// The controls to show. Its <see cref="PortalContentBase.KeyMode"/> decides which keys it gets, and
		/// <see cref="PortalContentBase.DismissOnOutsideClick"/> whether a click outside closes it. Escape closes it
		/// when it takes keys and does not use Escape itself. Colors it does not set are those of the theme's menus.
		/// </param>
		/// <param name="place">
		/// Where to put it on a desktop of this size, counted from the desktop's top left corner, below a top panel.
		/// Asked again each time the desktop has another size.
		/// </param>
		/// <returns>The open portal, to close it and to learn when it has closed.</returns>
		public OpenPortal OpenPortal(PortalContentContainer content, Func<Size, Rectangle> place)
		{
			ArgumentNullException.ThrowIfNull(content);
			ArgumentNullException.ThrowIfNull(place);
			if (_desktopPortalService.FindOpen(content) is { } already) return already;

			var size = PortalArea;
			content.HasOwnSurface = true;
			content.MoveTo(place(size));
			var portal = _desktopPortalService.CreatePortal(new DesktopPortalOptions(content, OnDesktop(content),
				DismissOnClickOutside: content.DismissOnOutsideClick,
				ConsumeClickOnDismiss: content.KeyMode == PortalKeyMode.All,
				OnDismiss: content.RaiseDismissRequested));
			return _desktopPortalService.Track(portal, new OpenPortal(content, place, size, _ => _desktopPortalService.RemovePortal(portal)));
		}

		/// <summary>Follows the desktop's size with the portals that asked to.</summary>
		internal void PlaceOpenPortals()
		{
			foreach (var (portal, open) in _desktopPortalService.OpenPortals)
				if (open.PlaceFor(PortalArea))
					_desktopPortalService.Move(portal, OnDesktop(open.Content));
		}

		private Size PortalArea => new(DesktopDimensions.Width, DesktopDimensions.Height);

		private Rectangle OnDesktop(PortalContentBase content)
		{
			var bounds = content.GetPortalBounds();
			bounds.Offset(DesktopUpperLeft);
			return bounds;
		}
	}
}
