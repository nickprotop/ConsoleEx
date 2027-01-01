// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Timers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
using Size = System.Drawing.Size;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A progress bar control with both determinate (percentage) and indeterminate (pulsing) modes.
	/// Uses box-drawing character ━ (U+2501) for clean terminal rendering.
	/// </summary>
	public class ProgressBarControl : BaseControl, IColorRoleableControl
	{

		#region ColorRole

		private ColorRole _role = ColorRole.Default;
		private ThemeMode? _colorRoleMode;
		private bool _outline;

		/// <inheritdoc/>
		public ColorRole ColorRole
		{
			get => _role;
			set => SetAppearance(ref _role, value);
		}

		/// <inheritdoc/>
		public ThemeMode? ColorRoleMode
		{
			get => _colorRoleMode;
			set => SetAppearance(ref _colorRoleMode, value);
		}

		/// <inheritdoc/>
		public bool Outline
		{
			get => _outline;
			set => SetProperty(ref _outline, value);
		}

		#endregion

		private const char BAR_CHAR = '━'; // U+2501 - Box Drawings Heavy Horizontal

		// Animation
		private IDisposable? _animationSchedule;
		private int _animationInterval = 100;
		private int _pulsePosition;
		private int _pulseWidth = 5;
		private bool _isIndeterminate;

		// Colors (nullable for theme resolution)
		private Color? _filledColorValue;
		private Color? _unfilledColorValue;
		private Color? _percentageColorValue;
		private Color? _backgroundColorValue;

		// Value properties
		private double _value;
		private double _maxValue = 100.0;

		// Display options
		private int? _barWidth;
		private bool _showPercentage;
		private bool _showHeader;
		private string? _header;

		// Container override uses base.Container — see Container property below.

		/// <summary>
		/// Initializes a new instance of the <see cref="ProgressBarControl"/> class.
		/// </summary>
		public ProgressBarControl()
		{
			HorizontalAlignment = HorizontalAlignment.Stretch;
		}

		#region Value Properties

		/// <summary>
		/// Gets or sets the current progress value (0 to MaxValue).
		/// </summary>
		public double Value
		{
			get => _value;
			set => SetProperty(ref _value, value, v => Math.Max(0, Math.Min(v, _maxValue)));
		}

		/// <summary>
		/// Gets or sets the maximum value for the progress bar (default: 100).
		/// </summary>
		public double MaxValue
		{
			get => _maxValue;
			set => SetProperty(ref _maxValue, value, v => Math.Max(0.01, v));
		}

		#endregion

		#region Indeterminate Mode Properties

		/// <summary>
		/// Gets or sets whether the progress bar is in indeterminate mode (pulsing animation).
		/// Setting this to true starts the internal animation timer; false stops it.
		/// </summary>
		public bool IsIndeterminate
		{
			get => _isIndeterminate;
			set
			{
				if (_isIndeterminate == value) return;
				_isIndeterminate = value;
				OnPropertyChanged();

				if (value && Visible)
					StartAnimation();
				else
					StopAnimation();

				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets the animation interval in milliseconds (default: 100).
		/// Only affects indeterminate mode.
		/// </summary>
		public int AnimationInterval
		{
			get => _animationInterval;
			set
			{
				_animationInterval = Math.Max(10, value);
				OnPropertyChanged();

				// A schedule carries its interval, so changing it means asking for a
				// new one rather than mutating a live timer.
				if (_animationSchedule != null) StartAnimation();
			}
		}

		/// <summary>
		/// Gets or sets the width of the pulse segment in indeterminate mode (default: 5).
		/// </summary>
		public int PulseWidth
		{
			get => _pulseWidth;
			set => SetProperty(ref _pulseWidth, value, v => Math.Max(1, v));
		}

		#endregion

		#region Display Properties

		/// <summary>
		/// Gets or sets the fixed width of the bar in characters.
		/// When null, the bar stretches to fill available width.
		/// </summary>
		public int? BarWidth
		{
			get => _barWidth;
			set => SetProperty(ref _barWidth, value, v => v.HasValue ? Math.Max(1, v.Value) : null);
		}

		/// <summary>
		/// Gets or sets whether to show the percentage text after the bar.
		/// Only displayed in determinate mode.
		/// </summary>
		public bool ShowPercentage
		{
			get => _showPercentage;
			set => SetProperty(ref _showPercentage, value);
		}

		/// <summary>
		/// Gets or sets whether to show the header text above the bar.
		/// </summary>
		public bool ShowHeader
		{
			get => _showHeader;
			set => SetProperty(ref _showHeader, value);
		}

		/// <summary>
		/// Gets or sets the header text displayed above the bar.
		/// </summary>
		public string? Header
		{
			get => _header;
			set => SetProperty(ref _header, value);
		}

		#endregion

		#region Color Properties

		/// <summary>
		/// Gets or sets the color for the filled portion of the bar.
		/// When null, uses theme color or default (Cyan1).
		/// </summary>
		public Color? FilledColor
		{
			get => _filledColorValue
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.ProgressBarFilledColor ?? Color.Cyan1;
			set => SetAppearance(ref _filledColorValue, value);
		}

		/// <summary>
		/// Gets or sets the color for the unfilled portion of the bar.
		/// When null, uses theme color or default (Grey35).
		/// </summary>
		public Color? UnfilledColor
		{
			get => _unfilledColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ProgressBarUnfilledColor ?? Color.Grey35;
			set => SetAppearance(ref _unfilledColorValue, value);
		}

		/// <summary>
		/// Gets or sets the color for the percentage text.
		/// When null, uses theme color or default (White).
		/// </summary>
		public Color? PercentageColor
		{
			get => _percentageColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ProgressBarPercentageColor ?? Color.White;
			set => SetAppearance(ref _percentageColorValue, value);
		}

		/// <summary>
		/// Gets or sets the background color.
		/// When null, inherits from the container.
		/// </summary>
		public Color? BackgroundColor
		{
			get => _backgroundColorValue;
			set => SetAppearance(ref _backgroundColorValue, value);
		}

		#endregion

		#region BaseControl Overrides

		/// <inheritdoc/>
		public override int? ContentWidth => Width;

		/// <inheritdoc/>
		public override IContainer? Container
		{
			get => base.Container;
			set
			{
				// Stop animation when removed from container
				if (value == null && base.Container != null)
					StopAnimation();

				base.Container = value;

				// And START it here rather than in IsIndeterminate's setter: a control
				// is usually configured before it is added to a window, and until then
				// there is no system to schedule the pulse against.
				if (value != null && _isIndeterminate && Visible)
					StartAnimation();

				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Gets or sets whether the bar is shown. The pulse of an indeterminate bar asks for
		/// frames, so it stops while nobody can see it.
		/// </summary>
		public override bool Visible
		{
			get => base.Visible;
			set
			{
				bool changed = base.Visible != value;
				base.Visible = value;
				if (!changed) return;
				if (!value) StopAnimation();
				else if (_isIndeterminate) StartAnimation();
			}
		}

		/// <inheritdoc/>
		public override int? Width
		{
			get => base.Width;
			set
			{
				var validatedValue = value.HasValue ? Math.Max(1, value.Value) : (int?)null;
				if (base.Width != validatedValue)
				{
					base.Width = validatedValue;
				}
			}
		}

		/// <inheritdoc/>
		public override Size GetLogicalContentSize()
		{
			int contentHeight = _showHeader && !string.IsNullOrEmpty(_header) ? 2 : 1;
			int contentWidth = CalculateContentWidth(50); // Use default width for logical size
			return new Size(contentWidth + Margin.Left + Margin.Right, contentHeight + Margin.Top + Margin.Bottom);
		}

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			StopAnimation();
		}

		#endregion

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int contentHeight = _showHeader && !string.IsNullOrEmpty(_header) ? 2 : 1;
			int height = contentHeight + Margin.Top + Margin.Bottom;

			int contentWidth;
			if (Width.HasValue)
			{
				// Explicit control width set — use it directly
				contentWidth = Width.Value - Margin.Left - Margin.Right;
			}
			else if (_barWidth.HasValue)
			{
				contentWidth = CalculateContentWidth(_barWidth.Value);
			}
			else
			{
				// Stretch mode: use max available width
				contentWidth = constraints.MaxWidth - Margin.Left - Margin.Right;
			}

			int width = contentWidth + Margin.Left + Margin.Right;

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);

			// In nested containers there is no system to schedule the pulse against
			// until the whole tree is in a window.
			if (_isIndeterminate && _animationSchedule == null && Visible)
				StartAnimation();

			// Resolve colors
			Color bgColor = _backgroundColorValue ?? Helpers.ColorResolver.InheritedBackground(Container) ?? defaultBg;
			Color filledColor = FilledColor ?? Color.Cyan1;
			Color unfilledColor = UnfilledColor ?? Color.Grey35;
			Color percentageColor = PercentageColor ?? Color.White;
			var effectiveBg = Color.Transparent;
			Color contentBg = _backgroundColorValue ?? Color.Transparent;

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;
			int currentY = startY;

			// Fill entire bounds with background first
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, defaultFg, effectiveBg);

			// Paint header if visible (supports markup like [cyan1]text[/])
			if (_showHeader && !string.IsNullOrEmpty(_header))
			{
				if (currentY >= clipRect.Y && currentY < clipRect.Bottom && currentY < bounds.Bottom)
				{
					// Fill the header line
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(startX, currentY, Math.Max(0, bounds.Width - Margin.Left - Margin.Right), 1), defaultFg, contentBg);

					// Parse header with markup support and paint cells
					var headerCells = Parsing.MarkupParser.Parse(_header, defaultFg, contentBg);
					int headerX = startX;
					foreach (var cell in headerCells)
					{
						if (headerX >= bounds.Right || headerX >= clipRect.Right)
							break;
						if (headerX >= clipRect.X)
							buffer.SetCell(headerX, currentY, cell);
						headerX++;
					}
				}
				currentY++;
			}

			// Calculate bar width
			int availableWidth = bounds.Width - Margin.Left - Margin.Right;
			int textWidth = CalculateContentWidth(0); // the percentage and the space before it
			int barWidth = Math.Max(1, Math.Min(_barWidth ?? int.MaxValue, availableWidth - textWidth));
			var contentClip = clipRect.Intersect(new LayoutRect(startX, bounds.Y, Math.Max(0, availableWidth), bounds.Height));

			// Paint bar line
			if (currentY >= clipRect.Y && currentY < clipRect.Bottom && currentY < bounds.Bottom)
			{
				// Fill the bar line background
				ControlRenderingHelpers.FillRect(buffer, new LayoutRect(startX, currentY, Math.Max(0, bounds.Width - Margin.Left - Margin.Right), 1), defaultFg, contentBg);

				int currentX = startX;

				if (_isIndeterminate)
				{
					// Indeterminate mode: paint pulsing bar
					PaintIndeterminateBar(buffer, contentClip, bounds, currentX, currentY, barWidth, filledColor, unfilledColor, contentBg);
				}
				else
				{
					// Determinate mode: paint filled/unfilled portions
					PaintDeterminateBar(buffer, contentClip, bounds, currentX, currentY, barWidth, filledColor, unfilledColor, contentBg);
					currentX = startX + barWidth;

					// Paint percentage if showing
					if (_showPercentage)
					{
						currentX++; // Space before percentage
						buffer.WriteStringClipped(currentX, currentY, GetPercentageText(), percentageColor, bgColor, contentClip);
					}
				}
			}
			currentY++;

			// Fill bottom margin
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, currentY, defaultFg, effectiveBg);
		}

		#endregion

		#region Private Methods

		private void PaintDeterminateBar(CharacterBuffer buffer, LayoutRect clipRect, LayoutRect bounds,
			int startX, int y, int barWidth, Color filledColor, Color unfilledColor, Color bgColor)
		{
			double percent = Math.Clamp(_value / _maxValue, 0.0, 1.0);
			int filledChars = (int)Math.Round(percent * barWidth);
			int unfilledChars = barWidth - filledChars;

			int currentX = startX;

			// Paint filled portion
			for (int i = 0; i < filledChars; i++)
			{
				if (currentX >= clipRect.X && currentX < clipRect.Right && currentX < bounds.Right)
				{
					Color cellBg = bgColor;
					buffer.SetNarrowCell(currentX, y, BAR_CHAR, filledColor, cellBg);
				}
				currentX++;
			}

			// Paint unfilled portion
			for (int i = 0; i < unfilledChars; i++)
			{
				if (currentX >= clipRect.X && currentX < clipRect.Right && currentX < bounds.Right)
				{
					Color cellBg = bgColor;
					buffer.SetNarrowCell(currentX, y, BAR_CHAR, unfilledColor, cellBg);
				}
				currentX++;
			}
		}

		private void PaintIndeterminateBar(CharacterBuffer buffer, LayoutRect clipRect, LayoutRect bounds,
			int startX, int y, int barWidth, Color filledColor, Color unfilledColor, Color bgColor)
		{
			// Written and read on the same thread now that the pulse is advanced by a
			// scheduled repaint rather than a pool timer, so no publication is needed.
			int pulseStart = _pulsePosition % barWidth;

			for (int i = 0; i < barWidth; i++)
			{
				int currentX = startX + i;
				if (currentX >= clipRect.X && currentX < clipRect.Right && currentX < bounds.Right)
				{
					// Check if this position is within the pulse
					bool inPulse = false;
					int pulseEnd = pulseStart + _pulseWidth;

					if (pulseEnd <= barWidth)
					{
						// Pulse doesn't wrap
						inPulse = i >= pulseStart && i < pulseEnd;
					}
					else
					{
						// Pulse wraps around
						inPulse = i >= pulseStart || i < (pulseEnd % barWidth);
					}

					Color charColor = inPulse ? filledColor : unfilledColor;
					Color cellBg = bgColor;
					buffer.SetNarrowCell(currentX, y, BAR_CHAR, charColor, cellBg);
				}
			}
		}

		private string GetPercentageText()
		{
			double percent = Math.Clamp((_value / _maxValue) * 100, 0.0, 100.0);
			return $"{percent:F0}%";
		}

		private int CalculateContentWidth(int barWidth)
		{
			int width = barWidth;

			if (_showPercentage && !_isIndeterminate)
			{
				width += 1 + UnicodeWidth.GetStringWidth(GetPercentageText()); // Space + percentage
			}

			return width;
		}

		private void StartAnimation()
		{
			// Not StopAnimation: that resets the pulse to the left edge, which would
			// make a change of AnimationInterval visibly restart the animation.
			_animationSchedule?.Dispose();
			_animationSchedule = null;

			// Serviced by the frame, on the UI thread, rather than by a timer of this
			// control's own on a pool thread. _pulsePosition is therefore written and
			// read by the same thread, which is why the Interlocked/Volatile pairing
			// this used to need is gone.
			_animationSchedule = Container?.GetConsoleWindowSystem?.ScheduleRepaint(
				TimeSpan.FromMilliseconds(_animationInterval),
				() =>
				{
					_pulsePosition++;
					Invalidate(Invalidation.Repaint);
				});
		}

		private void StopAnimation()
		{
			_animationSchedule?.Dispose();
			_animationSchedule = null;
			_pulsePosition = 0;
		}

		#endregion

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			base.DescribeState(w);
			// With its range: 70 is nearly full on a percentage and nearly empty
			// on a thousand, and a bar that looks wrong is usually a range that is.
			w.Value(Value, 0, MaxValue);
		}

	}
}
