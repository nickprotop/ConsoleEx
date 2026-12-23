// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class NavigationView
	{
		#region Item Properties

		/// <summary>
		/// Gets the read-only list of navigation items.
		/// </summary>
		public IReadOnlyList<NavigationItem> Items
		{
			get
			{
				lock (_itemsLock)
				{
					return _cachedReadOnlyItems ??= _items.ToList().AsReadOnly();
				}
			}
		}

		/// <summary>
		/// Gets the currently selected navigation item, or null if none is selected.
		/// </summary>
		public NavigationItem? SelectedItem
		{
			get
			{
				lock (_itemsLock)
				{
					return _selectedIndex >= 0 && _selectedIndex < _items.Count
						? _items[_selectedIndex]
						: null;
				}
			}
		}

		/// <summary>
		/// Gets or sets the index of the currently selected navigation item.
		/// </summary>
		public int SelectedIndex
		{
			get => _selectedIndex;
			set
			{
				NavigationItemChangingEventArgs? changingArgs = null;
				NavigationItemChangedEventArgs? changedArgs = null;

				// Phase 1: Validate and prepare event args under lock.
				// Headers carry IsEnabled=false (they are not content targets) but are still a
				// valid selection stop so they can be expanded/collapsed from the keyboard.
				lock (_itemsLock)
				{
					if (_selectedIndex != value && value >= 0 && value < _items.Count
						&& (_items[value].IsEnabled || _items[value].ItemType == NavigationItemType.Header))
					{
						var oldItem = _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
						var newItem = _items[value];
						changingArgs = new NavigationItemChangingEventArgs(_selectedIndex, value, oldItem, newItem);
					}
				}

				if (changingArgs == null) return;

				// Phase 2: Fire changing event (cancelable)
				SelectedItemChanging?.Invoke(this, changingArgs);
				if (changingArgs.Cancel) return;

				// Phase 3: Commit change under lock
				lock (_itemsLock)
				{
					if (value >= 0 && value < _items.Count)
					{
						_selectedIndex = value;
						OnPropertyChanged();
						ApplySelection(value);
						changedArgs = new NavigationItemChangedEventArgs(
							changingArgs.OldIndex, changingArgs.NewIndex,
							changingArgs.OldItem, changingArgs.NewItem);
					}
				}

				// Phase 4: Fire changed event
				if (changedArgs != null)
				{
					Core.AsyncEvent.Raise(SelectedItemChanged, SelectedItemChangedAsync, this, changedArgs, Container?.GetConsoleWindowSystem?.LogService);
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		#endregion

		#region Item Management

		/// <summary>
		/// Adds a navigation item to the control.
		/// </summary>
		public void AddItem(NavigationItem item)
		{
			MarkupControl itemControl;
			int count;
			lock (_itemsLock)
			{
				_items.Add(item);
				item.Owner = this;
				_cachedReadOnlyItems = null;
				count = _items.Count;

				itemControl = new MarkupControl(new List<string>
				{
					FormatNavEntry(item, false)
				});
				itemControl.Wrap = false;

				// Wire click handler — use runtime IndexOf to avoid stale captured index
				itemControl.MouseClick += (_, _) =>
				{
					int currentIndex = _items.IndexOf(item);
					if (currentIndex < 0) return;

					if (item.ItemType == NavigationItemType.Header)
					{
						ToggleHeaderExpanded(item);
					}
					else if (item.IsEnabled)
					{
						SelectedIndex = currentIndex;
					}
				};

				_itemControls.Add(itemControl);
			}

			_navScrollPanel.AddControl(itemControl);

			// Auto-select the first selectable item added
			if (_selectedIndex < 0 && item.IsEnabled && item.ItemType == NavigationItemType.Item)
				SelectedIndex = count - 1;

			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Adds a navigation item with the specified properties.
		/// </summary>
		/// <returns>The created NavigationItem.</returns>
		public NavigationItem AddItem(string text, string? icon = null, string? subtitle = null)
		{
			var item = new NavigationItem(text, icon, subtitle);
			AddItem(item);
			return item;
		}

		/// <summary>
		/// Adds a header item that groups subsequent child items.
		/// </summary>
		/// <returns>The created header NavigationItem.</returns>
		public NavigationItem AddHeader(string text, Color? color = null)
		{
			var header = NavigationItem.CreateHeader(text, color);
			AddItem(header);
			return header;
		}

		/// <summary>
		/// Adds a child item under the specified header.
		/// The item is inserted after the header's last existing child.
		/// </summary>
		/// <returns>The created child NavigationItem.</returns>
		public NavigationItem AddItemToHeader(NavigationItem header, string text, string? icon = null, string? subtitle = null)
		{
			if (header.ItemType != NavigationItemType.Header)
				throw new ArgumentException("Parent must be a Header item.", nameof(header));

			var child = new NavigationItem(text, icon, subtitle)
			{
				ParentHeader = header
			};

			int insertIndex = FindInsertIndexForHeader(header);
			InsertItem(insertIndex, child);

			// If header is collapsed, hide the new child
			if (!header.IsExpanded)
			{
				int childControlIndex;
				lock (_itemsLock) { childControlIndex = _items.IndexOf(child); }
				if (childControlIndex >= 0 && childControlIndex < _itemControls.Count)
					_itemControls[childControlIndex].Visible = false;
			}

			return child;
		}

		/// <summary>
		/// Inserts a navigation item at the specified index.
		/// </summary>
		public void InsertItem(int index, NavigationItem item)
		{
			MarkupControl itemControl;
			lock (_itemsLock)
			{
				index = Math.Clamp(index, 0, _items.Count);
				_items.Insert(index, item);
				item.Owner = this;
				_cachedReadOnlyItems = null;

				itemControl = new MarkupControl(new List<string>
				{
					FormatNavEntry(item, false)
				});
				itemControl.Wrap = false;

				itemControl.MouseClick += (_, _) =>
				{
					int currentIndex = _items.IndexOf(item);
					if (currentIndex < 0) return;

					if (item.ItemType == NavigationItemType.Header)
					{
						ToggleHeaderExpanded(item);
					}
					else if (item.IsEnabled)
					{
						SelectedIndex = currentIndex;
					}
				};

				_itemControls.Insert(index, itemControl);

				// Adjust selected/previous indices
				if (_selectedIndex >= index) _selectedIndex++;
				if (_previousSelectedIndex >= index) _previousSelectedIndex++;
			}

			// Insert into nav scroll panel at the matching position
			_navScrollPanel.InsertControl(index, itemControl);

			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Removes the navigation item at the specified index.
		/// If the item is a header, its children are also removed.
		/// </summary>
		public void RemoveItem(int index)
		{
			lock (_itemsLock)
			{
				if (index < 0 || index >= _items.Count) return;

				_cachedReadOnlyItems = null;
				var item = _items[index];
				bool hadSelection = _selectedIndex >= 0;

				// If removing a header, cascade-remove children first
				if (item.ItemType == NavigationItemType.Header)
				{
					for (int i = _items.Count - 1; i > index; i--)
					{
						if (_items[i].ParentHeader == item)
						{
							var childItem = _items[i];
							var childControl = _itemControls[i];
							childItem.Owner = null;
							_items.RemoveAt(i);
							_itemControls.RemoveAt(i);
							ForgetContent(childItem);
							_navScrollPanel.RemoveControl(childControl);

							if (_selectedIndex == i) _selectedIndex = -1;
							else if (_selectedIndex > i) _selectedIndex--;
							if (_previousSelectedIndex == i) _previousSelectedIndex = -1;
							else if (_previousSelectedIndex > i) _previousSelectedIndex--;
						}
					}
				}

				// Remove the item itself
				var control = _itemControls[index];
				item.Owner = null;
				_items.RemoveAt(index);
				_itemControls.RemoveAt(index);
				ForgetContent(item);
				_navScrollPanel.RemoveControl(control);

				// Adjust selected index
				if (_selectedIndex == index)
				{
					_selectedIndex = -1;
					_previousSelectedIndex = -1;
					// Try to select next enabled item
					for (int i = Math.Min(index, _items.Count - 1); i >= 0; i--)
					{
						if (_items[i].IsEnabled && _items[i].ItemType == NavigationItemType.Item)
						{
							_selectedIndex = i;
							ApplySelection(i);
							break;
						}
					}
				}
				else if (_selectedIndex > index)
				{
					_selectedIndex--;
				}

				if (_previousSelectedIndex > index) _previousSelectedIndex--;
				else if (_previousSelectedIndex == index) _previousSelectedIndex = -1;

				if (hadSelection && _selectedIndex < 0) ClearContentPane();
			}

			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Removes the specified navigation item.
		/// </summary>
		public void RemoveItem(NavigationItem item)
		{
			int index;
			lock (_itemsLock) { index = _items.IndexOf(item); }
			if (index >= 0) RemoveItem(index);
		}

		/// <summary>
		/// Removes all navigation items.
		/// </summary>
		public void ClearItems()
		{
			lock (_itemsLock)
			{
				_cachedReadOnlyItems = null;
				foreach (var control in _itemControls)
					_navScrollPanel.RemoveControl(control);

				foreach (var it in _items) it.Owner = null;
				_items.Clear();
				_itemControls.Clear();
				_contentFactories.Clear();
				_directContent.Clear();
				_selectedIndex = -1;
				_previousSelectedIndex = -1;
			}

			ClearContentPane();

			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		#endregion

		#region Header Expand/Collapse

		/// <summary>
		/// Toggles the expanded state of a header item, showing or hiding its children.
		/// </summary>
		public void ToggleHeaderExpanded(NavigationItem header)
		{
			if (header.ItemType != NavigationItemType.Header) return;

			// Flipping IsExpanded fires the setter → OnItemExpandChanged → SyncHeaderChildVisibility.
			header.IsExpanded = !header.IsExpanded;
		}

		/// <summary>
		/// Re-syncs the visibility of a header's child rows to its current <see cref="NavigationItem.IsExpanded"/>
		/// state, moves the selection off any now-hidden item, and re-bakes the header's own row so its
		/// expand/collapse indicator updates. Called when a header's expanded state changes.
		/// </summary>
		private void SyncHeaderChildVisibility(NavigationItem header)
		{
			if (header.ItemType != NavigationItemType.Header) return;

			lock (_itemsLock)
			{
				// Update child visibility
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i].ParentHeader == header)
					{
						_itemControls[i].Visible = header.IsExpanded;
					}
				}

				// If current selection is now hidden, move to the header or next visible item
				if (!header.IsExpanded && _selectedIndex >= 0 && _selectedIndex < _items.Count
					&& _items[_selectedIndex].ParentHeader == header)
				{
					int headerIndex = _items.IndexOf(header);
					// Find next selectable visible item
					int newSelection = -1;
					for (int i = headerIndex + 1; i < _items.Count; i++)
					{
						if (_items[i].ParentHeader != header && _items[i].IsEnabled
							&& _items[i].ItemType == NavigationItemType.Item
							&& IsItemVisible(i))
						{
							newSelection = i;
							break;
						}
					}
					// Search backward if nothing found forward
					if (newSelection < 0)
					{
						for (int i = headerIndex - 1; i >= 0; i--)
						{
							if (_items[i].IsEnabled && _items[i].ItemType == NavigationItemType.Item
								&& IsItemVisible(i))
							{
								newSelection = i;
								break;
							}
						}
					}

					if (newSelection >= 0)
					{
						_selectedIndex = newSelection;
						ApplySelection(newSelection);
					}
				}

				// Refresh header markup to update expand/collapse indicator
				int hdrIdx = _items.IndexOf(header);
				if (hdrIdx >= 0 && hdrIdx < _itemControls.Count)
				{
					_itemControls[hdrIdx].SetContent(new List<string>
					{
						FormatNavEntry(header, false)
					});
				}
			}
		}

		/// <summary>
		/// Re-bakes a single item's nav-list row (and the content header if it is the selected item)
		/// after a display property (Text/Icon/IsEnabled/HeaderColor) changes, then invalidates.
		/// No-op if the item is not currently in this view.
		/// </summary>
		internal void OnItemDisplayChanged(NavigationItem item)
		{
			lock (_itemsLock)
			{
				int i = _items.IndexOf(item);
				if (i < 0 || i >= _itemControls.Count) return;
				bool selected = (i == _selectedIndex);
				_itemControls[i].SetContent(new List<string> { FormatEntryForCurrentMode(item, selected) });
				RefreshContentHeaderIfSelected(item);
			}
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Refreshes the content header after a selected item's <see cref="NavigationItem.Subtitle"/>
		/// changes (subtitle only renders in the content header, for the selected item), then invalidates.
		/// </summary>
		internal void OnItemSubtitleChanged(NavigationItem item)
		{
			lock (_itemsLock)
			{
				RefreshContentHeaderIfSelected(item);
			}
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Re-syncs a header's child-row visibility after its <see cref="NavigationItem.IsExpanded"/>
		/// changes, then invalidates.
		/// </summary>
		internal void OnItemExpandChanged(NavigationItem header)
		{
			SyncHeaderChildVisibility(header);
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Refreshes the content header for <paramref name="item"/> if it is the currently selected,
		/// non-header item and the content header is shown. The content header (title + subtitle) only
		/// renders for the selected page item.
		/// </summary>
		private void RefreshContentHeaderIfSelected(NavigationItem item)
		{
			if (_showContentHeader && _selectedIndex >= 0 && _items.IndexOf(item) == _selectedIndex
				&& item.ItemType != NavigationItemType.Header)
			{
				ApplyContentHeader(item);
			}
		}

		/// <summary>
		/// Returns whether the item at the given index is visible (not hidden by a collapsed header).
		/// </summary>
		private bool IsItemVisible(int index)
		{
			// Must be called under _itemsLock
			var item = _items[index];
			if (item.ParentHeader != null && !item.ParentHeader.IsExpanded)
				return false;
			return true;
		}

		#endregion

		#region Content Management

		/// <summary>
		/// Registers a content factory delegate for a navigation item.
		/// The delegate is called to populate the content panel when the item is selected.
		/// </summary>
		public void SetItemContent(NavigationItem item, Action<ScrollablePanelControl> populate)
		{
			lock (_itemsLock)
			{
				_contentFactories[item] = populate;
				_directContent.Remove(item);
			}

			// If this is the currently selected item, apply the content now
			if (SelectedItem == item)
			{
				MountContent(_contentPanel);
				_contentPanel.ClearContents();
				populate(_contentPanel);
				_contentPanel.ScrollToTop();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Registers a content factory delegate for the navigation item at the specified index.
		/// </summary>
		public void SetItemContent(int index, Action<ScrollablePanelControl> populate)
		{
			lock (_itemsLock)
			{
				if (index >= 0 && index < _items.Count)
					SetItemContent(_items[index], populate);
			}
		}

		/// <summary>
		/// Registers a control to host DIRECTLY as the page content for <paramref name="item"/>, bypassing
		/// the built-in scrollable content panel — so a fill page root (e.g. a GridControl with
		/// VerticalAlignment.Fill) occupies the whole content area instead of collapsing inside the panel.
		/// </summary>
		public void SetItemContent(NavigationItem item, IWindowControl content)
		{
			lock (_itemsLock)
			{
				_directContent[item] = content;
				_contentFactories.Remove(item);
			}
			if (SelectedItem == item)
				ApplyDirectOrPanelContent(item);
		}

		/// <summary>Registers a direct content control for the item at <paramref name="index"/>.</summary>
		public void SetItemContent(int index, IWindowControl content)
		{
			lock (_itemsLock)
			{
				if (index >= 0 && index < _items.Count)
					SetItemContent(_items[index], content);
			}
		}

		#endregion

		#region Selection Helpers

		/// <summary>
		/// Formats a nav-list entry using the current display mode (Compact uses the compact
		/// formatter; Expanded/Minimal use the full formatter).
		/// </summary>
		private string FormatEntryForCurrentMode(NavigationItem item, bool selected)
			=> _currentDisplayMode == NavigationViewDisplayMode.Compact
				? FormatNavEntryCompact(item, selected)
				: FormatNavEntry(item, selected);

		private void ApplySelection(int newIndex)
		{
			// Update only the previously selected and newly selected item markup
			if (_previousSelectedIndex >= 0 && _previousSelectedIndex < _items.Count
				&& _previousSelectedIndex < _itemControls.Count)
			{
				_itemControls[_previousSelectedIndex].SetContent(new List<string>
				{
					FormatEntryForCurrentMode(_items[_previousSelectedIndex], false)
				});
			}

			if (newIndex >= 0 && newIndex < _items.Count && newIndex < _itemControls.Count)
			{
				_itemControls[newIndex].SetContent(new List<string>
				{
					FormatEntryForCurrentMode(_items[newIndex], true)
				});
			}

			_previousSelectedIndex = newIndex;

			// Scroll nav pane to keep selected item visible
			if (newIndex >= 0 && newIndex < _itemControls.Count)
			{
				_navScrollPanel.ScrollChildIntoView(_itemControls[newIndex]);
			}

			// Update content header — only Minimal mode gets hamburger prefix.
			// Headers are navigable selection stops but are not content pages, so selecting one
			// does not overwrite the content header title (it keeps showing the last content item).
			if (_showContentHeader && newIndex >= 0 && newIndex < _items.Count
				&& _items[newIndex].ItemType != NavigationItemType.Header)
			{
				var item = _items[newIndex];
				ApplyContentHeader(item);
			}

			// Switch content — direct control (bypasses SPC) or SPC populate factory.
			if (newIndex >= 0 && newIndex < _items.Count)
				ApplyDirectOrPanelContent(_items[newIndex]);
		}

		// The content column holds [contentHeaderGrid, <body>]. <body> is the SPC by default; for a
		// direct-content page we swap <body> to the registered control, and swap back to the SPC for
		// SPC/empty pages — so each page type gets the right host without disturbing the header.
		private void ApplyDirectOrPanelContent(NavigationItem item)
		{
			// DETACH, never RemoveContent. This view does not own what it swaps out: every direct
			// content control stays in _directContent for the lifetime of the view and the same
			// instance is re-added when the user navigates back. RemoveContent disposes, and a page
			// rooted in a ScrollablePanelControl CLEARS its children on dispose, so swapping away
			// used to destroy the page: it came back with its header intact and its body blank.
			if (_directContent.TryGetValue(item, out var control))
			{
				MountContent(control);
			}
			else
			{
				MountContent(_contentPanel);
				if (_contentFactories.TryGetValue(item, out var factory))
				{
					_contentPanel.ClearContents();
					factory(_contentPanel);
					_contentPanel.ScrollToTop();
				}
			}
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>Puts a control under the content header, in place of the one there.</summary>
		private void MountContent(IWindowControl body)
		{
			if (ReferenceEquals(_contentColumnBody, body)) return;

			_contentColumn.DetachContent(_contentColumnBody);
			_contentColumn.AddContent(body);
			_contentColumnBody = body;
		}

		/// <summary>Drops the page of an item that is gone. The control itself is the caller's to dispose.</summary>
		private void ForgetContent(NavigationItem item)
		{
			_contentFactories.Remove(item);
			if (_directContent.Remove(item, out var page) && ReferenceEquals(_contentColumnBody, page))
				MountContent(_contentPanel);
		}

		/// <summary>Empties the content pane, for when no item is selected.</summary>
		private void ClearContentPane()
		{
			MountContent(_contentPanel);
			_contentPanel.ClearContents();
			_contentHeader.SetContent(new List<string>());
			_contentSubtitle.SetContent(new List<string>());
		}

		private void RefreshAllItemMarkup()
		{
			lock (_itemsLock)
			{
				for (int i = 0; i < _items.Count && i < _itemControls.Count; i++)
				{
					_itemControls[i].SetContent(new List<string>
					{
						FormatEntryForCurrentMode(_items[i], i == _selectedIndex)
					});
				}
			}
		}

		/// <summary>
		/// Finds the insert index for a new child of the given header.
		/// Returns the index after the header's last existing child.
		/// </summary>
		private int FindInsertIndexForHeader(NavigationItem header)
		{
			// Must be called under _itemsLock or externally synchronized
			lock (_itemsLock)
			{
				int headerIndex = _items.IndexOf(header);
				if (headerIndex < 0) return _items.Count;

				// Walk forward from header to find last child
				int insertAt = headerIndex + 1;
				while (insertAt < _items.Count && _items[insertAt].ParentHeader == header)
				{
					insertAt++;
				}
				return insertAt;
			}
		}

		#endregion
	}
}
