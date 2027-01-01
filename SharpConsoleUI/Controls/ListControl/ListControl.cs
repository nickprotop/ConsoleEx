// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Sub-region gesture ownership for <see cref="ListControl"/> mouse handling. A fresh Button1 press
	/// hit-tests one of these regions and captures it; every subsequent resent press/drag routes to the
	/// captured region without re-hit-testing (SGR re-sends Button1Pressed on motion).
	/// </summary>
	internal enum ListGestureRegion
	{
		/// <summary>
		/// No region. Must stay first so <c>default(ListGestureRegion)</c> is never a real region:
		/// <see cref="Helpers.MouseGestureCapture{TRegion}.Route"/> returns <c>default</c> together
		/// with <see cref="Helpers.GesturePhase.None"/> for an uncaptured bare click, and a region
		/// worth 0 would make that read as a genuine hit.
		/// </summary>
		None = 0,

		/// <summary>The vertical scrollbar column.</summary>
		Scrollbar,

		/// <summary>The item area.</summary>
		Content
	}

	/// <summary>
	/// A scrollable list control that supports selection, highlighting, and keyboard navigation.
	/// </summary>
	public partial class ListControl : BaseControl, IFocusRows, IInteractiveControl, IFocusableControl, IMouseAwareControl, IColorRoleableControl
	{

		#region ColorRole

		private ColorRole _role = ColorRole.Default;
		private ThemeMode? _colorRoleMode;
		private bool _outline;

		/// <inheritdoc/>
		public ColorRole ColorRole
		{
			get => _role;
			set => SetAppearance(ref _role, value);
		}

		/// <inheritdoc/>
		public ThemeMode? ColorRoleMode
		{
			get => _colorRoleMode;
			set => SetAppearance(ref _colorRoleMode, value);
		}

		/// <inheritdoc/>
		public bool Outline
		{
			get => _outline;
			set => SetProperty(ref _outline, value);
		}

		#endregion

		/// <summary>
		/// Creates a fluent builder for constructing a ListControl.
		/// </summary>
		/// <returns>A new ListBuilder instance.</returns>
		public static Builders.ListBuilder Create()
		{
			return new Builders.ListBuilder();
		}

		#region Fields

		private readonly TimeSpan _searchResetDelay = TimeSpan.FromSeconds(1.5);
		private bool _autoAdjustWidth = false;
		private Color? _backgroundColorValue;
		private int? _calculatedMaxVisibleItems;
		private Color? _focusedBackgroundColorValue;
		private Color? _focusedForegroundColorValue;
		private Color? _foregroundColorValue;
		private Color? _highlightBackgroundColorValue;
		private Color? _highlightForegroundColorValue;
		private bool _isEnabled = true;
		private bool _isSelectable = true;
		private ItemFormatterEvent? _itemFormatter;
		private List<ListItem> _items = new List<ListItem>();
		private DateTime _lastKeyTime = DateTime.MinValue;
		private int? _maxVisibleItems = null;

		private readonly StringBuilder _searchBuilder = new();
		private string _searchText = string.Empty;
		private string _title = string.Empty;
		private int _scrollOffset = 0;

		// Scrollbar state
		private ScrollbarVisibility _scrollbarVisibility = ScrollbarVisibility.Auto;

		// Mouse gesture capture: a fresh Button1 press captures one sub-region; every subsequent
		// resent press/drag routes to it without re-hit-testing (SGR re-sends Button1Pressed on
		// motion). Replaces the former _isScrollbarDragging latch, which released only on
		// Button1Released and could leak a captured drag into content when the pointer left the bar.
		private readonly MouseGestureCapture<ListGestureRegion> _gesture = new();
		private bool _thumbDragging = false;
		private int _scrollbarDragStartY;
		private int _scrollbarDragStartOffset;

		// Local state
		private int _selectedIndex = -1;

		// Mouse interaction state
		private HoverPart<int>? _hoverPart;
		private HoverPart<int> _hover => _hoverPart ??= new HoverPart<int>(this, () => ItemHovered?.Invoke(this, HoveredIndex));

		// Interaction configuration
		private bool _selectOnRightClick = false;
		private bool _checkboxMode = false;
		private bool _hoverHighlightsItems = true;
		private bool _autoHighlightOnFocus = true;
		private bool _truncationFade;
		private int _mouseWheelScrollSpeed = ControlDefaults.DefaultScrollWheelLines;
		private bool _doubleClickActivates = true;
		private bool _activateOnSingleClick;
		private bool _swallowNextClick;
		private int _doubleClickThresholdMs = ControlDefaults.DefaultDoubleClickThresholdMs;

		// Performance: Cache for expensive text measurement operations
		private readonly TextMeasurementCache _textMeasurementCache = new(Parsing.MarkupParser.StripLength);

		// Thread-safety: _items may be modified from background threads (async build callbacks, etc.)
		// while the render loop reads from the main thread.
		private readonly object _itemsLock = new();

		// Read-only helpers
		private int CurrentSelectedIndex => _selectedIndex;
		private int CurrentScrollOffset => _scrollOffset;

		#endregion

		#region Private Helpers

		// Helper to set scroll offset. Clamps to the valid range so the last "page" stays full: scrolling
		// to the end must not push past (item count - visible rows), which would leave blank rows below
		// the final item. The upper bound uses the last rendered visible-item count; if that is not yet
		// known (before the first layout/paint) we cannot compute a meaningful max, so only clamp the
		// lower bound and let the next paint's scroll logic settle it.
		private void SetScrollOffset(int offset)
		{
			if ((_calculatedMaxVisibleItems ?? _maxVisibleItems) > 0)
			{
				_scrollOffset = Math.Clamp(offset, 0, MaxScrollOffset());
			}
			else
			{
				_scrollOffset = Math.Max(0, offset);
			}
		}

		/// <summary>What replacing every item needs, whichever property replaced them.</summary>
		private void OnItemsReplaced(int itemCount, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
		{
			SyncItemOwners();
			OnPropertyChanged(property);
			_textMeasurementCache.InvalidateCache(); // Clear cache when items change
													 // Adjust selection if out of bounds
			int currentSel = CurrentSelectedIndex;
			if (currentSel >= itemCount)
			{
				int newSel = itemCount > 0 ? 0 : -1;
				int oldIndex = _selectedIndex;
				_selectedIndex = newSel;
				if (oldIndex != _selectedIndex)
				{
					var log = Container?.GetConsoleWindowSystem?.LogService;
					Core.AsyncEvent.Raise(SelectedIndexChanged, SelectedIndexChangedAsync, this, _selectedIndex, log);
					Core.AsyncEvent.Raise(SelectedItemChanged, SelectedItemChangedAsync, this, SelectedItem, log);
					Core.AsyncEvent.Raise(SelectedValueChanged, SelectedValueChangedAsync, this, SelectedValue, log);
				}
			}
			// The old rows' scroll position and hover mean nothing in the new list.
			_hover.Clear();
			SetScrollOffset(_scrollOffset);
			EnsureSelectedItemVisible();
			Invalidate(Invalidation.Relayout);
		}

		private void RaiseItemActivated(ListItem item) =>
			Core.AsyncEvent.Raise(ItemActivated, ItemActivatedAsync, this, item, Container?.GetConsoleWindowSystem?.LogService);

		private void RaiseCheckedItemsChanged() =>
			Core.AsyncEvent.Raise(CheckedItemsChanged, CheckedItemsChangedAsync, this, EventArgs.Empty, Container?.GetConsoleWindowSystem?.LogService);

		// Helper to get cached text length (expensive operation)
		private int GetCachedTextLength(string text)
		{
			return _textMeasurementCache.GetCachedLength(text);
		}

		/// <summary>
		/// Called by an owned <see cref="ListItem"/> when one of its display properties changes,
		/// so the list re-renders. Items render LIVE each paint (no bake), so invalidating the
		/// container is sufficient to reflect the change.
		/// </summary>
		internal void OnItemInvalidated(Invalidation work)
		{
			if (work == Invalidation.Relayout)
				_textMeasurementCache.InvalidateCache();
			Container?.Invalidate(work);
		}

		/// <summary>
		/// Assigns this control as the Owner of every item in <see cref="_items"/> so that
		/// item display-property changes notify the control. Called after every bulk mutation
		/// of the items collection (there is no per-item remove, only Clear + wholesale replace).
		/// </summary>
		private void SyncItemOwners()
		{
			lock (_itemsLock)
			{
				foreach (var it in _items)
					it.Owner = this;
			}
		}

		// Helper to find containing Window by traversing container hierarchy
		private Window? FindContainingWindow()
		{
			IContainer? current = Container;
			while (current != null)
			{
				if (current is Window window)
					return window;
				if (current is IWindowControl control)
					current = control.Container;
				else
					break;
			}
			return null;
		}

		#endregion

		#region Constructors

		/// <summary>
		/// Initializes a new ListControl with a title and string items.
		/// </summary>
		/// <param name="title">The title displayed at the top of the list.</param>
		/// <param name="items">The initial items to populate the list.</param>
		public ListControl(string? title, IEnumerable<string>? items)
		{
			_title = title ?? string.Empty;
			if (items != null)
			{
				foreach (var item in items)
				{
					_items.Add(new ListItem(item));
				}
			}
			SyncItemOwners();
		}

		/// <summary>
		/// Initializes a new ListControl with string items and no title.
		/// </summary>
		/// <param name="items">The initial items to populate the list.</param>
		public ListControl(IEnumerable<string>? items)
		{
			_title = string.Empty;
			if (items != null)
			{
				foreach (var item in items)
				{
					_items.Add(new ListItem(item));
				}
			}
			SyncItemOwners();
		}

		/// <summary>
		/// Initializes a new ListControl with a title and ListItem objects.
		/// </summary>
		/// <param name="title">The title displayed at the top of the list.</param>
		/// <param name="items">The initial ListItem objects to populate the list.</param>
		public ListControl(string? title, IEnumerable<ListItem>? items)
		{
			_title = title ?? string.Empty;
			if (items != null)
			{
				_items.AddRange(items);
			}
			SyncItemOwners();
		}

		/// <summary>
		/// Initializes a new ListControl with ListItem objects and no title.
		/// </summary>
		/// <param name="items">The initial ListItem objects to populate the list.</param>
		public ListControl(IEnumerable<ListItem>? items)
		{
			_title = string.Empty;
			if (items != null)
			{
				_items.AddRange(items);
			}
			SyncItemOwners();
		}

		/// <summary>
		/// Initializes a new empty ListControl with no title.
		/// </summary>
		public ListControl()
		{
			_title = string.Empty;
		}

		/// <summary>
		/// Initializes a new empty ListControl with a title.
		/// </summary>
		/// <param name="title">The title displayed at the top of the list.</param>
		public ListControl(string title)
		{
			_title = title;
		}

		#endregion

		#region Events

		/// <summary>
		/// Delegate for custom item formatting.
		/// </summary>
		/// <param name="item">The item to format.</param>
		/// <param name="isSelected">Whether the item is currently selected.</param>
		/// <param name="hasFocus">Whether the list control has focus.</param>
		/// <returns>The formatted string to display.</returns>
		public delegate string ItemFormatterEvent(ListItem item, bool isSelected, bool hasFocus);

		/// <summary>
		/// Occurs when the selected index changes.
		/// </summary>
		public event EventHandler<int>? SelectedIndexChanged;

		/// <summary>Async counterpart of <see cref="SelectedIndexChanged"/>.</summary>
		public event Core.AsyncEventHandler<int>? SelectedIndexChangedAsync;

		/// <summary>
		/// Occurs when the selected item changes.
		/// </summary>
		public event EventHandler<ListItem?>? SelectedItemChanged;

		/// <summary>Async counterpart of <see cref="SelectedItemChanged"/>.</summary>
		public event Core.AsyncEventHandler<ListItem?>? SelectedItemChangedAsync;

		/// <summary>
		/// Occurs when the selected value (text) changes.
		/// </summary>
		public event EventHandler<string?>? SelectedValueChanged;

		/// <summary>Async counterpart of <see cref="SelectedValueChanged"/>.</summary>
		public event Core.AsyncEventHandler<string?>? SelectedValueChangedAsync;

		/// <summary>
		/// Occurs when an item is activated (Enter or double-click).
		/// </summary>
		public event EventHandler<ListItem>? ItemActivated;

		/// <summary>Async counterpart of <see cref="ItemActivated"/>.</summary>
		public event Core.AsyncEventHandler<ListItem>? ItemActivatedAsync;

		/// <summary>
		/// Occurs when the control is clicked with the mouse.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseClick;

#pragma warning disable CS0067  // Event never raised (interface requirement)
		/// <summary>
		/// Occurs when the mouse enters the control area.
		/// </summary>
#pragma warning disable CS0414 // Field is assigned but never used - reserved for future implementation
		public event EventHandler<MouseEventArgs>? MouseEnter;
#pragma warning restore CS0414

		/// <summary>
		/// Occurs when the mouse leaves the control area.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseLeave;

		/// <summary>
		/// Occurs when the mouse moves over the control.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseMove;
#pragma warning restore CS0067

		/// <summary>
		/// Occurs when an item is hovered by the mouse.
		/// The index is the hovered item index, or -1 if mouse left all items.
		/// </summary>
		public event EventHandler<int>? ItemHovered;

		/// <summary>
		/// Occurs when an item is double-clicked with the mouse.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseDoubleClick;

		/// <summary>
		/// Occurs when the control is right-clicked with the mouse.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseRightClick;

		#endregion

		#region Properties

		/// <summary>
		/// Gets or sets the background color of the list control.
		/// </summary>
		public Color? BackgroundColor
		{
			get => _backgroundColorValue;
			set => SetAppearance(ref _backgroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the background color when the list has focus.
		/// </summary>
		public Color? FocusedBackgroundColor
		{
			get => _focusedBackgroundColorValue;
			set => SetAppearance(ref _focusedBackgroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the foreground color when the list has focus.
		/// </summary>
		public Color FocusedForegroundColor
		{
			get => _focusedForegroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ListFocusedForegroundColor ?? Color.White;
			set => SetAppearance(ref _focusedForegroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the foreground color of the list control.
		/// </summary>
		public Color ForegroundColor
		{
			get => _foregroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.ListForegroundColor ?? Color.White;
			set => SetAppearance(ref _foregroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Whether the list looks as if it had the focus. For a list whose selection is moved by the keys of another
		/// control: the search box of a palette.
		/// </summary>
		internal bool ShowsFocus { get; set; }

		private bool LooksFocused => ShowsFocus || HasFocus;

		/// <inheritdoc/>
		public bool HasFocus
		{
			get => ComputeHasFocus();
		}

		/// <summary>
		/// Gets or sets the background color for highlighted items.
		/// </summary>
		public Color HighlightBackgroundColor
		{
			get => _highlightBackgroundColorValue
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.ListSelectedBackgroundColor ?? Color.DarkBlue;
			set => SetAppearance(ref _highlightBackgroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the foreground color for highlighted items.
		/// </summary>
		public Color HighlightForegroundColor
		{
			get => _highlightForegroundColorValue
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.ListSelectedForegroundColor ?? Color.White;
			set => SetAppearance(ref _highlightForegroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Resolves the scrollbar thumb/track colors via the shared <see cref="ScrollbarPaletteResolver"/>,
		/// so List follows the same theme cascade (and unfocused/disabled dimming) as every other
		/// scrollbar-bearing control instead of a bespoke resolution.
		/// </summary>
		private ScrollbarPalette ResolveScrollbarPalette()
		{
			var theme = Container?.GetConsoleWindowSystem?.Theme;
			return ScrollbarPaletteResolver.Resolve(new ScrollbarPaletteRequest(
				ThumbOverride: null,
				TrackOverride: null,
				Theme: theme,
				HasFocus: HasFocus,
				IsEnabled: IsEnabled,
				Background: Color.Transparent));
		}

		/// <summary>
		/// Resolves the scrollbar thumb color from the theme (<see cref="ITheme.ScrollbarThumbColor"/>),
		/// falling back to the focus-dependent defaults when the theme does not specify one. Mirrors the
		/// table control so both scrollbars follow the active theme instead of hardcoded colors.
		/// </summary>
		internal Color ResolveScrollbarThumbColor() => ResolveScrollbarPalette().Thumb;

		/// <summary>
		/// Resolves the scrollbar track color from the theme (<see cref="ITheme.ScrollbarTrackColor"/>),
		/// falling back to the focus-dependent defaults when the theme does not specify one.
		/// </summary>
		internal Color ResolveScrollbarTrackColor() => ResolveScrollbarPalette().Track;

		/// <summary>
		/// Gets or sets whether the list control is enabled and can be interacted with.
		/// </summary>
		public bool IsEnabled
		{
			get => _isEnabled;
			set => SetAppearance(ref _isEnabled, value);
		}

		/// <summary>
		/// Gets or sets whether items can be selected in the list.
		/// </summary>
		public bool IsSelectable
		{
			get => _isSelectable;
			set => SetProperty(ref _isSelectable, value);
		}

		/// <summary>
		/// Gets or sets the collection of items displayed in the list.
		/// </summary>
		public List<ListItem> Items
		{
			get => _items;
			set
			{
				int itemCount;
				lock (_itemsLock)
				{
					_items = value;
					itemCount = _items.Count;
				}
				OnItemsReplaced(itemCount);
			}
		}

		/// <summary>
		/// Gets or sets the maximum number of items visible at once. If null, calculated from available height.
		/// </summary>
		public int? MaxVisibleItems
		{
			get => _maxVisibleItems;
			set => SetProperty(ref _maxVisibleItems, value, v => v.HasValue ? Math.Max(1, v.Value) : null);
		}

		/// <summary>
		/// Gets or sets the index of the currently selected item. -1 if no item is selected.
		/// </summary>
		public int SelectedIndex
		{
			get => CurrentSelectedIndex;
			set
			{
				if (!_isSelectable)
					return;

				int oldIndex = CurrentSelectedIndex;
				var oldItem = SelectedItem;
				var oldValue = SelectedValue;

				// Early return if no change
				if (oldIndex == value)
					return;

				// Validate range
				if (value < -1 || value >= _items.Count)
					return;

				_selectedIndex = value;
				OnPropertyChanged();

				// Fire events ONCE
				var log = Container?.GetConsoleWindowSystem?.LogService;
				Core.AsyncEvent.Raise(SelectedIndexChanged, SelectedIndexChangedAsync, this, value, log);

				if (SelectedItem != oldItem)
					Core.AsyncEvent.Raise(SelectedItemChanged, SelectedItemChangedAsync, this, SelectedItem, log);

				if (SelectedValue != oldValue)
					Core.AsyncEvent.Raise(SelectedValueChanged, SelectedValueChangedAsync, this, SelectedValue, log);

				// Ensure selected item is visible
				if (value >= 0)
				{
					EnsureSelectedItemVisible();
				}

				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Gets or sets whether items display checkboxes ([x]/[ ]) and Space toggles checked state.
		/// </summary>
		public bool CheckboxMode
		{
			get => _checkboxMode;
			set => SetProperty(ref _checkboxMode, value);
		}

		/// <summary>
		/// Gets or sets whether truncated item text fades out instead of hard-cutting.
		/// When enabled, the last 4 characters of truncated items blend toward the background.
		/// Default: false.
		/// </summary>
		public bool TruncationFade
		{
			get => _truncationFade;
			set => SetProperty(ref _truncationFade, value);
		}

		/// <summary>
		/// Occurs when the checked state of any item changes.
		/// </summary>
		public event EventHandler<EventArgs>? CheckedItemsChanged;

		/// <summary>Async counterpart of <see cref="CheckedItemsChanged"/>.</summary>
		public event Core.AsyncEventHandler<EventArgs>? CheckedItemsChangedAsync;

		/// <summary>
		/// Returns all items where IsChecked is true.
		/// </summary>
		public List<ListItem> GetCheckedItems()
		{
			lock (_itemsLock)
			{
				return _items.Where(i => i.IsChecked).ToList();
			}
		}

		/// <summary>
		/// Sets all items' IsChecked state and fires CheckedItemsChanged once.
		/// </summary>
		public void SetAllChecked(bool value)
		{
			lock (_itemsLock)
			{
				foreach (var item in _items)
					item.IsChecked = value;
			}
			RaiseCheckedItemsChanged();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Gets or sets the currently selected item.
		/// </summary>
		public ListItem? SelectedItem
		{
			get
			{
				int idx = CurrentSelectedIndex;
				lock (_itemsLock)
				{
					return idx >= 0 && idx < _items.Count ? _items[idx] : null;
				}
			}
			set
			{
				if (!_isSelectable || value == null)
				{
					SelectedIndex = -1;
					return;
				}

				int index;
				lock (_itemsLock)
				{
					index = _items.IndexOf(value);
				}
				if (index >= 0)
				{
					SelectedIndex = index;
				}
			}
		}

		/// <summary>
		/// Gets or sets the text of the currently selected item.
		/// </summary>
		public string? SelectedValue
		{
			get
			{
				int idx = CurrentSelectedIndex;
				lock (_itemsLock)
				{
					return idx >= 0 && idx < _items.Count ? _items[idx].Text : null;
				}
			}
			set
			{
				if (!_isSelectable || value == null)
				{
					SelectedIndex = -1;
					return;
				}

				int foundIndex = -1;
				lock (_itemsLock)
				{
					for (int i = 0; i < _items.Count; i++)
					{
						if (_items[i].Text == value)
						{
							foundIndex = i;
							break;
						}
					}
				}
				if (foundIndex >= 0)
				{
					SelectedIndex = foundIndex;
				}
			}
		}

		/// <summary>
		/// Gets or sets the list items as simple strings.
		/// </summary>
		public List<string> StringItems
		{
			get => _items.Select(i => i.Text).ToList();
			set
			{
				int itemCount;
				lock (_itemsLock)
				{
					_items = value.Select(text => new ListItem(text)).ToList();
					itemCount = _items.Count;
				}
				OnItemsReplaced(itemCount);
			}
		}

		/// <summary>
		/// Gets or sets the title displayed at the top of the list.
		/// </summary>
		public string Title
		{
			get => _title;
			set => SetProperty(ref _title, value);
		}

		/// <summary>
		/// Gets or sets when the vertical scrollbar should be displayed.
		/// Default: Auto (shows only when content exceeds viewport).
		/// </summary>
		public ScrollbarVisibility ScrollbarVisibility
		{
			get => _scrollbarVisibility;
			set => SetProperty(ref _scrollbarVisibility, value);
		}

		#endregion

		#region Scrollbar

		internal bool ShouldShowScrollbar(int totalItems, int visibleItems)
		{
			return _scrollbarVisibility switch
			{
				ScrollbarVisibility.Always => true,
				ScrollbarVisibility.Never => false,
				_ => totalItems > visibleItems
			};
		}

		#endregion

		#region Item Management

		/// <summary>
		/// Adds a ListItem to the list.
		/// </summary>
		/// <param name="item">The item to add.</param>
		public void AddItem(ListItem item)
		{
			lock (_itemsLock) { _items.Add(item); item.Owner = this; }
			_textMeasurementCache.InvalidateCache(); // Clear cache when items change
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Adds a new item with text, optional icon, and icon color.
		/// </summary>
		/// <param name="text">The text of the item.</param>
		/// <param name="icon">Optional icon to display.</param>
		/// <param name="iconColor">Optional color for the icon.</param>
		public void AddItem(string text, string? icon = null, Color? iconColor = null)
		{
			AddItem(new ListItem(text, icon, iconColor));
		}

		/// <summary>
		/// Adds a new item with the specified text.
		/// </summary>
		/// <param name="text">The text of the item.</param>
		public void AddItem(string text)
		{
			AddItem(new ListItem(text));
		}

		/// <summary>
		/// Removes all items from the list.
		/// </summary>
		public void ClearItems()
		{
			lock (_itemsLock) { _items.Clear(); }
			_textMeasurementCache.InvalidateCache(); // Clear cache when items cleared

			// Clear state via services (single source of truth)
			_selectedIndex = -1;
			SetScrollOffset(0);

			Invalidate(Invalidation.Relayout);

			if (_isSelectable)
			{
				var log = Container?.GetConsoleWindowSystem?.LogService;
				Core.AsyncEvent.Raise(SelectedIndexChanged, SelectedIndexChangedAsync, this, -1, log);
				Core.AsyncEvent.Raise(SelectedItemChanged, SelectedItemChangedAsync, this, null, log);
				Core.AsyncEvent.Raise(SelectedValueChanged, SelectedValueChangedAsync, this, null, log);
			}
		}

		#endregion

		#region Lifecycle

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			// Clear all event handlers to prevent memory leaks
			SelectedIndexChanged = null;
			SelectedIndexChangedAsync = null;
			SelectedItemChanged = null;
			SelectedItemChangedAsync = null;
			SelectedValueChanged = null;
			SelectedValueChangedAsync = null;
			ItemActivated = null;
			ItemActivatedAsync = null;
			CheckedItemsChanged = null;
			CheckedItemsChangedAsync = null;
			MouseClick = null;
			MouseEnter = null;
			MouseLeave = null;
			MouseMove = null;
			ItemHovered = null;
			MouseDoubleClick = null;
			MouseRightClick = null;
		}

		#endregion

		#region IFocusableControl

		/// <inheritdoc/>
		public bool CanReceiveFocus => IsEnabled;

		#endregion

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			base.DescribeState(w);
			w.Selection(SelectedIndex, Items.Count);
		}

	}
}
