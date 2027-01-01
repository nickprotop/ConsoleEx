// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;

namespace SharpConsoleUI.Controls
{
	public partial class ScrollbarControl
	{
		private HoverPart<int>? _hoverPart;
		private HoverPart<int> _hover => _hoverPart ??= new HoverPart<int>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverThumbColor;

		/// <summary>
		/// Gets or sets whether the thumb and the arrows light up while the mouse is on the bar. They do not while
		/// everything fits and there is nothing to scroll.
		/// </summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the color of the thumb and the arrows while the mouse is on the bar. Null, the default, takes the
		/// color of the theme, else one a step away from their own.
		/// </summary>
		public Color? HoverThumbColor
		{
			get => _hoverThumbColor;
			set => SetAppearance(ref _hoverThumbColor, value);
		}

		private void UpdateHover(MouseEventArgs args)
		{
			int trackLength = TrackLength(ActualWidth, ActualHeight);
			bool isOver = !args.HasFlag(MouseFlags.MouseLeave) && !IsHidden && RegionAt(args, trackLength) != ScrollbarGestureRegion.None;
			if (_hoverEnabled && isOver) _hover.MoveTo(0);
			else _hover.Clear();
		}

		/// <summary>Further from what is behind the bar, or nearer when the thumb is as far as it goes.</summary>
		private Color Stronger(Color thumb)
		{
			Color away = PaletteColors.HoverOn(thumb, PaletteColors.ContrastOn(ColorResolver.SurfaceBehind(this)), ControlDefaults.HoverCellContrast);
			return PaletteColors.ContrastRatio(away, thumb) >= ControlDefaults.HoverContrast
				? away : PaletteColors.HoverOn(thumb, PaletteColors.ContrastOn(thumb), ControlDefaults.HoverCellContrast);
		}

		private ScrollbarPalette Lit(ScrollbarPalette palette)
		{
			if (!_isEnabled || _maximum <= _viewportLength || !_hover.IsLit(0)) return palette;
			var chosen = _hoverThumbColor ?? Container?.GetConsoleWindowSystem?.Theme?.ScrollbarHoverThumbColor;
			return palette with { Thumb = chosen ?? Stronger(palette.Thumb) };
		}
	}
}
