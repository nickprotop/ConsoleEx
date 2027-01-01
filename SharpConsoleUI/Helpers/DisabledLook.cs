// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Helpers
{
	/// <summary>
	/// Shows a control that is disabled the same way everywhere: whatever it drew recedes toward what is behind it,
	/// by the rule the themes use for disabled text, so it can still be read.
	/// </summary>
	internal static class DisabledLook
	{
		/// <summary>Fades what a control just drew, if it is disabled and has no disabled colors of its own.</summary>
		/// <param name="control">The control that was painted.</param>
		/// <param name="buffer">Where it was painted.</param>
		/// <param name="bounds">The place it was given.</param>
		/// <param name="clipRect">The part of it that is shown.</param>
		internal static void Apply(object? control, CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect)
		{
			if (control is not BaseControl { } painted || control is not IInteractiveControl { IsEnabled: false }) return;
			if (painted.DisabledArea(bounds) is not { } area) return;

			area = area.Intersect(clipRect);
			Color surface = ColorResolver.SurfaceBehind(painted);

			// A control uses a handful of colors for hundreds of cells.
			var known = new Dictionary<(Color, Color), (Color, Color)>();
			for (int y = area.Y; y < area.Bottom; y++)
			{
				for (int x = area.X; x < area.Right; x++)
				{
					var cell = buffer.GetCell(x, y);
					var colors = (cell.Foreground, cell.Background);
					if (!known.TryGetValue(colors, out var faded)) known[colors] = faded = Fade(colors.Foreground, colors.Background, surface);
					if (faded == colors) continue;
					buffer.SetCell(x, y, new Cell(cell.Character, faded.Item1, faded.Item2, cell.Decorations)
					{
						IsWideContinuation = cell.IsWideContinuation,
						Combiners = cell.Combiners
					});
				}
			}
		}

		private static (Color Foreground, Color Background) Fade(Color foreground, Color background, Color surface)
		{
			// A selection or a header keeps its shape, at half the strength.
			if (background.A > 0) background = Color.Blend(background, surface).Mix(surface, 0.5);
			Color under = Color.Blend(background, surface);
			Color text = Color.Blend(foreground, under);
			bool isWeak = PaletteColors.ContrastRatio(text, under) <= PaletteColors.GraphicContrast;
			return (isWeak ? foreground : PaletteColors.Dimmed(text, under), background); // never stronger than it was
		}
	}
}
