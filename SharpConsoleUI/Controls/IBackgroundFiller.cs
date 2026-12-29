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
	/// A container that fills the area behind its children with its own
	/// <see cref="IContainer.BackgroundColor"/>, before they are painted.
	/// </summary>
	/// <remarks>
	/// A child of such a container must not paint a see-through color of the container again: blended twice,
	/// it is stronger than the area around the child. Containers that do not fill, such as tabs, leave the
	/// color to their children, and do not implement this.
	/// </remarks>
	internal interface IBackgroundFiller
	{
		/// <summary>Whether the container fills with the color it reports.</summary>
		bool FillsBackground => true;
	}
}
