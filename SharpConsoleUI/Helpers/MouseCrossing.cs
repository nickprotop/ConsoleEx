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
	/// <summary>Tells the application that the mouse came over a control, moves on it or left it.</summary>
	internal static class MouseCrossing
	{
		/// <param name="control">The control that got the event.</param>
		/// <param name="args">The event. A click or the wheel does nothing here.</param>
		/// <param name="enter">Its MouseEnter, or null when it says that by itself.</param>
		/// <param name="leave">Its MouseLeave, or null when it says that by itself.</param>
		/// <param name="move">Its MouseMove, or null when it says that by itself.</param>
		public static void Raise(object control, MouseEventArgs args, EventHandler<MouseEventArgs>? enter, EventHandler<MouseEventArgs>? leave, EventHandler<MouseEventArgs>? move = null)
		{
			if (args.HasFlag(MouseFlags.MouseEnter)) enter?.Invoke(control, args);
			if (args.HasFlag(MouseFlags.MouseLeave)) leave?.Invoke(control, args);
			if (args.HasFlag(MouseFlags.ReportMousePosition) && !args.HasAnyFlag(MouseFlags.MouseEnter, MouseFlags.MouseLeave)) move?.Invoke(control, args);
		}
	}
}
