// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;

namespace SharpConsoleUI.Controls
{
	public partial class ScrollbarControl
	{
		#region IMouseAwareControl Implementation

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (args.Handled || !_isEnabled) return false;
			Helpers.MouseCrossing.Raise(this, args, MouseEnter, MouseLeave, MouseMove);

			UpdateHover(args);

			int trackLength = TrackLength(ActualWidth, ActualHeight);
			if (trackLength <= 0 || IsHidden) return false;

			bool isWheel = args.HasFlag(Drivers.MouseFlags.WheeledUp) || args.HasFlag(Drivers.MouseFlags.WheeledDown);
			if (isWheel)
			{
				// A notch that cannot move the value is left unhandled so it reaches the containers
				// around the bar, matching ScrollablePanelControl. Swallowing it strands a bar that
				// is already at an end inside a scrollable page.
				int before = _value;

				if (args.HasFlag(Drivers.MouseFlags.WheeledUp))
					SetValueFromUser(_value - _mouseWheelScrollSpeed);
				else
					SetValueFromUser(_value + _mouseWheelScrollSpeed);

				if (_value == before) return false;

				args.Handled = true;
				return true;
			}

			if (args.HasAnyFlag(Drivers.MouseFlags.Button1Pressed, Drivers.MouseFlags.Button1Dragged,
				Drivers.MouseFlags.Button1Released, Drivers.MouseFlags.Button1Clicked))
			{
				var route = _gesture.Route(args, press => RegionAt(press, trackLength));

				if (route.Phase == GesturePhase.None && args.HasFlag(Drivers.MouseFlags.Button1Clicked))
					route = new GestureRoute<ScrollbarGestureRegion>(GesturePhase.Down, RegionAt(args, trackLength));

				if (route.Phase != GesturePhase.None && route.Region == ScrollbarGestureRegion.Track)
					return HandleTrackGesture(route.Phase, args, trackLength);
			}

			return false;
		}

		/// <summary>Where an event falls along the track, whose first cell comes after the margin.</summary>
		private int PositionOnTrack(MouseEventArgs args) => _orientation == ScrollbarOrientation.Vertical
			? args.Position.Y - Margin.Top
			: args.Position.X - Margin.Left;

		private ScrollbarGestureRegion RegionAt(MouseEventArgs args, int trackLength)
		{
			int position = PositionOnTrack(args);
			return position >= 0 && position < trackLength ? ScrollbarGestureRegion.Track : ScrollbarGestureRegion.None;
		}

		private bool HandleTrackGesture(GesturePhase phase, MouseEventArgs args, int trackLength)
		{
			int relativePos = PositionOnTrack(args);
			var metrics = TrackMetrics(trackLength);

			switch (phase)
			{
				case GesturePhase.Down:
					_thumbDragging = false;
					{
						var zone = ScrollbarInput.HitTest(metrics, relativePos);
						if (zone == ScrollbarHitZone.Thumb)
						{
							_thumbDragging = true;
							_dragStartPointerPos = relativePos;
							_dragStartThumbPos = ScrollbarGeometry.ThumbPosForOffset(metrics);
						}
						else if (zone != ScrollbarHitZone.None)
						{
							int newValue = ScrollbarInput.OffsetForZone(metrics, zone, _smallChange, LargeChange);
							SetValueFromUser(newValue);
						}
					}
					args.Handled = true;
					return true;

				case GesturePhase.Move:
					if (_thumbDragging)
					{
						int delta = relativePos - _dragStartPointerPos;
						int newValue = ScrollbarInput.OffsetForDrag(metrics, _dragStartThumbPos, delta);
						SetValueFromUser(newValue);
					}
					args.Handled = true;
					return true;

				default: // Up
					_thumbDragging = false;
					args.Handled = true;
					return true;
			}
		}

		#endregion
	}
}
