// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	public partial class ScrollbarControl
	{
		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int width, height;

			if (_orientation == ScrollbarOrientation.Vertical)
			{
				width = 1 + Margin.Left + Margin.Right;
				height = (Height ?? (constraints.IsHeightEffectivelyUnbounded
					? Configuration.ControlDefaults.ScrollbarDefaultUnboundedLength
					: Math.Max(1, constraints.MaxHeight - Margin.Top - Margin.Bottom))) + Margin.Top + Margin.Bottom;
			}
			else
			{
				width = (Width ?? (constraints.IsWidthEffectivelyUnbounded
					? Configuration.ControlDefaults.ScrollbarDefaultUnboundedLength
					: Math.Max(1, constraints.MaxWidth - Margin.Left - Margin.Right))) + Margin.Left + Margin.Right;
				height = 1 + Margin.Top + Margin.Bottom;
			}

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight));
		}

		/// <inheritdoc/>
		internal override LayoutRect? DisabledArea(LayoutRect bounds) => Inside(bounds);

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultForeground, Color defaultBackground)
		{
			SetActualBounds(bounds);

			var bgColor = ColorResolver.ResolveBackground(null, Container);

			int trackLength = TrackLength(bounds.Width, bounds.Height);
			if (trackLength <= 0 || IsHidden) return;

			int x = bounds.X + Margin.Left;
			int y = bounds.Y + Margin.Top;

			var palette = Lit(ResolvePalette(bgColor));
			var axis = _orientation == ScrollbarOrientation.Vertical ? ScrollbarAxis.Vertical : ScrollbarAxis.Horizontal;

			ScrollbarRenderer.Draw(buffer, axis, x, y, TrackMetrics(trackLength), palette, clip: clipRect);
		}

		#endregion

		#region Private Rendering Helpers

		/// <summary>Opt-in: nothing is drawn while everything fits, the way the embedded scrollbars behave.</summary>
		private bool IsHidden => _autoHideWhenContentFits && _maximum <= _viewportLength;

		/// <summary>The cells the track has inside the margin, for a bar of the given size.</summary>
		private int TrackLength(int width, int height) => _orientation == ScrollbarOrientation.Vertical
			? height - Margin.Top - Margin.Bottom
			: width - Margin.Left - Margin.Right;

		/// <summary>The shared engine's view of this bar's geometry inputs, for the given track length.</summary>
		private ScrollbarMetrics TrackMetrics(int trackLength) =>
			new(trackLength, _maximum, _viewportLength, _value);

		private ScrollbarPalette ResolvePalette(Color background) =>
			ScrollbarPaletteResolver.Resolve(new ScrollbarPaletteRequest(
				ThumbOverride: _scrollbarThumbColor,
				TrackOverride: _scrollbarColor,
				Theme: Container?.GetConsoleWindowSystem?.Theme,
				HasFocus: _isActive,
				IsEnabled: _isEnabled,
				Background: background));

		#endregion
	}
}
