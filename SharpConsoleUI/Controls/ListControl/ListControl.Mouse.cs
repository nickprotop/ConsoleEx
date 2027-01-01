// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
namespace SharpConsoleUI.Controls
{
	public partial class ListControl
	{
		// IMouseAwareControl properties

		/// <inheritdoc/>
		public bool WantsMouseEvents => IsEnabled;

		/// <inheritdoc/>
		public bool CanFocusWithMouse => IsEnabled;

		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>
		/// Gets or sets the background of the item under the mouse. Null, the default, takes the color role, else the
		/// theme, else a tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of the item under the mouse. Null, the default, keeps its text readable on
		/// <see cref="HoverBackgroundColor"/>.
		/// </summary>
		public Color? HoverForegroundColor
		{
			get => _hoverForegroundColor;
			set => SetAppearance(ref _hoverForegroundColor, value);
		}

		/// <summary>
		/// Gets the index of the currently hovered item (mouse cursor). -1 if no item is hovered.
		/// </summary>
		public int HoveredIndex
		{
			get => _hover.Get(-1);
		}

		/// <summary>
		/// Gets or sets whether mouse hover highlights items visually.
		/// Default: true.
		/// </summary>
		public bool HoverHighlightsItems
		{
			get => _hoverHighlightsItems;
			set => SetProperty(ref _hoverHighlightsItems, value);
		}

		/// <summary>
		/// Gets or sets the number of lines scrolled per mouse wheel notch.
		/// Values below 1 are clamped to 1.
		/// Default: <see cref="ControlDefaults.DefaultScrollWheelLines"/>.
		/// </summary>
		public int MouseWheelScrollSpeed
		{
			get => _mouseWheelScrollSpeed;
			set => SetOption(ref _mouseWheelScrollSpeed, Math.Max(1, value));
		}

		/// <summary>
		/// Gets or sets whether a right-click selects the item under the mouse cursor
		/// before firing the <see cref="MouseRightClick"/> event.
		/// Default: false (preserves backward compatibility).
		/// </summary>
		public bool SelectOnRightClick
		{
			get => _selectOnRightClick;
			set => SetOption(ref _selectOnRightClick, value);
		}

		/// <summary>
		/// Gets or sets whether double-click activates items.
		/// Default: true.
		/// </summary>
		public bool DoubleClickActivates
		{
			get => _doubleClickActivates;
			set => SetOption(ref _doubleClickActivates, value);
		}

		/// <summary>
		/// Gets or sets whether a single click activates an item.
		/// Default: false.
		/// </summary>
		/// <remarks>
		/// <para>
		/// A list activates on a double click, which is right for a file list and
		/// wrong for a menu - nobody double clicks a start menu. Turn this on and one
		/// click both selects and activates.
		/// </para>
		/// <para>
		/// Independent of <see cref="DoubleClickActivates"/>: that one gates the
		/// double-click path, so turning it off does not make single clicks activate,
		/// it makes nothing activate. With both on, a double click still activates
		/// once - the second click lands on an item already activated by the first.
		/// </para>
		/// </remarks>
		public bool ActivateOnSingleClick
		{
			get => _activateOnSingleClick;
			set => SetOption(ref _activateOnSingleClick, value);
		}

		/// <summary>
		/// Gets or sets the double-click threshold in milliseconds.
		/// </summary>
		/// <remarks>
		/// No longer consulted. The double click is derived once, by
		/// <c>MouseGestureRecognizer</c>, so that every control agrees on what one
		/// is; this control used to run a second clock beside it and the two
		/// agreed only by accident. Kept because it is public API, and because
		/// setting it was never harmful - only ineffective from here on.
		/// Configure the timing on the recognizer instead.
		/// </remarks>
		public int DoubleClickThresholdMs
		{
			get => _doubleClickThresholdMs;
			set => SetOption(ref _doubleClickThresholdMs, Math.Max(100, value));
		}

		private ScrollbarHover? _barHoverPart;
		private ScrollbarHover _barHover => _barHoverPart ??= new ScrollbarHover(this);

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!IsEnabled || !WantsMouseEvents)
				return false;

			// Don't process if already handled
			if (args.Handled)
				return false;
			Helpers.MouseCrossing.Raise(this, args, MouseEnter, null);

			_barHover.Update(args, _hoverHighlightsItems && IsClickOnScrollbar(args) ? ScrollbarAxis.Vertical : null);

			// Handle mouse leave - clear hover state
			if (args.HasFlag(MouseFlags.MouseLeave))
			{
				_hover.Clear();
				MouseLeave?.Invoke(this, args);
				return true;
			}

			// Scrollbar gesture capture: once a press lands on the scrollbar, subsequent resent
			// press/drag events route to it without re-hit-testing, even if the pointer wanders off
			// the bar into the content column - this is what stops a thumb drag from leaking into
			// content selection. Content presses are captured too (region Content) so the capture is
			// always released on Up, but Content gestures fall through to the existing handling below
			// (this preserves the exact pre-existing content click/double-click/checkbox behavior).
			if (args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Dragged,
				MouseFlags.Button1Released, MouseFlags.Button1Clicked))
			{
				var route = _gesture.Route(args, HitTestRegion);
				if (route.Phase != GesturePhase.None && route.Region == ListGestureRegion.Scrollbar)
				{
					switch (route.Phase)
					{
						case GesturePhase.Down:
							if (!HasFocus && CanFocusWithMouse)
								this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
							_thumbDragging = false;
							HandleScrollbarThumbPress(args);
							if (!_thumbDragging)
								HandleScrollbarClick(args);
							args.Handled = true;
							return true;

						case GesturePhase.Move:
							if (_thumbDragging)
								HandleScrollbarDrag(args);
							args.Handled = true;
							return true;

						case GesturePhase.Up:
							_thumbDragging = false;
							args.Handled = true;
							return true;
					}
				}

				// A bare Button1Clicked with no prior captured press (some drivers/tests deliver a click
				// without a separate Button1Pressed) landing on the scrollbar: synthesize a full click by
				// hit-testing fresh and dispatching Down then Up, so arrow/track clicks still fire.
				if (route.Phase == GesturePhase.None && args.HasFlag(MouseFlags.Button1Clicked)
					&& HitTestRegion(args) == ListGestureRegion.Scrollbar)
				{
					if (!HasFocus && CanFocusWithMouse)
						this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
					_thumbDragging = false;
					HandleScrollbarThumbPress(args);
					if (!_thumbDragging)
						HandleScrollbarClick(args);
					_thumbDragging = false;
					args.Handled = true;
					return true;
				}
			}

			// Calculate which item the mouse is over
			// args.Position.Y is control-relative (includes margin), so subtract both margin and title
			int titleOffset = string.IsNullOrEmpty(_title) ? 0 : 1;
			int relativeY = args.Position.Y - Margin.Top - titleOffset;
			int hoveredIndex = -1;

			// Check if mouse is on the scrollbar column
			bool mouseOnScrollbar = IsClickOnScrollbar(args);

			// Get visible height to properly calculate item index
			int totalVisibleLines = CalculateTotalVisibleItemsHeight();
			if (!mouseOnScrollbar && relativeY >= 0 && relativeY < totalVisibleLines)
			{
				hoveredIndex = GetItemIndexAtRelativeY(relativeY);
			}

			// Update hover state (visual feedback only, doesn't change highlight/selection)
			if (_hoverHighlightsItems && hoveredIndex >= 0) _hover.MoveTo(hoveredIndex, _scrollOffset);
			else _hover.Clear();

			// Handle mouse wheel scrolling (no impact on selection/highlight)
			if (args.HasFlag(MouseFlags.WheeledUp))
			{
				if (_scrollOffset > 0)
				{
					_scrollOffset = Math.Max(0, _scrollOffset - _mouseWheelScrollSpeed);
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
				int maxScroll = MaxScrollOffset();
				if (_scrollOffset < maxScroll)
				{
					_scrollOffset = Math.Min(maxScroll, _scrollOffset + _mouseWheelScrollSpeed);
					Invalidate(Invalidation.Relayout);
					args.Handled = true;
					return true; // Consumed
				}
				else
				{
					return false; // Allow parent to handle
				}
			}

			// Handle right-click
			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				if (_selectOnRightClick && hoveredIndex >= 0 && hoveredIndex < _items.Count)
				{
					SelectedIndex = hoveredIndex;
					Invalidate(Invalidation.Relayout);
				}
				MouseRightClick?.Invoke(this, args);
				return true;
			}

			// Handle double-click event from driver (preferred method)
			// Not when a single click already activates: the recognizer reports the
			// click on the release and the double on the next press, so both branches
			// would fire and one double click would activate twice. Most specific
			// gesture first is the rule; here the specific one has nothing to add,
			// because the first click of the pair already did the work.
			// A real double click delivers Button1Clicked TWICE - once on each
			// release - with Button1DoubleClicked on the second press between them.
			// In single-click mode the first release already activated, so the
			// second must not. Remembered rather than timed: the recognizer owns
			// the timing, and a clock here would be the second opinion that
			// issue #92 was about.
			if (args.HasFlag(MouseFlags.Button1DoubleClicked)) _swallowNextClick = true;

			if (!mouseOnScrollbar && args.HasFlag(MouseFlags.Button1DoubleClicked)
				&& _doubleClickActivates && !_activateOnSingleClick)
			{
				int clickedIndex = GetItemIndexAtRelativeY(relativeY);
				// Taken before any handler runs: one of them may change the items.
				var item = ItemAt(clickedIndex);
				if (item != null)
				{
					// Commit highlight to selection
					if (_selectedIndex != clickedIndex)
					{
						SelectedIndex = clickedIndex;
					}

					MouseDoubleClick?.Invoke(this, args);

					// Fire ItemActivated
					if (item.IsEnabled)
					{
						RaiseItemActivated(item);
					}

					Invalidate(Invalidation.Relayout);
					args.Handled = true;
					return true;
				}
			}

			// Handle mouse clicks - set focus, select item, detect double-click
			if (args.HasFlag(MouseFlags.Button1Clicked))
			{
				// Set focus on click
				if (!HasFocus && CanFocusWithMouse)
				{
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
				}

				{
					int clickedIndex = GetItemIndexAtRelativeY(relativeY);
					var clickedItem = ItemAt(clickedIndex);
					if (clickedItem != null)
					{
						// Checkbox mode: clicking the [ ]/[x] prefix (first 5 columns) toggles without selecting
						if (_checkboxMode && clickedItem.IsEnabled)
						{
							int relativeX = args.Position.X - Margin.Left;
							if (relativeX >= 0 && relativeX < 5)
							{
								clickedItem.IsChecked = !clickedItem.IsChecked;
								RaiseCheckedItemsChanged();
								Invalidate(Invalidation.Relayout);
								args.Handled = true;
								return true;
							}
						}

						// A click selects. It activates too only when the list was
						// asked to behave like a menu - and note there is still no
						// clock here: the recognizer is the one place that decides
						// what a double click is, and a second one agreed with it
						// only by accident, which is how two double clicks in a row
						// once activated three times.
						SelectedIndex = clickedIndex;
						MouseClick?.Invoke(this, args);

						if (_activateOnSingleClick && clickedItem.IsEnabled
							&& !_swallowNextClick)
						{
							RaiseItemActivated(clickedItem);
						}

						_swallowNextClick = false;

						Invalidate(Invalidation.Relayout);
					}
				}

				args.Handled = true;
				return true;
			}

			// Handle mouse movement
			if (args.HasFlag(MouseFlags.ReportMousePosition))
			{
				MouseMove?.Invoke(this, args);
			}

			return false;
		}

		/// <summary>
		/// Maps a relative Y line position (within the item area) to an item index,
		/// accounting for multi-line items. Returns -1 if no item is drawn there.
		/// </summary>
		private int GetItemIndexAtRelativeY(int relativeY)
		{
			if (relativeY < 0) return -1;

			int scrollOffset = CurrentScrollOffset;
			int linesSoFar = 0;

			lock (_itemsLock)
			{
				int end = Math.Min(_items.Count, scrollOffset + (_calculatedMaxVisibleItems ?? _items.Count));
				for (int i = scrollOffset; i < end; i++)
				{
					int itemHeight = _items[i].Lines.Count;
					if (relativeY < linesSoFar + itemHeight)
						return i;
					linesSoFar += itemHeight;
				}
			}

			return -1;
		}

		private readonly RowTexts _rowTexts = new();

		/// <inheritdoc/>
		internal override TooltipPart? TooltipPartAt(System.Drawing.Point position, IWindowControl innermost) => _rowTexts.At(position);

		/// <summary>The item at an index, or null when there is none.</summary>
		private ListItem? ItemAt(int index)
		{
			lock (_itemsLock) { return index >= 0 && index < _items.Count ? _items[index] : null; }
		}

		private int CalculateTotalVisibleItemsHeight()
		{
			int totalHeight = 0;
			int scrollOffset = CurrentScrollOffset;

			lock (_itemsLock)
			{
				int itemsToCount = Math.Min(_calculatedMaxVisibleItems ?? _maxVisibleItems ?? 1, _items.Count - scrollOffset);

				for (int i = 0; i < itemsToCount; i++)
				{
					int itemIndex = i + scrollOffset;
					if (itemIndex < _items.Count)
					{
						totalHeight += _items[itemIndex].Lines.Count;
					}
				}
			}

			return totalHeight;
		}

		#region Scrollbar Interaction

		/// <summary>
		/// Maps a fresh Button1 press position to the sub-region that should own the resulting gesture.
		/// Called ONLY on a fresh press by <see cref="MouseGestureCapture{TRegion}"/>; never re-invoked
		/// mid-gesture, which is what stops a resent-press-on-motion from re-hit-testing a drag that has
		/// wandered off the scrollbar column into the item area (or vice versa).
		/// </summary>
		private ListGestureRegion HitTestRegion(MouseEventArgs args) =>
			IsClickOnScrollbar(args) ? ListGestureRegion.Scrollbar : ListGestureRegion.Content;

		private bool IsClickOnScrollbar(MouseEventArgs args)
		{
			int effectiveMaxVisibleItems = GetEffectiveVisibleItems();
			if (!ShouldShowScrollbar(_items.Count, effectiveMaxVisibleItems))
				return false;

			int fullListWidth = ActualWidth - Margin.Left - Margin.Right;
			int scrollbarX = fullListWidth - 1; // last column of content area
			int relativeX = args.Position.X - Margin.Left;
			return relativeX == scrollbarX;
		}

		private (int scrollbarStartY, int scrollbarHeight) GetScrollbarLayout()
		{
			bool hasTitle = !string.IsNullOrEmpty(_title);
			int scrollbarStartY = Margin.Top + (hasTitle ? 1 : 0);
			int scrollbarHeight = ActualHeight - Margin.Top - Margin.Bottom - (hasTitle ? 1 : 0);
			return (scrollbarStartY, Math.Max(0, scrollbarHeight));
		}

		private void HandleScrollbarThumbPress(MouseEventArgs args)
		{
			int effectiveMaxVisibleItems = GetEffectiveVisibleItems();
			var (scrollbarStartY, scrollbarHeight) = GetScrollbarLayout();
			if (scrollbarHeight <= 0) return;

			var (_, trackHeight, thumbY, thumbHeight) =
				ScrollbarHelper.GetVerticalGeometry(scrollbarHeight, _items.Count, effectiveMaxVisibleItems, _scrollOffset);

			int relY = args.Position.Y - scrollbarStartY;
			var zone = ScrollbarHelper.HitTest(relY, trackHeight, thumbY, thumbHeight);
			if (zone == ScrollbarHitZone.Thumb)
			{
				_thumbDragging = true;
				_scrollbarDragStartY = args.Position.Y;
				_scrollbarDragStartOffset = _scrollOffset;
			}
		}

		private void HandleScrollbarClick(MouseEventArgs args)
		{
			int effectiveMaxVisibleItems = GetEffectiveVisibleItems();
			var (scrollbarStartY, scrollbarHeight) = GetScrollbarLayout();
			if (scrollbarHeight <= 0) return;

			var (_, trackHeight, thumbY, thumbHeight) =
				ScrollbarHelper.GetVerticalGeometry(scrollbarHeight, _items.Count, effectiveMaxVisibleItems, _scrollOffset);

			int relY = args.Position.Y - scrollbarStartY;
			int maxOffset = MaxScrollOffset();

			var zone = ScrollbarHelper.HitTest(relY, trackHeight, thumbY, thumbHeight);
			switch (zone)
			{
				case ScrollbarHitZone.UpArrow:
					_scrollOffset = Math.Max(0, _scrollOffset - 1);
					break;
				case ScrollbarHitZone.DownArrow:
					_scrollOffset = Math.Min(maxOffset, _scrollOffset + 1);
					break;
				case ScrollbarHitZone.TrackAbove:
					_scrollOffset = Math.Max(0, _scrollOffset - effectiveMaxVisibleItems);
					break;
				case ScrollbarHitZone.TrackBelow:
					_scrollOffset = Math.Min(maxOffset, _scrollOffset + effectiveMaxVisibleItems);
					break;
			}

			Invalidate(Invalidation.Relayout);
		}

		private void HandleScrollbarDrag(MouseEventArgs args)
		{
			int effectiveMaxVisibleItems = GetEffectiveVisibleItems();
			var (_, scrollbarHeight) = GetScrollbarLayout();
			if (scrollbarHeight <= 0) return;

			var (_, _, _, thumbHeight) =
				ScrollbarHelper.GetVerticalGeometry(scrollbarHeight, _items.Count, effectiveMaxVisibleItems, _scrollOffset);

			int deltaY = args.Position.Y - _scrollbarDragStartY;
			_scrollOffset = ScrollbarHelper.CalculateDragOffset(
				deltaY, _scrollbarDragStartOffset,
				scrollbarHeight, thumbHeight,
				_items.Count, effectiveMaxVisibleItems);

			Invalidate(Invalidation.Relayout);
		}

		#endregion
	}
}
