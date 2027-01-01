// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Layout;
using Size = System.Drawing.Size;

namespace SharpConsoleUI.Controls
{
	public partial class DatePickerControl
	{
		#region Portal Lifecycle

		// The window the popup is in, while it is open
		private Window? _portalWindow;

		void IPopupOwner.ClosePopup() => CloseCalendar();

		private void OpenCalendar()
		{
			if (_isCalendarOpen) return;

			_isCalendarOpen = true;
			_mouseHoveredDay = -1;

			// Initialize display month from selected date or today
			var baseDate = _selectedDate ?? DateTime.Today;
			_displayMonth = new DateTime(baseDate.Year, baseDate.Month, 1);
			_highlightedDay = baseDate.Day;

			UpdateCalendarCache();
			CalculateCalendarBounds();

			var window = this.GetParentWindow();
			if (window != null)
			{
				_portalContent = new CalendarPortalContent(this);
				_portalContent.BorderStyle = Drawing.BoxChars.Rounded;
				_portalContent.DismissOnOutsideClick = true;
				_portalContent.DismissRequested += (s, e) => CloseCalendar();
				_calendarPortal = window.CreatePortal(this, _portalContent);
				_portalWindow = window;
				window.PopupOwners.Add(this);
			}

			OnPropertyChanged(nameof(IsCalendarOpen));
			Invalidate(Invalidation.Relayout);
		}

		private void CloseCalendar()
		{
			if (!_isCalendarOpen) return;

			// The window is remembered: a control that was removed can no longer find it.
			_portalWindow?.PopupOwners.Remove(this);
			if (_calendarPortal != null) _portalWindow?.RemovePortal(this, _calendarPortal);
			_calendarPortal = null;
			_portalContent = null;
			_portalWindow = null;

			_isCalendarOpen = false;
			_mouseHoveredDay = -1;

			OnPropertyChanged(nameof(IsCalendarOpen));
			Invalidate(Invalidation.Relayout);
		}

		#endregion

		#region Portal Bounds

		private Rectangle _calendarBounds;

		private void CalculateCalendarBounds()
		{
			int screenWidth = 160;
			int screenHeight = 40;

			var window = this.GetParentWindow();
			if (window != null)
			{
				screenWidth = window.Width;
				screenHeight = window.Height;
			}

			// Portal size includes border (2 chars each side)
			int portalWidth = ControlDefaults.CalendarPortalWidth + 2;
			int portalHeight = ControlDefaults.CalendarPortalHeight + 2;

			int headerX = _lastLayoutBounds.X + Margin.Left;
			int headerY = _lastLayoutBounds.Y + Margin.Top;

			var request = new PortalPositionRequest(
				Anchor: new Rectangle(headerX, headerY, portalWidth, 1),
				ContentSize: new Size(portalWidth, portalHeight),
				ScreenBounds: new Rectangle(0, 0, screenWidth, screenHeight),
				Placement: PortalPlacement.BelowOrAbove
			);

			var result = PortalPositioner.Calculate(request);
			_calendarBounds = result.Bounds;
		}

		internal Rectangle GetCalendarPortalBounds()
		{
			return _calendarBounds;
		}

		#endregion
	}
}
