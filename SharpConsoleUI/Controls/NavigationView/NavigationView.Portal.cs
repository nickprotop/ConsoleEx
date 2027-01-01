// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	public partial class NavigationView
	{
		private bool _isPortalOpen;
		private NavigationPopup? _portalContent;
		private ScrollablePanelControl? _popupPanel;
		private LayoutNode? _portalNode;
		private Window? _portalWindow; // remembered: a view being removed can no longer find it
		private IFocusableControl? _portalPreviousFocus;

		// The rows of the popup, in the order of the items, and the one the keys are on
		private readonly List<(NavigationItem Item, MarkupControl Row)> _popupRows = new();
		private NavigationItem? _popupCurrent;
		private (int Left, int Top) _popupBurger;

		#region Portal Lifecycle

		/// <summary>
		/// Gets whether the navigation portal overlay is currently open.
		/// </summary>
		public bool IsPortalOpen => _isPortalOpen;

		/// <summary>
		/// Opens the navigation portal overlay for Minimal and Compact mode.
		/// Creates a full-height overlay anchored to the left edge containing the full nav list.
		/// </summary>
		internal void OpenNavigationPortal()
		{
			if (_isPortalOpen || !IsEnabled) return;

			var window = this.GetParentWindow();
			if (window == null) return;

			// Save current focus so we can restore it when portal closes
			_portalPreviousFocus = window.FocusManager.FocusedControl;

			_portalContent = new NavigationPopup
			{
				PortalBounds = PopupBounds(),
				DismissOnOutsideClick = true,
				BorderStyle = null
			};

			_popupPanel = new ScrollablePanelControl
			{
				BorderStyle = BorderStyle.None,
				Padding = new Padding(0, 0, 0, 0),
				VerticalAlignment = VerticalAlignment.Fill,
				ArrowKeyScrolling = false // the arrows move from entry to entry
			};
			_popupPanel.VerticalScrollOffsetChanged += (_, _) => _hover.Clear();
			_portalContent.AddChild(_popupPanel);

			_isPortalOpen = true;
			_popupBurger = BurgerPosition();
			lock (_itemsLock) { _popupCurrent = CurrentRow(); }
			RefreshPopup();

			// Focus the scroll panel so wheel events work immediately without requiring a click first.
			_portalContent.SetFocusOnFirstChild();
			window.FocusManager.SetFocus(_popupPanel, FocusReason.Programmatic);

			_portalContent.DismissRequested += (_, _) => CloseNavigationPortal();
			window.PreviewKeyPressed += OnPopupKey;

			_portalNode = window.CreatePortal(this, _portalContent);
			_portalWindow = window;
			window.PopupOwners.Add(this);
			ScrollPopupToCurrent();
			Invalidate(Invalidation.Relayout);
		}

		void IPopupOwner.ClosePopup() => CloseNavigationPortal();

		/// <summary>
		/// Closes the navigation portal overlay and cleans up references.
		/// </summary>
		internal void CloseNavigationPortal()
		{
			if (!_isPortalOpen) return;

			var window = _portalWindow;
			if (window != null)
			{
				window.PopupOwners.Remove(this);
				window.PreviewKeyPressed -= OnPopupKey;
				if (_portalNode != null && _portalContent != null)
					window.RemovePortal(this, _portalNode);
			}

			_portalContent = null;
			_popupPanel = null;
			_popupRows.Clear();
			_popupCurrent = null;
			_hover.Clear();
			_portalNode = null;
			_portalWindow = null;
			_isPortalOpen = false;

			// Restore focus to whatever had it before the portal opened
			if (_portalPreviousFocus != null)
			{
				window?.FocusManager.SetFocus(_portalPreviousFocus, FocusReason.Programmatic);
				_portalPreviousFocus = null;
			}

			Invalidate(Invalidation.Relayout);
		}

		#endregion

		#region Popup Rows

		/// <summary>From the left edge, full height, as wide as the expanded pane and its edge, but inside the view.</summary>
		private System.Drawing.Rectangle PopupBounds() => new(ActualX, ActualY,
			Math.Min(_navPaneWidth + NavigationPopup.EdgeWidth, Math.Max(1, ActualWidth)), ActualHeight);

		private void SyncPopupBounds()
		{
			if (_portalContent == null) return;
			var bounds = PopupBounds();
			if (_portalContent.PortalBounds != bounds) _portalContent.PortalBounds = bounds;
		}

		/// <summary>Brings the open popup in line with the items: which there are, which show, and how they look.</summary>
		private void RefreshPopup()
		{
			if (_portalContent == null || _popupPanel == null) return;

			lock (_itemsLock)
			{
				_portalContent.BackgroundColor = PopupBackground();
				_portalContent.EdgeColor = Container?.GetConsoleWindowSystem?.Theme?.InactiveBorderForegroundColor ?? ItemForeground;

				if (!_popupRows.Select(row => row.Item).SequenceEqual(_items)) BuildPopupRows();
				if (_popupCurrent != null && !_items.Contains(_popupCurrent)) _popupCurrent = CurrentRow();
				if (_popupCurrent is { ParentHeader: { IsExpanded: false } header }) _popupCurrent = header;

				foreach (var (item, row) in _popupRows)
				{
					row.Visible = IsItemVisible(item);
					row.SetContent(new List<string> { FormatNavEntry(item, ReferenceEquals(item, _popupCurrent)) });
				}
			}
		}

		private void RefreshPopupRow(NavigationItem item)
		{
			foreach (var (rowItem, row) in _popupRows)
				if (ReferenceEquals(rowItem, item)) row.SetContent(new List<string> { FormatNavEntry(item, ReferenceEquals(item, _popupCurrent)) });
		}

		private void BuildPopupRows()
		{
			_popupPanel!.ClearContents();
			_popupRows.Clear();

			_popupPanel.AddControl(BuildPopupHeader());

			foreach (var item in _items)
			{
				var row = new MarkupControl(new List<string>()) { Wrap = false };
				row.MouseClick += (_, _) => InvokePopupRow(item);
				TrackHover(row, item);
				_popupPanel.AddControl(row);
				_popupRows.Add((item, row));
			}
		}

		/// <summary>The hamburger in the place it had before, to close the popup again, and the pane header beside it.</summary>
		private MarkupControl BuildPopupHeader()
		{
			var (left, top) = _popupBurger;
			var burger = $"{new string(' ', left)}{ControlDefaults.NavigationViewHamburgerChar}";
			var title = _paneHeaderText ?? string.Empty;
			if (!Parsing.MarkupParser.Remove(title).StartsWith(' ')) title = " " + title;

			var header = new MarkupControl(new List<string> { $"[bold {Rgb(ItemForeground)}]{burger}[/]{title}", "" })
			{
				Wrap = false,
				Margin = new Margin(0, top, 0, 0),
				StickyPosition = StickyPosition.Top // it stays when a long list scrolls
			};
			header.MouseClick += (_, args) =>
			{
				if (args.Position.X < left + ControlDefaults.NavigationViewHamburgerClickWidth) CloseNavigationPortal();
			};
			return header;
		}

		/// <summary>Where the hamburger is in the view: in the pane when it is compact, else in front of the title.</summary>
		private (int Left, int Top) BurgerPosition()
		{
			bool inPane = _currentDisplayMode == NavigationViewDisplayMode.Compact;
			var holder = inPane ? _paneHeader : _contentHeader;
			int indent = inPane ? Math.Max(0, (CompactRowWidth - 1) / 2) : 0;
			return (Math.Max(0, holder.ActualX + holder.Margin.Left + indent - ActualX),
				Math.Max(0, holder.ActualY + holder.Margin.Top - ActualY));
		}

		/// <summary>A solid background, because the page is below. The one the item colors are made for.</summary>
		private Color PopupBackground()
		{
			var below = this.GetParentWindow()?.BackgroundColor ?? Color.Black;
			var color = _backgroundColorValue
				?? (_itemForeground == null ? Container?.GetConsoleWindowSystem?.Theme?.MenuDropdownBackgroundColor : null)
				?? below;
			return color.A == byte.MaxValue ? color : Color.Blend(color, Color.Blend(below, Color.Black));
		}

		/// <summary>What a click or Enter does: a header opens or closes, an item is selected and the popup closes.</summary>
		private void InvokePopupRow(NavigationItem item)
		{
			if (item.ItemType == NavigationItemType.Header)
			{
				_popupCurrent = item;
				ToggleHeaderExpanded(item);
			}
			else if (IsSelectable(item))
			{
				CloseNavigationPortal();
				SelectItem(item);
			}
		}

		#endregion

		#region Popup Keys

		private void OnPopupKey(object? sender, KeyPressedEventArgs e)
		{
			_hover.Clear(); // the keyboard took over, until the mouse moves
			if (e.KeyInfo.Modifiers != 0) return;
			var current = _popupCurrent;
			switch (e.KeyInfo.Key)
			{
				case ConsoleKey.Escape:
				case ConsoleKey.Tab:
					CloseNavigationPortal();
					break;
				case ConsoleKey.UpArrow:
					MovePopup(-1, fromEnd: false);
					break;
				case ConsoleKey.DownArrow:
					MovePopup(1, fromEnd: false);
					break;
				case ConsoleKey.Home:
					MovePopup(1, fromEnd: true);
					break;
				case ConsoleKey.End:
					MovePopup(-1, fromEnd: true);
					break;
				case ConsoleKey.Enter:
				case ConsoleKey.Spacebar:
					if (current != null) InvokePopupRow(current);
					break;
				case ConsoleKey.LeftArrow:
					if (current is { ItemType: NavigationItemType.Header, IsExpanded: true }) ToggleHeaderExpanded(current);
					else if (current?.ParentHeader is { } parent) SetPopupCurrent(parent);
					break;
				case ConsoleKey.RightArrow:
					if (current is { ItemType: NavigationItemType.Header, IsExpanded: false }) ToggleHeaderExpanded(current);
					break;
				default:
					return;
			}
			e.Handled = true;
		}

		/// <summary>Moves to the next entry in a direction, or to the first one when it starts from an end.</summary>
		private void MovePopup(int direction, bool fromEnd)
		{
			NavigationItem? next = null;
			lock (_itemsLock)
			{
				int at = _popupCurrent != null ? _items.IndexOf(_popupCurrent) : -1;
				if (fromEnd || at < 0) at = direction > 0 ? -1 : _items.Count;
				for (int i = at + direction; i >= 0 && i < _items.Count && next == null; i += direction)
				{
					var item = _items[i];
					if (IsItemVisible(item) && (item.ItemType == NavigationItemType.Header || IsSelectable(item))) next = item;
				}
			}
			if (next != null) SetPopupCurrent(next);
		}

		private void SetPopupCurrent(NavigationItem item)
		{
			_popupCurrent = item;
			RefreshPopup();
			ScrollPopupToCurrent();
		}

		private void ScrollPopupToCurrent()
		{
			foreach (var (item, row) in _popupRows)
				if (ReferenceEquals(item, _popupCurrent)) _popupPanel?.ScrollChildIntoView(row);
		}

		#endregion
	}
}
