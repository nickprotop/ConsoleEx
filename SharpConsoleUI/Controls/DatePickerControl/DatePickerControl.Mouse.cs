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
	public partial class DatePickerControl
	{
		#region IMouseAwareControl - Inline Header

		private HoverPart<int>? _hoverPart;
		private HoverPart<int> _hover => _hoverPart ??= new HoverPart<int>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>Gets or sets whether the part of the date, or the day in the calendar, lights up under the mouse, with or without the focus.</summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the background of the part of the date, or the day in the calendar, under the mouse. Null, the default, takes the color of the theme, else a
		/// tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of the part of the date, or the day in the calendar, under the mouse. Null, the default, keeps the text readable on
		/// <see cref="HoverBackgroundColor"/>.
		/// </summary>
		public Color? HoverForegroundColor
		{
			get => _hoverForegroundColor;
			set => SetAppearance(ref _hoverForegroundColor, value);
		}

		/// <summary>The colors under the mouse, on top of those there are now.</summary>
		private (Color Foreground, Color Background) HoverFace(Color foreground, Color background)
		{
			var theme = Container?.GetConsoleWindowSystem?.Theme;
			return ColorResolver.HoverFace(this, (_hoverForegroundColor, _hoverBackgroundColor), ColorRole,
				(theme?.DatePickerHoverForegroundColor, theme?.DatePickerHoverBackgroundColor), (foreground, background));
		}
		private const int NoPart = -1;
		private const int IndicatorPart = -2;

		/// <summary>A part of the date, the button of the calendar, or neither.</summary>
		private int PartAt(System.Drawing.Point position)
		{
			if (position.Y != Margin.Top) return NoPart;
			int x = position.X - Margin.Left;
			int start = Parsing.MarkupParser.StripLength(_prompt) + 1;
			if (x < start) return NoPart;
			for (int i = 0; i < _segments.Length; i++)
			{
				if (i > 0) start++; // the separator
				if (x >= start && x < start + _segments[i].DisplayWidth) return i;
				start += _segments[i].DisplayWidth;
			}
			int width = Parsing.MarkupParser.StripLength(ControlDefaults.DatePickerDropdownIndicator) + 2; // a space on each side
			return x >= start && x < start + width ? IndicatorPart : NoPart;
		}

		/// <summary>Lights what the mouse is over, or puts it out.</summary>
		private void UpdateHover(MouseEventArgs args)
		{
			int part = args.HasFlag(MouseFlags.MouseLeave) ? NoPart : PartAt(args.Position);
			if (_hoverEnabled && part != NoPart) _hover.MoveTo(part);
			else _hover.Clear();
		}

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!_isEnabled)
				return false;

			UpdateHover(args);

			if (args.HasFlag(MouseFlags.MouseLeave))
			{
				MouseLeave?.Invoke(this, args);
				Invalidate(Invalidation.Relayout);
				return true;
			}

			if (args.HasFlag(MouseFlags.MouseEnter))
			{
				MouseEnter?.Invoke(this, args);
				return true;
			}

			// Validate within actual rendered content area, not full layout bounds
			int contentHeight = _lastLayoutBounds.Height > 0 ? _lastLayoutBounds.Height : 1;
			if (args.Position.Y < Margin.Top ||
				args.Position.Y >= contentHeight - Margin.Bottom)
			{
				return false;
			}

			int contentX = args.Position.X - Margin.Left;
			if (contentX < 0 || contentX >= _lastContentWidth)
			{
				// Click is outside the visual content — close calendar if open
				if (_isCalendarOpen && args.HasFlag(MouseFlags.Button1Released))
				{
					CloseCalendar();
					Invalidate(Invalidation.Relayout);
					return true;
				}
				return false;
			}

			if (args.HasAnyFlag(MouseFlags.ReportMousePosition))
			{
				MouseMove?.Invoke(this, args);
				return true;
			}

			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				MouseRightClick?.Invoke(this, args);
				return true;
			}

			// Handle mouse down — capture focus and track press state
			if (args.HasAnyFlag(MouseFlags.Button1Pressed))
			{
				if (!HasFocus)
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);

				_isHeaderPressed = true;
				Invalidate(Invalidation.Relayout);
				return true;
			}

			// Handle mouse up — perform action on complete click
			if (args.HasFlag(MouseFlags.Button1Released))
			{
				bool wasPressed = _isHeaderPressed;
				_isHeaderPressed = false;

				if (!wasPressed)
					return true;

				int part = PartAt(args.Position);
				if (part >= 0)
				{
					_focusedSegment = part;
					_pendingDigit = -1;
				}
				else if (part == IndicatorPart)
				{
					if (_isCalendarOpen)
						CloseCalendar();
					else
						OpenCalendar();
				}

				MouseClick?.Invoke(this, args);
				Invalidate(Invalidation.Relayout);
				return true;
			}

			return false;
		}

		#endregion

		#region Calendar Portal Mouse

		/// <summary>The day at a cell of the calendar that can be chosen, or -1.</summary>
		private int DayAt(int x, int y) => DateAt(x, y) is { } date && IsDateInRange(date) ? date.Day : -1;

		/// <summary>
		/// The day at a place in the popup, border included. Its tooltip goes beside the calendar, where it covers no day.
		/// </summary>
		internal Helpers.TooltipPart? CalendarTooltipAt(System.Drawing.Point position, int width) =>
			DateAt(position.X - 1, position.Y - 1) is { } date
				? new Helpers.TooltipPart(date, new Layout.LayoutRect(0, position.Y, width - 1, 1), BesideAll: true)
				: null;

		/// <summary>The date at a cell of the calendar, which may be out of the range, or null.</summary>
		private DateTime? DateAt(int x, int y)
		{
			int row = y - CalendarHeaderRows, column = x / ControlDefaults.CalendarDayColumnWidth;
			if (row < 0 || row >= ControlDefaults.CalendarGridRows || column < 0 || column >= ControlDefaults.CalendarGridColumns || x < 0) return null;
			int day = row * ControlDefaults.CalendarGridColumns + column - _cachedStartColumn + 1;
			return day >= 1 && day <= _cachedDaysInMonth ? new DateTime(_displayMonth.Year, _displayMonth.Month, day) : null;
		}

		private const int CalendarHeaderRows = 2; // the month and the names of the days

		private void HoverDay(int day)
		{
			if (!_hoverEnabled) day = -1;
			if (_mouseHoveredDay == day) return;
			_mouseHoveredDay = day;
			Invalidate(Invalidation.Repaint);
		}

		internal bool ProcessCalendarMouseEvent(MouseEventArgs args)
		{
			if (!_isEnabled || !_isCalendarOpen)
				return false;

			int contentX = args.Position.X;
			int contentY = args.Position.Y;

			// Handle mouse wheel
			if (args.HasFlag(MouseFlags.WheeledUp))
			{
				NavigateCalendarMonth(-1);
				args.Handled = true;
				return true;
			}
			if (args.HasFlag(MouseFlags.WheeledDown))
			{
				NavigateCalendarMonth(1);
				args.Handled = true;
				return true;
			}

			if (args.HasFlag(MouseFlags.MouseLeave))
			{
				_mouseHoveredDay = -1;
				Invalidate(Invalidation.Relayout);
				return true;
			}

			if (args.HasFlag(MouseFlags.ReportMousePosition)) HoverDay(DayAt(contentX, contentY));

			// Row 0: Header with ◄ ►
			if (contentY == 0)
			{
				if (args.HasFlag(MouseFlags.Button1Released))
				{
					// ◄ is at position ~2, ► is at position ~innerWidth-3
					if (contentX <= 3)
						NavigateCalendarMonth(-1);
					else if (contentX >= ControlDefaults.CalendarPortalWidth - 5)
						NavigateCalendarMonth(1);
				}
				return true;
			}

			// Row 1: Day-of-week headers (non-interactive)
			if (contentY == 1)
				return true;

			// Rows 2-7: Day grid
			int gridRow = contentY - 2;
			if (gridRow >= 0 && gridRow < ControlDefaults.CalendarGridRows)
			{
				int col = contentX / ControlDefaults.CalendarDayColumnWidth;
				if (col >= 0 && col < ControlDefaults.CalendarGridColumns)
				{
					int cellIndex = gridRow * ControlDefaults.CalendarGridColumns + col;
					int dayNumber = cellIndex - _cachedStartColumn + 1;

					if (dayNumber >= 1 && dayNumber <= _cachedDaysInMonth)
					{
						if (args.HasAnyFlag(MouseFlags.ReportMousePosition))
						{
							return true;
						}

						if (args.HasFlag(MouseFlags.Button1Released))
						{
							_highlightedDay = dayNumber;
							SelectHighlightedDay();
							return true;
						}
					}
				}
				return true;
			}

			// Row 8: Today button
			int todayRow = 2 + ControlDefaults.CalendarGridRows;
			if (contentY == todayRow)
			{
				if (args.HasFlag(MouseFlags.Button1Released))
				{
					JumpToToday();
					SelectHighlightedDay();
				}
				return true;
			}

			return false;
		}

		#endregion
	}
}
