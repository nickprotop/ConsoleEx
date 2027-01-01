// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
using Size = System.Drawing.Size;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Represents a color threshold for gradient bar effects.
	/// When the bar value reaches or exceeds the threshold percentage, this color is used.
	/// </summary>
	/// <param name="Threshold">The percentage threshold (0-100) at which this color activates.</param>
	/// <param name="Color">The color to use when value meets or exceeds the threshold.</param>
	public record struct ColorThreshold(double Threshold, Color Color);

	/// <summary>
	/// A horizontal bar graph control for visualizing percentage-based data.
	/// Displays a filled/unfilled bar with optional label, value, and custom colors.
	/// </summary>
	public partial class BarGraphControl : BaseControl, IColorRoleableControl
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

		private const int DEFAULT_BAR_WIDTH = 20;
		private const char FILLED_CHAR = '█';
		private const char EMPTY_CHAR = '░';

		private Color? _backgroundColorValue;
		private int _barWidth = DEFAULT_BAR_WIDTH;
		private Color? _filledColor;
		private Color? _foregroundColorValue;
		private string _label = string.Empty;
		private int? _labelWidth;
		private string _labelSeparator = ": ";
		private double _maxValue = 100.0;
		private bool _showLabel = true;
		private bool _showValue = true;
		private Color? _unfilledColor;
		private double _value;
		private string _valueFormat = "F1";
		private readonly object _thresholdsLock = new();
		private List<ColorThreshold>? _colorThresholds;

		// Gradient support
		private ColorGradient? _smoothGradient;

		/// <summary>
		/// Initializes a new instance of the <see cref="BarGraphControl"/> class.
		/// </summary>
		public BarGraphControl()
		{
		}

		/// <summary>
		/// Gets or sets the background color of the control.
		/// When null, inherits from the container.
		/// </summary>
		public Color? BackgroundColor
		{
			get => _backgroundColorValue;
			set => SetAppearance(ref _backgroundColorValue, value);
		}

		/// <summary>
		/// Gets or sets the width of the bar in characters.
		/// </summary>
		public int BarWidth
		{
			get => _barWidth;
			set => SetProperty(ref _barWidth, value, v => Math.Max(1, v));
		}

		/// <summary>
		/// Gets or sets the color for the filled portion of the bar.
		/// </summary>
		public Color FilledColor
		{
			get => _filledColor
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.ProgressBarFilledColor ?? Color.Cyan1;
			set => SetAppearance(ref _filledColor, value);
		}

		/// <summary>
		/// Gets or sets the foreground color for labels and values.
		/// When null, inherits from the container.
		/// </summary>
		public Color? ForegroundColor
		{
			get => _foregroundColorValue;
			set => SetAppearance(ref _foregroundColorValue, value);
		}

		/// <summary>
		/// Gets or sets the label text displayed before the bar.
		/// </summary>
		public string Label
		{
			get => _label;
			set => SetProperty(ref _label, value, v => v ?? string.Empty);
		}

		/// <summary>
		/// Gets or sets the fixed width for the label column in characters.
		/// When set, labels are padded or truncated to this width, ensuring bars align vertically.
		/// When null (default), the label uses its natural length.
		/// </summary>
		public int? LabelWidth
		{
			get => _labelWidth;
			set => SetProperty(ref _labelWidth, value, v => v.HasValue ? Math.Max(0, v.Value) : null);
		}

		/// <summary>
		/// Gets or sets the separator written between the label and the bar. Defaults to
		/// <c>": "</c>; set to <c>" "</c> (or <see cref="string.Empty"/>) to omit the colon.
		/// </summary>
		public string LabelSeparator
		{
			get => _labelSeparator;
			set => SetProperty(ref _labelSeparator, value, v => v ?? string.Empty);
		}

		/// <summary>
		/// Gets or sets the maximum value for the bar (100% fill).
		/// </summary>
		public double MaxValue
		{
			get => _maxValue;
			set => SetProperty(ref _maxValue, value, v => Math.Max(0.01, v));
		}

		/// <summary>
		/// Gets or sets whether to show the label.
		/// </summary>
		public bool ShowLabel
		{
			get => _showLabel;
			set => SetProperty(ref _showLabel, value);
		}

		/// <summary>
		/// Gets or sets whether to show the value after the bar.
		/// </summary>
		public bool ShowValue
		{
			get => _showValue;
			set => SetProperty(ref _showValue, value);
		}

		/// <summary>The theme's track, strong enough for the light shade it is drawn with.</summary>
		private Color TrackColor => PaletteColors.EnsureContrastRatio(
			Container?.GetConsoleWindowSystem?.Theme?.SliderTrackColor ?? Color.Grey35,
			ColorResolver.SurfaceBehind(this), ControlDefaults.BarGraphTrackContrast);

		/// <summary>
		/// Gets or sets the color for the unfilled portion of the bar.
		/// </summary>
		public Color UnfilledColor
		{
			get => _unfilledColor ?? TrackColor;
			set => SetAppearance(ref _unfilledColor, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the current value to display.
		/// </summary>
		public double Value
		{
			get => _value;
			set
			{
				var clamped = Math.Max(0, value);
				double previous = _value;
				if (SetProperty(ref _value, clamped))
					OnValueChanged(previous, clamped);
			}
		}

		/// <summary>
		/// Gets or sets the format string for displaying the value (e.g., "F1", "F2", "0").
		/// </summary>
		public string ValueFormat
		{
			get => _valueFormat;
			set => SetProperty(ref _valueFormat, value, v => v ?? "F1");
		}

		/// <summary>
		/// Gets the current color thresholds for gradient effect.
		/// </summary>
		public IReadOnlyList<ColorThreshold>? ColorThresholds
		{
			get
			{
				lock (_thresholdsLock)
				{
					return _colorThresholds != null ? new List<ColorThreshold>(_colorThresholds) : null;
				}
			}
		}

		/// <summary>
		/// Sets color thresholds for gradient effect.
		/// Colors apply when the bar percentage is greater than or equal to the threshold.
		/// Example: (0, Green), (50, Yellow), (80, Red) shows green 0-49%, yellow 50-79%, red 80%+.
		/// </summary>
		/// <param name="thresholds">Color thresholds ordered by percentage. Will be auto-sorted.</param>
		public void SetColorThresholds(params ColorThreshold[] thresholds)
		{
			lock (_thresholdsLock)
			{
				if (thresholds == null || thresholds.Length == 0)
				{
					_colorThresholds = null;
				}
				else
				{
					_colorThresholds = thresholds.OrderBy(t => t.Threshold).ToList();
				}
			}
			Invalidate(Invalidation.Repaint);
		}

		/// <summary>
		/// Clears all color thresholds, reverting to single FilledColor.
		/// </summary>
		public void ClearColorThresholds()
		{
			lock (_thresholdsLock)
			{
				_colorThresholds = null;
			}
			Invalidate(Invalidation.Repaint);
		}

		/// <summary>
		/// Gets or sets the smooth color gradient for horizontal color interpolation.
		/// When set, the bar smoothly transitions from start to end color based on fill percentage.
		/// This is in addition to (not replacement of) threshold-based gradients.
		/// Threshold gradients take precedence when both are set.
		/// </summary>
		public ColorGradient? SmoothGradient
		{
			get => _smoothGradient;
			set => SetProperty(ref _smoothGradient, value);
		}

		#region BaseControl Overrides

		/// <inheritdoc/>
		public override int? ContentWidth => Width;

		/// <inheritdoc/>
		public override IContainer? Container
		{
			get => base.Container;
			set
			{
				base.Container = value;
				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public override Margin Margin
		{
			get => base.Margin;
			set
			{
				base.Margin = value;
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
			int contentWidth = CalculateContentWidth();
			return new Size(contentWidth + Margin.Left + Margin.Right, 1 + Margin.Top + Margin.Bottom);
		}

		#endregion

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int contentWidth = CalculateContentWidth();
			int width = contentWidth + Margin.Left + Margin.Right;
			int height = 1 + Margin.Top + Margin.Bottom;

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);

			// Resolve colors
			Color bgColor = ColorResolver.ResolveBarGraphBackground(_backgroundColorValue, Container);
			Color fgColor = _foregroundColorValue ?? Container?.ForegroundColor ?? defaultFg;
			var effectiveBg = Color.Transparent;

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;
			int paintY = startY;

			if (paintY < clipRect.Y || paintY >= clipRect.Bottom || paintY >= bounds.Bottom)
				return;

			// Fill margins and background
			for (int y = bounds.Y; y < bounds.Bottom; y++)
			{
				if (y >= clipRect.Y && y < clipRect.Bottom)
				{
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, y, bounds.Width, 1), fgColor, effectiveBg);
				}
			}

			int currentX = startX;

			// Paint label
			if (_showLabel && !string.IsNullOrEmpty(_label))
			{
				string labelContent = _label;
				string suffix = _labelSeparator;
				int targetWidth = _labelWidth ?? Parsing.MarkupParser.StripLength(labelContent);

				// Truncate label if it exceeds target width (handles markup correctly)
				int visibleLength = Parsing.MarkupParser.StripLength(labelContent);
				if (visibleLength > targetWidth)
				{
					labelContent = TextTruncationHelper.Truncate(labelContent, targetWidth);
					visibleLength = Parsing.MarkupParser.StripLength(labelContent);
				}

				// Convert markup to cells and write label
				var labelCells = Parsing.MarkupParser.Parse(labelContent, fgColor, bgColor);

				foreach (var cell in labelCells)
				{
					if (currentX >= clipRect.X && currentX < clipRect.Right && currentX < bounds.Right)
					{
						buffer.SetCell(currentX, paintY, cell);
					}
					currentX++;
				}

				// Pad to target width if needed
				int paddingNeeded = targetWidth - visibleLength;
				for (int i = 0; i < paddingNeeded; i++)
				{
					if (currentX >= clipRect.X && currentX < clipRect.Right && currentX < bounds.Right)
					{
						buffer.SetNarrowCell(currentX, paintY, ' ', fgColor, bgColor);
					}
					currentX++;
				}

				// Write suffix ": "
				buffer.WriteStringClipped(currentX, paintY, suffix, fgColor, bgColor, clipRect);
				currentX += UnicodeWidth.GetStringWidth(suffix);
			}

			// Paint bar - auto-expand bar width when stretched
			int effectiveBarWidth = _barWidth;
			if (HorizontalAlignment == Layout.HorizontalAlignment.Stretch)
			{
				int usedWidth = currentX - startX; // label + suffix consumed
				int valueWidth = _showValue ? 1 + Parsing.MarkupParser.StripLength(_value.ToString(_valueFormat)) : 0;
				int availableForBar = bounds.Width - Margin.Left - Margin.Right - usedWidth - valueWidth;
				if (availableForBar > effectiveBarWidth)
					effectiveBarWidth = availableForBar;
			}

			double percent = Math.Clamp(DisplayValue / _maxValue, 0.0, 1.0);  // DisplayValue eases while animating
			int filledChars = (int)Math.Round(percent * effectiveBarWidth);
			int unfilledChars = effectiveBarWidth - filledChars;
			Color unfilledColor = UnfilledColor;

			// Snapshot thresholds for thread safety
			List<ColorThreshold>? thresholdsSnapshot;
			lock (_thresholdsLock)
			{
				thresholdsSnapshot = _colorThresholds != null ? new List<ColorThreshold>(_colorThresholds) : null;
			}

			// Resolve the fill color based on thresholds (used for value text)
			Color resolvedFilledColor = GetFilledColorForPercent(percent * 100, thresholdsSnapshot);

			// Filled portion (with per-character gradient support)
			for (int i = 0; i < filledChars; i++)
			{
				Color charColor;
				if (_smoothGradient != null && (thresholdsSnapshot == null || thresholdsSnapshot.Count == 0))
				{
					// Per-character gradient (smoother than per-bar)
					double charPercent = (double)(i + 1) / effectiveBarWidth;
					charColor = _smoothGradient.Interpolate(charPercent);
				}
				else
				{
					// Use existing threshold logic (or solid color)
					charColor = resolvedFilledColor;
				}

				if (currentX >= clipRect.X && currentX < clipRect.Right && currentX < bounds.Right)
				{
					buffer.SetNarrowCell(currentX, paintY, FILLED_CHAR, charColor, bgColor);
				}
				currentX++;
			}

			// Unfilled portion
			for (int i = 0; i < unfilledChars; i++)
			{
				if (currentX >= clipRect.X && currentX < clipRect.Right && currentX < bounds.Right)
				{
					buffer.SetNarrowCell(currentX, paintY, EMPTY_CHAR, unfilledColor, bgColor);
				}
				currentX++;
			}

			// Paint value (supports markup in valueFormat)
			if (_showValue)
			{
				currentX++; // Space before value
				string valueText = _value.ToString(_valueFormat);
				var valueCells = Parsing.MarkupParser.Parse(valueText, resolvedFilledColor, bgColor);
				foreach (var cell in valueCells)
				{
					if (currentX >= bounds.Right || currentX >= clipRect.Right)
						break;
					if (currentX >= clipRect.X)
						buffer.SetCell(currentX, paintY, cell);
					currentX++;
				}
			}
		}

		#endregion

		#region Private Helper Methods

		private int CalculateContentWidth()
		{
			int width = _barWidth;

			if (_showLabel && !string.IsNullOrEmpty(_label))
			{
				width += (_labelWidth ?? Parsing.MarkupParser.StripLength(_label)) + Parsing.MarkupParser.StripLength(_labelSeparator); // Label + separator
			}

			if (_showValue)
			{
				width += 1 + Parsing.MarkupParser.StripLength(_value.ToString(_valueFormat)); // Space + value
			}

			return width;
		}

		/// <summary>
		/// Gets the appropriate fill color based on the current percentage and thresholds.
		/// </summary>
		/// <param name="percent">Current value as percentage (0-100).</param>
		/// <param name="colorThresholds">Snapshot of color thresholds to use.</param>
		/// <returns>The color to use for the filled portion.</returns>
		private Color GetFilledColorForPercent(double percent, List<ColorThreshold>? colorThresholds)
		{
			// Priority 1: Threshold-based gradients (existing functionality)
			if (colorThresholds != null && colorThresholds.Count > 0)
			{
				Color result = FilledColor;
				foreach (var threshold in colorThresholds)
				{
					if (percent >= threshold.Threshold)
						result = threshold.Color;
				}
				return result;
			}

			// Priority 2: Smooth gradient (new functionality)
			if (_smoothGradient != null)
			{
				return _smoothGradient.Interpolate(percent / 100.0);
			}

			// Default: Solid color
			return FilledColor;
		}

		#endregion

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);
			base.DescribeState(w);

			w.Value(Value, 0, MaxValue);
			w.Text(StateVocabulary.Shorten(Label));
		}

	}
}
