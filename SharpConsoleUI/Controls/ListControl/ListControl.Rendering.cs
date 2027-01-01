// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	public partial class ListControl
	{
		/// <summary>
		/// Gets the actual rendered height in lines.
		/// </summary>
		public int? ContentHeight
		{
			get
			{
				bool hasTitle = !string.IsNullOrEmpty(_title);
				int titleHeight = hasTitle ? 1 : 0;
				int itemsHeight = 0;
				int scrollOffset = CurrentScrollOffset;
				lock (_itemsLock)
				{
					int visibleItems = _calculatedMaxVisibleItems ?? _maxVisibleItems ?? Math.Min(10, _items.Count);
					for (int i = 0; i < Math.Min(visibleItems, _items.Count - scrollOffset); i++)
					{
						int itemIndex = i + scrollOffset;
						if (itemIndex < _items.Count)
							itemsHeight += _items[itemIndex].Lines.Count;
					}
				}
				return titleHeight + itemsHeight + Margin.Top + Margin.Bottom;
			}
		}

		/// <summary>
		/// Gets the actual rendered width in characters.
		/// </summary>
		public override int? ContentWidth
		{
			get
			{
				// Calculate based on content
				int maxItemWidth;
				List<ListItem> itemSnapshot;
				lock (_itemsLock) { itemSnapshot = _items.ToList(); }
				maxItemWidth = WidestItem(itemSnapshot);

				// Calculate indicator space: needed in CheckboxMode
				int indicatorSpace = (_isSelectable && _checkboxMode) ? 5 : 0;
				int titleLength = string.IsNullOrEmpty(_title) ? 0 : GetCachedTextLength(_title) + 5;

				int width = Width ?? Math.Max(maxItemWidth + indicatorSpace + 4, titleLength);
				return width + Margin.Left + Margin.Right;
			}
		}

		/// <summary>
		/// Gets or sets whether the control automatically adjusts its width to fit content.
		/// </summary>
		public bool AutoAdjustWidth
		{
			get => _autoAdjustWidth;
			set => SetProperty(ref _autoAdjustWidth, value);
		}

		/// <summary>
		/// Gets or sets a custom formatter for rendering list items.
		/// </summary>
		public ItemFormatterEvent? ItemFormatter
		{
			get => _itemFormatter;
			set => SetProperty(ref _itemFormatter, value);
		}

		private int _measuredItems;

		/// <summary>How many item texts were measured since the list was created. Test-visible.</summary>
		internal int MeasuredItemCountForTest => _measuredItems;

		/// <summary>The width the widest item asks for, with the space kept free after its text.</summary>
		private int WidestItem(List<ListItem> items)
		{
			int terminal = MeasuredWidth.Terminal;
			int widest = -1;
			foreach (var item in items)
			{
				if (item == null) continue; // defensive: guard against concurrent modification
				widest = Math.Max(widest, item.TextWidth.Of(item.Text, terminal, ref _measuredItems));
			}
			return widest < 0 ? 0 : widest + ControlDefaults.ListItemTrailingSpace;
		}

		/// <inheritdoc/>
		public override System.Drawing.Size GetLogicalContentSize()
		{
			// Calculate content size directly
			bool hasTitle = !string.IsNullOrEmpty(_title);
			int titleHeight = hasTitle ? 1 : 0;
			int itemsHeight = 0;
			int scrollOffset = CurrentScrollOffset;
			int maxItemWidth;

			// Calculate indicator space: needed in CheckboxMode
			int indicatorSpace = (_isSelectable && _checkboxMode) ? 5 : 0;

			lock (_itemsLock)
			{
				int visibleItems = _calculatedMaxVisibleItems ?? _maxVisibleItems ?? Math.Min(10, _items.Count);

				for (int i = 0; i < Math.Min(visibleItems, _items.Count - scrollOffset); i++)
				{
					int itemIndex = i + scrollOffset;
					if (itemIndex < _items.Count)
						itemsHeight += _items[itemIndex].Lines.Count;
				}

				maxItemWidth = WidestItem(_items);
			}

			int height = titleHeight + itemsHeight + Margin.Top + Margin.Bottom;

			int titleLength = string.IsNullOrEmpty(_title) ? 0 : GetCachedTextLength(_title) + 5;
			int width = Width ?? Math.Max(maxItemWidth + indicatorSpace + 4, titleLength);
			width += Margin.Left + Margin.Right;

			return new System.Drawing.Size(width, height);
		}

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			// Calculate indicator space: needed in CheckboxMode
			int indicatorSpace = (_isSelectable && _checkboxMode) ? 5 : 0;

			// Calculate max item width (thread-safe snapshot)
			List<ListItem> measureSnapshot;
			lock (_itemsLock) { measureSnapshot = _items.ToList(); }
			int maxItemWidth = WidestItem(measureSnapshot);

			// Calculate list width
			int listWidth;
			if (Width.HasValue)
			{
				listWidth = Width.Value;
			}
			else if (HorizontalAlignment == HorizontalAlignment.Stretch)
			{
				listWidth = constraints.MaxWidth - Margin.Left - Margin.Right;
			}
			else
			{
				int titleLength = string.IsNullOrEmpty(_title) ? 0 : GetCachedTextLength(_title) + 5;
				listWidth = Math.Max(maxItemWidth + indicatorSpace + 4, titleLength);
				listWidth = Math.Max(listWidth, 40);
			}

			if (_autoAdjustWidth)
				listWidth = Math.Max(listWidth, maxItemWidth + indicatorSpace + 4);

			int width = listWidth + Margin.Left + Margin.Right;

			// Calculate height
			bool hasTitle = !string.IsNullOrEmpty(_title);
			int titleHeight = hasTitle ? 1 : 0;
			int scrollOffset = CurrentScrollOffset;

			int effectiveMaxVisibleItems;
			if (_maxVisibleItems.HasValue)
			{
				effectiveMaxVisibleItems = _maxVisibleItems.Value;
			}
			else if (VerticalAlignment == VerticalAlignment.Fill)
			{
				// Check if we have unbounded constraints
				bool isUnbounded = constraints.MaxHeight >= int.MaxValue / 2;

				if (isUnbounded)
				{
					// With unbounded constraints and Fill alignment, return a reasonable default
					// instead of trying to fit all items. The parent container should provide
					// proper bounded constraints during the arrange phase.
					effectiveMaxVisibleItems = Math.Min(10, measureSnapshot.Count);
				}
				else
				{
					// When VerticalAlignment.Fill with bounded constraints, use available height
					int fullAvailableHeight = constraints.MaxHeight - titleHeight - Margin.Top - Margin.Bottom;

					// Check if ALL items fit
					int totalItemsHeight = 0;
					for (int j = 0; j < measureSnapshot.Count; j++) totalItemsHeight += measureSnapshot[j].Lines.Count;

					if (totalItemsHeight <= fullAvailableHeight)
					{
						effectiveMaxVisibleItems = measureSnapshot.Count;
					}
					else
					{
						// Scrollbar takes a column, not a row — full height available for items
						effectiveMaxVisibleItems = CountItemsFitting(measureSnapshot, scrollOffset, 1, fullAvailableHeight);
					}
				}
			}
			else
			{
				effectiveMaxVisibleItems = Math.Min(10, measureSnapshot.Count);
			}

			_calculatedMaxVisibleItems = effectiveMaxVisibleItems;

			int itemsHeight = 0;
			// The last page is full, also where the container shows less of the list than this and it could be
			// scrolled past that. Otherwise the list would get shorter by scrolling it.
			int itemsToShow = Math.Min(effectiveMaxVisibleItems, measureSnapshot.Count);
			int firstItem = Math.Clamp(scrollOffset, 0, measureSnapshot.Count - itemsToShow);
			for (int i = firstItem; i < firstItem + itemsToShow; i++)
				itemsHeight += measureSnapshot[i].Lines.Count;

			int height = titleHeight + itemsHeight + Margin.Top + Margin.Bottom;

			// VerticalAlignment.Fill is handled during arrangement, not measurement.
			// Measurement should return actual content height, not constraints.MaxHeight.
			// This prevents integer overflow when measured with unbounded height.

			var result = new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);

			return result;
		}

		private int _lastPaintedVisibleItems;

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			bool keepSelection = bounds.Height < ActualHeight &&
				ScrollingHelper.WasVisible(CurrentSelectedIndex, CurrentScrollOffset, _lastPaintedVisibleItems);
			SetActualBounds(bounds);

			// Thread-safe snapshot: _items may be modified concurrently from background threads
			List<ListItem> items;
			lock (_itemsLock) { items = _items.ToList(); }

			Color backgroundColor;
			Color foregroundColor;

			// Determine colors based on enabled/focused state
			if (!_isEnabled)
			{
				backgroundColor = ColorResolver.ResolveButtonDisabledBackground(null, Container);
				foregroundColor = ColorResolver.ResolveButtonDisabledForeground(null, Container, Color.DarkSlateGray1);
			}
			else if (LooksFocused)
			{
				// Focus must NOT flood the whole list with an accent (the old behavior borrowed the
				// button-focused background, painting every row blue). The list surface stays the list
				// background; only the SELECTED item gets a highlight. An explicit focused bg still wins.
				backgroundColor = _focusedBackgroundColorValue
					?? ColorResolver.ResolveListBackground(_backgroundColorValue, Container);
				foregroundColor = FocusedForegroundColor;
			}
			else
			{
				backgroundColor = ColorResolver.ResolveListBackground(_backgroundColorValue, Container);
				foregroundColor = ForegroundColor;
			}

			var effectiveBg = Color.Transparent;

			// Calculate indicator space: needed in CheckboxMode
			int indicatorSpace = (_isSelectable && _checkboxMode) ? 5 : 0;
			int fullListWidth = bounds.Width - Margin.Left - Margin.Right;
			if (fullListWidth <= 0) return;

			// Items may have come or gone, or the list been resized, since the offset was set: the last
			// page stays full.
			if (keepSelection) EnsureSelectedItemVisible();
			_scrollOffset = Math.Min(_scrollOffset, MaxScrollOffset());

			// Reserve 1 column for scrollbar when shown
			int visibleItems = GetEffectiveVisibleItems();
			_lastPaintedVisibleItems = visibleItems;
			bool showScrollbar = ShouldShowScrollbar(items.Count, visibleItems);
			int scrollbarWidth = showScrollbar ? 1 : 0;
			int listWidth = fullListWidth - scrollbarWidth;
			if (listWidth <= 0) return;

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;
			int currentY = startY;

			// Fill top margin
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, foregroundColor, effectiveBg);

			bool hasTitle = !string.IsNullOrEmpty(_title);
			int scrollOffset = CurrentScrollOffset;
			int selectedIndex = CurrentSelectedIndex;

			// Note: Highlight initialization moved to SetFocus to avoid firing events during render

			// Render title
			if (hasTitle && currentY < bounds.Bottom)
			{
				if (currentY >= clipRect.Y && currentY < clipRect.Bottom)
				{
					// Fill left margin
					if (Margin.Left > 0)
					{
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, currentY, Margin.Left, 1), foregroundColor, effectiveBg);
					}

					string titleBarContent = _title;
					int titleLen = GetCachedTextLength(titleBarContent);
					if (titleLen < listWidth)
					{
						titleBarContent += new string(' ', listWidth - titleLen);
					}

					var titleCells = Parsing.MarkupParser.Parse(titleBarContent, foregroundColor, backgroundColor);
					buffer.WriteCellsClipped(startX, currentY, titleCells, clipRect);

					// Fill right margin
					if (Margin.Right > 0)
					{
						ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.Right - Margin.Right, currentY, Margin.Right, 1), foregroundColor, effectiveBg);
					}
				}
				currentY++;
			}

			// Calculate effective visible items
			int availableContentHeight = bounds.Height - Margin.Top - Margin.Bottom - (hasTitle ? 1 : 0);
			int effectiveMaxVisibleItems;

			if (_maxVisibleItems.HasValue)
			{
				effectiveMaxVisibleItems = _maxVisibleItems.Value;
			}
			else
			{
				effectiveMaxVisibleItems = CountItemsFitting(items, scrollOffset, 1, availableContentHeight);
			}

			_calculatedMaxVisibleItems = effectiveMaxVisibleItems;

			int itemsToShow = Math.Min(effectiveMaxVisibleItems, items.Count - scrollOffset);

			_rowTexts.Clear();

			// Render each visible item
			for (int i = 0; i < itemsToShow && currentY < bounds.Bottom - Margin.Bottom; i++)
			{
				int itemIndex = i + scrollOffset;
				if (itemIndex >= items.Count) break;

				List<string> itemLines = items[itemIndex].Lines;

				for (int lineIndex = 0; lineIndex < itemLines.Count && currentY < bounds.Bottom - Margin.Bottom; lineIndex++)
				{
					if (currentY >= clipRect.Y && currentY < clipRect.Bottom)
					{
						// Fill left margin
						if (Margin.Left > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, currentY, Margin.Left, 1), foregroundColor, effectiveBg);
						}

						string lineText = itemLines[lineIndex];
						if (lineIndex == 0 && _itemFormatter != null)
						{
							lineText = _itemFormatter(items[itemIndex], itemIndex == selectedIndex, LooksFocused);
						}

						// Truncate if necessary
						int maxTextWidth = listWidth - (indicatorSpace + 2);
						bool wasTruncated = false;
						if (maxTextWidth > ControlDefaults.DefaultMinTextWidth)
						{
							int originalWidth = _textMeasurementCache?.GetCachedLength(lineText) ?? Parsing.MarkupParser.StripLength(lineText);
							if (originalWidth > maxTextWidth)
							{
								wasTruncated = true;
								if (_truncationFade)
									lineText = Parsing.MarkupParser.Truncate(lineText, maxTextWidth);
								else
									lineText = TextTruncationHelper.Truncate(lineText, maxTextWidth, cache: _textMeasurementCache);
							}
						}

						// Determine colors for this item
						// Priority: Disabled > Selected > Hovered > Normal
						Color itemBg, itemFg;
						bool isHovered = _hoverHighlightsItems && _hover.IsLit(itemIndex, _scrollOffset);

						// When a ColorRole is set the whole item surface is themed by it (so the list reads as
						// its role even with nothing selected): the role fill drives selection/hover at
						// graded intensities and the role foreground tints normal item text. ColorRoleBackground
						// / ColorRoleForeground return null for ColorRole.Default, so the no-role paths are unchanged.
						Color? roleFill = ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, mode: ColorRoleMode);
						Color? roleText = ColorResolver.ColorRoleForeground(ColorRole, Container, Outline, mode: ColorRoleMode);
						Color roleSurface = Container?.GetConsoleWindowSystem?.Theme?.WindowBackgroundColor ?? Color.Black;

						if (!IsEnabled)
						{
							itemBg = Container?.GetConsoleWindowSystem?.Theme?.ListDisabledBackgroundColor ?? Color.Grey;
							itemFg = Container?.GetConsoleWindowSystem?.Theme?.ListDisabledForegroundColor ?? Color.DarkSlateGray1;
						}
						else if (_isSelectable && itemIndex == selectedIndex && LooksFocused)
						{
							// Full-strength selection (HighlightBackgroundColor/ForegroundColor already
							// resolve to the role fill + readable text when a role is set).
							itemBg = HighlightBackgroundColor;
							itemFg = HighlightForegroundColor;
						}
						else if (_isSelectable && itemIndex == selectedIndex && !LooksFocused)
						{
							if (roleFill != null)
							{
								// Unfocused selection = a dimmed role fill (quieter, still visible).
								itemBg = roleFill.Value.Mix(roleSurface, 0.35);
								itemFg = PaletteColors.ReadableOn(itemBg);
							}
							else
							{
								itemBg = Container?.GetConsoleWindowSystem?.Theme?.ListUnfocusedHighlightBackgroundColor ?? HighlightBackgroundColor;
								itemFg = Container?.GetConsoleWindowSystem?.Theme?.ListUnfocusedHighlightForegroundColor ?? Color.Grey;
							}
						}
						else if (isHovered)
						{
							// Under the mouse, with or without the keyboard: a click picks it either way.
							var theme = Container?.GetConsoleWindowSystem?.Theme;
							(itemFg, itemBg) = ColorResolver.ResolveHover(
								(_hoverForegroundColor, _hoverBackgroundColor), roleFill?.Mix(roleSurface, ControlDefaults.HoverRoleMix),
								(theme?.ListHoverForegroundColor, theme?.ListHoverBackgroundColor),
								roleText ?? foregroundColor, Color.Blend(backgroundColor, ColorResolver.SurfaceBehind(this)));
						}
						else
						{
							// Normal item: keep the list surface, but tint the text with the role so the
							// list reads as its role even when no row is selected.
							itemBg = backgroundColor;
							itemFg = roleText ?? foregroundColor;
						}

						// Build item content with checkbox markers
						string selectionIndicator = "";
						if (_isSelectable && _checkboxMode)
						{
							selectionIndicator = lineIndex == 0
								? (items[itemIndex].IsChecked ? "[x]  " : "[ ]  ")
								: "     ";
						}

						int contentWidth;
						string itemContent;
						if (lineIndex == 0 && items[itemIndex].Icon != null)
						{
							string iconText = items[itemIndex].Icon!;
							Color iconColor = items[itemIndex].IconColor ?? itemFg;
							string iconMarkup = $"[{iconColor.ToMarkup()}]{iconText}[/] ";
							int iconVisibleLength = GetCachedTextLength(iconText) + 1;
							itemContent = selectionIndicator + iconMarkup + lineText;
							int visibleTextLength = UnicodeWidth.GetStringWidth(selectionIndicator) + iconVisibleLength + GetCachedTextLength(lineText);
							contentWidth = visibleTextLength;
							int paddingNeeded = Math.Max(0, listWidth - visibleTextLength);
							if (paddingNeeded > 0) itemContent += new string(' ', paddingNeeded);
						}
						else
						{
							string indent = "";
							if (lineIndex > 0 && items[itemIndex].Icon != null)
							{
								string iconText = items[itemIndex].Icon!;
								int iconWidth = GetCachedTextLength(iconText) + 1;
								indent = new string(' ', iconWidth);
							}
							itemContent = selectionIndicator + indent + lineText;
							int visibleTextLength = UnicodeWidth.GetStringWidth(selectionIndicator) + indent.Length + GetCachedTextLength(lineText);
							contentWidth = visibleTextLength;
							int paddingNeeded = Math.Max(0, listWidth - visibleTextLength);
							if (paddingNeeded > 0) itemContent += new string(' ', paddingNeeded);
						}

						_rowTexts.Add(items[itemIndex], startX - bounds.X, currentY - bounds.Y, Math.Min(contentWidth, listWidth), startX - bounds.X + listWidth);
						var itemCells = Parsing.MarkupParser.Parse(itemContent, itemFg, itemBg);
						buffer.WriteCellsClipped(startX, currentY, itemCells, clipRect);

						// Apply truncation fade if enabled
						if (_truncationFade && wasTruncated && maxTextWidth > 4)
						{
							float[] fadeSteps = { 0.10f, 0.35f, 0.65f, 0.90f };
							int fadeStartX = startX + maxTextWidth + indicatorSpace - 4;
							for (int fi = 0; fi < fadeSteps.Length; fi++)
							{
								int fx = fadeStartX + fi;
								if (fx >= clipRect.X && fx < clipRect.Right && fx >= 0 && fx < buffer.Width)
								{
									var existing = buffer.GetCell(fx, currentY);
									var fadedFg = ColorBlendHelper.BlendColor(existing.Foreground, existing.Background, fadeSteps[fi]);
									buffer.SetCellColors(fx, currentY, fadedFg, existing.Background);
								}
							}
						}

						// Fill right margin
						if (Margin.Right > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.Right - Margin.Right, currentY, Margin.Right, 1), foregroundColor, effectiveBg);
						}
					}
					currentY++;
				}
			}

			// Fill empty lines if VerticalAlignment.Fill
			if (VerticalAlignment == VerticalAlignment.Fill)
			{
				int fillEndY = bounds.Bottom - Margin.Bottom;
				while (currentY < fillEndY)
				{
					if (currentY >= clipRect.Y && currentY < clipRect.Bottom)
					{
						if (Margin.Left > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, currentY, Margin.Left, 1), foregroundColor, effectiveBg);
						}
						buffer.FillRect(new LayoutRect(startX, currentY, listWidth, 1), ' ', foregroundColor, backgroundColor);
						if (Margin.Right > 0)
						{
							ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.Right - Margin.Right, currentY, Margin.Right, 1), foregroundColor, effectiveBg);
						}
					}
					currentY++;
				}
			}

			// Draw vertical scrollbar on right edge
			if (showScrollbar)
			{
				int scrollbarX = startX + listWidth;
				int scrollbarStartY = bounds.Y + Margin.Top + (hasTitle ? 1 : 0);
				int scrollbarHeight = bounds.Height - Margin.Top - Margin.Bottom - (hasTitle ? 1 : 0);

				if (scrollbarHeight > 0)
				{
					Color thumbColor = _barHover.Light(ScrollbarAxis.Vertical, ResolveScrollbarPalette()).Thumb;
					Color trackColor = ResolveScrollbarTrackColor();
					ScrollbarHelper.DrawVerticalScrollbar(
						buffer, scrollbarX, scrollbarStartY, scrollbarHeight,
						items.Count, visibleItems, scrollOffset,
						thumbColor, trackColor, effectiveBg);
				}
			}

			// Fill bottom margin
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, currentY, foregroundColor, effectiveBg);
		}

		#endregion
	}
}
