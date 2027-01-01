// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------


using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;

namespace SharpConsoleUI.Helpers
{
	/// <summary>Tells the application that the mouse came over a control or left it.</summary>
	internal static class MouseCrossing
	{
		/// <param name="control">The control that got the event.</param>
		/// <param name="args">The event. Only one that says the mouse came or left does anything.</param>
		/// <param name="enter">Its MouseEnter, or null when it says that by itself.</param>
		/// <param name="leave">Its MouseLeave, or null when it says that by itself.</param>
		public static void Raise(object control, MouseEventArgs args, EventHandler<MouseEventArgs>? enter, EventHandler<MouseEventArgs>? leave)
		{
			if (args.HasFlag(MouseFlags.MouseEnter)) enter?.Invoke(control, args);
			if (args.HasFlag(MouseFlags.MouseLeave)) leave?.Invoke(control, args);
		}
	}
}
