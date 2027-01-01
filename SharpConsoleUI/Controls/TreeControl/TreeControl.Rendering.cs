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
	public partial class TreeControl
	{
		// The expand indicators as markup, escaped once per change rather than per node per paint.
		private string _expandedIndicator = Configuration.ControlDefaults.TreeExpandedIndicator;
		private string _collapsedIndicator = Configuration.ControlDefaults.TreeCollapsedIndicator;
		private string _expandedIndicatorMarkup = Parsing.MarkupParser.Escape(Configuration.ControlDefaults.TreeExpandedIndicator);
		private string _collapsedIndicatorMarkup = Parsing.MarkupParser.Escape(Configuration.ControlDefaults.TreeCollapsedIndicator);

		/// <summary>
		/// The text in front of an expanded node that has children. Defaults to
		/// <see cref="Configuration.ControlDefaults.TreeExpandedIndicator"/> ("[-] ").
		/// </summary>
		/// <remarks>
		/// Set this and <see cref="CollapsedIndicator"/> together, and to strings of the SAME
		/// display width: the width is what the content is indented by and what a click on the
		/// expander is hit-tested against, so a mismatched pair makes the two states shift and
		/// mis-aim. A single narrow glyph plus a space is the usual choice.
		///
		/// Prefer narrow glyphs. Several obvious candidates (U+25BC, U+25B2) are East Asian
		/// Ambiguous and render 2-wide on some terminals, which shifts the indent column there;
		/// their small forms (U+25BE, U+25B4) are reliably 1-wide.
		/// </remarks>
		public string ExpandedIndicator
		{
			get => _expandedIndicator;
			set { if (SetProperty(ref _expandedIndicator, value ?? string.Empty)) _expandedIndicatorMarkup = Parsing.MarkupParser.Escape(_expandedIndicator); }
		}

		/// <summary>
		/// The text in front of a collapsed node that has children. Defaults to
		/// <see cref="Configuration.ControlDefaults.TreeCollapsedIndicator"/> ("[+] ").
		/// </summary>
		/// <remarks>See <see cref="ExpandedIndicator"/> for the width constraint.</remarks>
		public string CollapsedIndicator
		{
			get => _collapsedIndicator;
			set { if (SetProperty(ref _collapsedIndicator, value ?? string.Empty)) _collapsedIndicatorMarkup = Parsing.MarkupParser.Escape(_collapsedIndicator); }
		}

		/// <summary>
		/// The cells the expander takes, which is also the span a click toggles the node on.
		/// Derived from <see cref="ExpandedIndicator"/> rather than the static default, so a
		/// control with custom indicators indents and hit-tests against its own width.
		/// </summary>
		internal int ExpanderWidth => Helpers.UnicodeWidth.GetStringWidth(_expandedIndicator);

		/// <summary>
		/// Build the tree prefix for a node based on its depth and position
		/// </summary>
		private string BuildTreePrefix(int depth, bool[] ancestorIsLast, TreeGuideChars guides)
		{
			if (depth == 0)
				return "";

			_prefixBuilder.Clear();
			TreeGuideHelper.AppendPrefix(_prefixBuilder, ancestorIsLast, guides, _indent);
			return _prefixBuilder.ToString();
		}

		private TreeGuideChars GetGuideChars() => TreeGuideHelper.GetGuideChars(_guide);

		/// <summary>
		/// Returns the display-column width of the expand/collapse indicator for a node at the given index.
		/// Used by the mouse handler to detect clicks on the indicator.
		/// </summary>
		internal int GetIndicatorStartColumn(int nodeIndex)
		{
			List<TreeNode> snapshot;
			lock (_treeLock) { snapshot = _flattenedNodes.ToList(); }
			if (nodeIndex < 0 || nodeIndex >= snapshot.Count) return -1;
			var node = snapshot[nodeIndex];
			if (node.Children.Count == 0) return -1;

			var guideChars = GetGuideChars();
			int depth = node.Depth;
			bool[] ancestorIsLast = GetAncestorIsLastArray(node);
			string prefix = BuildTreePrefix(depth, ancestorIsLast, guideChars);
			return Margin.Left + GetCachedTextLength(prefix);
		}

		private int _measuredNodes;

		/// <summary>How many node texts were measured since the tree was created. Test-visible.</summary>
		internal int MeasuredNodeCountForTest => _measuredNodes;

		/// <summary>
		/// The width of the widest row: its guides, the expander when it has children, and its text.
		/// </summary>
		/// <remarks>
		/// The guides are the same width for every node at a depth, whichever glyphs they are (see
		/// <see cref="TreeGuideHelper.AppendPrefix"/>), so they are added up rather than built.
		/// </remarks>
		private int WidestNode(List<TreeNode> nodes, string expanderMarkup)
		{
			int terminal = MeasuredWidth.Terminal;
			int expander = GetCachedTextLength(expanderMarkup);
			int connector = GetCachedTextLength(BuildTreePrefix(1, [true], GetGuideChars()));
			int level = GetCachedTextLength(BuildTreePrefix(2, [true, true], GetGuideChars())) - connector;

			int widest = 0;
			foreach (var node in nodes)
			{
				int guides = node.Depth == 0 ? 0 : (node.Depth - 1) * level + connector;
				int width = guides + (node.ChildList.Count > 0 ? expander : 0) + node.TextWidth.Of(node.Text, terminal, ref _measuredNodes);
				widest = Math.Max(widest, width);
			}
			return widest;
		}

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			List<TreeNode> snapshot;
			lock (_treeLock)
			{
				UpdateFlattenedNodes();
				snapshot = _flattenedNodes.ToList();
			}

			int contentWidth = constraints.MaxWidth - Margin.Left - Margin.Right;

			// Calculate max item width
			int maxItemWidth = WidestNode(snapshot, _expandedIndicatorMarkup);

			// Calculate height based on visible items
			int effectiveMaxVisibleItems;
			if (MaxVisibleItems.HasValue)
			{
				effectiveMaxVisibleItems = MaxVisibleItems.Value;
			}
			else if (_height.HasValue)
			{
				effectiveMaxVisibleItems = Math.Max(0, _height.Value - Margin.Top - Margin.Bottom);
			}
			else
			{
				effectiveMaxVisibleItems = Math.Clamp(constraints.MaxHeight - Margin.Top - Margin.Bottom, 0, snapshot.Count);
			}

			_calculatedMaxVisibleItems = effectiveMaxVisibleItems;

			bool showScrollbar = ShouldShowScrollbar(snapshot.Count, effectiveMaxVisibleItems);
			int contentHeight = Math.Min(snapshot.Count, effectiveMaxVisibleItems);
			int height = contentHeight + Margin.Top + Margin.Bottom;

			if (_height.HasValue)
			{
				height = _height.Value;
			}

			// A content-sized tree must grow by the scrollbar column; an explicit Width and Stretch keep theirs.
			int scrollbarWidth = showScrollbar ? 1 : 0;
			int contentBasedWidth = (Width ?? (maxItemWidth + scrollbarWidth)) + Margin.Left + Margin.Right;

			// For Stretch alignment, request full available width
			// For other alignments, request only what content needs
			int width = HorizontalAlignment == HorizontalAlignment.Stretch
				? constraints.MaxWidth
				: contentBasedWidth;

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);
		}

		private int _lastPaintedVisibleItems;

		private Color? _disabledForegroundColor;
		private Color? _disabledBackgroundColor;

		/// <summary>
		/// Gets or sets the color of everything written in the tree while the control is disabled. Null, the default,
		/// takes the color of the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledForegroundColor
		{
			get => _disabledForegroundColor;
			set => SetAppearance(ref _disabledForegroundColor, value);
		}

		/// <summary>
		/// Gets or sets the background of the tree while the control is disabled. Null, the default, takes the color of
		/// the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledBackgroundColor
		{
			get => _disabledBackgroundColor;
			set => SetAppearance(ref _disabledBackgroundColor, value);
		}

		/// <inheritdoc/>
		internal override LayoutRect? DisabledArea(LayoutRect bounds) => Inside(bounds);

		/// <inheritdoc/>
		internal override (Color? Foreground, Color? Background) DisabledColors
		{
			get
			{
				var theme = Container?.GetConsoleWindowSystem?.Theme;
				return ColorResolver.ResolveChosen((_disabledForegroundColor, _disabledBackgroundColor), ColorRole,
					(theme?.TreeDisabledForegroundColor, theme?.TreeDisabledBackgroundColor));
			}
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			bool keepSelection = bounds.Height < ActualHeight &&
				ScrollingHelper.WasVisible(CurrentSelectedIndex, CurrentScrollOffset, _lastPaintedVisibleItems);
			SetActualBounds(bounds);

			var bgColor = ColorResolver.ResolveTreeBackground(_backgroundColorValue, Container);
			var fgColor = ForegroundColor;
			var effectiveBg = Color.Transparent;
			int contentWidth = bounds.Width - Margin.Left - Margin.Right;
			int contentHeight = bounds.Height - Margin.Top - Margin.Bottom;

			if (contentWidth <= 0 || contentHeight <= 0) return;

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;

			// Fill top margin
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);

			// Thread-safe snapshot of flattened nodes
			List<TreeNode> snapshot;
			lock (_treeLock)
			{
				UpdateFlattenedNodes();
				snapshot = _flattenedNodes.ToList();
			}

			// Determine visible items
			// For VerticalAlignment.Fill controls, use the actual content height from bounds, not the cached measurement
			int effectiveMaxVisibleItems;
			if (VerticalAlignment == VerticalAlignment.Fill)
			{
				// VerticalAlignment.Fill: use all available space
				effectiveMaxVisibleItems = MaxVisibleItems ?? contentHeight;
			}
			else
			{
				// Normal: use cached measurement or content height
				effectiveMaxVisibleItems = _calculatedMaxVisibleItems ?? MaxVisibleItems ?? contentHeight;
			}
			bool showScrollbar = ShouldShowScrollbar(snapshot.Count, effectiveMaxVisibleItems);
			int visibleItemsHeight = contentHeight;
			effectiveMaxVisibleItems = Math.Min(effectiveMaxVisibleItems, visibleItemsHeight);
			int scrollbarWidth = showScrollbar ? 1 : 0;
			int renderContentWidth = contentWidth - scrollbarWidth;
			_calculatedMaxVisibleItems = effectiveMaxVisibleItems;

			_lastPaintedVisibleItems = effectiveMaxVisibleItems;
			if (keepSelection) EnsureSelectedItemVisible();

			// Get and validate scroll offset
			int scrollOffset = CurrentScrollOffset;
			int maxScrollOffset = Math.Max(0, snapshot.Count - effectiveMaxVisibleItems);
			if (scrollOffset < 0 || scrollOffset > maxScrollOffset)
			{
				scrollOffset = Math.Max(0, Math.Min(scrollOffset, maxScrollOffset));
				_scrollOffset = scrollOffset;
			}

			// Get guide characters
			var guideChars = GetGuideChars();
			int selectedIndex = CurrentSelectedIndex;

			_rowTexts.Clear();

			// Render visible nodes
			int endIndex = Math.Min(scrollOffset + effectiveMaxVisibleItems, snapshot.Count);
			int paintRow = 0;
			for (int i = scrollOffset; i < endIndex && paintRow < visibleItemsHeight; i++, paintRow++)
			{
				var node = snapshot[i];
				int paintY = startY + paintRow;

				if (paintY < clipRect.Y || paintY >= clipRect.Bottom || paintY >= bounds.Bottom)
					continue;

				// Calculate node depth and build prefix
				int depth = node.Depth;
				bool[] ancestorIsLast = GetAncestorIsLastArray(node);
				string prefix = BuildTreePrefix(depth, ancestorIsLast, guideChars);

				// Get node text and colors
				string displayText = node.Text ?? string.Empty;
				Color textColor;
				Color nodeBgColor;

				var selectionBg = _highlightBackgroundColorValue
					?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, mode: ColorRoleMode)
					?? ColorResolver.ResolveTreeSelectionBackground(null, Container);

				// When a ColorRole is set, the role fill drives every state at graded intensities (so the tree
				// reads as its role even with nothing selected). ColorRoleBackground/ColorRoleForeground are null
				// for ColorRole.Default, leaving the legacy paths unchanged.
				Color? roleFill = ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, mode: ColorRoleMode);
				Color? roleText = ColorResolver.ColorRoleForeground(ColorRole, Container, Outline, mode: ColorRoleMode);
				Color roleSurface = Container?.GetConsoleWindowSystem?.Theme?.WindowBackgroundColor ?? Color.Black;

				if (i == selectedIndex && HasFocus && _isEnabled)
				{
					textColor = HighlightForegroundColor;
					nodeBgColor = selectionBg;
				}
				else if (i == selectedIndex)
				{
					// Unfocused selection = a dimmed role fill (or the legacy unfocused highlight).
					if (roleFill != null)
					{
						nodeBgColor = roleFill.Value.Mix(roleSurface, 0.35);
						textColor = PaletteColors.ReadableOn(nodeBgColor);
					}
					else
					{
						var theme = Container?.GetConsoleWindowSystem?.Theme;
						textColor = theme?.ListUnfocusedHighlightForegroundColor ?? Color.Grey;
						nodeBgColor = ColorResolver.Coalesce(theme?.TreeUnfocusedSelectionBackgroundColor)
							?? theme?.ListUnfocusedHighlightBackgroundColor ?? Color.Grey23;
					}
				}
				else if (_hover.IsLit(node, _scrollOffset))
				{
					// Under the mouse, with or without the keyboard: a click picks it either way.
					var theme = Container?.GetConsoleWindowSystem?.Theme;
					(textColor, nodeBgColor) = ColorResolver.ResolveHover(
						(_hoverForegroundColor, _hoverBackgroundColor), roleFill?.Mix(roleSurface, ControlDefaults.HoverRoleMix),
						(theme?.TreeHoverForegroundColor ?? theme?.ListHoverForegroundColor, theme?.TreeHoverBackgroundColor ?? theme?.ListHoverBackgroundColor),
						node.TextColor ?? roleText ?? fgColor, Color.Blend(bgColor, ColorResolver.SurfaceBehind(this)), keepText: node.TextColor != null);
				}
				else
				{
					// Normal node: surface background, but tint the text with the role (a node's own
					// explicit TextColor still wins) so the tree reads as its role with nothing selected.
					textColor = node.TextColor ?? roleText ?? fgColor;
					nodeBgColor = bgColor;
				}

				// Add expand/collapse indicator on the left side
				// Escape brackets so Spectre markup in displayText (e.g. colored badges) is processed correctly
				string expandIndicator = node.Children.Count > 0 ? (node.IsExpanded ? _expandedIndicatorMarkup : _collapsedIndicatorMarkup) : "";

				// Build full node text
				string nodeText = prefix + expandIndicator + displayText;
				int visibleLength = GetCachedTextLength(nodeText);

				// Truncate if necessary
				if (visibleLength > renderContentWidth)
				{
					nodeText = TextTruncationHelper.TruncateWithFixedParts(
						prefix + expandIndicator,
						displayText,
						string.Empty,
						renderContentWidth,
						_textMeasurementCache);
					visibleLength = GetCachedTextLength(nodeText);
				}

				// Fill left margin
				if (Margin.Left > 0)
				{
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, paintY, Margin.Left, 1), fgColor, effectiveBg);
				}

				// Calculate alignment offset
				int alignOffset = 0;
				if (visibleLength < renderContentWidth)
				{
					switch (HorizontalAlignment)
					{
						case HorizontalAlignment.Center:
							alignOffset = (renderContentWidth - visibleLength) / 2;
							break;
						case HorizontalAlignment.Right:
							alignOffset = renderContentWidth - visibleLength;
							break;
					}
				}

				// Fill left alignment padding
				if (alignOffset > 0)
				{
					buffer.FillRect(new LayoutRect(startX, paintY, alignOffset, 1), ' ', textColor, nodeBgColor);
				}

				_rowTexts.Add(node, startX - bounds.X + alignOffset, paintY - bounds.Y, visibleLength, startX - bounds.X + renderContentWidth);

				// Render the node text
				var cells = Parsing.MarkupParser.Parse(nodeText, textColor, nodeBgColor);
				buffer.WriteCellsClipped(startX + alignOffset, paintY, cells, clipRect);

				// Fill right padding
				int rightPadStart = startX + alignOffset + visibleLength;
				int rightPadWidth = bounds.Right - rightPadStart - Margin.Right;
				if (rightPadWidth > 0)
				{
					buffer.FillRect(new LayoutRect(rightPadStart, paintY, rightPadWidth, 1), ' ', textColor, nodeBgColor);
				}

				// Fill right margin
				if (Margin.Right > 0)
				{
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.Right - Margin.Right, paintY, Margin.Right, 1), fgColor, effectiveBg);
				}
			}

			// Fill remaining content rows if needed
			for (int row = paintRow; row < visibleItemsHeight; row++)
			{
				int paintY = startY + row;
				if (paintY >= clipRect.Y && paintY < clipRect.Bottom && paintY < bounds.Bottom)
				{
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, paintY, bounds.Width, 1), fgColor, effectiveBg);
				}
			}

			// Draw scrollbar if needed
			if (showScrollbar)
			{
				var palette = _barHover.Light(ScrollbarAxis.Vertical, ResolveScrollbarPalette());
				int scrollbarX = startX + contentWidth - 1;
				ScrollbarHelper.DrawVerticalScrollbar(buffer, scrollbarX, startY, contentHeight,
					snapshot.Count, effectiveMaxVisibleItems, scrollOffset, palette.Thumb, palette.Track, bgColor);
			}

			// Fill bottom margin
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, bounds.Bottom - Margin.Bottom, fgColor, effectiveBg);
		}

		#endregion
	}
}
