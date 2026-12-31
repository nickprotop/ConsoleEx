// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using Spectre.Console;
using Spectre.Console.Rendering;
using Color = Spectre.Console.Color;
using HorizontalAlignment = SharpConsoleUI.Layout.HorizontalAlignment;
using NativeColor = SharpConsoleUI.Color;
using VerticalAlignment = SharpConsoleUI.Layout.VerticalAlignment;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A control that wraps any Spectre.Console IRenderable for display within the window system.
	/// Provides a bridge between Spectre.Console's rich rendering and the SharpConsoleUI framework.
	/// </summary>
	/// <remarks>
	/// This control does not implement <see cref="IColorRoleableControl"/>, so it has no semantic role and does
	/// not honour them: it has no single themed colour surface (it wraps an arbitrary Spectre IRenderable
	/// that owns its own colours).
	/// </remarks>
	public class SpectreRenderableControl : BaseControl, IMouseAwareControl
	{
		private Color? _backgroundColorValue;
		private Color? _foregroundColorValue;
		private IRenderable? _renderable;

		// Mouse interaction state
		private bool _wantsMouseEvents = true;
		private bool _canFocusWithMouse = false;
		private bool _isMouseInside = false;
		private int _clickCount = 0;

		/// <summary>
		/// Initializes a new instance of the <see cref="SpectreRenderableControl"/> class.
		/// </summary>
		public SpectreRenderableControl()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SpectreRenderableControl"/> class with a renderable.
		/// </summary>
		/// <param name="renderable">The Spectre.Console renderable to display.</param>
		public SpectreRenderableControl(IRenderable renderable)
		{
			_renderable = renderable;
		}

		/// <inheritdoc/>
		public override int? ContentWidth
		{
			get
			{
				if (_renderable == null) return Margin.Left + Margin.Right;

				var bgColor = BackgroundColor;
				if (!Width.HasValue)
				{
					// Without a fixed width, a renderable that fills the room it is offered (a rule,
					// an expanded panel) has no width of its own; one that draws at its natural size
					// (a small panel) reports that size instead of a made-up 80 columns.
					int naturalWidth = MeasureNaturalWidth(_renderable, bgColor, LayoutDefaults.MaxSafeRenderWidth);
					if (naturalWidth >= LayoutDefaults.MaxSafeRenderWidth) return null;
					return naturalWidth + Margin.Left + Margin.Right;
				}

				var content = RenderToAnsi(_renderable, Width.Value, null, bgColor);

				int maxLength = 0;
				foreach (var line in content)
				{
					int length = StripAnsiLength(line);
					if (length > maxLength) maxLength = length;
				}
				return maxLength + Margin.Left + Margin.Right;
			}
		}

		/// <summary>
		/// Gets or sets the background color for rendering.
		/// Falls back to container or theme colors if not explicitly set.
		/// </summary>
		public Color BackgroundColor
		{
			get => ColorResolver.ResolveBackground(_backgroundColorValue, Container);
			set => SetAppearance(ref _backgroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the foreground color for rendering.
		/// Falls back to theme colors if not explicitly set.
		/// </summary>
		public Color ForegroundColor
		{
			get => _foregroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.WindowForegroundColor ?? Color.White;
			set => SetAppearance(ref _foregroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the Spectre.Console renderable to display.
		/// </summary>
		public IRenderable? Renderable
		{ get => _renderable; set => SetProperty(ref _renderable, value); }

		/// <inheritdoc/>
		public bool WantsMouseEvents
		{
			get => _wantsMouseEvents;
			set => SetProperty(ref _wantsMouseEvents, value);
		}

		/// <inheritdoc/>
		public bool CanFocusWithMouse
		{
			get => _canFocusWithMouse;
			set => SetProperty(ref _canFocusWithMouse, value);
		}

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseDoubleClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseRightClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseEnter;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseLeave;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseMove;

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!WantsMouseEvents)
				return false;

			if (args.Handled)
				return false;

			// Handle mouse leave
			if (args.HasFlag(MouseFlags.MouseLeave))
			{
				if (_isMouseInside)
				{
					_isMouseInside = false;
					MouseLeave?.Invoke(this, args);
					Invalidate(Invalidation.Relayout);
				}
				return true;
			}

			// Handle mouse enter
			if (!_isMouseInside && args.HasFlag(MouseFlags.ReportMousePosition))
			{
				_isMouseInside = true;
				MouseEnter?.Invoke(this, args);
				Invalidate(Invalidation.Relayout);
			}

			// Handle right-click
			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				MouseRightClick?.Invoke(this, args);
				args.Handled = true;
				return true;
			}

			// Scroll events - ALWAYS bubble up (don't consume)
			if (args.HasFlag(MouseFlags.WheeledUp) || args.HasFlag(MouseFlags.WheeledDown) ||
				args.HasFlag(MouseFlags.WheeledLeft) || args.HasFlag(MouseFlags.WheeledRight))
			{
				return false;  // Let scroll events bubble to parent
			}

			// Handle driver-provided double-click (preferred method)
			if (args.HasFlag(MouseFlags.Button1DoubleClicked))
			{
				// Reset tracking state since driver handled the gesture

				MouseDoubleClick?.Invoke(this, args);
				args.Handled = true;
				Invalidate(Invalidation.Relayout);
				return true;
			}

			// A click is a click. MouseDoubleClick belongs to the
			// Button1DoubleClicked branch above: the recognizer is the one place
			// that decides what a double click is, and this "fallback" was a second
			// opinion that agreed only by accident.
			if (args.HasFlag(MouseFlags.Button1Clicked))
			{
				MouseClick?.Invoke(this, args);
				args.Handled = true;
				Invalidate(Invalidation.Relayout);
				return true;
			}

			// Handle mouse movement
			if (args.HasFlag(MouseFlags.ReportMousePosition))
			{
				MouseMove?.Invoke(this, args);
			}

			return false;
		}

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			// Clear mouse event handlers to prevent memory leaks
			MouseClick = null;
			MouseDoubleClick = null;
			MouseRightClick = null;
			MouseEnter = null;
			MouseLeave = null;
			MouseMove = null;
		}

		/// <summary>
		/// Creates a new builder for configuring a SpectreRenderableControl
		/// </summary>
		/// <returns>A new builder instance</returns>
		public static Builders.SpectreRenderableBuilder Create()
		{
			return new Builders.SpectreRenderableBuilder();
		}

		/// <inheritdoc/>
		public override System.Drawing.Size GetLogicalContentSize()
		{
			if (_renderable == null)
				return new System.Drawing.Size(Margin.Left + Margin.Right, Margin.Top + Margin.Bottom);

			// Reuse ContentWidth for width
			int? contentWidth = ContentWidth;
			int width = contentWidth ?? 0;

			// Calculate height at the width the content actually has
			var bgColor = BackgroundColor;
			int margins = Margin.Left + Margin.Right;
			int renderWidth = Width ?? (contentWidth.HasValue ? Math.Max(1, contentWidth.Value - margins) : 80);
			var content = RenderToAnsi(_renderable, renderWidth, null, bgColor);
			int height = content.Count + Margin.Top + Margin.Bottom;

			return new System.Drawing.Size(width, height);
		}

		/// <summary>
		/// Sets the Spectre.Console renderable to display.
		/// </summary>
		/// <param name="renderable">The renderable to display.</param>
		public void SetRenderable(IRenderable renderable)
		{
			_renderable = renderable;
			Invalidate(Invalidation.Relayout);
		}

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			if (_renderable == null)
			{
				return new LayoutSize(
					Math.Clamp(Margin.Left + Margin.Right, constraints.MinWidth, constraints.MaxWidth),
					Math.Clamp(Margin.Top + Margin.Bottom, constraints.MinHeight, constraints.MaxHeight)
				);
			}

			var bgColor = BackgroundColor;
			int targetWidth = Math.Max(1, Width ?? constraints.MaxWidth - Margin.Left - Margin.Right);

			var content = RenderToAnsi(_renderable, targetWidth, null, bgColor);

			int maxWidth;
			if (Width.HasValue)
			{
				// Padded to the fixed width, so this is the fixed width (as before).
				maxWidth = content.Count > 0 ? content.Max(line => StripAnsiLength(line)) : 0;
			}
			else
			{
				// A renderable that fills its width takes the offered room; one with a natural size
				// keeps it, clipped to the room there is. Measure at the offered width so nothing is
				// ever rendered wider than the room the control actually has.
				maxWidth = MeasureNaturalWidth(_renderable, bgColor, targetWidth);
			}
			int width = maxWidth + Margin.Left + Margin.Right;
			int height = content.Count + Margin.Top + Margin.Bottom;

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);
		}


		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);

			var bgColor = BackgroundColor;
			var fgColor = ForegroundColor;
			var effectiveBg = Color.Transparent;
			int targetWidth = bounds.Width - Margin.Left - Margin.Right;

			if (targetWidth <= 0) return;

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;

			// Fill top margin
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);

			if (_renderable != null)
			{
				int renderWidth = Width ?? targetWidth;
				var renderedContent = RenderToAnsi(_renderable, renderWidth, null, bgColor);

				int contentHeight = renderedContent.Count;
				int availableHeight = bounds.Height - Margin.Top - Margin.Bottom;

				for (int i = 0; i < Math.Min(contentHeight, availableHeight); i++)
				{
					int paintY = startY + i;
					if (paintY >= clipRect.Y && paintY < clipRect.Bottom && paintY < bounds.Bottom)
					{
						// Fill left margin
						if (Margin.Left > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, paintY, Margin.Left, 1), fgColor, effectiveBg);
						}

						// Calculate alignment
						int lineWidth = StripAnsiLength(renderedContent[i]);
						int alignOffset = 0;
						if (lineWidth < targetWidth)
						{
							switch (HorizontalAlignment)
							{
								case HorizontalAlignment.Center:
									alignOffset = (targetWidth - lineWidth) / 2;
									break;
								case HorizontalAlignment.Right:
									alignOffset = targetWidth - lineWidth;
									break;
							}
						}

						// Fill left alignment padding
						if (alignOffset > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(startX, paintY, alignOffset, 1), fgColor, effectiveBg);
						}

						// Parse and write the content line
						var cells = ParseAnsiToCells(renderedContent[i], fgColor, effectiveBg);
						buffer.WriteCellsClipped(startX + alignOffset, paintY, cells, clipRect);

						// Fill right padding
						int rightPadStart = startX + alignOffset + lineWidth;
						int rightPadWidth = bounds.Right - rightPadStart - Margin.Right;
						if (rightPadWidth > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(rightPadStart, paintY, rightPadWidth, 1), fgColor, effectiveBg);
						}

						// Fill right margin
						if (Margin.Right > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.Right - Margin.Right, paintY, Margin.Right, 1), fgColor, effectiveBg);
						}
					}
				}

				// Fill any remaining height after content
				for (int y = startY + contentHeight; y < bounds.Bottom - Margin.Bottom; y++)
				{
					if (y >= clipRect.Y && y < clipRect.Bottom)
					{
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, y, bounds.Width, 1), fgColor, effectiveBg);
					}
				}
			}

			// Fill bottom margin
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, bounds.Bottom - Margin.Bottom, fgColor, effectiveBg);
		}

		#endregion

		#region Spectre Rendering Helpers

		/// <summary>
		/// Width a renderable draws at when offered at most <paramref name="offeredWidth"/>: its own
		/// natural width (clipped to the offer), or the full offer when it fills whatever width it is
		/// given (a rule, a bar chart, an expanded panel, columns).
		/// </summary>
		private static int MeasureNaturalWidth(IRenderable renderable, Color backgroundColor, int offeredWidth)
		{
			int probe = Math.Max(1, offeredWidth);

			// Exact measure first: renderables that report the full offer (Rule, BarChart, ...)
			// need no render at all, and most others report their exact natural width.
			var console = CreateCaptureConsole(TextWriter.Null, probe, 1);
			var options = new RenderOptions(console.Profile.Capabilities, new Spectre.Console.Size(probe, 1));
			int measured = renderable.Measure(options, probe).Max;
			if (measured >= probe) return probe;

			// Some renderables (an expanded Panel, Columns) measure at their content but draw at the
			// full width they are offered. Offer a little more than they measured: one with a natural
			// size stays at that size, one that fills takes the extra room. The offer stays narrow
			// instead of rendering the full probe width (10000 columns) just to find out.
			int testWidth = (int)Math.Min(probe, (long)measured + LayoutDefaults.NaturalWidthProbeSlack);
			int rendered = 0;
			foreach (var line in RenderToAnsi(renderable, testWidth, null, backgroundColor, padToWidth: false))
			{
				int length = StripAnsiLength(line);
				if (length > rendered) rendered = length;
			}
			return rendered >= testWidth ? probe : rendered;
		}

		/// <summary>
		/// Converts a Spectre.Console IRenderable to ANSI-formatted strings, padded to width.
		/// This is the only place in the codebase that renders Spectre IRenderable objects.
		/// </summary>
		private static List<string> RenderToAnsi(IRenderable renderable, int? width, int? height, Color backgroundColor, bool padToWidth = true)
		{
			if (renderable == null) return new List<string>();

			var writer = new StringWriter();
			var console = CreateCaptureConsole(writer, width, height);

			if (width.HasValue) console.Profile.Width = Math.Max(1, width.Value); // Spectre refuses 0
			if (height.HasValue) console.Profile.Height = height.Value;

			console.Write(renderable);

			var lines = writer.ToString()
				.Split('\n')
				.Select(line => line.Replace("\r", "").Replace("\n", ""))
				.ToList();

			// Pad each line to width with spaces using the background color
			if (padToWidth && width.HasValue && width.Value > 0)
			{
				for (int i = 0; i < lines.Count; i++)
				{
					string line = lines[i];
					int visibleLength = StripAnsiLength(line);
					if (visibleLength < width.Value)
					{
						int paddingSize = width.Value - visibleLength;
						paddingSize = Math.Min(paddingSize, LayoutDefaults.MaxSafeRenderWidth);
						string padding = CreateAnsiPadding(paddingSize, backgroundColor);
						lines[i] = line + padding;
					}
				}
			}

			return lines;
		}

		/// <summary>
		/// Creates ANSI-formatted padding spaces with the given background color.
		/// </summary>
		private static string CreateAnsiPadding(int width, Color backgroundColor)
		{
			if (width <= 0) return string.Empty;

			var writer = new StringWriter();
			var console = CreateCaptureConsole(writer, width, 1);
			console.Profile.Width = width;

			var markup = new Markup(new string(' ', width), new Style(background: backgroundColor));
			console.Write(markup);

			var result = writer.ToString().Split('\n');
			return result.Length > 0 ? result[0].Replace("\r", "") : string.Empty;
		}

		/// <summary>
		/// Creates an IAnsiConsole that captures output to a TextWriter.
		/// </summary>
		private static IAnsiConsole CreateCaptureConsole(TextWriter writer, int? width, int? height)
		{
			var consoleOutput = new AnsiConsoleOutput(writer);
			consoleOutput.SetEncoding(Encoding.UTF8);

			var console = AnsiConsole.Create(new AnsiConsoleSettings
			{
				Ansi = AnsiSupport.Yes,
				ColorSystem = ColorSystemSupport.TrueColor,
				Out = consoleOutput,
				Interactive = InteractionSupport.No,
				Enrichment = new ProfileEnrichment
				{
					UseDefaultEnrichers = false
				}
			});

			if (width.HasValue) console.Profile.Width = Math.Max(1, width.Value); // Spectre refuses 0
			if (height.HasValue) console.Profile.Height = height.Value;

			return console;
		}

		#endregion

		#region ANSI Parsing (Spectre IRenderable bridge)

		// These methods exist solely to convert ANSI escape sequences produced by
		// Spectre.Console's IRenderable.Write() into Cell arrays. No other code
		// in the framework needs ANSI parsing — all other controls use MarkupParser.

		private static readonly Regex AnsiEscapePattern =
			new(@"\x1B\[[0-9;]*[a-zA-Z]|\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)", RegexOptions.Compiled);

		private static readonly NativeColor[] StandardAnsiColors =
		[
			NativeColor.Black, NativeColor.Maroon, NativeColor.Green, NativeColor.Olive,
			NativeColor.Navy, NativeColor.Purple, NativeColor.Teal, NativeColor.Silver
		];

		private static readonly NativeColor[] BrightAnsiColors =
		[
			NativeColor.Grey, NativeColor.Red, NativeColor.Lime, NativeColor.Yellow,
			NativeColor.Blue, NativeColor.Fuchsia, NativeColor.Aqua, NativeColor.White
		];

		private static int StripAnsiLength(string input)
		{
			if (string.IsNullOrEmpty(input))
				return 0;

			// Return terminal display columns, not UTF-16 code units, so every width consumer
			// (Measure, ContentWidth, padding, alignment) agrees with the cell count produced by
			// ParseAnsiToCells — which computes width via UnicodeWidth. Using .Length here miscounts
			// wide chars (CJK, emoji) and combining marks, bleeding content past the bounds.
			return Helpers.UnicodeWidth.GetStringWidth(AnsiEscapePattern.Replace(input, string.Empty));
		}

		private static IEnumerable<Cell> ParseAnsiToCells(string ansiString, Color defaultFg, Color defaultBg)
		{
			if (string.IsNullOrEmpty(ansiString))
				yield break;

			NativeColor currentFg = defaultFg;
			NativeColor currentBg = defaultBg;
			var isBold = false;

			// Pending cell for VS16 widening: we hold back width-1 cells so that
			// if VS16 follows, we can widen them before yielding.
			Cell? pendingCell = null;

			int i = 0;
			while (i < ansiString.Length)
			{
				if (ansiString[i] == '\x1b' && i + 1 < ansiString.Length && ansiString[i + 1] == '[')
				{
					i += 2; // Skip ESC[

					var paramsBuilder = new StringBuilder();
					while (i < ansiString.Length && (char.IsDigit(ansiString[i]) || ansiString[i] == ';'))
					{
						paramsBuilder.Append(ansiString[i]);
						i++;
					}

					if (i < ansiString.Length)
					{
						char command = ansiString[i];
						i++;

						if (command == 'm')
						{
							var paramsStr = paramsBuilder.ToString();
							if (string.IsNullOrEmpty(paramsStr))
							{
								currentFg = defaultFg;
								currentBg = defaultBg;
								isBold = false;
							}
							else
							{
								ProcessSgrParams(paramsStr, ref currentFg, ref currentBg, ref isBold,
									(NativeColor)defaultFg, (NativeColor)defaultBg);
							}
						}
					}
				}
				else if (ansiString[i] == '\x1b' && i + 1 < ansiString.Length && ansiString[i + 1] == ']')
				{
					// An operating system command, such as the address of a link: ends at BEL or ESC \
					i += 2;
					while (i < ansiString.Length && ansiString[i] != '\a' && ansiString[i] != '\x1b') i++;
					i += i < ansiString.Length && ansiString[i] == '\x1b' ? 2 : 1;
				}
				else
				{
					if (System.Text.Rune.TryGetRuneAt(ansiString, i, out var rune))
					{
						int rw = Helpers.UnicodeWidth.GetRuneWidth(rune);

						if (rw == 0)
						{
							// Zero-width: check for VS16 widening
							if (Helpers.UnicodeWidth.IsVS16(rune) && pendingCell != null
								&& Helpers.UnicodeWidth.IsVs16Widened(pendingCell.Value.Character)
								&& !Helpers.UnicodeWidth.IsWideRune(pendingCell.Value.Character))
							{
								// Widen: yield base cell with VS16 combiner + continuation
								var widened = pendingCell.Value;
								widened.AppendCombiner(rune);
								yield return widened;
								yield return new Cell(' ', widened.Foreground, widened.Background) { IsWideContinuation = true };
								pendingCell = null;
							}
							else if (pendingCell != null)
							{
								// Regular combiner on pending cell — attach and keep pending
								var p = pendingCell.Value;
								p.AppendCombiner(rune);
								pendingCell = p;
							}
							// else: no pending cell, ignore stray zero-width
						}
						else if (Helpers.UnicodeWidth.IsWideRune(rune))
						{
							// Wide char: flush pending, yield wide char + continuation immediately
							if (pendingCell != null)
							{
								yield return pendingCell.Value;
								pendingCell = null;
							}
							yield return new Cell(rune, currentFg, currentBg);
							yield return new Cell(' ', currentFg, currentBg) { IsWideContinuation = true };
						}
						else
						{
							// Normal width-1 char: flush previous pending, set new pending
							if (pendingCell != null)
								yield return pendingCell.Value;
							pendingCell = new Cell(rune, currentFg, currentBg);
						}

						i += rune.Utf16SequenceLength;
					}
					else
					{
						i++;
					}
				}
			}

			// Flush any remaining pending cell
			if (pendingCell != null)
				yield return pendingCell.Value;
		}

		private static void ProcessSgrParams(string paramsStr, ref NativeColor fg, ref NativeColor bg,
			ref bool isBold, NativeColor defaultFg, NativeColor defaultBg)
		{
			var codes = paramsStr.Split(';', StringSplitOptions.RemoveEmptyEntries);
			int codeIndex = 0;

			while (codeIndex < codes.Length)
			{
				if (!int.TryParse(codes[codeIndex], out int code))
				{
					codeIndex++;
					continue;
				}

				switch (code)
				{
					case 0:
						fg = defaultFg;
						bg = defaultBg;
						isBold = false;
						break;
					case 1:
						isBold = true;
						break;
					case 22:
						isBold = false;
						break;
					case >= 30 and <= 37:
						fg = isBold ? BrightAnsiColors[code - 30] : StandardAnsiColors[code - 30];
						break;
					case 38:
						codeIndex++;
						fg = ParseExtendedAnsiColor(codes, ref codeIndex) ?? fg;
						continue;
					case 39:
						fg = defaultFg;
						break;
					case >= 40 and <= 47:
						bg = StandardAnsiColors[code - 40];
						break;
					case 48:
						codeIndex++;
						bg = ParseExtendedAnsiColor(codes, ref codeIndex) ?? bg;
						continue;
					case 49:
						bg = defaultBg;
						break;
					case >= 90 and <= 97:
						fg = BrightAnsiColors[code - 90];
						break;
					case >= 100 and <= 107:
						bg = BrightAnsiColors[code - 100];
						break;
				}

				codeIndex++;
			}
		}

		private static NativeColor? ParseExtendedAnsiColor(string[] codes, ref int index)
		{
			if (index >= codes.Length)
				return null;

			if (!int.TryParse(codes[index], out int mode))
				return null;

			index++;

			switch (mode)
			{
				case 5: // 256-color
					if (index < codes.Length && int.TryParse(codes[index], out int colorIndex))
					{
						index++;
						return Get256Color(colorIndex);
					}
					break;
				case 2: // 24-bit RGB
					if (index + 2 < codes.Length &&
						int.TryParse(codes[index], out int r) &&
						int.TryParse(codes[index + 1], out int g) &&
						int.TryParse(codes[index + 2], out int b))
					{
						index += 3;
						return new NativeColor(
							(byte)Math.Clamp(r, 0, 255),
							(byte)Math.Clamp(g, 0, 255),
							(byte)Math.Clamp(b, 0, 255));
					}
					break;
			}

			return null;
		}

		private static NativeColor Get256Color(int index)
		{
			if (index < 8) return StandardAnsiColors[index];
			if (index < 16) return BrightAnsiColors[index - 8];

			if (index < 232)
			{
				int ci = index - 16;
				int r = ci / 36, g = (ci % 36) / 6, b = ci % 6;
				byte ToComp(int v) => v == 0 ? (byte)0 : (byte)(55 + v * 40);
				return new NativeColor(ToComp(r), ToComp(g), ToComp(b));
			}

			if (index < 256)
			{
				byte gray = (byte)Math.Clamp(8 + (index - 232) * 10, 0, 255);
				return new NativeColor(gray, gray, gray);
			}

			return NativeColor.White;
		}

		#endregion

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);
			base.DescribeState(w);

			// Whether a renderable was handed over at all. The renderable itself is a
			// Spectre object this cannot put on a wire.
			w.Write("hasRenderable", Renderable != null);
		}

	}
}
