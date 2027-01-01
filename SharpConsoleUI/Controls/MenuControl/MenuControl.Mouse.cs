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
using SharpConsoleUI.Layout;
namespace SharpConsoleUI.Controls;

public partial class MenuControl
{
	private PointerShape? _itemPointerShape;

	/// <summary>Gets or sets the pointer over enabled menu items, including submenu items.</summary>
	public PointerShape? ItemPointerShape
	{
		get => _itemPointerShape;
		set => SetPointerProperty(ref _itemPointerShape, value);
	}

	/// <inheritdoc/>
	public override PointerShape? GetPointerShape(System.Drawing.Point position) =>
		ItemPointerShape == null ? PointerShape : ItemPointer(HitTest(position.X, position.Y));

	private PointerShape? ItemPointer(MenuItem? item) =>
		item is { IsEnabled: true, IsSeparator: false } ? ItemPointerShape ?? PointerShape : PointerShape;

	/// <summary>Returns the pointer over a submenu item, excluding its surrounding border.</summary>
	/// <remarks>Use for popup coordinates. The menu bar has its own hit test.</remarks>
	/// <param name="dropdown">The visible submenu whose scroll offset determines the row.</param>
	/// <param name="position">The cell relative to the submenu including its one-cell border.</param>
	internal PointerShape? DropdownPointer(MenuDropdown dropdown, System.Drawing.Point position)
	{
		if (position.X <= 0 || position.X >= dropdown.Bounds.Width - 1) return PointerShape;
		return ItemPointer(DropdownItemAt(dropdown, position.Y));
	}

	private static MenuItem? DropdownItemAt(MenuDropdown dropdown, int y)
	{
		var (start, end) = dropdown.GetVisibleRange();
		int index = dropdown.ScrollOffset + y - 1;
		return index >= start && index < end ? dropdown.VisibleItems[index] : null;
	}

	#region IMouseAwareControl Implementation

	/// <inheritdoc/>
	public bool WantsMouseEvents => _enabled;
	/// <inheritdoc/>
	public bool CanFocusWithMouse => _enabled;

	/// <inheritdoc/>
	public event EventHandler<MouseEventArgs>? MouseClick;
	/// <inheritdoc/>
	public event EventHandler<MouseEventArgs>? MouseEnter;
	/// <inheritdoc/>
	public event EventHandler<MouseEventArgs>? MouseLeave;
#pragma warning disable CS0067  // Event never raised (interface requirement)
	/// <inheritdoc/>
	public event EventHandler<MouseEventArgs>? MouseDoubleClick;

	/// <summary>
	/// Occurs when the control is right-clicked with the mouse.
	/// </summary>
	public event EventHandler<MouseEventArgs>? MouseRightClick;
	/// <inheritdoc/>
	public event EventHandler<MouseEventArgs>? MouseMove;
#pragma warning restore CS0067

	/// <inheritdoc/>
	public bool ProcessMouseEvent(MouseEventArgs args)
	{
		if (!_enabled)
			return false;
		Helpers.MouseCrossing.Raise(this, args, null, null, MouseMove);

		// Handle right-click
		if (args.HasFlag(MouseFlags.Button3Clicked))
		{
			CloseAllMenus();
			MouseRightClick?.Invoke(this, args);
			return true;
		}

		// Handle mouse leave event - clear hover if unfocused
		if (args.HasFlag(MouseFlags.MouseLeave))
		{
			HoverItem(null, null);
			MouseLeave?.Invoke(this, args);
			return true;
		}

		// Handle mouse enter event
		if (args.HasFlag(MouseFlags.MouseEnter))
		{
			MouseEnter?.Invoke(this, args);
			return true;
		}

		if (args.HasAnyFlag(MouseFlags.ReportMousePosition))
		{
			// A press on the bar that is dragged on comes here too, also when it is over a dropdown.
			var under = HitTest(args.Position.X, args.Position.Y);
			HoverItem(under, DropdownOf(under));
			return true;
		}

		// Mouse down - track pressed state for visual feedback
		if (args.HasAnyFlag(MouseFlags.Button1Pressed))
		{
			var hitItem = HitTest(args.Position.X, args.Position.Y);

			if (hitItem == null)
			{
				// Clicked outside menu - close all
				CloseAllMenus();
				return false;
			}

			// The driver repeats the press of a held button. Only the first one starts a click.
			bool isNewClick = _pressedItem == null;
			_pressedItem = hitItem;

			// Set focus on mouse down
			if (!HasFocus)
			{
				this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
			}

			// The press opens, and the release of the same click then leaves it open.
			if (isNewClick) _openedByPress = null;
			if (isNewClick && IsTopLevelItem(hitItem) && hitItem is { HasChildren: true, IsEnabled: true, IsOpen: false })
			{
				SwitchTo(hitItem);
				_openedByPress = hitItem;
			}

			Invalidate(Invalidation.Relayout);
			return true;
		}

		// Mouse up - execute action (only handle Released, not Clicked to avoid duplicate processing)
		if (args.HasFlag(MouseFlags.Button1Released))
		{
			var hitItem = HitTest(args.Position.X, args.Position.Y);
			var pressedItem = _pressedItem; // Save before clearing
			var openedItem = _openedByPress;
			_openedByPress = null;

			// Only process if we have a pressedItem - prevents duplicate processing
			if (pressedItem == null)
			{
				return true;
			}

			_pressedItem = null;

			if (hitItem == null)
			{
				CloseAllMenus();
				return false;
			}

			if (!hitItem.IsEnabled || hitItem.IsSeparator)
				return true;

			// Always update focus to clicked item and clear hover
			// (click "commits" the hover to a focused state)
			_focusedItem = hitItem;
			_hoveredItem = null;

			// Top-level item clicked
			if (IsTopLevelItem(hitItem))
			{
				if (hitItem == openedItem)
				{
					// The press that began this click has just opened it
				}
				else if (hitItem.IsOpen && hitItem == pressedItem)
				{
					CloseAllMenus();
				}
				else if (!hitItem.HasChildren)
				{
					ExecuteMenuItem(hitItem);
				}
			}
			// Submenu item with children
			else if (hitItem.HasChildren)
			{
				OpenSubmenu(hitItem, enter: false);
			}
			// Leaf item - execute action
			else
			{
				ExecuteMenuItem(hitItem);
			}

			MouseClick?.Invoke(this, args);
			Invalidate(Invalidation.Relayout);
			return true;
		}

		// A bare Button1Clicked, with no press before it. A terminal sends Clicked together
		// with the release, so the handler above has already consumed it and cleared
		// _pressedItem; reaching here means the click arrived alone - which is all a
		// synthesising client sends, and what every other control in the library acts on.
		if (args.HasFlag(MouseFlags.Button1Clicked))
		{
			var clicked = HitTest(args.Position.X, args.Position.Y);
			if (clicked == null || !clicked.IsEnabled || clicked.IsSeparator)
				return true;

			if (!HasFocus)
				this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);

			_focusedItem = clicked;
			_hoveredItem = null;

			if (IsTopLevelItem(clicked) && clicked.HasChildren)
			{
				if (clicked.IsOpen) CloseAllMenus();
				else SwitchTo(clicked);
			}
			else if (clicked.HasChildren)
			{
				OpenSubmenu(clicked, enter: false);
			}
			else
			{
				ExecuteMenuItem(clicked);
			}

			MouseClick?.Invoke(this, args);
			Invalidate(Invalidation.Relayout);
			return true;
		}

		return false;
	}

	#endregion

	#region Dropdown Mouse Handling

	/// <summary>
	/// Processes mouse events for a dropdown portal.
	/// Called by MenuPortalContent when the portal receives mouse events.
	/// </summary>
	internal bool ProcessDropdownMouseEvent(MenuDropdown dropdown, MouseEventArgs args)
	{
		if (!_enabled)
			return false;

		// Handle mouse wheel scrolling
		if (args.HasFlag(MouseFlags.WheeledUp))
		{
			dropdown.ScrollUp();
			Invalidate(Invalidation.Relayout);
			return true;
		}

		if (args.HasFlag(MouseFlags.WheeledDown))
		{
			dropdown.ScrollDown();
			Invalidate(Invalidation.Relayout);
			return true;
		}

		var hitItem = DropdownItemAt(dropdown, args.Position.Y);

		// Handle mouse leave
		if (args.HasFlag(MouseFlags.MouseLeave))
		{
			HoverItem(null, null);
			MouseLeave?.Invoke(this, args);
			return true;
		}

		// Handle mouse enter
		if (args.HasFlag(MouseFlags.MouseEnter))
		{
			MouseEnter?.Invoke(this, args);
			return true;
		}

		if (args.HasAnyFlag(MouseFlags.ReportMousePosition))
		{
			HoverItem(hitItem, dropdown);
			return true;
		}

		// Handle mouse down
		if (args.HasAnyFlag(MouseFlags.Button1Pressed))
		{
			if (hitItem == null || !hitItem.IsEnabled || hitItem.IsSeparator)
			{
				return true;
			}

			_pressedItem = hitItem;
			Invalidate(Invalidation.Repaint);
			return true;
		}

		// Handle mouse up - execute action
		if (args.HasFlag(MouseFlags.Button1Released))
		{
			var pressedItem = _pressedItem;
			_pressedItem = null;

			if (pressedItem == null || hitItem == null || hitItem != pressedItem)
			{
				Invalidate(Invalidation.Relayout);
				return true;
			}

			if (!hitItem.IsEnabled || hitItem.IsSeparator)
				return true;

			// Update focus and clear hover
			_focusedItem = hitItem;
			_hoveredItem = null;

			// Item with children - open submenu
			if (hitItem.HasChildren)
			{
				OpenSubmenu(hitItem, enter: false);
			}
			// Leaf item - execute action
			else
			{
				ExecuteMenuItem(hitItem);
			}

			MouseClick?.Invoke(this, args);
			Invalidate(Invalidation.Relayout);
			return true;
		}

		return false;
	}

	#endregion

	#region Hit Testing

	private MenuItem? HitTest(int controlRelativeX, int controlRelativeY)
	{
		// Convert control-relative coordinates to bounds-relative coordinates
		int boundsX = controlRelativeX + _lastBounds.X;
		int boundsY = controlRelativeY + _lastBounds.Y;

		// Check top-level items
		List<MenuItem> snapshot;
		lock (_menuLock) { snapshot = _items.ToList(); }
		foreach (var item in snapshot)
		{
			if (item.Bounds.Contains(boundsX, boundsY))
			{
				return item;
			}
		}

		// Check open dropdowns in reverse order (topmost first)
		for (int i = _openDropdowns.Count - 1; i >= 0; i--)
		{
			var dropdown = _openDropdowns[i];

			// Check if click is in dropdown bounds
			if (dropdown.Contains(boundsX, boundsY))
			{
				// Check only items in visible range (scrolled dropdowns have stale bounds for off-screen items)
				var (start, end) = dropdown.GetVisibleRange();
				for (int j = start; j < end; j++)
				{
					var item = dropdown.VisibleItems[j];
					if (item.Bounds.Contains(boundsX, boundsY))
						return item;
				}

				// Click inside dropdown but not on item (border/padding)
				return null;
			}
		}

		return null;
	}

	private bool IsTopLevelItem(MenuItem item)
	{
		lock (_menuLock) { return _items.Contains(item); }
	}

	#endregion
}
