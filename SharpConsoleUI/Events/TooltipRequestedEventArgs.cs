// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Events
{
	/// <summary>Asks for the tooltip of what the mouse rests on.</summary>
	public sealed class TooltipRequestedEventArgs : EventArgs
	{
		internal TooltipRequestedEventArgs(object? part, string? text, TooltipPlacement placement)
		{
			Part = part;
			Text = text;
			Placement = placement;
		}

		/// <summary>
		/// Gets the part of the control under the mouse: a <see cref="ListItem"/>, a <see cref="TreeNode"/>, a
		/// <see cref="TabPage"/>, a <see cref="StatusBarItem"/>, a <see cref="NavigationItem"/>, the <see cref="DateTime"/> of a day in an open calendar, or for a table a
		/// <see cref="TableHitTestResult"/> with the row and the column. Null for a control without parts, and between them.
		/// </summary>
		public object? Part { get; }

		/// <summary>Gets or sets the text, with markup. It starts as that of the part or the control. Null or empty shows none.</summary>
		public string? Text { get; set; }

		/// <summary>Gets or sets the side it takes when there is room for it. It starts as that of the control.</summary>
		public TooltipPlacement Placement { get; set; }
	}
}
