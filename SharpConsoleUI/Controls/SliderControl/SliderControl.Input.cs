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
	public partial class SliderControl
	{
		/// <inheritdoc/>
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			if (!_isEnabled || !HasFocus)
				return false;

			_hover.Clear(); // the keyboard took over, until the mouse moves

			bool isVertical = _orientation == SliderOrientation.Vertical;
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
					// Non-primary axis arrows are not handled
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
					Value = _minValue;
					return true;

				case ConsoleKey.End:
					Value = _maxValue;
					return true;

				default:
					return false;
			}

			if (handled && Math.Abs(delta) > 0)
			{
				Value = _value + delta;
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

		private int PartAt(System.Drawing.Point position) => TrackCellAt(position) < 0 ? NoPart : 0;

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!_isEnabled) return false;

			UpdateHover(args);

			// Ignore synthetic enter/leave events
			if (args.HasAnyFlag(MouseFlags.MouseEnter, MouseFlags.MouseLeave))
				return false;

			bool isVertical = _orientation == SliderOrientation.Vertical;

			// Handle drag-in-progress: use absolute position for smooth tracking
			if (_isMouseDragging && args.HasAnyFlag(MouseFlags.Button1Dragged, MouseFlags.Button1Pressed))
			{
				SetValueFromMousePosition(args, isVertical);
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

			// Handle press to start drag or jump to position
			if (args.HasFlag(MouseFlags.Button1Pressed) && !_isMouseDragging)
			{
				if (!HasFocus)
				{
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
				}

				// Calculate position on track
				int trackStart = GetTrackStart();
				int trackLength = GetTrackLength();
				int clickPos = isVertical ? args.Position.Y : args.Position.X;
				int trackPos = clickPos - trackStart;

				if (trackLength > 0 && trackPos >= 0 && trackPos < trackLength)
				{
					// Check if click is near the thumb
					int thumbPos = SliderRenderingHelper.ValueToPosition(_value, _minValue, _maxValue, trackLength);
					if (isVertical) thumbPos = trackLength - 1 - thumbPos; // the highest value is on the first row
					int distance = Math.Abs(trackPos - thumbPos);

					if (distance > ControlDefaults.SliderThumbHitRadius)
					{
						// Jump to clicked position
						SetValueFromTrackPosition(trackPos, trackLength, isVertical);
					}

					// Start drag (whether on thumb or after jump)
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
		/// Sets the value based on the current absolute mouse position on the track.
		/// Uses absolute positioning instead of delta-based for smooth, responsive tracking.
		/// </summary>
		private void SetValueFromMousePosition(MouseEventArgs args, bool isVertical)
		{
			int trackStart = GetTrackStartAbsolute();
			int trackLength = GetTrackLength();
			if (trackLength <= 0) return;

			// Use window-relative position for absolute coordinate
			int mousePos = isVertical ? args.WindowPosition.Y : args.WindowPosition.X;
			int trackPos = Math.Clamp(mousePos - trackStart, 0, trackLength - 1);

			SetValueFromTrackPosition(trackPos, trackLength, isVertical);
		}

		/// <summary>
		/// Converts a track position to a value and sets it.
		/// </summary>
		private void SetValueFromTrackPosition(int trackPos, int trackLength, bool isVertical)
		{
			double newValue;
			if (isVertical)
			{
				newValue = SliderRenderingHelper.PositionToValue(trackLength - 1 - trackPos, _minValue, _maxValue, trackLength);
			}
			else
			{
				newValue = SliderRenderingHelper.PositionToValue(trackPos, _minValue, _maxValue, trackLength);
			}
			Value = SliderRenderingHelper.SnapToStep(newValue, _minValue, _maxValue, _step);
		}

		/// <summary>
		/// Gets the absolute (window-relative) X or Y of the track start,
		/// using the last layout bounds for the absolute offset.
		/// </summary>
		private int GetTrackStartAbsolute()
		{
			if (_orientation == SliderOrientation.Horizontal)
			{
				int start = _lastLayoutBounds.X + Margin.Left;
				if (_showMinMaxLabels)
					start += FormatValue(_minValue).Length + ControlDefaults.SliderLabelSpacing;
				return start + 1; // +1 to skip left end-cap
			}
			else
			{
				int start = _lastLayoutBounds.Y + Margin.Top;
				if (_showMinMaxLabels)
					start += 1;
				return start + 1; // +1 to skip top end-cap
			}
		}

		private int GetTrackStart()
		{
			if (_orientation == SliderOrientation.Horizontal)
			{
				int start = Margin.Left;
				if (_showMinMaxLabels)
					start += FormatValue(_minValue).Length + ControlDefaults.SliderLabelSpacing;
				return start + 1; // +1 to skip left end-cap
			}
			else
			{
				int start = Margin.Top;
				if (_showMinMaxLabels)
					start += FormatValue(_maxValue).Length > 0 ? 1 : 0; // max label row
				return start + 1; // +1 to skip top end-cap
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
					available -= FormatValue(_maxValue).Length + ControlDefaults.SliderLabelSpacing;
				}
				// Reserve 2 for end-caps (must match rendering calculation)
				return Math.Max(ControlDefaults.SliderMinTrackLength, available - 2);
			}
			else
			{
				int available = _lastLayoutBounds.Height - Margin.Top - Margin.Bottom;
				if (_showMinMaxLabels)
					available -= 2; // min and max label rows
									// Reserve 2 for end-caps (must match rendering calculation)
				return Math.Max(ControlDefaults.SliderMinTrackLength, available - 2);
			}
		}
	}
}
