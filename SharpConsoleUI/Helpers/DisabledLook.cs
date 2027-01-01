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
			if (area.Width <= 0 || area.Height <= 0) return;

			Color surface = ColorResolver.SurfaceBehind(painted);
			var chosen = painted.DisabledColors;
			Color? ground = chosen.Background == null ? null : MostUsedBackground(buffer, area);

			// A control uses a handful of colors for hundreds of cells.
			var known = new Dictionary<(Color, Color), (Color Foreground, Color Background)>();
			for (int y = area.Y; y < area.Bottom; y++)
			{
				for (int x = area.X; x < area.Right; x++)
				{
					var cell = buffer.GetCell(x, y);
					var colors = (cell.Foreground, cell.Background);
					if (!known.TryGetValue(colors, out var disabled))
					{
						disabled = ground is { } own
							? Repaint(colors.Foreground, colors.Background, own, chosen.Background!.Value, surface)
							: Fade(colors.Foreground, colors.Background, surface);
						if (chosen.Foreground is { } text) disabled.Foreground = text;
						known[colors] = disabled;
					}
					if (disabled == colors) continue;
					buffer.SetCell(x, y, new Cell(cell.Character, disabled.Foreground, disabled.Background, cell.Decorations)
					{
						IsWideContinuation = cell.IsWideContinuation,
						Combiners = cell.Combiners
					});
				}
			}
		}

		/// <summary>What the control is on. Anything else, such as the selected row, is there to stand out.</summary>
		private static Color MostUsedBackground(CharacterBuffer buffer, LayoutRect area)
		{
			var count = new Dictionary<Color, int>();
			for (int y = area.Y; y < area.Bottom; y++)
				for (int x = area.X; x < area.Right; x++)
				{
					var background = buffer.GetCell(x, y).Background;
					count[background] = count.GetValueOrDefault(background) + 1;
				}
			return count.MaxBy(entry => entry.Value).Key;
		}

		/// <summary>The colors on a chosen background: what stood out still does, at half the strength.</summary>
		private static (Color Foreground, Color Background) Repaint(
			Color foreground, Color background, Color ground, Color chosen, Color surface)
		{
			Color under = Color.Blend(background, surface);
			Color text = Color.Blend(foreground, under);
			if (background != ground && background.A > 0) chosen = under.Mix(Color.Blend(chosen, surface), 0.5);
			return (PaletteColors.Dimmed(text, Color.Blend(chosen, surface)), chosen);
		}

		private static (Color Foreground, Color Background) Fade(Color foreground, Color background, Color surface)
		{
			Color before = Color.Blend(background, surface);
			Color text = Color.Blend(foreground, before);

			// A selection or a header keeps its shape, at half the strength.
			if (background.A > 0) background = before.Mix(surface, 0.5);
			Color under = Color.Blend(background, surface);

			// What was weak already does not get stronger by being disabled.
			bool wasWeak = PaletteColors.ContrastRatio(text, before) <= PaletteColors.GraphicContrast;
			return (wasWeak ? foreground : PaletteColors.Dimmed(text, under), background);
		}

	}
}
