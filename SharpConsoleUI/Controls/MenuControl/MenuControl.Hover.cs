// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Animation;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls;

/// <summary>What the mouse opens and closes by resting on an item.</summary>
public partial class MenuControl
{
	private bool _inUse;                // From the first dropdown until all is closed: hovering the bar opens
	private IAnimation? _pendingTimer;  // What happens when the mouse stays where it is

	/// <summary>The mouse is over an item, or over none: a frame, a separator, the empty bar.</summary>
	/// <param name="item">The item under the mouse, or null.</param>
	/// <param name="dropdown">The dropdown under the mouse, or null for the bar.</param>
	private void HoverItem(MenuItem? item, MenuDropdown? dropdown)
	{
		if (item is { IsSeparator: true }) item = null;
		if (ReferenceEquals(item, _hoveredItem)) return;
		_hoveredItem = item;

		// Whatever was about to happen was meant for the item before. Reaching a submenu keeps it open.
		CancelPending();

		if (item != null)
		{
			// In an open menu there is one current item, for the mouse and the keys. With a second one, the
			// item clicked at first lit up again on every frame and separator.
			if (_inUse && item.IsEnabled) _focusedItem = item;

			if (dropdown != null) HoverDropdownItem(item, dropdown);
			else if (_inUse && item.IsEnabled && !item.IsOpen) HoverBarItem(item);

			ItemHovered?.Invoke(this, item);
		}
		Invalidate(Invalidation.Repaint);
	}

	private void HoverBarItem(MenuItem item)
	{
		// With a submenu open the mouse may only be crossing the bar on its way there.
		if (_openDropdowns.Count > 1) After(ControlDefaults.MenuAimDelayMs, () => SwitchTo(item));
		else SwitchTo(item);
	}

	private void HoverDropdownItem(MenuItem item, MenuDropdown dropdown)
	{
		if (item.IsOpen) return;
		bool opens = item is { HasChildren: true, IsEnabled: true };
		bool submenuIsOpen = !ReferenceEquals(_openDropdowns.LastOrDefault(), dropdown);

		if (submenuIsOpen)
			After(ControlDefaults.MenuAimDelayMs, () => { if (opens) OpenSubmenu(item, enter: false); else CloseSubmenusOf(dropdown); });
		else if (opens)
			OpenSubmenu(item, enter: false);
	}

	/// <summary>Makes another item of the bar the current one, and shows its dropdown when it has one.</summary>
	private void SwitchTo(MenuItem item)
	{
		CloseDropdowns();
		_focusedItem = item;
		if (item.HasChildren) OpenDropdownInternal(item);
		Invalidate(Invalidation.Relayout);
	}

	/// <summary>Does something once the mouse has stayed, without waiting for it to move again.</summary>
	private void After(int milliseconds, Action action)
	{
		var animations = Container?.GetConsoleWindowSystem?.Animations;
		if (animations is not { IsEnabled: true })
		{
			action();
			return;
		}
		_pendingTimer = animations.Animate(0f, 1f, TimeSpan.FromMilliseconds(milliseconds), onComplete: () =>
		{
			_pendingTimer = null;
			action();
		});
	}

	private void CancelPending()
	{
		_pendingTimer?.Cancel();
		_pendingTimer = null;
	}

	/// <summary>The open dropdown an item is shown in, or null for an item of the bar.</summary>
	private MenuDropdown? DropdownOf(MenuItem? item) =>
		item == null ? null : _openDropdowns.LastOrDefault(dropdown => dropdown.VisibleItems.Contains(item));

	/// <summary>The dropdown the keys move in: the one with the current item, or the last when none has it.</summary>
	private MenuDropdown CurrentDropdown => DropdownOf(_focusedItem) ?? _openDropdowns[^1];
}
