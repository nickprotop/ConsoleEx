// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Drawing.Size;

namespace SharpConsoleUI.Controls
{
	/// <summary>What a tooltip shows: the text of a control, with a bar in its color at the left.</summary>
	internal sealed class TooltipContent : PortalContentBase
	{
		private readonly BaseControl _control;
		private readonly string _text;
		private readonly bool _bar;
		private Rectangle _bounds;

		/// <param name="control">The control the tooltip is about. It chooses the colors.</param>
		/// <param name="text">The text, with markup.</param>
		/// <param name="bar">Whether it has the bar.</param>
		public TooltipContent(BaseControl control, string text, bool bar)
		{
			_control = control;
			_text = text;
			_bar = bar;
			DismissOnOutsideClick = false;
		}

		/// <summary>The bar and a space, or only the space.</summary>
		private int Before => _bar ? 2 : 1;

		/// <summary>The size when it may take so many columns.</summary>
		public Size Measure(int columns)
		{
			var rows = ToastTextLayout.Wrap(_text, columns - Before - 1, int.MaxValue);
			return new Size(Math.Min(columns, rows.Max(row => row.Count) + Before + 1), rows.Count);
		}

		public void Place(Rectangle bounds) => _bounds = bounds;

		/// <inheritdoc/>
		public override Rectangle GetPortalBounds() => _bounds;

		/// <inheritdoc/>
		public override bool ProcessMouseEvent(MouseEventArgs args) => false;

		/// <inheritdoc/>
		protected override void PaintPortalContent(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			var (text, back, accent) = Colors(_control, _bar);
			buffer.FillRect(bounds, ' ', text, back);
			var rows = ToastTextLayout.Wrap(_text, bounds.Width - Before - 1, bounds.Height);
			for (int y = 0; y < bounds.Height; y++)
			{
				if (_bar) buffer.SetNarrowCell(bounds.X, bounds.Y + y, ControlDefaults.AccentBarGlyph, accent, back);
				if (y >= rows.Count) continue;
				for (int x = 0; x < rows[y].Count && x < bounds.Width - Before; x++)
				{
					var cell = rows[y][x];
					// A color from the markup stays, the plain text takes that of the tooltip.
					buffer.SetCell(bounds.X + Before + x, bounds.Y + y, new Cell(cell.Character,
						cell.Foreground == ToastTextLayout.Plain ? text : cell.Foreground, back, cell.Decorations)
					{ IsWideContinuation = cell.IsWideContinuation, Combiners = cell.Combiners });
				}
			}
		}

		/// <summary>The colors of a tooltip: those set on the control, else of its tooltip's role, else of the theme, else derived.</summary>
		internal static (Color Text, Color Background, Color Accent) Colors(BaseControl control, bool bar)
		{
			var container = control.Container;
			var theme = container?.GetConsoleWindowSystem?.Theme;
			var role = control.TooltipColorRole;
			Color surface = ColorResolver.SurfaceBehind(control), ink = PaletteColors.ContrastOn(surface);
			bool isLight = PaletteColors.ContrastRatio(ink, Color.White) > PaletteColors.ContrastRatio(ink, Color.Black);

			// With a bar the role is in the bar, and the rest stays quiet.
			Color? fill = bar ? null : ColorResolver.ColorRoleBackground(role, container, outline: false);
			if (role == ColorRole.Default) fill = null;
			var (text, back) = ColorResolver.ResolveHover(
				(control.TooltipForegroundColor, control.TooltipBackgroundColor), fill,
				(theme?.TooltipForegroundColor, theme?.TooltipBackgroundColor),
				ink, surface, contrast: isLight ? ControlDefaults.TooltipContrastOnLight : ControlDefaults.TooltipContrast);

			Color accent = ColorResolver.Coalesce(control.TooltipAccentColor)
				?? (role == ColorRole.Default ? ColorResolver.Coalesce(theme?.TooltipAccentColor) : null)
				?? ColorResolver.ColorRoleBorder(role == ColorRole.Default ? ColorRole.Primary : role, container, outline: true) ?? text;
			return (text, back, accent);
		}
	}
}
