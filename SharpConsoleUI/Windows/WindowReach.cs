// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using Size = SharpConsoleUI.Helpers.Size;

namespace SharpConsoleUI.Windows
{
	/// <summary>
	/// How far a window may go past the edges of the desktop: it can hang over the left, right and
	/// bottom, but enough of its title bar stays visible to drag it back.
	/// </summary>
	internal static class WindowReach
	{
		/// <summary>
		/// The columns of the title row that drag the window, relative to its left edge. The end is
		/// exclusive: the corner before them resizes, the buttons after them do something else.
		/// </summary>
		internal static (int Start, int End) DraggableTitle(Window window)
		{
			// Nothing to grab with the mouse, so any visible cell counts.
			if (window.BorderStyle == BorderStyle.None || !window.HasInteractiveFrame)
				return (0, window.Width);

			int buttons = (window.IsClosable ? 1 : 0) + (window.IsMaximizable ? 1 : 0) + (window.IsMinimizable ? 1 : 0);
			return (LayoutDefaults.TitleCornerWidth, window.Width - 1 - buttons * LayoutDefaults.TitleButtonWidth);
		}

		/// <summary>Moves a position the least it takes to leave the title bar within reach.</summary>
		internal static Point Clamp(Window window, int left, int top, Size desktop)
			=> new(ClampLeft(window, left, desktop), ClampTop(top, desktop));

		private static int ClampLeft(Window window, int left, Size desktop)
		{
			var (start, end) = DraggableTitle(window);
			int min = Math.Min(0, LayoutDefaults.ReachableTitleCells - end);
			int max = Math.Max(0, desktop.Width - start - LayoutDefaults.ReachableTitleCells);
			return Math.Clamp(left, min, max);
		}

		private static int ClampTop(int top, Size desktop)
			=> Math.Clamp(top, 0, Math.Max(0, desktop.Height - 1));

		/// <summary>
		/// The bounds a resize ends with. Only the edges that were asked to move do, a growing edge
		/// stops at the desktop's, and a shrinking one stops while the title can still be grabbed.
		/// </summary>
		internal static Rectangle Resize(Window window, Rectangle wanted, Size desktop)
		{
			var old = new Rectangle(window.Left, window.Top, window.Width, window.Height);
			var reachable = Clamp(window, wanted.Left, wanted.Top, desktop);

			// The title's draggable end moves with the right edge.
			int hiddenTitle = Math.Max(0, -wanted.Left);
			int minWidth = hiddenTitle == 0 ? 0
				: hiddenTitle + LayoutDefaults.ReachableTitleCells + old.Width - DraggableTitle(window).End;

			var (left, width) = ResizeAxis(old.Left, old.Width, wanted.Left, wanted.Width, reachable.X, minWidth, desktop.Width);
			var (top, height) = ResizeAxis(old.Top, old.Height, wanted.Top, wanted.Height, reachable.Y, 0, desktop.Height);
			return new Rectangle(left, top, width, height);
		}

		private static (int Position, int Size) ResizeAxis(int oldPosition, int oldSize, int position, int size,
			int reachable, int minSize, int desktop)
		{
			int oldEnd = oldPosition + oldSize;
			int end = position + size;

			if (position == oldPosition)
			{
				// The far edge moves. One already past the desktop may stay there.
				if (end > oldEnd) size = Math.Max(oldEnd, Math.Min(end, desktop)) - position;
				else size = Math.Max(size, Math.Min(oldSize, minSize));
				return (position, size);
			}

			if (end == oldEnd)
			{
				// The near edge moves.
				position = position < oldPosition
					? Math.Max(position, Math.Min(0, oldPosition))
					: Math.Min(position, Math.Max(oldPosition, reachable));
				return (position, end - position);
			}

			return (reachable, Math.Min(size, Math.Max(oldSize, desktop)));
		}

		/// <summary>
		/// Where a window goes when the desktop changes size. One that was wholly inside is kept
		/// inside; one the user left hanging over an edge only has to stay within reach.
		/// </summary>
		internal static Point AfterDesktopChange(Window window, Size? before, Size after)
		{
			int left = window.Left, top = window.Top;

			if (left + window.Width > after.Width)
				left = IsInside(left, window.Width, before?.Width)
					? Math.Max(0, after.Width - window.Width)
					: Math.Min(left, ClampLeft(window, left, after));

			if (top + window.Height > after.Height)
				top = IsInside(top, window.Height, before?.Height)
					? Math.Max(0, after.Height - window.Height)
					: Math.Min(top, ClampTop(top, after));

			return new Point(left, top);
		}

		// With no earlier size to judge by, a window counts as having been inside.
		private static bool IsInside(int position, int size, int? desktop)
			=> desktop == null || (position >= 0 && position + size <= desktop);
	}
}
