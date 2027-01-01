// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Extensions;
namespace SharpConsoleUI.Controls
{
	public partial class DropdownControl
	{
		/// <inheritdoc/>
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			if (!_isEnabled || !HasFocus)
				return false;

			if (key.Modifiers.HasFlag(ConsoleModifiers.Shift) || key.Modifiers.HasFlag(ConsoleModifiers.Alt) || key.Modifiers.HasFlag(ConsoleModifiers.Control)) return false;

			int currentHighlight = CurrentHighlightedIndex;
			int currentSelection = CurrentSelectedIndex;

			switch (key.Key)
			{
				case ConsoleKey.Enter:
					if (_isDropdownOpen)
					{
						// Select the currently highlighted item and close the dropdown
						if (IsPickable(currentHighlight))
						{
							SelectedIndex = currentHighlight; // Actually select the highlighted item
						}
						// Use the property setter to handle scroll offset
						IsDropdownOpen = false;
						return true;
					}
					else if (_items.Count > 0)
					{
						// Open dropdown - use property setter to handle scroll offset
						IsDropdownOpen = true;
						_highlightedIndex = currentSelection;
						return true;
					}
					return false;

				case ConsoleKey.Escape:
					if (_isDropdownOpen)
					{
						// Close dropdown without changing selection - reset highlighted to selected
						_highlightedIndex = currentSelection;
						// Use property setter to handle scroll offset
						IsDropdownOpen = false;
						return true;
					}
					return false;

				case ConsoleKey.DownArrow:
					if (_isDropdownOpen) return HighlightFrom(currentHighlight + 1, 1);
					if (_items.Count == 0) return false;
					// Open dropdown - use property to trigger OpenDropdown()
					IsDropdownOpen = true;
					_highlightedIndex = currentSelection;
					return true;

				case ConsoleKey.UpArrow:
					return _isDropdownOpen && HighlightFrom(currentHighlight - 1, -1);

				case ConsoleKey.Home:
					return _isDropdownOpen && HighlightFrom(0, 1);

				case ConsoleKey.End:
					return _isDropdownOpen && HighlightFrom(_items.Count - 1, -1);

				case ConsoleKey.PageUp:
					return _isDropdownOpen && HighlightFrom(Math.Max(0, currentHighlight - _maxVisibleItems), 1, currentHighlight);

				case ConsoleKey.PageDown:
					return _isDropdownOpen && HighlightFrom(Math.Min(_items.Count - 1, currentHighlight + _maxVisibleItems), -1, currentHighlight);

				default:
					// Check if it's a letter/number key for quick selection
					if (!char.IsControl(key.KeyChar) && _isDropdownOpen)
					{
						// Check if this is part of a search sequence or new search
						if ((DateTime.Now - _lastKeyTime) > _searchResetDelay)
						{
							_searchBuilder.Clear();
							_searchBuilder.Append(key.KeyChar);
						}
						else
						{
							_searchBuilder.Append(key.KeyChar);
						}

						_searchText = _searchBuilder.ToString();
						_lastKeyTime = DateTime.Now;

						// Search for items starting with the search text
						for (int i = 0; i < _items.Count; i++)
						{
							if (IsPickable(i) && _items[i].Text.StartsWith(_searchText, StringComparison.OrdinalIgnoreCase))
							{
								_highlightedIndex = i;
								EnsureHighlightedItemVisible();
								Invalidate(Invalidation.Repaint);
								return true;
							}
						}
					}
					return false;
			}
		}

		/// <summary>
		/// Moves the highlight of the open list to the first item that can be picked, looking from
		/// <paramref name="start"/> on in steps of <paramref name="step"/>. Stays where it is when there is none
		/// before <paramref name="stopAt"/>.
		/// </summary>
		/// <returns>True: the open list takes the key also at its ends, or the page behind it would scroll.</returns>
		private bool HighlightFrom(int start, int step, int stopAt = -1)
		{
			for (int i = start; i >= 0 && i < _items.Count && (stopAt < 0 || i != stopAt); i += step)
			{
				if (!IsPickable(i)) continue;
				if (i == _highlightedIndex) return true;
				_highlightedIndex = i;
				EnsureHighlightedItemVisible();
				Invalidate(Invalidation.Repaint);
				return true;
			}
			return true;
		}
	}
}
