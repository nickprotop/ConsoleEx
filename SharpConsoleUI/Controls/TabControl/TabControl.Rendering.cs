// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Linq;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;

namespace SharpConsoleUI.Controls
{
	public partial class TabControl
	{
		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			// Layout system handles this via TabLayout
			// This won't be called directly, but provide fallback
			int height = _height ?? (TabHeaderHeight + 10); // Default height
			int width = Width ?? constraints.MaxWidth;
			return new LayoutSize(width, height);
		}

		private Color? _disabledForegroundColor;
		private Color? _disabledBackgroundColor;

		/// <summary>
		/// Gets or sets the color of everything written in the header while the control is disabled. Null, the default,
		/// takes the color of the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledForegroundColor
		{
			get => _disabledForegroundColor;
			set => SetAppearance(ref _disabledForegroundColor, value);
		}

		/// <summary>
		/// Gets or sets the background of the header while the control is disabled. Null, the default, takes the color of
		/// the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledBackgroundColor
		{
			get => _disabledBackgroundColor;
			set => SetAppearance(ref _disabledBackgroundColor, value);
		}

		/// <inheritdoc/>
		/// <remarks>The header. What is on the page is enabled or not by itself.</remarks>
		internal override LayoutRect? DisabledArea(LayoutRect bounds) => Inside(bounds, TabHeaderHeight);

		/// <inheritdoc/>
		internal override (Color? Foreground, Color? Background) DisabledColors
		{
			get
			{
				var theme = Container?.GetConsoleWindowSystem?.Theme;
				return ColorResolver.ResolveChosen((_disabledForegroundColor, _disabledBackgroundColor), ColorRole,
					(theme?.TabHeaderDisabledForegroundColor, theme?.TabHeaderDisabledBackgroundColor));
			}
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds,
			LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);

			FillPage(buffer, bounds, clipRect, defaultFg);

			// Paint tab headers at Y=0
			if (_showTabHeader)
				PaintTabHeaders(buffer, bounds, defaultFg, defaultBg);

			// Tab content painted by layout system
		}

		/// <summary>
		/// Fills the area under the header with the control's own background color, when one is set.
		/// </summary>
		private void FillPage(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color fg)
		{
			if (_backgroundColor == null) return;
			int top = bounds.Y + Margin.Top + TabHeaderHeight;
			var page = new LayoutRect(
				bounds.X + Margin.Left,
				top,
				Math.Max(0, bounds.Width - Margin.Left - Margin.Right),
				Math.Max(0, bounds.Bottom - Margin.Bottom - top)).Intersect(clipRect);
			if (page.Width > 0 && page.Height > 0)
				ControlRenderingHelpers.FillRect(buffer, page, fg, _backgroundColor.Value);
		}

		private void PaintTabHeaders(CharacterBuffer buffer, LayoutRect bounds,
			Color defaultFg, Color defaultBg)
		{
			List<TabPage> snapshot;
			int activeIdx;
			lock (_tabLock) { snapshot = _tabPages.ToList(); activeIdx = _activeTabIndex; }
			var bgColor = ColorResolver.ResolveBackground(_backgroundColor, Container);

			// Resolve per-state header colors once per paint. The active tab is the role surface: when a
			// ColorRole is set its fill/text-on-fill take precedence over the theme defaults (explicit overrides
			// still win). For ColorRole=Default the role helpers return null, keeping the no-role path identical.
			var activeFocFg = _activeFocusedForeground
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, Themes.ColorRoleState.Focused, mode: ColorRoleMode)
				?? ColorResolver.ResolveTabHeaderActiveFocusedForeground(null, Container);
			var activeFocBg = _activeFocusedBackground
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, Themes.ColorRoleState.Focused, mode: ColorRoleMode)
				?? ColorResolver.ResolveTabHeaderActiveFocusedBackground(null, Container);
			var activeUnfocFg = _activeUnfocusedForeground
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, Themes.ColorRoleState.Normal, mode: ColorRoleMode)
				?? ColorResolver.ResolveTabHeaderActiveForeground(null, Container);
			var activeUnfocBg = _activeUnfocusedBackground
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, Themes.ColorRoleState.Normal, mode: ColorRoleMode)
				?? ColorResolver.ResolveTabHeaderActiveBackground(null, Container);
			var inactFocFg = ColorResolver.ResolveTabHeaderFocusedForeground(_inactiveFocusedForeground, Container);
			var inactFocBg = ColorResolver.ResolveTabHeaderFocusedBackground(_inactiveFocusedBackground, Container);
			var inactUnfocFg = ColorResolver.ResolveTabHeaderForeground(_inactiveUnfocusedForeground, Container);
			var inactUnfocBg = ColorResolver.ResolveTabHeaderBackground(_inactiveUnfocusedBackground, Container);

			// The rule under the strip, and the accent marking the active tab within
			// it. Both were hardcoded - Grey and Cyan1 - so the one part of the
			// control that did not follow the theme was the part drawn largest: a
			// bright cyan underline on a dark blue-grey palette read as a stray
			// highlight from another application.
			//
			// The accent is drawn ON THE STRIP, so it needs a colour picked against
			// the strip - which neither of the active tab's own colours is. Its
			// background is often the window surface (that is what makes an active
			// tab look joined to the content below), and its foreground when focused
			// is text-on-fill, chosen to read against that fill rather than against
			// this row. Taking either one painted the mark in something within a
			// point or two of the background and it vanished.
			//
			// So: start from the active tab's accent - its focused fill, which IS
			// the theme's accent colour, falling back to its text when unfocused -
			// then guarantee it clears the contrast floor against the surface it
			// actually lands on.
			var ruleColor = ColorResolver.ResolveTabContentBorder(null, Container);
			var markColor = _separatorColor ?? Color.Grey;

			bool focused = HasFocus && _isEnabled;
			Color accentSeed = focused ? activeFocBg : activeUnfocFg;
			var accentColorResolved =
				PaletteColors.EnsureContrastRatio(accentSeed, bgColor, PaletteColors.GraphicContrast);

			int headerLeft = bounds.X + Margin.Left;
			int headerRight = bounds.X + bounds.Width - Margin.Right;
			int headerY = bounds.Y + Margin.Top;
			int x = headerLeft;

			int activeTabStartX = -1;
			int activeTabEndX = -1;

			// Which tabs fit, positioned so the active one is among them. Without this the row drew from
			// index 0 and clipped, so a strip narrower than its tabs simply stopped — with the active tab
			// itself off the end whenever it sat late enough in the order.
			var strip = LayoutStrip(snapshot, activeIdx, headerRight - headerLeft);

			// MoreLeft/MoreRight are facts about the strip; the property decides whether to say them out
			// loud. With it off no cell was reserved for them either, so nothing here has room to draw.
			if (strip.MoreLeft && _showTabScrollIndicators)
			{
				buffer.SetNarrowCell(x, headerY, ControlDefaults.TabScrollLeftGlyph, markColor, bgColor);
				x++;
			}

			for (int drawn = 0; drawn < strip.Count; drawn++)
			{
				int i = strip.First + drawn;
				bool isActive = i == activeIdx;
				var title = $" {snapshot[i].Title} ";

				Color tileFg, tileBg;
				if (isActive)
				{
					tileFg = focused ? activeFocFg : activeUnfocFg;
					tileBg = focused ? activeFocBg : activeUnfocBg;
				}
				else
				{
					tileFg = focused ? inactFocFg : inactUnfocFg;
					tileBg = focused ? inactFocBg : inactUnfocBg;
				}

				if (!isActive && _isEnabled && _hover.IsLit((snapshot[i], false))) (tileFg, tileBg) = HoverFace(tileFg, tileBg);

				if (isActive)
					activeTabStartX = x;

				// Draw tab title with markup support
				var titleCells = MarkupParser.Parse(title, tileFg, tileBg);
				var titleClip = new LayoutRect(headerLeft, headerY, headerRight - headerLeft, 1);
				buffer.WriteCellsClipped(x, headerY, titleCells, titleClip);
				x += titleCells.Count;

				// Draw close button (×) for closable tabs
				if (snapshot[i].IsClosable && x < headerRight)
				{
					var (closeFg, closeBg) = _isEnabled && _hover.IsLit((snapshot[i], true)) ? HoverFace(tileFg, tileBg) : (tileFg, tileBg);
					buffer.SetNarrowCell(x, headerY, '×', closeFg, closeBg);
					x++;
				}

				if (isActive)
					activeTabEndX = x;

				// Draw separator — between the tabs actually drawn, not between every tab there is.
				if (x < headerRight && drawn < strip.Count - 1)
				{
					buffer.SetNarrowCell(x, headerY, '│', markColor, bgColor);
					x++;
				}
			}

			const string navHint = " ← → ";
			bool showHint = focused && snapshot.Count > 1;
			int navHintDisplayWidth = UnicodeWidth.GetStringWidth(navHint);
			int hintStartX = headerRight - navHintDisplayWidth;
			bool drawHint = showHint && hintStartX >= x - 1;

			// Drawn after the tabs and before the fill, so the cell it needs is one the fill will not
			// take back. It sits at the row's own right edge rather than after the last tab: it marks
			// where the row ends, and a strip a cell short of full would otherwise strand it mid-row.
			// The fill stops where the hint begins: painted twice, a see-through color is stronger there.
			int fillRight = drawHint ? hintStartX : headerRight;
			if (strip.MoreRight && _showTabScrollIndicators && !drawHint && headerRight - 1 >= headerLeft)
			{
				buffer.SetNarrowCell(headerRight - 1, headerY, ControlDefaults.TabScrollRightGlyph, markColor, bgColor);
				fillRight--;
			}

			if (_headerStyle == TabHeaderStyle.Classic)
			{
				// Fill remaining header space with ─
				while (x < fillRight)
				{
					buffer.SetNarrowCell(x, headerY, '─', markColor, bgColor);
					x++;
				}
			}
			else
			{
				// Fill remaining row 1 space with spaces
				while (x < fillRight)
				{
					buffer.SetNarrowCell(x, headerY, ' ', markColor, bgColor);
					x++;
				}

				// Draw row 2 separator line
				int separatorY = headerY + 1;
				if (_headerStyle == TabHeaderStyle.Separator)
				{
					var sepColor = focused ? accentColorResolved : ruleColor;
					for (int x2 = headerLeft; x2 < headerRight; x2++)
						buffer.SetNarrowCell(x2, separatorY, '─', sepColor, bgColor);
				}
				else // AccentedSeparator
				{
					// When the tab strip has keyboard focus the entire separator row is
					// drawn in the accent colour so it stands out as a highlighted band.
					var sepColor = focused ? accentColorResolved : ruleColor;
					var accentColor = accentColorResolved;

					for (int x2 = headerLeft; x2 < headerRight; x2++)
					{
						char c2 = '─';
						Color c2Color = sepColor;

						if (activeTabStartX >= 0 && activeTabEndX > activeTabStartX)
						{
							bool isLeftBoundary = x2 == activeTabStartX;
							bool isRightBoundary = x2 == activeTabEndX - 1;
							bool isInner = x2 > activeTabStartX && x2 < activeTabEndX - 1;

							if (isLeftBoundary)
							{
								// '╡' connects a ─ on the left to ═ on the right; only valid when
								// there is actually a ─ segment to the left.  At the very left
								// edge of the control there is nothing to connect, so draw '═'.
								c2 = x2 > headerLeft ? '╡' : '═';
								c2Color = accentColor;
							}
							else if (isRightBoundary)
							{
								// '╞' connects ═ on the left to ─ on the right; only valid when
								// there is a ─ segment to the right.
								c2 = x2 < headerRight - 1 ? '╞' : '═';
								c2Color = accentColor;
							}
							else if (isInner)
							{
								c2 = '═';
								c2Color = accentColor;
							}
						}

						buffer.SetNarrowCell(x2, separatorY, c2, c2Color, bgColor);
					}
				}
			}

			// Navigation hint at the right edge of the header row
			if (drawHint)
			{
				var navHintCells = Parsing.MarkupParser.Parse(navHint, Color.Grey, bgColor);
				for (int h = 0; h < navHintCells.Count; h++)
					buffer.SetCell(hintStartX + h, headerY, navHintCells[h]);
			}
		}

		private int CalculateHeaderWidth()
		{
			List<TabPage> snapshot;
			lock (_tabLock) { snapshot = _tabPages.ToList(); }
			return CalculateHeaderWidth(snapshot);
		}

		private int CalculateHeaderWidth(List<TabPage> tabs)
		{
			int width = 0;
			for (int i = 0; i < tabs.Count; i++)
			{
				width += MarkupParser.StripLength(tabs[i].Title) + 2; // " title "
				if (tabs[i].IsClosable)
					width += 1; // ×
				if (i < tabs.Count - 1)
					width += 1; // separator
			}
			return width;
		}

		#endregion
	}
}
