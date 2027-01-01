// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls;

public partial class MenuControl
{
	#region IDOMPaintable Implementation

	/// <inheritdoc/>
	public override LayoutSize MeasureDOM(LayoutConstraints constraints)
	{
		int width, height;

		List<MenuItem> snapshot;
		lock (_menuLock) { snapshot = _items.ToList(); }

		if (_orientation == MenuOrientation.Horizontal)
		{
			// Calculate total width of all menu items
			int totalWidth = 0;
			foreach (var item in snapshot)
			{
				if (!item.IsSeparator)
					totalWidth += MeasureText(item.Text) + Configuration.ControlDefaults.MenuItemHorizontalPadding;
			}

			width = Width ?? totalWidth;
			height = 1;
		}
		else // Vertical
		{
			// Calculate max width and total height
			int maxWidth = 0;
			foreach (var item in snapshot)
			{
				if (!item.IsSeparator)
					maxWidth = Math.Max(maxWidth, MeasureText(item.Text));
			}

			width = Width ?? (maxWidth + Configuration.ControlDefaults.MenuItemHorizontalPadding);
			height = snapshot.Count;
		}

		// Add margins
		width += Margin.Left + Margin.Right;
		height += Margin.Top + Margin.Bottom;

		return new LayoutSize(
			Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
			Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
		);
	}

	private Color? _disabledForegroundColor;
	private Color? _disabledBackgroundColor;

	/// <summary>
	/// Gets or sets the color of everything written in the menu while the control is disabled. Null, the default,
	/// takes the color of the theme, and fades what is drawn when the theme has none.
	/// </summary>
	public Color? DisabledForegroundColor
	{
		get => _disabledForegroundColor;
		set => SetAppearance(ref _disabledForegroundColor, value);
	}

	/// <summary>
	/// Gets or sets the background of the menu while the control is disabled. Null, the default, takes the color of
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
				(theme?.MenuDisabledForegroundColor, theme?.MenuDisabledBackgroundColor));
		}
	}

	/// <inheritdoc/>
	public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
	{
		SetActualBounds(bounds);

		_lastBounds = bounds;

		Color windowBg = Container?.BackgroundColor ?? defaultBg;
		Color windowFg = Container?.ForegroundColor ?? defaultFg;

		// 1. Paint top-level menu items
		if (_orientation == MenuOrientation.Horizontal)
		{
			PaintHorizontalMenuBar(buffer, bounds, clipRect, windowFg, windowBg);
		}
		else
		{
			PaintVerticalMenu(buffer, bounds, clipRect, windowFg, windowBg);
		}

		// Note: Dropdowns now render via portal system, not here
	}

	#endregion

	#region Rendering - Menu Bar

	private void PaintHorizontalMenuBar(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color fg, Color bg)
	{
		int x = bounds.X + Margin.Left;
		int y = bounds.Y + Margin.Top;

		List<MenuItem> snapshot;
		lock (_menuLock) { snapshot = _items.ToList(); }
		foreach (var item in snapshot)
		{
			if (item.IsSeparator)
				continue;

			int itemWidth = MeasureText(item.Text) + Configuration.ControlDefaults.MenuItemHorizontalPadding;
			var itemBounds = new Rectangle(x, y, itemWidth, 1);
			item.Bounds = itemBounds;

			var state = GetItemState(item);
			PaintMenuItem(buffer, item, x, y, itemWidth, state, true);

			x += itemWidth;
		}
	}

	private void PaintVerticalMenu(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color fg, Color bg)
	{
		int x = bounds.X + Margin.Left;
		int y = bounds.Y + Margin.Top;
		int width = bounds.Width - Margin.Left - Margin.Right;

		List<MenuItem> snapshot;
		lock (_menuLock) { snapshot = _items.ToList(); }
		foreach (var item in snapshot)
		{
			if (item.IsSeparator)
			{
				// Draw separator line
				if (y >= clipRect.Y && y < clipRect.Bottom)
				{
					buffer.FillRect(new LayoutRect(x, y, width, 1), '─', fg, bg);
				}
			}
			else
			{
				var itemBounds = new Rectangle(x, y, width, 1);
				item.Bounds = itemBounds;

				var state = GetItemState(item);
				PaintMenuItem(buffer, item, x, y, width, state, false);
			}

			y++;
		}
	}

	#endregion

	#region Rendering - Dropdown

	/// <summary>
	/// Internal method for portal content to paint dropdowns.
	/// Called by MenuPortalContent.PaintDOM() to render dropdown overlays.
	/// </summary>
	internal void PaintDropdownInternal(CharacterBuffer buffer, MenuDropdown dropdown, LayoutRect clipRect)
	{
		PaintDropdown(buffer, dropdown, clipRect);
	}

	private void PaintDropdown(CharacterBuffer buffer, MenuDropdown dropdown, LayoutRect clipRect)
	{
		var bounds = dropdown.Bounds;

		// Draw border (rounded box)
		DrawBox(buffer, bounds);

		// Draw items
		int y = bounds.Y + 1;
		var (start, end) = dropdown.GetVisibleRange();

		for (int i = start; i < end; i++)
		{
			var item = dropdown.VisibleItems[i];
			int x = bounds.X + 1;
			int width = bounds.Width - 2;

			if (item.IsSeparator)
			{
				// Draw separator line
				buffer.FillRect(new LayoutRect(x, y, width, 1), '─', Faded(ResolvedDropdownForeground, ResolvedDropdownBackground), ResolvedDropdownBackground);
			}
			else
			{
				var itemBounds = new Rectangle(x, y, width, 1);
				item.Bounds = itemBounds;

				var state = GetItemState(item);
				PaintMenuItem(buffer, item, x, y, width, state, false);
			}

			y++;
		}

		// Place scroll indicators on border rows using narrow arrows from ControlDefaults
		if (dropdown.CanScrollUp)
		{
			var upCells = Parsing.MarkupParser.Parse(Configuration.ControlDefaults.DropdownScrollUpArrow, ResolvedDropdownForeground, ResolvedDropdownBackground);
			buffer.WriteCells(bounds.X + bounds.Width / 2, bounds.Y, upCells);
		}

		if (dropdown.CanScrollDown)
		{
			var downCells = Parsing.MarkupParser.Parse(Configuration.ControlDefaults.DropdownScrollDownArrow, ResolvedDropdownForeground, ResolvedDropdownBackground);
			buffer.WriteCells(bounds.X + bounds.Width / 2, bounds.Bottom - 1, downCells);
		}
	}

	private void PaintMenuItem(CharacterBuffer buffer, MenuItem item, int x, int y, int width, MenuItemState state, bool isTopLevel)
	{
		// Determine colors based on state and whether this is a top-level item or dropdown item
		Color bg, fg;
		if (isTopLevel)
		{
			(bg, fg) = state switch
			{
				MenuItemState.Disabled => (ResolvedMenuBarBackground, DisabledColors.Foreground ?? Faded(ResolvedMenuBarForeground, ResolvedMenuBarBackground)),
				MenuItemState.Pressed => Pressed(ResolvedMenuBarHighlightBackground, ResolvedMenuBarHighlightForeground),
				MenuItemState.Highlighted => (ResolvedMenuBarHighlightBackground, ResolvedMenuBarHighlightForeground),
				MenuItemState.Open => (ResolvedMenuBarHighlightBackground, ResolvedMenuBarHighlightForeground),
				_ => (ResolvedMenuBarBackground, ResolvedMenuBarForeground)
			};
		}
		else
		{
			(bg, fg) = state switch
			{
				MenuItemState.Disabled => (ResolvedDropdownBackground, DisabledColors.Foreground ?? Faded(ResolvedDropdownForeground, ResolvedDropdownBackground)),
				MenuItemState.Pressed => Pressed(ResolvedDropdownHighlightBackground, ResolvedDropdownHighlightForeground),
				MenuItemState.Highlighted => (ResolvedDropdownHighlightBackground, ResolvedDropdownHighlightForeground),
				MenuItemState.Open => (ResolvedDropdownHighlightBackground, ResolvedDropdownHighlightForeground),
				_ => (ResolvedDropdownBackground, ResolvedDropdownForeground)
			};
		}

		// Apply custom foreground color if set (only for normal states)
		if (item.ForegroundColor.HasValue &&
			state != MenuItemState.Disabled &&
			state != MenuItemState.Pressed &&
			state != MenuItemState.Highlighted &&
			state != MenuItemState.Open)
		{
			fg = item.ForegroundColor.Value;
		}

		// Build item text
		string text = item.Text;

		// Render
		if (isTopLevel)
		{
			// Top-level items: simple text with padding (no truncation needed)
			string displayText = $" {text} ";
			var cells = Parsing.MarkupParser.Parse(displayText, fg, bg);
			buffer.WriteCellsClipped(x, y, cells, new LayoutRect(x, y, cells.Count, 1));
		}
		else
		{
			// Dropdown items: full width with alignment
			string shortcut = item.Shortcut ?? "";
			int shortcutWidth = MeasureText(shortcut);
			int indicatorWidth = item.HasChildren ? Configuration.ControlDefaults.MenuSubmenuIndicatorWidth : 0;
			int textWidth = MeasureText(text);
			int availableForText = width - shortcutWidth - indicatorWidth - Configuration.ControlDefaults.MenuDropdownItemTextPadding;

			// Truncate text if needed (only when text exceeds available space)
			if (textWidth > availableForText && availableForText > 0)
			{
				text = TextTruncationHelper.Truncate(text, availableForText);
			}

			buffer.FillRect(new LayoutRect(x, y, width, 1), ' ', fg, bg);
			var textCells = Parsing.MarkupParser.Parse(text, fg, bg);
			buffer.WriteCellsClipped(x + 2, y, textCells, new LayoutRect(x, y, width, 1));

			if (!string.IsNullOrEmpty(shortcut))
			{
				int shortcutX = x + width - shortcutWidth - indicatorWidth - Configuration.ControlDefaults.MenuSubmenuIndicatorWidth;
				var shortcutCells = Parsing.MarkupParser.Parse(shortcut, Faded(fg, bg), bg);
				buffer.WriteCellsClipped(shortcutX, y, shortcutCells, new LayoutRect(x, y, width, 1));
			}

			if (item.HasChildren)
			{
				var indicatorCells = Parsing.MarkupParser.Parse(Configuration.ControlDefaults.MenuSubmenuIndicator, fg, bg);
				buffer.WriteCells(x + width - Configuration.ControlDefaults.MenuSubmenuIndicatorWidth, y, indicatorCells);
			}
		}
	}

	/// <summary>A color that recedes on its background and can still be read there.</summary>
	private Color Faded(Color foreground, Color background) =>
		PaletteColors.Dimmed(foreground, Color.Blend(background, ColorResolver.SurfaceBehind(this)));

	/// <summary>The highlight turned around, as a button does when it is pressed.</summary>
	private static (Color Background, Color Foreground) Pressed(Color background, Color foreground) =>
		(foreground, background.A == 0 ? PaletteColors.ContrastOn(foreground) : background);

	private void DrawBox(CharacterBuffer buffer, Rectangle bounds)
	{
		var fg = ResolvedDropdownForeground;
		var bg = ResolvedDropdownBackground;

		// Use BoxChars abstraction for rounded dropdown borders
		var chars = BoxChars.Rounded;

		// Corners
		buffer.SetNarrowCell(bounds.X, bounds.Y, chars.TopLeft, fg, bg);
		buffer.SetNarrowCell(bounds.Right - 1, bounds.Y, chars.TopRight, fg, bg);
		buffer.SetNarrowCell(bounds.X, bounds.Bottom - 1, chars.BottomLeft, fg, bg);
		buffer.SetNarrowCell(bounds.Right - 1, bounds.Bottom - 1, chars.BottomRight, fg, bg);

		// Horizontal lines
		for (int x = bounds.X + 1; x < bounds.Right - 1; x++)
		{
			buffer.SetNarrowCell(x, bounds.Y, chars.Horizontal, fg, bg);
			buffer.SetNarrowCell(x, bounds.Bottom - 1, chars.Horizontal, fg, bg);
		}

		// Vertical lines
		for (int y = bounds.Y + 1; y < bounds.Bottom - 1; y++)
		{
			buffer.SetNarrowCell(bounds.X, y, chars.Vertical, fg, bg);
			buffer.SetNarrowCell(bounds.Right - 1, y, chars.Vertical, fg, bg);
		}

		// Fill interior
		for (int y = bounds.Y + 1; y < bounds.Bottom - 1; y++)
		{
			buffer.FillRect(new LayoutRect(bounds.X + 1, y, bounds.Width - 2, 1), ' ', fg, bg);
		}
	}

	#endregion

	#region Rendering - Item State

	private enum MenuItemState
	{
		Normal,
		Highlighted,  // Hovered or keyboard focused
		Pressed,      // Mouse down
		Open,         // Has open dropdown/submenu
		Disabled
	}

	private MenuItemState GetItemState(MenuItem item)
	{
		if (!item.IsEnabled)
			return MenuItemState.Disabled;
		if (item == _pressedItem)
			return MenuItemState.Pressed;

		// Priority: hover takes precedence when mouse is active
		if (_hoveredItem != null)
		{
			if (item == _hoveredItem)
				return MenuItemState.Highlighted;
		}
		else if (item == _focusedItem && (_inUse || HasFocus))
		{
			return MenuItemState.Highlighted;
		}

		if (item.IsOpen)
			return MenuItemState.Open;
		return MenuItemState.Normal;
	}

	#endregion
}
