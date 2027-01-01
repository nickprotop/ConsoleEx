// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	public partial class MultilineEditControl
	{
		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int baseWidth = Width ?? constraints.MaxWidth - Margin.Left - Margin.Right;

			// When VerticalAlignment is Fill, use the max available height from constraints
			int effectiveViewport = VerticalAlignment == VerticalAlignment.Fill && !constraints.IsHeightEffectivelyUnbounded
				? Math.Max(_viewportHeight, constraints.MaxHeight - Margin.Top - Margin.Bottom)
				: _viewportHeight;
			int contentHeight = effectiveViewport;

			int gutterWidth = GetGutterWidth();
			// Authoritative gutter-width tracking: if a gutter renderer's GetWidth changed since the last
			// measure (e.g. git markers appeared/disappeared), the text content width shifts, so drop the
			// wrapped-lines cache now and remember the new width. The render loop is woken by the renderer's
			// (levelless) Invalidated signal; THIS is where the layout consequence is derived — no renderer or
			// consumer ever decides "relayout vs repaint".
			if (gutterWidth != _lastKnownGutterWidth)
			{
				_lastKnownGutterWidth = gutterWidth;
				InvalidateWrappedLinesCache();
			}

			// Account for vertical scrollbar and gutter taking columns from content area. The rows are
			// counted at the width this measure is for, not the width of the last paint: after a resize
			// the last paint's width is the old one, and the scrollbar would be decided a frame late.
			bool needsVerticalScrollbar = _verticalScrollbarVisibility == ScrollbarVisibility.Always ||
				(_verticalScrollbarVisibility == ScrollbarVisibility.Auto &&
				 TakesMoreRowsThan(effectiveViewport, baseWidth - gutterWidth));
			int scrollbarWidth = needsVerticalScrollbar ? 1 : 0;
			int contentWidth = baseWidth - scrollbarWidth - gutterWidth;

			// Account for horizontal scrollbar if needed (using content width after scrollbar and gutter)
			bool needsHorizontalScrollbar = _wrapMode == WrapMode.NoWrap &&
				(_horizontalScrollbarVisibility == ScrollbarVisibility.Always ||
				 (_horizontalScrollbarVisibility == ScrollbarVisibility.Auto &&
				  GetMaxLineLength() > contentWidth));
			if (needsHorizontalScrollbar)
			{
				contentHeight++; // extra row for horizontal scrollbar

				// Horizontal scrollbar reduces viewport by 1, which may trigger vertical scrollbar
				if (!needsVerticalScrollbar &&
					_verticalScrollbarVisibility == ScrollbarVisibility.Auto &&
					TakesMoreRowsThan(effectiveViewport - 1, contentWidth))
				{
					needsVerticalScrollbar = true;
					scrollbarWidth = 1;
					contentWidth = baseWidth - scrollbarWidth - gutterWidth;
				}
			}

			int width = baseWidth + Margin.Left + Margin.Right;
			int height = contentHeight + Margin.Top + Margin.Bottom;

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);
		}

		private Color? _disabledForegroundColor;
		private Color? _disabledBackgroundColor;

		/// <summary>
		/// Gets or sets the color of everything written in the editor while the control is disabled. Null, the default,
		/// takes the color of the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledForegroundColor
		{
			get => _disabledForegroundColor;
			set => SetAppearance(ref _disabledForegroundColor, value);
		}

		/// <summary>
		/// Gets or sets the background of the editor while the control is disabled. Null, the default, takes the color of
		/// the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledBackgroundColor
		{
			get => _disabledBackgroundColor;
			set => SetAppearance(ref _disabledBackgroundColor, value);
		}

		/// <inheritdoc/>
		/// <remarks>A color role has its own disabled colors.</remarks>
		internal override LayoutRect? DisabledArea(LayoutRect bounds) => ColorRole == ColorRole.Default || DisabledColors != default ? Inside(bounds) : null;


		/// <inheritdoc/>
		internal override (Color? Foreground, Color? Background) DisabledColors
		{
			get
			{
				var theme = Container?.GetConsoleWindowSystem?.Theme;
				return ColorResolver.ResolveChosen((_disabledForegroundColor, _disabledBackgroundColor), ColorRole,
					(theme?.MultilineEditDisabledForegroundColor, theme?.MultilineEditDisabledBackgroundColor));
			}
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);
			FollowThemeColors();
			var windowBackground = WindowBackground;
			_syntaxWantedLine = -1; // the lines about to be drawn say how far the colors are needed

			// Snapshot collections under lock for thread safety
			List<string> linesSnapshot;
			List<IGutterRenderer> gutterSnapshot;
			lock (_contentLock)
			{
				linesSnapshot = _lines.ToList();
				gutterSnapshot = _gutterRenderers.ToList();
			}

			// ColorRole link applied between explicit override and theme default; identical to legacy when ColorRole==Default.
			ColorRoleState roleState = CurrentRoleState;
			Color bgColor;
			bool focused = HasFocus && _isEnabled;
			if (focused)
				bgColor = _focusedBackgroundColorValue
					?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, roleState, mode: ColorRoleMode)
					?? ColorResolver.ResolveMultilineEditFocusedBackground(null, Container);
			else
				bgColor = _backgroundColorValue
					?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, roleState, mode: ColorRoleMode)
					?? ColorResolver.ResolveMultilineEditBackground(null, Container);
			Color fgColor = focused ? FocusedForegroundColor : ForegroundColor;
			if (_builtInLineNumberRenderer != null && _lineNumberColorValue == null)
				_builtInLineNumberRenderer.DerivedColor = DimOn(fgColor, bgColor);
			Color selBgColor = SelectionBackgroundColor;
			Color selFgColor = SelectionForegroundColor;
			var effectiveBg = Color.Transparent;
			Color currentLineBg = _currentLineHighlightColorValue ?? CurrentLineOn(Color.Blend(bgColor, windowBackground));

			int targetWidth = bounds.Width - Margin.Left - Margin.Right;
			if (targetWidth <= 0) { _skipUpdateScrollPositionsInRender = false; return; }

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;

			// When VerticalAlignment is Fill, use the actual layout bounds instead of fixed viewport height
			int effectiveViewport = VerticalAlignment == VerticalAlignment.Fill
				? Math.Max(_viewportHeight, bounds.Height - Margin.Top - Margin.Bottom)
				: _viewportHeight;

			// Fill top margin
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);

			// Determine if scrollbars will be shown
			int gutterWidth = GetGutterWidth();

			// Counted at this paint's width: _effectiveWidth still holds the previous paint's.
			bool needsVerticalScrollbar = _verticalScrollbarVisibility == ScrollbarVisibility.Always ||
				(_verticalScrollbarVisibility == ScrollbarVisibility.Auto &&
				 TakesMoreRowsThan(effectiveViewport, targetWidth - gutterWidth));

			int scrollbarWidth = needsVerticalScrollbar ? 1 : 0;
			int effectiveWidth = targetWidth - scrollbarWidth - gutterWidth;

			bool needsHorizontalScrollbar = _wrapMode == WrapMode.NoWrap &&
				(_horizontalScrollbarVisibility == ScrollbarVisibility.Always ||
				 (_horizontalScrollbarVisibility == ScrollbarVisibility.Auto &&
				  GetMaxLineLength() > effectiveWidth));

			// Horizontal scrollbar takes 1 row from viewport, which may trigger vertical scrollbar
			if (needsHorizontalScrollbar)
			{
				effectiveViewport = Math.Max(1, effectiveViewport - 1);

				if (!needsVerticalScrollbar &&
					_verticalScrollbarVisibility == ScrollbarVisibility.Auto &&
					TakesMoreRowsThan(effectiveViewport, effectiveWidth))
				{
					needsVerticalScrollbar = true;
					scrollbarWidth = 1;
					effectiveWidth = targetWidth - scrollbarWidth - gutterWidth;
				}
			}

			_effectiveWidth = effectiveWidth;
			_effectiveViewportHeight = effectiveViewport;
			_needsHorizontalScrollbar = needsHorizontalScrollbar;
			_needsVerticalScrollbar = needsVerticalScrollbar;

			if (effectiveWidth <= 0) { _skipUpdateScrollPositionsInRender = false; return; }

			// Use shared wrapping infrastructure
			var wrappedLines = GetWrappedLines(effectiveWidth);

			// Find wrapped line with cursor and adjust scroll
			int wrappedLineWithCursor = (_wrapMode != WrapMode.NoWrap)
				? FindWrappedLineForCursor(wrappedLines)
				: _cursorY;

			// A viewport that grew (a taller ViewportHeight, a Fill editor given more rows) leaves the
			// offset where the smaller one needed it, with blank rows under the last line and rows above
			// it hidden. No other path scrolls back, so the offset is held to the last full page here,
			// before the caret is followed. Every other writer of the offset already clamps to this.
			int maxVerticalOffset = Math.Max(0, wrappedLines.Count - effectiveViewport);
			if (_verticalScrollOffset > maxVerticalOffset)
				_verticalScrollOffset = maxVerticalOffset;

			if (wrappedLineWithCursor >= 0 && !_skipUpdateScrollPositionsInRender && !_scrollbarInteracted)
			{
				if (wrappedLineWithCursor < _verticalScrollOffset)
					_verticalScrollOffset = wrappedLineWithCursor;
				else if (wrappedLineWithCursor >= _verticalScrollOffset + effectiveViewport)
					_verticalScrollOffset = wrappedLineWithCursor - effectiveViewport + 1;
			}
			_skipUpdateScrollPositionsInRender = false;

			// Get selection bounds
			var (selStartX, selStartY, selEndX, selEndY) = GetOrderedSelectionBounds();

			// Paint visible lines
			int availableHeight = bounds.Height - Margin.Top - Margin.Bottom - (needsHorizontalScrollbar ? 1 : 0);
			int linesToPaint = Math.Min(effectiveViewport, availableHeight);

			// Determine if placeholder should be shown
			bool showPlaceholder = !string.IsNullOrEmpty(_placeholderText) && !_isEditing &&
				linesSnapshot.Count == 1 && linesSnapshot[0].Length == 0;

			// Pre-compute vertical scrollbar thumb position (avoid per-row recalculation)
			int vThumbHeight = 0, vThumbPos = 0;
			int totalWrappedLineCount = 0;
			if (needsVerticalScrollbar)
			{
				totalWrappedLineCount = GetTotalWrappedLineCount();
				// Reserve arrow positions so thumb never overlaps them
				int arrowSlots = effectiveViewport >= 3 ? 2 : 0;
				int thumbTrackHeight = effectiveViewport - arrowSlots;
				vThumbHeight = Math.Clamp((int)(thumbTrackHeight * ((double)effectiveViewport / Math.Max(1, totalWrappedLineCount))), 1, Math.Max(1, thumbTrackHeight));
				vThumbPos = arrowSlots > 0 ? 1 : 0; // start after top arrow
				if (totalWrappedLineCount > effectiveViewport)
				{
					int maxThumbPos = thumbTrackHeight - vThumbHeight;
					double scrollRatio = (double)_verticalScrollOffset / (totalWrappedLineCount - effectiveViewport);
					vThumbPos += Math.Min((int)Math.Round(maxThumbPos * scrollRatio), maxThumbPos);
				}
			}

			// Scrollbar colors: instance override (ScrollbarThumbColor/ScrollbarColor) → theme general
			// (focus-aware) → hardcoded fallback. The 13 downstream uses of activeThumbColor/
			// activeTrackColor are unchanged.
			Color scrollbarBg = bgColor;
			var sbTheme = Container?.GetConsoleWindowSystem?.Theme;
			Color activeThumbColor = _scrollbarThumbColorValue
				?? (sbTheme != null ? ((HasFocus ? sbTheme.ScrollbarThumbColor : sbTheme.ScrollbarThumbUnfocusedColor) ?? sbTheme.WindowForegroundColor)
									 : (HasFocus ? Color.Cyan1 : Color.Grey));
			Color activeTrackColor = _scrollbarColorValue
				?? (sbTheme != null ? ((HasFocus ? sbTheme.ScrollbarTrackColor : sbTheme.ScrollbarTrackUnfocusedColor) ?? sbTheme.WindowBackgroundColor)
									 : (HasFocus ? Color.Grey : Color.Grey23));
			var barPalette = new ScrollbarPalette(activeThumbColor, activeTrackColor, scrollbarBg);
			Color verticalThumbColor = _barHover.Light(ScrollbarAxis.Vertical, barPalette).Thumb;
			Color horizontalThumbColor = _barHover.Light(ScrollbarAxis.Horizontal, barPalette).Thumb;

			int contentStartX = startX + gutterWidth;

			for (int i = 0; i < linesToPaint; i++)
			{
				int paintY = startY + i;
				if (paintY >= clipRect.Y && paintY < clipRect.Bottom && paintY < bounds.Bottom)
				{
					// Fill left margin
					if (Margin.Left > 0)
					{
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, paintY, Margin.Left, 1), fgColor, effectiveBg);
					}

					int wrappedIndex = i + _verticalScrollOffset;

					// Render gutter via pluggable renderers
					if (gutterWidth > 0)
					{
						int gutterX = startX;
						int sourceLineIndex;
						bool isFirstSegment;
						bool isCursorLine;

						if (wrappedIndex < wrappedLines.Count)
						{
							var gwl = wrappedLines[wrappedIndex];
							sourceLineIndex = gwl.SourceLineIndex;
							isFirstSegment = gwl.SourceCharOffset == 0;
							isCursorLine = _highlightCurrentLine && _isEditing && gwl.SourceLineIndex == _cursorY;
						}
						else
						{
							sourceLineIndex = -1;
							isFirstSegment = false;
							isCursorLine = false;
						}

						for (int r = 0; r < gutterSnapshot.Count; r++)
						{
							int rWidth = gutterSnapshot[r].GetWidth(linesSnapshot.Count);
							if (rWidth <= 0) continue;
							var ctx = new GutterRenderContext
							{
								Buffer = buffer,
								X = gutterX,
								Y = paintY,
								SourceLineIndex = sourceLineIndex,
								IsFirstWrappedSegment = isFirstSegment,
								IsCursorLine = isCursorLine,
								HasFocus = HasFocus,
								ForegroundColor = fgColor,
								BackgroundColor = bgColor,
								TotalLineCount = linesSnapshot.Count
							};
							gutterSnapshot[r].Render(in ctx, rWidth);
							gutterX += rWidth;
						}
					}

					if (wrappedIndex < wrappedLines.Count)
					{
						// Render placeholder text on first visible line when content is empty
						if (showPlaceholder && i == 0)
						{
							Color dimFg = Color.Grey;
							var placeholderCells = Parsing.MarkupParser.Parse(_placeholderText!, dimFg, bgColor);
							int phLen = placeholderCells.Count;

							for (int charPos = 0; charPos < effectiveWidth; charPos++)
							{
								int cellX = contentStartX + charPos;
								if (cellX >= clipRect.X && cellX < clipRect.Right)
								{
									if (charPos < phLen)
										buffer.SetCell(cellX, paintY, placeholderCells[charPos]);
									else
										buffer.SetNarrowCell(cellX, paintY, ' ', dimFg, bgColor);
								}
							}

							// Fill right margin and scrollbar area
							int rightMarginStart = contentStartX + effectiveWidth;
							int rightFill = bounds.Right - rightMarginStart;
							if (rightFill > 0)
								ControlRenderingHelpers.FillRect(buffer, new LayoutRect(rightMarginStart, paintY, rightFill, 1), fgColor, effectiveBg);

							continue;
						}

						var wl = wrappedLines[wrappedIndex];
						string line = wl.DisplayText;
						string visibleLine = line;

						// hSliceChar is the char index where the visible slice begins. It is used
						// (not _horizontalScrollOffset directly) when mapping rendered columns back to
						// source char positions, because _horizontalScrollOffset is a DISPLAY COLUMN
						// and the slice begins at a char boundary that may not equal that column.
						int hSliceChar = 0;

						// Apply horizontal scrolling (only in NoWrap mode)
						if (_wrapMode == WrapMode.NoWrap && _horizontalScrollOffset > 0)
						{
							// _horizontalScrollOffset is a display column. Convert to a char index.
							// ColumnToCharOffset returns the char at/before the column; if the offset
							// lands inside a wide char (its leading column scrolled off, trailing column
							// would be the first visible column) it returns that wide char's START.
							// Rendering it there would shift content right by one column, so we advance
							// past the straddled wide char to keep columns aligned. The half-clipped wide
							// char is simply dropped; the first visible column is the next char's start.
							int hStartChar = FirstVisibleChar(line);

							hSliceChar = hStartChar;
							if (hStartChar < line.Length)
								visibleLine = line.Substring(hStartChar);
							else
								visibleLine = string.Empty;
						}

						int hScrollForCalc = (_wrapMode == WrapMode.NoWrap) ? hSliceChar : 0;

						// Determine current line highlight (custom line highlights take precedence)
						bool isCurrentLine = _highlightCurrentLine && _isEditing && wl.SourceLineIndex == _cursorY;
						Color lineBg;
						if (_lineHighlights.TryGetValue(wl.SourceLineIndex, out var customLineBg))
							lineBg = customLineBg;
						else if (isCurrentLine)
							lineBg = currentLineBg;
						else
							lineBg = bgColor;

						// Paint each character with selection, syntax, and whitespace handling
						// Use Rune-aware iteration to properly handle surrogate pairs,
						// wide characters, and zero-width combining/variation selectors
						int col = 0;        // display column
						int srcCharIdx = 0; // char index into visibleLine
						Rune? lastRenderedRune = null; // track for VS16 widening

						while (col < effectiveWidth)
						{
							Rune rune;
							int runeCharLen;
							int runeDisplayWidth;
							bool isContentChar;
							int actualCharPos;

							if (srcCharIdx < visibleLine.Length)
							{
								// Decode a Rune from the string (handles surrogate pairs)
								if (char.IsHighSurrogate(visibleLine[srcCharIdx]) &&
									srcCharIdx + 1 < visibleLine.Length &&
									char.IsLowSurrogate(visibleLine[srcCharIdx + 1]))
								{
									rune = new Rune(visibleLine[srcCharIdx], visibleLine[srcCharIdx + 1]);
									runeCharLen = 2;
								}
								else if (char.IsSurrogate(visibleLine[srcCharIdx]))
								{
									rune = new Rune('\uFFFD');
									runeCharLen = 1;
								}
								else
								{
									rune = new Rune(visibleLine[srcCharIdx]);
									runeCharLen = 1;
								}

								runeDisplayWidth = UnicodeWidth.GetRuneWidth(rune);
								isContentChar = true;
								actualCharPos = srcCharIdx + wl.SourceCharOffset + hScrollForCalc;
								srcCharIdx += runeCharLen;

								// Handle zero-width characters (combining marks, variation selectors)
								if (runeDisplayWidth == 0)
								{
									if (col > 0 && UnicodeWidth.IsVS16(rune) &&
										lastRenderedRune.HasValue &&
										UnicodeWidth.IsVs16Widened(lastRenderedRune.Value) &&
										!UnicodeWidth.IsWideRune(lastRenderedRune.Value))
									{
										// VS16 widens previous character from 1→2 columns
										int prevCellX = contentStartX + col - 1;
										if (prevCellX >= clipRect.X && prevCellX < clipRect.Right)
										{
											var prev = buffer.GetCell(prevCellX, paintY);
											prev.AppendCombiner(rune);
											buffer.SetCell(prevCellX, paintY, prev);
										}
										// Place continuation cell at current column
										int cellX = contentStartX + col;
										if (cellX >= clipRect.X && cellX < clipRect.Right)
										{
											var prev = buffer.GetCell(contentStartX + col - 1, paintY);
											buffer.SetCell(cellX, paintY, new Cell(' ', prev.Foreground, prev.Background) { IsWideContinuation = true });
										}
										lastRenderedRune = null;
										col++;
									}
									else if (col > 0)
									{
										// Regular combining mark — attach to previous cell
										int prevCellX = contentStartX + col - 1;
										// The mark belongs to the character, not to the second column of a wide one.
										if (prevCellX > contentStartX && prevCellX < clipRect.Right
											&& buffer.GetCell(prevCellX, paintY).IsWideContinuation)
											prevCellX--;
										if (prevCellX >= clipRect.X && prevCellX < clipRect.Right)
										{
											var prev = buffer.GetCell(prevCellX, paintY);
											prev.AppendCombiner(rune);
											buffer.SetCell(prevCellX, paintY, prev);
											if (UnicodeWidth.IsWideRune(prev.Character) && prevCellX + 1 < clipRect.Right)
												buffer.SetCell(prevCellX + 1, paintY, new Cell(' ', prev.Foreground, prev.Background) { IsWideContinuation = true });
										}
									}
									// Don't advance col for zero-width chars (except VS16 widening above)
									continue;
								}
							}
							else
							{
								rune = new Rune(' ');
								runeDisplayWidth = 1;
								isContentChar = false;
								actualCharPos = col + wl.SourceCharOffset + hScrollForCalc;
							}

							// Selection check
							bool isSelected = false;
							if (_hasSelection && wl.SourceLineIndex >= selStartY && wl.SourceLineIndex <= selEndY)
							{
								if (wl.SourceLineIndex == selStartY && wl.SourceLineIndex == selEndY)
									isSelected = actualCharPos >= selStartX && actualCharPos < selEndX;
								else if (wl.SourceLineIndex == selStartY)
									isSelected = actualCharPos >= selStartX;
								else if (wl.SourceLineIndex == selEndY)
									isSelected = actualCharPos < selEndX;
								else
									isSelected = true;
							}

							// Color priority: Selection > Search Match > Syntax > Visible whitespace > Default
							Color charFg;
							Color charBg;
							var charDecorations = TextDecoration.None;
							if (_syntaxHighlighter != null && isContentChar)
								charDecorations = GetSyntaxToken(wl.SourceLineIndex, actualCharPos)?.Decorations ?? TextDecoration.None;
							if (isSelected)
							{
								charFg = selFgColor;
								charBg = selBgColor;
							}
							else
							{
								// Check search match highlighting
								var (isSearchMatch, isCurrentSearchMatch) = GetSearchMatchState(wl.SourceLineIndex, actualCharPos);
								if (isSearchMatch)
								{
									charBg = isCurrentSearchMatch ? Color.Orange1 : Color.Yellow;
									charFg = Color.Black;
								}
								else
								{
									charBg = lineBg;

									if (_showWhitespace && rune.Value == ' ' && isContentChar)
									{
										rune = new Rune(ControlDefaults.WhitespaceSpaceChar);
										charFg = Color.Grey37;
									}
									else if (_syntaxHighlighter != null)
									{
										var token = GetSyntaxToken(wl.SourceLineIndex, actualCharPos);
										if (token?.BackgroundColor is { } tokenBg)
											charBg = tokenBg;
										charFg = token is { } syntax ? ReadableSyntaxColor(syntax, charBg, windowBackground) : fgColor;
									}
									else
									{
										charFg = fgColor;
									}
								}
							}

							int cellX2 = contentStartX + col;

							if (runeDisplayWidth == 2 && col + 1 < effectiveWidth)
							{
								// Wide character — write base cell + continuation cell
								if (cellX2 >= clipRect.X && cellX2 < clipRect.Right)
									buffer.SetCell(cellX2, paintY, new Cell(rune, charFg, charBg, charDecorations));
								if (cellX2 + 1 >= clipRect.X && cellX2 + 1 < clipRect.Right)
									buffer.SetCell(cellX2 + 1, paintY, new Cell(' ', charFg, charBg, charDecorations) { IsWideContinuation = true });
								col += 2;
							}
							else if (runeDisplayWidth == 2)
							{
								// Wide character at right edge — can't fit, show space
								if (cellX2 >= clipRect.X && cellX2 < clipRect.Right)
									buffer.SetNarrowCell(cellX2, paintY, ' ', charFg, charBg);
								col++;
							}
							else
							{
								// Narrow character (BMP or non-BMP single-width)
								if (cellX2 >= clipRect.X && cellX2 < clipRect.Right)
								{
									if (charDecorations == TextDecoration.None)
										buffer.SetNarrowCell(cellX2, paintY, rune, charFg, charBg);
									else
										buffer.SetCell(cellX2, paintY, new Cell(rune, charFg, charBg, charDecorations));
								}
								col++;
							}

							lastRenderedRune = rune;
						}
					}
					else
					{
						// Empty line beyond content
						buffer.FillRect(new LayoutRect(contentStartX, paintY, effectiveWidth, 1), ' ', fgColor, bgColor);
					}

					// Paint vertical scrollbar
					if (needsVerticalScrollbar)
					{
						int scrollX = contentStartX + effectiveWidth;
						if (scrollX >= clipRect.X && scrollX < clipRect.Right)
						{
							char scrollChar;
							Color scrollFg;
							if (i == 0)
							{
								scrollChar = '▲';
								scrollFg = verticalThumbColor;
							}
							else if (i == effectiveViewport - 1)
							{
								scrollChar = '▼';
								scrollFg = verticalThumbColor;
							}
							else if (i >= vThumbPos && i < vThumbPos + vThumbHeight)
							{
								scrollChar = '█';
								scrollFg = verticalThumbColor;
							}
							else
							{
								scrollChar = '│';
								scrollFg = activeTrackColor;
							}
							buffer.SetNarrowCell(scrollX, paintY, scrollChar, scrollFg, scrollbarBg);
						}
					}

					// Fill right margin
					if (Margin.Right > 0)
					{
						int rightMarginX = contentStartX + effectiveWidth + scrollbarWidth;
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(rightMarginX, paintY, Margin.Right, 1), fgColor, effectiveBg);
					}
				}
			}

			// Fill remaining viewport height with empty lines
			for (int i = linesToPaint; i < effectiveViewport && startY + i < bounds.Bottom - Margin.Bottom; i++)
			{
				int paintY = startY + i;
				if (paintY >= clipRect.Y && paintY < clipRect.Bottom)
				{
					if (Margin.Left > 0)
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, paintY, Margin.Left, 1), fgColor, effectiveBg);

					// Render gutter for empty rows via pluggable renderers
					if (gutterWidth > 0)
					{
						int gutterX = startX;
						for (int r = 0; r < gutterSnapshot.Count; r++)
						{
							int rWidth = gutterSnapshot[r].GetWidth(linesSnapshot.Count);
							if (rWidth <= 0) continue;
							var ctx = new GutterRenderContext
							{
								Buffer = buffer,
								X = gutterX,
								Y = paintY,
								SourceLineIndex = -1,
								IsFirstWrappedSegment = false,
								IsCursorLine = false,
								HasFocus = HasFocus,
								ForegroundColor = fgColor,
								BackgroundColor = bgColor,
								TotalLineCount = linesSnapshot.Count
							};
							gutterSnapshot[r].Render(in ctx, rWidth);
							gutterX += rWidth;
						}
					}

					buffer.FillRect(new LayoutRect(contentStartX, paintY, effectiveWidth, 1), ' ', fgColor, bgColor);

					if (needsVerticalScrollbar)
					{
						int scrollX = contentStartX + effectiveWidth;
						if (scrollX >= clipRect.X && scrollX < clipRect.Right)
						{
							char scrollChar;
							Color scrollFg;
							if (i == 0)
							{
								scrollChar = '▲';
								scrollFg = verticalThumbColor;
							}
							else if (i == effectiveViewport - 1)
							{
								scrollChar = '▼';
								scrollFg = verticalThumbColor;
							}
							else if (i >= vThumbPos && i < vThumbPos + vThumbHeight)
							{
								scrollChar = '█';
								scrollFg = verticalThumbColor;
							}
							else
							{
								scrollChar = '│';
								scrollFg = activeTrackColor;
							}
							buffer.SetNarrowCell(scrollX, paintY, scrollChar, scrollFg, scrollbarBg);
						}
					}

					if (Margin.Right > 0)
					{
						int rightMarginX = contentStartX + effectiveWidth + scrollbarWidth;
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(rightMarginX, paintY, Margin.Right, 1), fgColor, effectiveBg);
					}
				}
			}

			// Paint horizontal scrollbar
			if (needsHorizontalScrollbar)
			{
				int scrollY = startY + effectiveViewport;
				if (scrollY >= clipRect.Y && scrollY < clipRect.Bottom && scrollY < bounds.Bottom)
				{
					if (Margin.Left > 0)
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, scrollY, Margin.Left, 1), fgColor, effectiveBg);

					// Fill gutter area under horizontal scrollbar
					if (gutterWidth > 0)
						buffer.FillRect(new LayoutRect(startX, scrollY, gutterWidth, 1), ' ', fgColor, bgColor);

					int maxLineLength = GetMaxLineLength();
					int hMaxScroll = Math.Max(0, maxLineLength - effectiveWidth);
					// Reserve arrow positions so thumb never overlaps them
					int hArrowSlots = effectiveWidth >= 3 ? 2 : 0;
					int hThumbTrackWidth = effectiveWidth - hArrowSlots;
					int thumbWidth = Math.Clamp((hThumbTrackWidth * hThumbTrackWidth) / Math.Max(1, maxLineLength), 1, Math.Max(1, hThumbTrackWidth));
					int thumbPos = hArrowSlots > 0 ? 1 : 0;
					if (maxLineLength > effectiveWidth)
					{
						int maxThumbPos = hThumbTrackWidth - thumbWidth;
						thumbPos += Math.Min((int)Math.Round((double)_horizontalScrollOffset / (maxLineLength - effectiveWidth) * maxThumbPos), maxThumbPos);
					}

					for (int x = 0; x < effectiveWidth; x++)
					{
						int cellX = contentStartX + x;
						if (cellX >= clipRect.X && cellX < clipRect.Right)
						{
							char scrollChar;
							Color scrollFg;
							if (x == 0)
							{
								scrollChar = '◄';
								scrollFg = horizontalThumbColor;
							}
							else if (x == effectiveWidth - 1)
							{
								scrollChar = '►';
								scrollFg = horizontalThumbColor;
							}
							else if (x >= thumbPos && x < thumbPos + thumbWidth)
							{
								scrollChar = '▬';
								scrollFg = horizontalThumbColor;
							}
							else
							{
								scrollChar = '─';
								scrollFg = activeTrackColor;
							}
							buffer.SetNarrowCell(cellX, scrollY, scrollChar, scrollFg, scrollbarBg);
						}
					}

					if (needsVerticalScrollbar)
					{
						int cornerX = contentStartX + effectiveWidth;
						if (cornerX >= clipRect.X && cornerX < clipRect.Right)
						{
							buffer.SetNarrowCell(cornerX, scrollY, '┘', activeTrackColor, scrollbarBg);
						}
					}

					if (Margin.Right > 0)
					{
						int rightMarginX = contentStartX + effectiveWidth + scrollbarWidth;
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(rightMarginX, scrollY, Margin.Right, 1), fgColor, effectiveBg);
					}
				}
			}

			// Render editing mode hint overlay at bottom-right of viewport
			if (_showEditingHints && focused)
			{
				string hintText = _isEditing
					? ControlDefaults.EditingModeHint
					: ControlDefaults.BrowseModeHint;

				int hintDisplayWidth = UnicodeWidth.GetStringWidth(hintText);
				int lastVisibleRow = startY + linesToPaint - 1;
				if (hintDisplayWidth <= effectiveWidth && lastVisibleRow >= clipRect.Y && lastVisibleRow < clipRect.Bottom)
				{
					int hintStartX = contentStartX + effectiveWidth - hintDisplayWidth;
					Color hintFg = Color.Grey50;
					Color hintBg = bgColor;

					var hintCells = Parsing.MarkupParser.Parse(hintText, hintFg, hintBg);
					for (int c = 0; c < hintCells.Count; c++)
					{
						int cellX = hintStartX + c;
						if (cellX >= clipRect.X && cellX < clipRect.Right)
							buffer.SetCell(cellX, lastVisibleRow, hintCells[c]);
					}
				}
			}

			// Fill bottom margin
			int contentEndY = startY + effectiveViewport + (needsHorizontalScrollbar ? 1 : 0);
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, contentEndY, fgColor, effectiveBg);
		}

		private int GetGutterWidth()
		{
			lock (_contentLock)
			{
				if (_gutterRenderers.Count == 0) return 0;
				int total = 0;
				for (int r = 0; r < _gutterRenderers.Count; r++)
					total += _gutterRenderers[r].GetWidth(_lines.Count);
				return total;
			}
		}

		/// <summary>
		/// Computes vertical scrollbar geometry for hit-testing and rendering.
		/// Returns (trackHeight, thumbY, thumbHeight) relative to the viewport top.
		/// </summary>
		private (int trackHeight, int thumbY, int thumbHeight) GetVerticalScrollbarGeometry()
		{
			int effectiveViewport = _effectiveViewportHeight > 0 ? _effectiveViewportHeight : GetEffectiveViewportHeight();
			int totalLines = GetTotalWrappedLineCount();
			// Reserve arrow positions so thumb never overlaps them
			int arrowSlots = effectiveViewport >= 3 ? 2 : 0;
			int thumbTrackHeight = effectiveViewport - arrowSlots;
			int thumbHeight = Math.Clamp((int)(thumbTrackHeight * ((double)effectiveViewport / Math.Max(1, totalLines))), 1, Math.Max(1, thumbTrackHeight));
			int thumbY = arrowSlots > 0 ? 1 : 0;
			if (totalLines > effectiveViewport)
			{
				int maxThumbPos = thumbTrackHeight - thumbHeight;
				thumbY += Math.Min((int)Math.Round((double)_verticalScrollOffset / (totalLines - effectiveViewport) * maxThumbPos), maxThumbPos);
			}
			return (effectiveViewport, thumbY, thumbHeight);
		}

		/// <summary>
		/// Computes horizontal scrollbar geometry for hit-testing and rendering.
		/// Returns (trackWidth, thumbX, thumbWidth) relative to the content start.
		/// </summary>
		private (int trackWidth, int thumbX, int thumbWidth) GetHorizontalScrollbarGeometry()
		{
			int maxLineLength = GetMaxLineLength();
			// Reserve arrow positions so thumb never overlaps them
			int arrowSlots = _effectiveWidth >= 3 ? 2 : 0;
			int thumbTrackWidth = _effectiveWidth - arrowSlots;
			int thumbWidth = Math.Clamp((thumbTrackWidth * thumbTrackWidth) / Math.Max(1, maxLineLength), 1, Math.Max(1, thumbTrackWidth));
			int thumbX = arrowSlots > 0 ? 1 : 0;
			if (maxLineLength > _effectiveWidth)
			{
				int maxThumbPos = thumbTrackWidth - thumbWidth;
				thumbX += Math.Min((int)Math.Round((double)_horizontalScrollOffset / (maxLineLength - _effectiveWidth) * maxThumbPos), maxThumbPos);
			}
			return (_effectiveWidth, thumbX, thumbWidth);
		}

		#endregion
	}
}
