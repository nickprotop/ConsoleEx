// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Layout
{
	/// <summary>
	/// Marks a grid source whose Star columns are at least as wide as their content, for as long as the
	/// contents fit beside each other. <see cref="Controls.HorizontalGridControl"/> works this way; a plain
	/// grid gives its Star columns their share and nothing else.
	/// </summary>
	internal interface IContentWidthColumns
	{
	}
}
