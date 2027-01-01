// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// The side of its control a tooltip takes when there is room for it. Without room it takes another, and it never
	/// covers what it is about.
	/// </summary>
	public enum TooltipPlacement
	{
		/// <summary>Below the control, else above it, else beside it.</summary>
		Auto,

		/// <summary>Below the control.</summary>
		Below,

		/// <summary>Above the control.</summary>
		Above,

		/// <summary>To the right of the control.</summary>
		Right,

		/// <summary>To the left of the control.</summary>
		Left,

		/// <summary>Below the cell the mouse is on, whatever the size of the control.</summary>
		Mouse
	}
}
