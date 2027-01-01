// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers.Scrollbar;

namespace SharpConsoleUI.Controls
{
	public partial class ScrollbarControl
	{
		private ScrollbarHover? _barHover;
		private ScrollbarHover _hover => _barHover ??= new ScrollbarHover(this);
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

		private ScrollbarAxis Axis => _orientation == ScrollbarOrientation.Vertical ? ScrollbarAxis.Vertical : ScrollbarAxis.Horizontal;

		private void UpdateHover(MouseEventArgs args)
		{
			bool isOver = !IsHidden && RegionAt(args, TrackLength(ActualWidth, ActualHeight)) != ScrollbarGestureRegion.None;
			_hover.Update(args, _hoverEnabled && isOver ? Axis : null);
		}

		private ScrollbarPalette Lit(ScrollbarPalette palette) =>
			!_isEnabled || _maximum <= _viewportLength ? palette : _hover.Light(Axis, palette, _hoverThumbColor);
	}
}
