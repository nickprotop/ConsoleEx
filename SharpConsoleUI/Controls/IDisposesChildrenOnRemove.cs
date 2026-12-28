// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	/// <summary>A container that can be told to take its children with it when it is removed.</summary>
	internal interface IDisposesChildrenOnRemove
	{
		/// <summary>
		/// Gets or sets whether removing this container from its window or parent also disposes everything
		/// inside it, nested containers included. The default is <c>false</c>: the children stay in it,
		/// alive, so it can be added again or they can be moved to another container.
		/// </summary>
		bool DisposeChildrenOnRemove { get; set; }
	}
}
