// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	/// <summary>Which keys an open portal takes before the window it is on.</summary>
	/// <remarks>
	/// Only the application's global shortcuts and the exit key come before a portal. The window's
	/// <see cref="Window.PreviewKeyPressed"/> sees what the portal leaves.
	/// </remarks>
	public enum PortalKeyMode
	{
		/// <summary>None: a tooltip or another overlay that is only looked at. The default.</summary>
		None,

		/// <summary>
		/// It is asked first, and what it does not use goes on to the window: a completion list under an editor
		/// that keeps receiving what is typed.
		/// </summary>
		First,

		/// <summary>
		/// All of them. Nothing reaches the window while it is open, and neither does a click outside it: a command
		/// palette or a context menu.
		/// </summary>
		All
	}
}
