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
	/// A control whose keys move something within it: a selection, a cursor. When the control is taller than
	/// what the containers around it show, they scroll to those rows after each key it handled.
	/// </summary>
	internal interface IFocusRows
	{
		/// <summary>
		/// The rows the keys are on, from the control's top edge, or null when there are none or they are not
		/// among the rows the control shows.
		/// </summary>
		(int Top, int Height)? FocusRows { get; }
	}
}
