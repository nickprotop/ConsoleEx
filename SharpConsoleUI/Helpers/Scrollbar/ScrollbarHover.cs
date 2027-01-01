// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;

namespace SharpConsoleUI.Helpers.Scrollbar
{
	/// <summary>Lights the thumb and the arrows of a scrollbar while the mouse is on it, the same way in every control.</summary>
	internal sealed class ScrollbarHover
	{
		private readonly BaseControl _owner;
		private readonly HoverPart<ScrollbarAxis> _bar;

		/// <param name="owner">The control that draws the scrollbar.</param>
		public ScrollbarHover(BaseControl owner)
		{
			_owner = owner;
			_bar = new HoverPart<ScrollbarAxis>(owner);
		}

		/// <summary>Takes a mouse event of the control.</summary>
		/// <param name="args">The event. A leave puts the scrollbar out.</param>
		/// <param name="bar">The scrollbar at its position, or null.</param>
		public void Update(MouseEventArgs args, ScrollbarAxis? bar)
		{
			if (bar is { } axis && !args.HasFlag(MouseFlags.MouseLeave) && _owner is not IInteractiveControl { IsEnabled: false }) _bar.MoveTo(axis);
			else _bar.Clear();
		}

		/// <summary>No scrollbar is under the mouse any more.</summary>
		public void Clear() => _bar.Clear();

		/// <summary>The colors to draw a scrollbar with.</summary>
		/// <param name="axis">Which scrollbar.</param>
		/// <param name="palette">Its colors without the mouse.</param>
		/// <param name="own">The color the control has for the thumb under the mouse, before that of the theme.</param>
		public ScrollbarPalette Light(ScrollbarAxis axis, ScrollbarPalette palette, Color? own = null) =>
			_bar.IsLit(axis)
				? palette with { Thumb = own ?? _owner.Container?.GetConsoleWindowSystem?.Theme?.ScrollbarHoverThumbColor ?? Stronger(palette.Thumb) }
				: palette;

		/// <summary>Further from what is behind the bar, or nearer when the thumb is as far as it goes.</summary>
		private Color Stronger(Color thumb)
		{
			Color away = PaletteColors.HoverOn(thumb, PaletteColors.ContrastOn(ColorResolver.SurfaceBehind(_owner)), ControlDefaults.HoverCellContrast);
			return PaletteColors.ContrastRatio(away, thumb) >= ControlDefaults.HoverContrast
				? away : PaletteColors.HoverOn(thumb, PaletteColors.ContrastOn(thumb), ControlDefaults.HoverCellContrast);
		}
	}
}
