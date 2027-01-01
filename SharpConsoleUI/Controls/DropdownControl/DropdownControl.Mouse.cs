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
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class DropdownControl
	{
		private PointerShape? _itemPointerShape;

		/// <summary>Gets or sets the pointer over enabled options in the open list.</summary>
		public PointerShape? ItemPointerShape
		{
			get => _itemPointerShape;
			set => SetPointerProperty(ref _itemPointerShape, value);
		}

		/// <summary>Returns the list pointer at a row, respecting the current scroll offset.</summary>
		/// <remarks>Use for the popup list only. The closed dropdown uses its own control pointer.</remarks>
		/// <param name="row">The zero-based row in the popup. The scroll indicator is not an item.</param>
		internal PointerShape? ItemPointerAt(int row)
		{
			int index = PortalItemIndex(row);
			return index >= 0 && _items[index].IsEnabled ? ItemPointerShape ?? PointerShape : PointerShape;
		}

		private bool IsPickable(int index) => index >= 0 && index < _items.Count && _items[index].IsEnabled;

		private int PortalItemIndex(int row)
		{
			int index = _dropdownScrollOffset + row;
			if (row < 0 || row >= _maxVisibleItems) return -1;
			return index < _items.Count ? index : -1;
		}

		#region IMouseAwareControl Implementation

		private HoverPart<int>? _hoverPart;
		private HoverPart<int> _hover => _hoverPart ??= new HoverPart<int>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>Gets or sets whether the dropdown, or the item in its open list, lights up under the mouse, with or without the focus.</summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the background of the dropdown, or the item in its open list, under the mouse. Null, the default, takes the color of the theme, else a
		/// tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of the dropdown, or the item in its open list, under the mouse. Null, the default, keeps the text readable on
		/// <see cref="HoverBackgroundColor"/>.
		/// </summary>
		public Color? HoverForegroundColor
		{
			get => _hoverForegroundColor;
			set => SetAppearance(ref _hoverForegroundColor, value);
		}

		/// <summary>The colors under the mouse, on top of those there are now.</summary>
		private (Color Foreground, Color Background) HoverFace(Color foreground, Color background)
		{
			var theme = Container?.GetConsoleWindowSystem?.Theme;
			return ColorResolver.HoverFace(this, (_hoverForegroundColor, _hoverBackgroundColor), ColorRole,
				(theme?.DropdownHoverForegroundColor, theme?.DropdownHoverBackgroundColor), (foreground, background));
		}
		private const int NoPart = -1;

		/// <summary>The closed field, which may be narrower than the place it was given.</summary>
		private int PartAt(System.Drawing.Point position) =>
			position.Y == Margin.Top && position.X >= Margin.Left + _lastAlignOffset
			&& position.X < Margin.Left + _lastAlignOffset + _lastHeaderWidth ? 0 : NoPart;

		/// <summary>Lights what the mouse is over, or puts it out.</summary>
		private void UpdateHover(MouseEventArgs args)
		{
			int part = args.HasFlag(MouseFlags.MouseLeave) ? NoPart : PartAt(args.Position);
			if (_hoverEnabled && part != NoPart) _hover.MoveTo(part);
			else _hover.Clear();
		}

		/// <summary>
		/// Processes mouse events for the dropdown header.
		/// Note: When the dropdown list is open, it's rendered as a portal and
		/// receives events via ProcessPortalMouseEvent instead.
		/// </summary>
		/// <param name="args">Mouse event arguments with control-relative coordinates.</param>
		/// <returns>True if the event was handled.</returns>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!_isEnabled)
				return false;

			UpdateHover(args);

			// Handle mouse leave
			if (args.HasFlag(MouseFlags.MouseLeave))
			{
				_isHeaderPressed = false;
				if (!HasFocus)
				{
					_mouseHoveredIndex = -1;
				}
				MouseLeave?.Invoke(this, args);
				Invalidate(Invalidation.Repaint);
				return true;
			}

			// Handle mouse enter
			if (args.HasFlag(MouseFlags.MouseEnter))
			{
				MouseEnter?.Invoke(this, args);
				return true;
			}

			// Validate click is within the actual rendered header area, not the full layout bounds.
			// The header may be narrower than the layout allocation (e.g. in a row/toolbar).
			int contentHeight = (_lastLayoutBounds.Height > 0 ? _lastLayoutBounds.Height : 1);
			if (args.Position.Y < Margin.Top ||
				args.Position.Y >= contentHeight - Margin.Bottom)
			{
				return false;
			}

			int contentX = args.Position.X - Margin.Left;
			if (contentX < _lastAlignOffset || contentX >= _lastAlignOffset + _lastHeaderWidth)
			{
				// Click is outside the visual header content — close dropdown if open, but don't open
				if (_isDropdownOpen && args.HasFlag(MouseFlags.Button1Released))
				{
					IsDropdownOpen = false;
					Invalidate(Invalidation.Relayout);
					return true;
				}
				return false;
			}

			// Check if click is on header row (accounts for top margin)
			// The header is painted at margin.Top, not at Y=0
			bool isOnHeader = args.Position.Y == Margin.Top;

			// Handle mouse move
			if (args.HasAnyFlag(MouseFlags.ReportMousePosition))
			{
				MouseMove?.Invoke(this, args);
				return true;
			}

			// Handle right-click
			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				MouseRightClick?.Invoke(this, args);
				return true;
			}

			// Handle mouse down
			if (args.HasAnyFlag(MouseFlags.Button1Pressed))
			{
				bool dismissedByThisPress = _dismissedByOutsideClick;
				_dismissedByOutsideClick = false;

				if (isOnHeader)
				{
					// If the dropdown was just dismissed by an outside-click on this
					// same mouse-down, suppress so the release doesn't reopen it.
					if (dismissedByThisPress)
					{
						_isHeaderPressed = false;

						if (!HasFocus)
							this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);

						Invalidate(Invalidation.Repaint);
						return true;
					}

					_isHeaderPressed = true;

					// Capture focus on mouse down
					if (!HasFocus)
					{
						this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
					}

					Invalidate(Invalidation.Repaint);
					return true;
				}

				// Click outside header area
				return false;
			}

			// Handle mouse up
			if (args.HasFlag(MouseFlags.Button1Released))
			{
				bool wasHeaderPressed = _isHeaderPressed;
				_isHeaderPressed = false;

				if (wasHeaderPressed && isOnHeader)
				{
					// Toggle dropdown
					IsDropdownOpen = !_isDropdownOpen;

					MouseClick?.Invoke(this, args);
					Invalidate(Invalidation.Relayout);
					return true;
				}

				return true;
			}

			// A bare Button1Clicked, with no press before it. Every other control in the
			// library opens on this flag; this one needed the press/release pair, which made
			// it the only control a synthesising client could not drive - and it failed
			// silently, taking focus without opening. A terminal sends Clicked together with
			// the release, so the handler above has already run and cleared _isHeaderPressed;
			// reaching here means the click arrived alone.
			if (args.HasFlag(MouseFlags.Button1Clicked) && isOnHeader)
			{
				IsDropdownOpen = !_isDropdownOpen;

				if (!HasFocus)
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);

				MouseClick?.Invoke(this, args);
				Invalidate(Invalidation.Relayout);
				return true;
			}

			return false;
		}

		/// <summary>
		/// Processes mouse events from the dropdown portal (when dropdown list is open).
		/// Called by DropdownPortalContent when the portal receives mouse events.
		/// </summary>
		/// <param name="args">Mouse event arguments with portal-relative coordinates.</param>
		/// <returns>True if the event was handled.</returns>
		internal bool ProcessPortalMouseEvent(MouseEventArgs args)
		{
			if (!_isEnabled || !_isDropdownOpen)
				return false;

			// Portal coordinates are relative to portal bounds (no border, starts at 0,0)
			int contentY = args.Position.Y;
			int contentX = args.Position.X;

			// Calculate visible structure for hit testing
			int effectiveMaxVisibleItems = _maxVisibleItems;
			bool hasScrollIndicator = (_items.Count > effectiveMaxVisibleItems);
			int visibleItemCount = Math.Min(effectiveMaxVisibleItems, _items.Count - _dropdownScrollOffset);
			int scrollIndicatorRow = hasScrollIndicator ? visibleItemCount : -1;

			// Check if click is on scroll indicator row
			bool isOnScrollIndicatorRow = hasScrollIndicator && contentY == scrollIndicatorRow;

			int hitItemIndex = PortalItemIndex(contentY);

			// Handle mouse wheel scrolling
			if (args.HasFlag(MouseFlags.WheeledUp))
			{
				if (_dropdownScrollOffset > 0)
				{
					SetDropdownScrollOffset(_dropdownScrollOffset - 1);
					Invalidate(Invalidation.Relayout);
					args.Handled = true;
					return true; // Consumed
				}
				else
				{
					return false; // Allow parent to handle
				}
			}
			else if (args.HasFlag(MouseFlags.WheeledDown))
			{
				int maxScroll = Math.Max(0, _items.Count - effectiveMaxVisibleItems);
				if (_dropdownScrollOffset < maxScroll)
				{
					SetDropdownScrollOffset(_dropdownScrollOffset + 1);
					Invalidate(Invalidation.Relayout);
					args.Handled = true;
					return true; // Consumed
				}
				else
				{
					return false; // Allow parent to handle
				}
			}

			// Handle mouse leave
			if (args.HasFlag(MouseFlags.MouseLeave))
			{
				if (!HasFocus)
				{
					_mouseHoveredIndex = -1;
				}
				Invalidate(Invalidation.Repaint);
				return true;
			}

			// Handle mouse move (hover)
			if (args.HasAnyFlag(MouseFlags.ReportMousePosition))
			{
				int hovered = IsPickable(hitItemIndex) ? hitItemIndex : -1;
				if (hovered != _mouseHoveredIndex)
				{
					_mouseHoveredIndex = hovered;
					Invalidate(Invalidation.Repaint);
				}
				return true;
			}

			// Handle scroll indicator clicks
			if (isOnScrollIndicatorRow)
			{
				// Only act on mouse release to avoid double-scroll
				if (args.HasFlag(MouseFlags.Button1Released))
				{
					int dropdownWidth = _dropdownBounds.Width;

					// Small click areas: ▲ at positions 0-2, ▼ at last 3 positions
					if (contentX <= 2 && _dropdownScrollOffset > 0)
					{
						// Click on ▲ area - scroll up
						SetDropdownScrollOffset(_dropdownScrollOffset - 1);
						Invalidate(Invalidation.Relayout);
					}
					else if (contentX >= dropdownWidth - 3)
					{
						// Click on ▼ area - scroll down
						int maxScroll = Math.Max(0, _items.Count - effectiveMaxVisibleItems);
						if (_dropdownScrollOffset < maxScroll)
						{
							SetDropdownScrollOffset(_dropdownScrollOffset + 1);
							Invalidate(Invalidation.Relayout);
						}
					}
				}
				return true; // Consume all events on scroll indicator row
			}

			// Handle mouse down on items
			if (args.HasAnyFlag(MouseFlags.Button1Pressed))
			{
				if (IsPickable(hitItemIndex))
				{
					_mouseHoveredIndex = hitItemIndex;
					Invalidate(Invalidation.Relayout);
				}
				return true;
			}

			// Handle mouse up - select item
			if (args.HasFlag(MouseFlags.Button1Released))
			{
				if (IsPickable(hitItemIndex) && hitItemIndex == _mouseHoveredIndex)
				{
					// Select the item and close dropdown
					SelectedIndex = hitItemIndex;
					IsDropdownOpen = false;
					_mouseHoveredIndex = -1;

					MouseClick?.Invoke(this, args);
					Invalidate(Invalidation.Repaint);
				}
				return true;
			}

			return false;
		}

		#endregion
	}
}
