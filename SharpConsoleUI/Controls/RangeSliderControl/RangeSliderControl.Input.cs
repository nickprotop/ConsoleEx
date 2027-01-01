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
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class RangeSliderControl
	{
		/// <inheritdoc/>
		/// <remarks>Tab goes through the parts of the control, and leaves it after the last one.</remarks>
		public bool WantsTabKey => true;

		/// <inheritdoc/>
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			if (!_isEnabled || !HasFocus)
				return false;

			_hover.Clear(); // the keyboard took over, until the mouse moves

			bool isVertical = _orientation == SliderOrientation.Vertical;

			// Tab switches active thumb: Low→High is handled internally,
			// High→next control (or Shift+Tab: High→Low internally, Low→previous control)
			if (key.Key == ConsoleKey.Tab && !key.Modifiers.HasFlag(ConsoleModifiers.Control))
			{
				bool backward = key.Modifiers.HasFlag(ConsoleModifiers.Shift);
				if (!backward && _activeThumb == ActiveThumb.Low)
				{
					// Forward Tab on Low thumb → switch to High thumb
					ActiveThumb = ActiveThumb.High;
					Invalidate(Invalidation.Relayout);
					return true;
				}
				else if (backward && _activeThumb == ActiveThumb.High)
				{
					// Shift+Tab on High thumb → switch to Low thumb
					ActiveThumb = ActiveThumb.Low;
					Invalidate(Invalidation.Relayout);
					return true;
				}
				// Otherwise let Tab/Shift+Tab pass through to move focus to next/previous control
				return false;
			}

			double delta = 0;
			bool handled = false;

			switch (key.Key)
			{
				case ConsoleKey.RightArrow when !isVertical:
				case ConsoleKey.UpArrow when isVertical:
					delta = key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? _largeStep : _step;
					handled = true;
					break;

				case ConsoleKey.LeftArrow when !isVertical:
				case ConsoleKey.DownArrow when isVertical:
					delta = key.Modifiers.HasFlag(ConsoleModifiers.Shift) ? -_largeStep : -_step;
					handled = true;
					break;

				case ConsoleKey.UpArrow when !isVertical:
				case ConsoleKey.RightArrow when isVertical:
					return false;

				case ConsoleKey.DownArrow when !isVertical:
				case ConsoleKey.LeftArrow when isVertical:
					return false;

				case ConsoleKey.PageUp:
					delta = _largeStep;
					handled = true;
					break;

				case ConsoleKey.PageDown:
					delta = -_largeStep;
					handled = true;
					break;

				case ConsoleKey.Home:
					if (_activeThumb == ActiveThumb.Low)
						LowValue = _minValue;
					else
						HighValue = _lowValue + EffectiveMinRange;
					return true;

				case ConsoleKey.End:
					if (_activeThumb == ActiveThumb.Low)
						LowValue = _highValue - EffectiveMinRange;
					else
						HighValue = _maxValue;
					return true;

				default:
					return false;
			}

			if (handled && Math.Abs(delta) > 0)
			{
				if (_activeThumb == ActiveThumb.Low)
					LowValue = _lowValue + delta;
				else
					HighValue = _highValue + delta;
			}

			return handled;
		}

		private const int NoPart = -1;

		private HoverPart<int>? _hoverPart;
		private HoverPart<int> _hover => _hoverPart ??= new HoverPart<int>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverThumbColor;

		/// <summary>
		/// Gets or sets whether the thumb lights up while the mouse is on the track, where a click would move it.
		/// </summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the color of the thumb while the mouse is on the track. Null, the default, takes the color of the
		/// theme, else keeps its color and tints what is behind it.
		/// </summary>
		public Color? HoverThumbColor
		{
			get => _hoverThumbColor;
			set => SetAppearance(ref _hoverThumbColor, value);
		}

		/// <summary>Lights the thumb a click would move, or puts it out.</summary>
		private void UpdateHover(MouseEventArgs args)
		{
			int part = args.HasFlag(MouseFlags.MouseLeave) ? NoPart : PartAt(args.Position);
			if (_hoverEnabled && part != NoPart) _hover.MoveTo(part);
			else _hover.Clear();
		}

		/// <summary>The thumb, as it is or as it is under the mouse.</summary>
		private (Color Foreground, Color Background) ThumbFace(int part, Color thumb, Color background)
		{
			if (!_isEnabled || _isDragging || !_hover.IsLit(part)) return (thumb, background);
			var chosen = _hoverThumbColor ?? (ColorRole == Themes.ColorRole.Default ? Container?.GetConsoleWindowSystem?.Theme?.SliderHoverThumbColor : null);
			if (chosen is { } color) return (color, background);
			return (thumb, PaletteColors.HoverOn(Color.Blend(background, ColorResolver.SurfaceBehind(this)), thumb, ControlDefaults.HoverCellContrast));
		}

		/// <summary>The cell of the track under the mouse, or -1.</summary>
		private int TrackCellAt(System.Drawing.Point position)
		{
			bool isVertical = _orientation == SliderOrientation.Vertical;
			if (!isVertical && position.Y != Margin.Top) return -1;
			int cell = (isVertical ? position.Y : position.X) - GetTrackStart();
			return cell >= 0 && cell < GetTrackLength() ? cell : -1;
		}

		private int PartAt(System.Drawing.Point position)
		{
			int cell = TrackCellAt(position);
			return cell < 0 ? NoPart : (int)ThumbFor(cell, GetTrackLength(), out _);
		}

		/// <summary>The thumb a press on the track takes hold of, and whether it has to jump there.</summary>
		private ActiveThumb ThumbFor(int cell, int trackLength, out bool jumps)
		{
			int low = SliderRenderingHelper.ValueToPosition(_lowValue, _minValue, _maxValue, trackLength);
			int high = SliderRenderingHelper.ValueToPosition(_highValue, _minValue, _maxValue, trackLength);
			if (_orientation == SliderOrientation.Vertical)
			{
				low = trackLength - 1 - low;
				high = trackLength - 1 - high;
			}

			int toLow = Math.Abs(cell - low), toHigh = Math.Abs(cell - high);
			jumps = Math.Min(toLow, toHigh) > ControlDefaults.SliderThumbHitRadius;
			if (jumps) return toLow < toHigh ? ActiveThumb.Low : ActiveThumb.High;
			return toHigh <= ControlDefaults.SliderThumbHitRadius ? ActiveThumb.High : ActiveThumb.Low; // the high one is on top
		}

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!_isEnabled) return false;

			UpdateHover(args);

			if (args.HasAnyFlag(MouseFlags.MouseEnter, MouseFlags.MouseLeave))
				return false;

			bool isVertical = _orientation == SliderOrientation.Vertical;

			// Handle drag-in-progress: use absolute position for smooth tracking
			if (_isMouseDragging && args.HasAnyFlag(MouseFlags.Button1Dragged, MouseFlags.Button1Pressed))
			{
				SetActiveThumbFromMousePosition(args, isVertical);
				args.Handled = true;
				return true;
			}

			// Handle drag end
			if (args.HasFlag(MouseFlags.Button1Released) && _isMouseDragging)
			{
				_isMouseDragging = false;
				_isDragging = false;
				Invalidate(Invalidation.Relayout);
				args.Handled = true;
				return true;
			}

			// Handle press to start drag or jump
			if (args.HasFlag(MouseFlags.Button1Pressed) && !_isMouseDragging)
			{
				if (!HasFocus)
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);

				int trackStart = GetTrackStart();
				int trackLength = GetTrackLength();
				int clickPos = isVertical ? args.Position.Y : args.Position.X;
				int trackPos = clickPos - trackStart;

				if (trackLength > 0 && trackPos >= 0 && trackPos < trackLength)
				{
					_activeThumb = ThumbFor(trackPos, trackLength, out bool jumps);
					if (jumps)
					{
						double newValue = SliderRenderingHelper.PositionToValue(
							isVertical ? trackLength - 1 - trackPos : trackPos, _minValue, _maxValue, trackLength);
						double snapped = SliderRenderingHelper.SnapToStep(newValue, _minValue, _maxValue, _step);
						if (_activeThumb == ActiveThumb.Low) LowValue = snapped;
						else HighValue = snapped;
					}

					_isMouseDragging = true;
					_isDragging = true;
				}

				args.Handled = true;
				Invalidate(Invalidation.Relayout);
				return true;
			}

			return false;
		}

		/// <summary>
		/// Sets the active thumb's value based on absolute mouse position for smooth tracking.
		/// </summary>
		private void SetActiveThumbFromMousePosition(MouseEventArgs args, bool isVertical)
		{
			int trackStart = GetTrackStartAbsolute();
			int trackLength = GetTrackLength();
			if (trackLength <= 0) return;

			int mousePos = isVertical ? args.WindowPosition.Y : args.WindowPosition.X;
			int trackPos = Math.Clamp(mousePos - trackStart, 0, trackLength - 1);

			double newValue;
			if (isVertical)
				newValue = SliderRenderingHelper.PositionToValue(trackLength - 1 - trackPos, _minValue, _maxValue, trackLength);
			else
				newValue = SliderRenderingHelper.PositionToValue(trackPos, _minValue, _maxValue, trackLength);

			double snapped = SliderRenderingHelper.SnapToStep(newValue, _minValue, _maxValue, _step);

			if (_activeThumb == ActiveThumb.Low)
				LowValue = snapped;
			else
				HighValue = snapped;
		}

		/// <summary>
		/// Gets the absolute (window-relative) track start position.
		/// </summary>
		private int GetTrackStartAbsolute()
		{
			if (_orientation == SliderOrientation.Horizontal)
			{
				int start = _lastLayoutBounds.X + Margin.Left;
				if (_showMinMaxLabels)
					start += FormatValue(_minValue).Length + ControlDefaults.SliderLabelSpacing;
				return start + 1; // past the end cap
			}
			else
			{
				int start = _lastLayoutBounds.Y + Margin.Top;
				if (_showMinMaxLabels) start += 1;
				return start + 1; // past the end cap
			}
		}

		private int GetTrackStart()
		{
			if (_orientation == SliderOrientation.Horizontal)
			{
				int start = Margin.Left;
				if (_showMinMaxLabels)
					start += FormatValue(_minValue).Length + ControlDefaults.SliderLabelSpacing;
				return start + 1; // past the end cap
			}
			else
			{
				int start = Margin.Top;
				if (_showMinMaxLabels) start += 1;
				return start + 1; // past the end cap
			}
		}

		private int GetTrackLength()
		{
			if (_lastLayoutBounds.Width <= 0 && _lastLayoutBounds.Height <= 0)
				return ControlDefaults.SliderMinTrackLength;

			if (_orientation == SliderOrientation.Horizontal)
			{
				int available = _lastLayoutBounds.Width - Margin.Left - Margin.Right;
				if (_showMinMaxLabels)
				{
					available -= FormatValue(_minValue).Length + FormatValue(_maxValue).Length +
						ControlDefaults.SliderLabelSpacing * 2;
				}
				if (_showValueLabel)
				{
					available -= FormatValue(_maxValue).Length * 2 + 1 + ControlDefaults.SliderLabelSpacing;
				}
				return Math.Max(ControlDefaults.SliderMinTrackLength, available - 2);
			}
			else
			{
				int available = _lastLayoutBounds.Height - Margin.Top - Margin.Bottom;
				if (_showMinMaxLabels) available -= 2;
				return Math.Max(ControlDefaults.SliderMinTrackLength, available - 2);
			}
		}
	}
}
