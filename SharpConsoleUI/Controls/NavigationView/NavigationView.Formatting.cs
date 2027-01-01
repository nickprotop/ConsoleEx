// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class NavigationView
	{
		#region Formatting

		/// <summary>
		/// Routes formatting to the appropriate method based on item type and current display mode.
		/// </summary>
		private string FormatNavEntry(NavigationItem item, bool selected)
		{
			return item.ItemType switch
			{
				NavigationItemType.Header => FormatNavHeader(item, selected),
				NavigationItemType.Separator => FormatNavSeparator(),
				_ => FormatNavItem(item, selected)
			};
		}

		/// <summary>
		/// Routes formatting based on item type for compact mode.
		/// Headers and separators are hidden in compact mode (via Visible=false),
		/// so this only needs to handle selectable items.
		/// </summary>
		private string FormatNavEntryCompact(NavigationItem item, bool selected)
		{
			if (item.ItemType != NavigationItemType.Item)
				return FormatNavEntry(item, selected);

			return FormatNavItemCompact(item, selected);
		}

		/// <summary>The columns an icon is centered in: the compact pane, less its scrollbar when it has one.</summary>
		private int CompactRowWidth
		{
			get
			{
				int besideScrollbar = _compactPaneWidth - ScrollablePanelControl.VerticalScrollbarColumns;
				return besideScrollbar > 0 && _navScrollPanel.ContentViewportWidth == besideScrollbar
					? besideScrollbar
					: _compactPaneWidth;
			}
		}

		private Color RowForeground(NavigationItem item) => IsEnabled && item.IsEnabled
			? ItemForeground
			: Color.Blend(ColorResolver.ResolveButtonDisabledForeground(null, Container), RowSurface()); // markup has no transparency

		private static string Rgb(Color c) => $"rgb({c.R},{c.G},{c.B})";

		private string FormatNavHeader(NavigationItem item, bool selected)
		{
			var indicator = item.IsExpanded
				? ControlDefaults.NavigationViewExpandedIndicator
				: ControlDefaults.NavigationViewCollapsedIndicator;
			var text = $"{indicator} {item.Text}";
			if (selected)
			{
				// As wide as a selected item: the item overhead is the two leading spaces and the indicator's two
				int fill = _navPaneWidth - ControlDefaults.NavigationViewHeaderOverhead;
				return $"[bold {Rgb(SelectedItemForeground)} on {Rgb(SelectedItemBackground)}]  {PadMarkup(text, fill)}[/]";
			}

			// Explicit HeaderColor wins; otherwise follow the theme foreground (not a hardcoded white,
			// which is invisible on light themes).
			var colors = RowColors(item, item.HeaderColor ?? ItemForeground);
			if (ReferenceEquals(item, _hoverItem)) text = PadMarkup(text, _navPaneWidth - ControlDefaults.NavigationViewHeaderOverhead);
			return $"[bold {colors}]  {text}[/]";
		}

		/// <summary>Fills a text that may hold markup up to a width in columns.</summary>
		private static string PadMarkup(string markup, int width) =>
			markup + new string(' ', Math.Max(0, width - Parsing.MarkupParser.StripLength(markup)));

		private string FormatNavSeparator()
		{
			int lineWidth = Math.Max(1, _navPaneWidth - ControlDefaults.NavigationViewSubItemExtraIndent);
			return $"[dim]{new string('─', lineWidth)}[/]";
		}

		/// <summary>
		/// Sets the content-header title (in the toolbar-sharing grid row) and the subtitle (a full-width row
		/// below the grid) for the selected item, in the theme foreground (not a hardcoded white, which is
		/// invisible on light themes). The subtitle is a separate control so a long subtitle wraps at the whole
		/// pane width rather than the reduced title-column width. Shared by the selection-changed and
		/// display-mode update paths so they stay consistent.
		/// </summary>
		private void ApplyContentHeader(NavigationItem item)
		{
			_contentHeader.SetContent(FormatContentTitle(item));
			_contentSubtitle.SetContent(FormatContentSubtitle(item));
		}

		/// <summary>Builds the title line for the content-header grid row (hamburger-prefixed in Minimal mode).</summary>
		private List<string> FormatContentTitle(NavigationItem item)
		{
			string title = _currentDisplayMode == NavigationViewDisplayMode.Minimal
				? $"{ControlDefaults.NavigationViewHamburgerChar} {item.Text}"
				: item.Text;
			return new List<string> { $"[bold {Rgb(ItemForeground)}]{title}[/]" };
		}

		/// <summary>Builds the full-width subtitle row (empty when the item has no subtitle, so it collapses).</summary>
		private List<string> FormatContentSubtitle(NavigationItem item)
		{
			return item.Subtitle != null
				? new List<string> { $"[dim]{item.Subtitle}[/]" }
				: new List<string>();
		}

		private string FormatNavItem(NavigationItem item, bool selected)
		{
			var icon = item.Icon != null ? $"{item.Icon} " : "";
			int extraIndent = item.ParentHeader != null ? ControlDefaults.NavigationViewSubItemExtraIndent : 0;
			int targetWidth = _navPaneWidth - ControlDefaults.NavigationViewItemOverhead - extraIndent;
			var paddedText = PadMarkup(icon + item.Text, Math.Max(1, targetWidth));
			var indentSpaces = new string(' ', extraIndent);

			if (selected)
			{
				var bg = SelectedItemBackground;
				// Readable selected-item fg from the theme (not hardcoded white, which is invisible
				// when a light theme produces a light selection background).
				return $"[bold {Rgb(SelectedItemForeground)} on {Rgb(bg)}]  {indentSpaces}{_selectionIndicator} {paddedText}[/]";
			}
			else
			{
				// Theme foreground (not the bare [dim] tag, which dims toward the surface and
				// vanishes on light themes).
				return $"[{RowColors(item, RowForeground(item))}]    {indentSpaces}{paddedText}[/]";
			}
		}

		/// <summary>
		/// Formats a navigation item for compact (icon-only) display mode.
		/// Shows the icon centered in the compact pane width, or the first
		/// character of the item's text if no icon is set.
		/// </summary>
		private string FormatNavItemCompact(NavigationItem item, bool selected)
		{
			string icon;
			if (item.Icon != null)
			{
				icon = item.Icon;
			}
			else
			{
				// Use first character of the item's plain text as the compact icon
				var plainText = Parsing.MarkupParser.Remove(item.Text);
				icon = plainText.Length > 0
					? System.Globalization.StringInfo.GetNextTextElement(plainText, 0).ToUpperInvariant()
					: "?";
			}
			int iconWidth = UnicodeWidth.GetStringWidth(icon);
			int totalWidth = CompactRowWidth;
			int leftPad = Math.Max(0, (totalWidth - iconWidth) / 2);
			int rightPad = Math.Max(0, totalWidth - iconWidth - leftPad);
			var padded = new string(' ', leftPad) + icon + new string(' ', rightPad);

			if (selected)
			{
				var bg = SelectedItemBackground;
				return $"[bold {Rgb(SelectedItemForeground)} on {Rgb(bg)}]{padded}[/]";
			}
			else
			{
				return $"[{RowColors(item, RowForeground(item))}]{padded}[/]";
			}
		}

		/// <summary>
		/// Refreshes all item markup formatting based on the current display mode.
		/// In Compact mode, headers and separators are hidden and items show icon-only.
		/// In Expanded mode, all items show full formatting.
		/// </summary>
		internal void RefreshAllItemMarkupForMode()
		{
			lock (_itemsLock)
			{
				for (int i = 0; i < _items.Count && i < _itemControls.Count; i++)
				{
					_itemControls[i].Visible = ShowsRow(_items[i]);
					RefreshRow(_items[i]);
				}
			}
		}

		#endregion
	}
}
