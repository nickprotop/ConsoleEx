// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class TimePickerControl
	{
		private HoverPart<int>? _hoverPart;
		private HoverPart<int> _hover => _hoverPart ??= new HoverPart<int>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>Gets or sets whether the part of the time lights up under the mouse, with or without the focus.</summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the background of the part of the time under the mouse. Null, the default, takes the color of the theme, else a
		/// tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of the part of the time under the mouse. Null, the default, keeps the text readable on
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
				(theme?.TimePickerHoverForegroundColor, theme?.TimePickerHoverBackgroundColor), (foreground, background));
		}
		private const int NoPart = -1;

		private int PartAt(System.Drawing.Point position) =>
			position.Y == Margin.Top ? HitTestSegment(_lastLayoutBounds.X + position.X) : NoPart;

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
			if (!_isEnabled || !WantsMouseEvents)
				return false;

			UpdateHover(args);

			if (args.HasFlag(MouseFlags.MouseLeave))
			{
				MouseLeave?.Invoke(this, args);
				return true;
			}

			if (args.HasFlag(MouseFlags.MouseEnter))
			{
				MouseEnter?.Invoke(this, args);
				return true;
			}

			if (args.HasAnyFlag(MouseFlags.ReportMousePosition))
			{
				MouseMove?.Invoke(this, args);
				return true;
			}

			// Determine absolute click X position
			int clickAbsX = _lastLayoutBounds.X + args.Position.X;
			int clickAbsY = _lastLayoutBounds.Y + args.Position.Y;

			// Check within content row
			int contentY = _lastLayoutBounds.Y + Margin.Top;
			if (clickAbsY != contentY)
				return false;

			// Mouse wheel on focused segment — only respond if already focused.
			// Don't steal focus on wheel; let parent scroll instead.
			if (args.HasAnyFlag(MouseFlags.WheeledDown | MouseFlags.WheeledUp))
			{
				if (!HasFocus)
					return false;

				int delta = args.HasFlag(MouseFlags.WheeledUp) ? 1 : -1;
				_pendingDigit = -1;
				IncrementSegment(_focusedSegment, delta);
				args.Handled = true;
				return true;
			}

			if (args.HasFlag(MouseFlags.Button1Clicked))
			{
				if (!HasFocus)
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);

				// Hit-test against segment positions
				int hitSegment = HitTestSegment(clickAbsX);
				if (hitSegment >= 0)
				{
					_pendingDigit = -1;
					_focusedSegment = hitSegment;
					Invalidate(Invalidation.Relayout);
				}

				MouseClick?.Invoke(this, args);
				args.Handled = true;
				return true;
			}

			if (args.HasFlag(MouseFlags.Button1DoubleClicked))
			{
				MouseDoubleClick?.Invoke(this, args);
				args.Handled = true;
				return true;
			}

			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				MouseRightClick?.Invoke(this, args);
				return true;
			}

			return false;
		}

		private int HitTestSegment(int absX)
		{
			for (int i = 0; i < _segmentXPositions.Length; i++)
			{
				int segStart = _segmentXPositions[i];
				int segEnd = segStart + _segmentWidths[i];
				if (absX >= segStart && absX < segEnd)
					return i;
			}
			return -1;
		}
	}
}
