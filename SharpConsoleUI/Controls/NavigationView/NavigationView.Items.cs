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
					RefreshPopup();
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
			int count;
			lock (_itemsLock) { count = _items.Count; }
			InsertItem(count, item);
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

			return child;
		}

		/// <summary>
		/// Inserts a navigation item at the specified index.
		/// </summary>
		public void InsertItem(int index, NavigationItem item)
		{
			MarkupControl itemControl;
			bool select;
			lock (_itemsLock)
			{
				index = Math.Clamp(index, 0, _items.Count);
				_items.Insert(index, item);
				item.Owner = this;
				_cachedReadOnlyItems = null;

				itemControl = new MarkupControl(new List<string> { FormatEntryForCurrentMode(item, false) })
				{
					Wrap = false,
					Visible = ShowsRow(item)
				};

				// By item, not by index: entries may come and go before the click
				itemControl.MouseClick += (_, _) =>
				{
					if (!IsEnabled) return;
					if (item.ItemType == NavigationItemType.Header)
						ToggleHeaderExpanded(item);
					else if (item.IsEnabled)
						SelectItem(item);
				};

				itemControl.MouseDoubleClick += (_, _) =>
				{
					// Its first click selected it, unless the application did not let it
					if (IsEnabled && IsSelectable(item) && ReferenceEquals(SelectedItem, item)) FireItemInvoked();
				};

				TrackHover(itemControl, item);
				_itemControls.Insert(index, itemControl);
				if (_selectedIndex >= index) _selectedIndex++;
				select = _selectedIndex < 0 && IsSelectable(item) && IsItemVisible(item);
			}

			_navScrollPanel.InsertControl(index, itemControl);

			// The first entry that can be selected is, also when it comes under a header
			if (select) SelectItem(item);

			RefreshPopup();
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		private void SelectItem(NavigationItem item)
		{
			int index;
			lock (_itemsLock) { index = _items.IndexOf(item); }
			if (index >= 0) SelectedIndex = index;
		}

		/// <summary>
		/// Removes the navigation item at the specified index.
		/// If the item is a header, its children are also removed.
		/// </summary>
		public void RemoveItem(int index)
		{
			NavigationItemChangedEventArgs? changedArgs = null;
			lock (_itemsLock)
			{
				if (index < 0 || index >= _items.Count) return;

				_cachedReadOnlyItems = null;
				var item = _items[index];
				int oldIndex = _selectedIndex;
				var selected = oldIndex >= 0 && oldIndex < _items.Count ? _items[oldIndex] : null;

				// A header takes its children with it
				for (int i = _items.Count - 1; i >= 0; i--)
				{
					var candidate = _items[i];
					if (!ReferenceEquals(candidate, item) && !ReferenceEquals(candidate.ParentHeader, item)) continue;

					var control = _itemControls[i];
					candidate.Owner = null;
					_items.RemoveAt(i);
					_itemControls.RemoveAt(i);
					ForgetContent(candidate);
					_navScrollPanel.RemoveControl(control);
					if (ReferenceEquals(_pageItem, candidate)) _pageItem = null;
					if (ReferenceEquals(_litItem, candidate)) _litItem = null;
				}

				_selectedIndex = selected == null ? -1 : _items.IndexOf(selected);
				if (selected != null && _selectedIndex < 0)
				{
					_selectedIndex = NearestSelectable(index);
					if (_selectedIndex >= 0) ApplySelection(_selectedIndex);
					changedArgs = new NavigationItemChangedEventArgs(oldIndex, _selectedIndex, selected,
						_selectedIndex >= 0 ? _items[_selectedIndex] : null);
				}

				// Its page goes with the entry, also when the selection was on a header meanwhile
				if (selected != null && _pageItem == null) ClearContentPane();
			}

			if (changedArgs != null)
			{
				OnPropertyChanged(nameof(SelectedIndex));
				Core.AsyncEvent.Raise(SelectedItemChanged, SelectedItemChangedAsync, this, changedArgs, Container?.GetConsoleWindowSystem?.LogService);
			}

			RefreshPopup();
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>What to select when the entry at an index is gone: the one that took its place, else one before it, else one after it.</summary>
		private int NearestSelectable(int index)
		{
			// Must be called under _itemsLock
			foreach (bool visibleOnly in new[] { true, false })
			{
				bool Fits(int i) => IsSelectable(_items[i]) && (!visibleOnly || IsItemVisible(_items[i]));
				for (int i = Math.Min(index, _items.Count - 1); i >= 0; i--)
					if (Fits(i)) return i;
				for (int i = index + 1; i < _items.Count; i++)
					if (Fits(i)) return i;
			}
			return -1;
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
				_litItem = null;
				_pageItem = null;
			}

			ClearContentPane();
			RefreshPopup();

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
				for (int i = 0; i < _items.Count; i++)
				{
					if (_items[i].ParentHeader == header)
						_itemControls[i].Visible = ShowsRow(_items[i]);
				}

				// The page stays when its entry is hidden. The header is lit in its place.
				UpdateLitRow();
				RefreshRow(header);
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
				if (!RefreshRow(item)) return;
				RefreshContentHeaderIfSelected(item);
			}
			RefreshPopup();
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
			RefreshPopup();
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Refreshes the content header for <paramref name="item"/> if its page is the one showing.
		/// </summary>
		private void RefreshContentHeaderIfSelected(NavigationItem item)
		{
			if (_showContentHeader && ReferenceEquals(item, _pageItem))
				ApplyContentHeader(item);
		}

		/// <summary>
		/// Returns whether an item is visible (not hidden by a collapsed header).
		/// </summary>
		private static bool IsItemVisible(NavigationItem item) => item.ParentHeader is not { IsExpanded: false };

		/// <summary>Whether an entry has a row in the pane. In compact mode the headers and separators have none.</summary>
		private bool ShowsRow(NavigationItem item) => IsItemVisible(item)
			&& (item.ItemType == NavigationItemType.Item || _currentDisplayMode != NavigationViewDisplayMode.Compact);

		private static bool IsSelectable(NavigationItem item) => item.IsEnabled && item.ItemType == NavigationItemType.Item;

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

			// If its page is showing, apply the content now
			if (ReferenceEquals(_pageItem, item) || SelectedItem == item)
				ApplyDirectOrPanelContent(item);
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
			if (ReferenceEquals(_pageItem, item) || SelectedItem == item)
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
			UpdateLitRow();
			if (_litItem != null) _navScrollPanel.ScrollChildIntoView(_itemControls[_items.IndexOf(_litItem)]);

			// A header is a stop for the keys, not a page: the page and its title stay as they are.
			var item = _items[newIndex];
			if (item.ItemType == NavigationItemType.Header && !HasContent(item)) return;

			_pageItem = item;
			if (_showContentHeader) ApplyContentHeader(item);
			ApplyDirectOrPanelContent(item);
		}

		private bool HasContent(NavigationItem item) => _directContent.ContainsKey(item) || _contentFactories.ContainsKey(item);

		/// <summary>The entry whose row shows the selection: the header of a closed group stands for the entries in it.</summary>
		private int RowOf(int index)
		{
			// Must be called under _itemsLock
			if (index < 0 || index >= _items.Count || IsItemVisible(_items[index])) return index;
			int header = _items.IndexOf(_items[index].ParentHeader!);
			return header >= 0 ? header : index;
		}

		private void UpdateLitRow()
		{
			// Must be called under _itemsLock
			int row = RowOf(_selectedIndex);
			var lit = row >= 0 && row < _items.Count ? _items[row] : null;
			if (ReferenceEquals(lit, _litItem)) return;

			var before = _litItem;
			_litItem = lit;
			if (before != null) RefreshRow(before);
			if (lit != null) RefreshRow(lit);
		}

		private bool RefreshRow(NavigationItem item)
		{
			// Must be called under _itemsLock
			int i = _items.IndexOf(item);
			if (i < 0 || i >= _itemControls.Count) return false;
			_itemControls[i].SetContent(new List<string> { FormatEntryForCurrentMode(item, ReferenceEquals(item, _litItem)) });
			return true;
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
					_panelHoldsPage = true;
				}
				else if (_panelHoldsPage)
				{
					// Not the page of another entry. What the application put there itself stays.
					_contentPanel.ClearContents();
					_panelHoldsPage = false;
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
			_panelHoldsPage = false;
			_contentHeader.SetContent(new List<string>());
			_contentSubtitle.SetContent(new List<string>());
		}

		private void RefreshAllItemMarkup()
		{
			lock (_itemsLock)
			{
				foreach (var item in _items) RefreshRow(item);
			}
			RefreshPopup();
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
