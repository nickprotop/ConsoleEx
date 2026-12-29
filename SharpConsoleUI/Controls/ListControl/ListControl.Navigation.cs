// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	public partial class ListControl
	{
		/// <summary>
		/// Gets or sets whether to auto-highlight on focus gain.
		/// When true, the control will highlight the selected item (or first item) when focused.
		/// Default: true (fixes UX issue where focus had no visual feedback).
		/// </summary>
		public bool AutoHighlightOnFocus
		{
			get => _autoHighlightOnFocus;
			set { _autoHighlightOnFocus = value; OnPropertyChanged(); }
		}

		/// <summary>
		/// The lines the items can be seen in: what the list was given to draw in, less what its container
		/// does not show. Null before the first layout, when neither is known.
		/// </summary>
		private int? VisibleItemLines()
		{
			int height = ActualHeight > 0 ? ActualHeight : int.MaxValue;
			if (Container?.GetVisibleHeightForControl(this) is int shown && shown > 0)
				height = Math.Min(height, shown);
			if (height == int.MaxValue)
				return null;

			int titleHeight = string.IsNullOrEmpty(_title) ? 0 : 1;
			return Math.Max(1, height - titleHeight - Margin.Top - Margin.Bottom);
		}

		/// <summary>
		/// How many items fit in <paramref name="lines"/>, starting at <paramref name="start"/> and going
		/// down (<paramref name="step"/> 1) or up (-1). At least one, so that there is always a way on.
		/// </summary>
		private static int CountItemsFitting(IReadOnlyList<ListItem> items, int start, int step, int lines)
		{
			int count = 0;
			for (int i = start; i >= 0 && i < items.Count; i += step)
			{
				lines -= items[i].Lines.Count;
				if (lines < 0) break;
				count++;
			}
			return Math.Max(1, count);
		}

		/// <summary>How many items can be seen from the current offset. The one count all scrolling uses.</summary>
		private int GetEffectiveVisibleItems()
		{
			int? lines = VisibleItemLines();
			int count;
			lock (_itemsLock) // painting asks too, and items may be added from another thread
			{
				count = lines.HasValue
					? CountItemsFitting(_items, CurrentScrollOffset, 1, lines.Value)
					: _calculatedMaxVisibleItems ?? Math.Min(Configuration.ControlDefaults.DefaultVisibleItems, _items.Count);
			}

			return _maxVisibleItems.HasValue ? Math.Min(_maxVisibleItems.Value, count) : count;
		}

		/// <summary>The first item on a page ending at the specified item, or at the end of the list.</summary>
		private int MaxScrollOffset(int? lastItemIndex = null)
		{
			int? lines = VisibleItemLines();
			lock (_itemsLock)
			{
				int last = Math.Min(lastItemIndex ?? int.MaxValue, _items.Count - 1);
				int lastPage = lines.HasValue
					? CountItemsFitting(_items, last, -1, lines.Value)
					: GetEffectiveVisibleItems();
				if (_maxVisibleItems.HasValue)
					lastPage = Math.Min(_maxVisibleItems.Value, lastPage);

				return Math.Max(0, last + 1 - lastPage);
			}
		}

		private void EnsureSelectedItemVisible()
		{
			int selectedIndex = CurrentSelectedIndex;
			if (selectedIndex < 0)
				return;

			int effectiveMaxVisibleItems = GetEffectiveVisibleItems();
			int scrollOffset = CurrentScrollOffset;

			if (selectedIndex < scrollOffset)
			{
				SetScrollOffset(selectedIndex);
			}
			else if (selectedIndex >= scrollOffset + effectiveMaxVisibleItems)
			{
				// Items can have different heights. Count back from the selection, not from the old page.
				SetScrollOffset(MaxScrollOffset(selectedIndex));
			}
		}
	}
}
