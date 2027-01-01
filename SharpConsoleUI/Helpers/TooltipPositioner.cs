// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using CellSize = System.Drawing.Size; // this namespace has a Size of its own

namespace SharpConsoleUI.Helpers
{
	/// <summary>Finds the place of a tooltip: on the screen, and never over what it is about.</summary>
	internal static class TooltipPositioner
	{
		/// <param name="part">What the tooltip is about, on the screen.</param>
		/// <param name="mouse">The cell of the mouse.</param>
		/// <param name="screen">Where a tooltip may be.</param>
		/// <param name="wanted">The side it takes if there is room.</param>
		/// <param name="measure">The size of the tooltip when it may take so many columns.</param>
		/// <param name="afterText">When nobody asked for a side: to the right of the part. To the left is what comes before it.</param>
		/// <param name="besideAll">When nobody asked for a side: to the right of the part or to the left.</param>
		/// <returns>The place, or null when there is none. It is lower than the tooltip when the text has to be cut.</returns>
		public static Rectangle? Place(Rectangle part, Point mouse, Rectangle screen, TooltipPlacement wanted, Func<int, CellSize> measure,
			bool afterText = false, bool besideAll = false)
		{
			if (wanted == TooltipPlacement.Mouse) part = new Rectangle(mouse, new CellSize(1, 1));
			else if (part.Height > ControlDefaults.TooltipTallControl) part = new Rectangle(part.X, mouse.Y, part.Width, 1);

			CellSize full = measure(screen.Width);
			if (full.Width <= 0 || full.Height <= 0) return null;
			var order = wanted != TooltipPlacement.Auto ? Order(wanted) : besideAll ? Order(TooltipPlacement.Right) : afterText ? AfterText : Order(wanted);
			foreach (var side in order)
			{
				bool fits = side is TooltipPlacement.Left or TooltipPlacement.Right
					? full.Width <= Room(side, part, screen) && full.Height <= screen.Height
					: full.Height <= Room(side, part, screen);
				if (fits) return At(side, part, mouse, screen, full);
			}

			var larger = Room(TooltipPlacement.Below, part, screen) >= Room(TooltipPlacement.Above, part, screen) ? TooltipPlacement.Below : TooltipPlacement.Above;
			int rows = Room(larger, part, screen);
			return rows < 1 ? null : At(larger, part, mouse, screen, full with { Height = rows });
		}

		private static readonly TooltipPlacement[] AfterText = [TooltipPlacement.Right, TooltipPlacement.Below, TooltipPlacement.Above];

		private static TooltipPlacement[] Order(TooltipPlacement wanted) => wanted switch
		{
			TooltipPlacement.Above => [TooltipPlacement.Above, TooltipPlacement.Below, TooltipPlacement.Right, TooltipPlacement.Left],
			TooltipPlacement.Right => [TooltipPlacement.Right, TooltipPlacement.Left, TooltipPlacement.Below, TooltipPlacement.Above],
			TooltipPlacement.Left => [TooltipPlacement.Left, TooltipPlacement.Right, TooltipPlacement.Below, TooltipPlacement.Above],
			_ => [TooltipPlacement.Below, TooltipPlacement.Above, TooltipPlacement.Right, TooltipPlacement.Left],
		};

		/// <summary>The rows above or below, or the columns beside, without the one that keeps the two apart.</summary>
		private static int Room(TooltipPlacement side, Rectangle part, Rectangle screen) => side switch
		{
			TooltipPlacement.Below => screen.Bottom - part.Bottom,
			TooltipPlacement.Above => part.Y - screen.Y,
			TooltipPlacement.Right => screen.Right - part.Right - 1,
			_ => part.X - screen.X - 1,
		};

		private static Rectangle At(TooltipPlacement side, Rectangle part, Point mouse, Rectangle screen, CellSize size)
		{
			// Under something wide, such as a line over the whole window, it starts where the user looks.
			int along = part.Width > size.Width ? mouse.X : part.X;
			var (x, y) = side switch
			{
				TooltipPlacement.Below => (along, part.Bottom),
				TooltipPlacement.Above => (along, part.Y - size.Height),
				TooltipPlacement.Right => (part.Right + 1, part.Y),
				_ => (part.X - size.Width - 1, part.Y),
			};
			x = Math.Max(screen.X, Math.Min(x, screen.Right - size.Width));
			y = Math.Max(screen.Y, Math.Min(y, screen.Bottom - size.Height));
			return new Rectangle(new Point(x, y), size);
		}
	}
}
