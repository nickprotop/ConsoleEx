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
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A navigation view control with a left navigation pane and a right content area.
	/// Inspired by WinUI's NavigationView pattern, encapsulating nav item selection,
	/// content switching, and header updates into a single reusable control.
	/// </summary>
	public partial class NavigationView : BaseControl, IInteractiveControl,
		IFocusableControl, IMouseAwareControl, IContainer, IContainerControl,
		IFocusScope, IColorRoleableControl, IDisposesChildrenOnRemove, IPopupOwner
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

		private readonly HorizontalGridControl _grid;
		private readonly ColumnContainer _navColumn;
		private readonly ColumnContainer _contentColumn;
		private readonly MarkupControl _paneHeader;
		private readonly ScrollablePanelControl _navScrollPanel;
		private readonly MarkupControl _contentHeader;
		private readonly MarkupControl _contentSubtitle;
		private readonly ScrollablePanelControl _contentPanel;
		private IWindowControl _contentColumnBody = null!;

		private readonly HorizontalGridControl _contentHeaderGrid;
		private readonly ColumnContainer _contentHeaderTitleColumn;
		private readonly ColumnContainer _contentHeaderToolbarColumn;
		private readonly ToolbarControl _contentToolbar;

		private readonly List<NavigationItem> _items = new();
		private readonly List<MarkupControl> _itemControls = new();
		private readonly Dictionary<NavigationItem, Action<ScrollablePanelControl>> _contentFactories = new();
		private readonly Dictionary<NavigationItem, IWindowControl> _directContent = new();
		private readonly object _itemsLock = new();
		private IReadOnlyList<NavigationItem>? _cachedReadOnlyItems;

		private int _selectedIndex = -1;
		private NavigationItem? _litItem; // whose row shows the selection
		private NavigationItem? _pageItem; // whose page and title are showing
		private bool _panelHoldsPage; // the content panel was filled for an entry, not by the application

		// Configuration
		private int _navPaneWidth = ControlDefaults.DefaultNavigationViewPaneWidth;
		private string? _paneHeaderText;
		// Null = follow the active theme's menu-highlight background, so the selected row stays a
		// theme-consistent pair with SelectedItemForeground (which reads against this same surface).
		// An explicit set pins the value.
		private Color? _selectedItemBackground;
		// Null = follow the active theme (menu foreground / highlight foreground), so light themes get
		// readable dark text instead of a hardcoded white/grey that vanishes on a light surface.
		// An explicit set pins the value.
		private Color? _selectedItemForeground;
		private Color? _itemForeground;

		// What was last baked into the cached item markup: the resolved colors, and the room for an icon. When
		// the live values differ (first attach, a theme switch, a role), the render pass re-formats the items.
		private (Color Item, Color SelectedBackground, Color SelectedForeground, int CompactWidth)? _lastFormatted;
		private char _selectionIndicator = '▸';
		private BorderStyle _contentBorderStyle = BorderStyle.Rounded;
		private Color? _contentBorderColor;
		private Color? _contentBackgroundColor;
		private Padding _contentPadding = new Padding(1, 0, 1, 0);
		private bool _showContentHeader = true;

		// Responsive display mode
		private NavigationViewDisplayMode _paneDisplayMode = NavigationViewDisplayMode.Auto;
		private int _expandedThreshold = ControlDefaults.DefaultNavigationViewExpandedThreshold;
		private int _compactThreshold = ControlDefaults.DefaultNavigationViewCompactThreshold;
		private int _compactPaneWidth = ControlDefaults.DefaultNavigationViewCompactPaneWidth;
		private bool _animateTransitions = true;
		private NavigationViewDisplayMode _currentDisplayMode = NavigationViewDisplayMode.Expanded;
		private int _effectiveNavWidth;
		private int _lastKnownWidth;

		// IContainer properties
		private Color? _backgroundColorValue;
		// Null = follow the theme's WindowForegroundColor so a light theme gets dark text;
		// an explicit set pins the value. The public getter always returns a resolved Color.
		private Color? _foregroundColor;

		/// <summary>
		/// Initializes a new instance of the <see cref="NavigationView"/> class.
		/// </summary>
		public NavigationView()
		{
			_effectiveNavWidth = _navPaneWidth;

			_grid = new HorizontalGridControl();

			_navColumn = new ColumnContainer(_grid);
			_contentColumn = new ColumnContainer(_grid);

			_paneHeader = new MarkupControl(new List<string>());
			_paneHeader.Margin = new Margin(0, 1, 0, 0);

			_navScrollPanel = new ScrollablePanelControl
			{
				BorderStyle = BorderStyle.None,
				Padding = new Padding(0, 0, 0, 0),
				VerticalAlignment = VerticalAlignment.Fill,
				ForceReceiveFocus = true,
				// Arrow keys move the selected nav item (NavigationView handles them and
				// auto-scrolls to keep the selection visible) rather than scrolling the viewport.
				ArrowKeyScrolling = false
			};
			_navScrollPanel.VerticalScrollOffsetChanged += (_, _) => _hoverPart?.Clear(); // another entry is under the mouse now

			_contentHeader = new MarkupControl(new List<string>());
			_contentHeader.Margin = new Margin(0, 0, 0, 0);

			// The subtitle is a full-width row BELOW the header grid (not inside the title column), so a long
			// subtitle wraps at the whole pane width instead of the title-column width (which is reduced by the
			// toolbar column on the same row). Stretch so it fills the available width.
			_contentSubtitle = new MarkupControl(new List<string>())
			{
				HorizontalAlignment = HorizontalAlignment.Stretch
			};
			_contentSubtitle.Margin = new Margin(0, 0, 0, 0);

			_contentPanel = new ScrollablePanelControl
			{
				BorderStyle = _contentBorderStyle,
				Padding = _contentPadding,
				VerticalAlignment = VerticalAlignment.Fill
			};

			// Build content header grid (title on left, toolbar on right)
			_contentHeaderGrid = new HorizontalGridControl();
			_contentHeaderGrid.HorizontalAlignment = HorizontalAlignment.Stretch;
			_contentHeaderGrid.Margin = new Margin(0, 1, 0, 0);

			_contentHeaderTitleColumn = new ColumnContainer(_contentHeaderGrid);
			_contentHeaderToolbarColumn = new ColumnContainer(_contentHeaderGrid)
			{
				FlexFactor = 0  // Toolbar column sizes to content; title column takes remaining space
			};

			_contentHeaderTitleColumn.AddContent(_contentHeader);

			_contentToolbar = new ToolbarControl();
			_contentToolbar.HorizontalAlignment = HorizontalAlignment.Right;
			_contentToolbar.Visible = false;
			_contentHeaderToolbarColumn.AddContent(_contentToolbar);
			_contentHeaderToolbarColumn.Width = 0;

			_contentHeaderGrid.AddColumn(_contentHeaderTitleColumn);
			_contentHeaderGrid.AddColumn(_contentHeaderToolbarColumn);

			// Build column structure
			_navColumn.AddContent(_paneHeader);
			_navColumn.AddContent(_navScrollPanel);
			_contentColumn.AddContent(_contentHeaderGrid);
			_contentColumn.AddContent(_contentSubtitle);
			_contentColumn.AddContent(_contentPanel);
			_contentColumnBody = _contentPanel;

			_grid.AddColumn(_navColumn);
			_grid.AddColumn(_contentColumn);

			_grid.HorizontalAlignment = HorizontalAlignment.Stretch;
			_grid.VerticalAlignment = VerticalAlignment.Fill;

			// Wire content header click to open portal in Minimal mode —
			// only when clicking near the hamburger character (first few chars)
			_contentHeader.MouseClick += (_, args) =>
			{
				if (_currentDisplayMode == NavigationViewDisplayMode.Minimal
					&& args.Position.X < ControlDefaults.NavigationViewHamburgerClickWidth)
					OpenNavigationPortal();
			};

			// Wire pane header click to open portal in Compact mode
			_paneHeader.MouseClick += (_, _) =>
			{
				if (_currentDisplayMode == NavigationViewDisplayMode.Compact)
					OpenNavigationPortal();
			};

			SyncInternalControls();
		}

		/// <summary>
		/// Gets the internal grid control for layout integration.
		/// </summary>
		internal HorizontalGridControl InternalGrid => _grid;

		/// <summary>
		/// Gets the nav scroll panel (left pane). Exposed internal for tests.
		/// </summary>
		internal ScrollablePanelControl NavScrollPanel => _navScrollPanel;

		#region IFocusScope Implementation

		/// <inheritdoc/>
		/// <remarks>NavigationView ignores SavedFocus — it always delegates to child panels.</remarks>
		public IFocusableControl? SavedFocus { get; set; }

		/// <inheritdoc/>
		public IFocusableControl? GetInitialFocus(bool backward) =>
			backward
				? (ShowsContentPanel ? _contentPanel.GetInitialFocus(true) : ContentStop(backward: true) ?? _navScrollPanel)
				: _navScrollPanel; // Forward: enter nav pane (scroll mode) first

		/// <inheritdoc/>
		public IFocusableControl? GetNextFocus(IFocusableControl current, bool backward)
		{
			bool hasToolbar = _contentToolbar.Visible;

			if (!backward)
			{
				if (ReferenceEquals(current, _navScrollPanel))
					return hasToolbar ? _contentToolbar : ContentStop(backward: false);
				if (hasToolbar && ReferenceEquals(current, _contentToolbar))
					return ContentStop(backward: false);
				if (IsContentBody(current))
					return _navScrollPanel; // wrap back to nav pane
			}
			else
			{
				if (IsContentBody(current))
					return hasToolbar ? _contentToolbar : _navScrollPanel;
				if (hasToolbar && ReferenceEquals(current, _contentToolbar))
					return _navScrollPanel;
				if (ReferenceEquals(current, _navScrollPanel))
					return null; // exit NavigationView backward
			}
			return null;
		}

		/// <summary>
		/// Returns true if the given control lives anywhere inside the nav pane (recursive).
		/// </summary>
		internal bool IsInNavPane(IFocusableControl control) =>
			ReferenceEquals(control, _navScrollPanel) || ContainsDescendant(_navScrollPanel, control);

		/// <summary>
		/// Returns true if the given control lives anywhere inside the content pane (recursive).
		/// </summary>
		internal bool IsInContentPane(IFocusableControl control) =>
			ReferenceEquals(control, _contentColumnBody)
			|| (_contentColumnBody is IContainerControl body && ContainsDescendant(body, control));

		/// <summary>Whether the built-in panel is mounted, rather than a control an item supplied.</summary>
		private bool ShowsContentPanel => ReferenceEquals(_contentColumnBody, _contentPanel);

		/// <summary>Whether focus on <paramref name="control"/> leaves the content pane when it moves on.</summary>
		private bool IsContentBody(IFocusableControl control) =>
			ShowsContentPanel ? ReferenceEquals(control, _contentPanel) : IsInContentPane(control);

		/// <summary>What focus lands on when it enters the content pane, or null when the page takes none.</summary>
		private IFocusableControl? ContentStop(bool backward) => _contentColumnBody switch
		{
			_ when ShowsContentPanel => _contentPanel,
			IFocusableControl { CanReceiveFocus: true } page => page,
			IFocusScope page => page.GetInitialFocus(backward),
			_ => null
		};

		private static bool ContainsDescendant(IContainerControl container, IWindowControl target)
		{
			foreach (var child in container.GetChildren())
			{
				if (ReferenceEquals(child, target)) return true;
				if (child is IContainerControl nested && ContainsDescendant(nested, target)) return true;
			}
			return false;
		}

		#endregion

		#region Configuration Properties

		/// <summary>
		/// Gets or sets the width of the left navigation pane in characters.
		/// </summary>
		public int NavPaneWidth
		{
			get => _navPaneWidth;
			set
			{
				if (SetProperty(ref _navPaneWidth, Math.Max(ControlDefaults.MinNavigationViewPaneWidth, value)))
				{
					if (_currentDisplayMode == NavigationViewDisplayMode.Expanded)
						_effectiveNavWidth = _navPaneWidth;
					SyncInternalControls();
				}
			}
		}

		/// <summary>
		/// Gets or sets the markup text shown as the navigation pane header.
		/// </summary>
		public string? PaneHeader
		{
			get => _paneHeaderText;
			set { if (SetProperty(ref _paneHeaderText, value)) UpdatePaneHeaderForMode(_currentDisplayMode); }
		}

		/// <summary>
		/// Gets or sets the background color for the selected navigation item.
		/// </summary>
		public Color SelectedItemBackground
		{
			// Unset → theme menu-highlight background so the selection follows the theme; explicit set pins it.
			get => _selectedItemBackground
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, ColorRoleState.Normal, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.MenuDropdownHighlightBackgroundColor
				?? new Color(
					ControlDefaults.NavigationViewSelectedBgR,
					ControlDefaults.NavigationViewSelectedBgG,
					ControlDefaults.NavigationViewSelectedBgB);
			set { if (SetAppearance(ref _selectedItemBackground, value)) RefreshAllItemMarkup(); }
		}

		/// <summary>
		/// Gets or sets the foreground color for the selected navigation item.
		/// </summary>
		public Color SelectedItemForeground
		{
			// Unset → theme highlight foreground, or a color guaranteed readable on the RESOLVED
			// selection background (so the bg/fg pair always has contrast). Explicit set pins it.
			get => _selectedItemForeground
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, ColorRoleState.Normal, mode: ColorRoleMode)
				?? Container?.GetConsoleWindowSystem?.Theme?.MenuDropdownHighlightForegroundColor
				?? PaletteColors.ReadableOn(SelectedItemBackground);
			set { if (SetAppearance(ref _selectedItemForeground, value)) RefreshAllItemMarkup(); }
		}

		/// <summary>
		/// Gets or sets the foreground color for unselected navigation items.
		/// </summary>
		public Color ItemForeground
		{
			// Unset → theme menu foreground so a light theme yields dark, readable text; explicit set pins it.
			get => _itemForeground
				?? Container?.GetConsoleWindowSystem?.Theme?.MenuDropdownForegroundColor
				?? ForegroundColor;
			set { if (SetAppearance(ref _itemForeground, value)) RefreshAllItemMarkup(); }
		}

		/// <summary>
		/// Gets or sets the character used as the selection indicator prefix.
		/// </summary>
		public char SelectionIndicator
		{
			get => _selectionIndicator;
			set { if (SetProperty(ref _selectionIndicator, value)) RefreshAllItemMarkup(); }
		}

		/// <summary>
		/// Gets or sets the border style for the content panel.
		/// </summary>
		public BorderStyle ContentBorderStyle
		{
			get => _contentBorderStyle;
			set { if (SetProperty(ref _contentBorderStyle, value)) SyncInternalControls(); }
		}

		/// <summary>
		/// Gets or sets the border color for the content panel.
		/// </summary>
		public Color? ContentBorderColor
		{
			get => _contentBorderColor;
			set { if (SetAppearance(ref _contentBorderColor, value)) SyncInternalControls(); }
		}

		/// <summary>
		/// Gets or sets the background color for the content panel.
		/// </summary>
		public Color? ContentBackgroundColor
		{
			get => _contentBackgroundColor;
			set { if (SetAppearance(ref _contentBackgroundColor, value)) SyncInternalControls(); }
		}

		/// <summary>
		/// Gets or sets the padding inside the content panel.
		/// </summary>
		public Padding ContentPadding
		{
			get => _contentPadding;
			set { if (SetProperty(ref _contentPadding, value)) SyncInternalControls(); }
		}

		/// <summary>
		/// Gets or sets the space around the whole content side: the header, the toolbar and the content.
		/// </summary>
		/// <remarks>
		/// Zero by default, which leaves the header right beside the navigation pane.
		/// <see cref="ContentPadding"/> is the space inside the content panel.
		/// </remarks>
		public Margin ContentMargin
		{
			get => _contentColumn.Margin;
			set
			{
				if (_contentColumn.Margin.Equals(value)) return;
				_contentColumn.Margin = value;
				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Gets or sets whether the content header (title + subtitle) is shown.
		/// </summary>
		public bool ShowContentHeader
		{
			get => _showContentHeader;
			set
			{
				if (_showContentHeader == value) return;
				_showContentHeader = value;
				_contentHeaderGrid.Visible = value;
				_contentSubtitle.Visible = value;
				UpdateContentHeaderForMode(); // it was not kept up to date while it was hidden
				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Gets the content panel for direct access.
		/// </summary>
		public ScrollablePanelControl ContentPanel => _contentPanel;

		#endregion

		#region Responsive Display Mode Properties

		/// <summary>
		/// Gets or sets the pane display mode. When set to <see cref="NavigationViewDisplayMode.Auto"/>,
		/// the mode is resolved based on available width and configured thresholds.
		/// </summary>
		public NavigationViewDisplayMode PaneDisplayMode
		{
			get => _paneDisplayMode;
			set
			{
				if (_paneDisplayMode == value) return;
				_paneDisplayMode = value;
				OnPropertyChanged();
				// Re-evaluate mode with current width
				if (_lastKnownWidth > 0)
					CheckAndApplyDisplayMode(_lastKnownWidth);
				else if (value != NavigationViewDisplayMode.Auto)
					ApplyDisplayMode(value);
			}
		}

		/// <summary>
		/// Gets or sets the width threshold at or above which Auto mode resolves to Expanded.
		/// </summary>
		public int ExpandedThreshold
		{
			get => _expandedThreshold;
			set { if (SetProperty(ref _expandedThreshold, value) && _lastKnownWidth > 0) CheckAndApplyDisplayMode(_lastKnownWidth); }
		}

		/// <summary>
		/// Gets or sets the width threshold at or above which Auto mode resolves to Compact.
		/// Below this threshold, Auto resolves to Minimal.
		/// </summary>
		public int CompactThreshold
		{
			get => _compactThreshold;
			set { if (SetProperty(ref _compactThreshold, value) && _lastKnownWidth > 0) CheckAndApplyDisplayMode(_lastKnownWidth); }
		}

		/// <summary>
		/// Gets or sets the width of the navigation pane in Compact display mode.
		/// </summary>
		public int CompactPaneWidth
		{
			get => _compactPaneWidth;
			set
			{
				if (SetProperty(ref _compactPaneWidth, value) && _currentDisplayMode == NavigationViewDisplayMode.Compact)
				{
					_effectiveNavWidth = value;
					SyncInternalControls();
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>
		/// Gets or sets whether width transitions are animated.
		/// </summary>
		public bool AnimateTransitions
		{
			get => _animateTransitions;
			set => SetProperty(ref _animateTransitions, value);
		}

		/// <summary>
		/// Gets the currently resolved display mode (never <see cref="NavigationViewDisplayMode.Auto"/>).
		/// </summary>
		public NavigationViewDisplayMode CurrentDisplayMode => _currentDisplayMode;

		#endregion

		#region Events

		/// <summary>
		/// Raised when the resolved display mode changes.
		/// </summary>
		public event EventHandler<NavigationViewDisplayMode>? DisplayModeChanged;

		/// <summary>Async counterpart of <see cref="DisplayModeChanged"/>.</summary>
		public event Core.AsyncEventHandler<NavigationViewDisplayMode>? DisplayModeChangedAsync;

		/// <summary>
		/// Raised before the selected item changes. Can be canceled.
		/// </summary>
		public event EventHandler<NavigationItemChangingEventArgs>? SelectedItemChanging;

		/// <summary>
		/// Raised after the selected item has changed.
		/// </summary>
		public event EventHandler<NavigationItemChangedEventArgs>? SelectedItemChanged;

		/// <summary>Async counterpart of <see cref="SelectedItemChanged"/>.</summary>
		public event Core.AsyncEventHandler<NavigationItemChangedEventArgs>? SelectedItemChangedAsync;

		/// <summary>
		/// Raised when the selected item is invoked (Enter/Space key or double-click on already-selected item).
		/// </summary>
		public event EventHandler<NavigationItemChangedEventArgs>? ItemInvoked;

		/// <summary>Async counterpart of <see cref="ItemInvoked"/>.</summary>
		public event Core.AsyncEventHandler<NavigationItemChangedEventArgs>? ItemInvokedAsync;

		#endregion

		#region IContainer Implementation

		/// <inheritdoc/>
		public Color BackgroundColor
		{
			get => _backgroundColorValue ?? Color.Transparent;
			set => SetAppearance(ref _backgroundColorValue, (Color?)value);
		}

		/// <inheritdoc/>
		public Color ForegroundColor
		{
			// Unset → resolve from the theme's window foreground so a theme switch (e.g. to a light
			// theme) recolors the nav text instead of leaving it stale-white. An explicit set pins it.
			get => ColorResolver.ResolveForeground(_foregroundColor, Container);
			set => SetAppearance(ref _foregroundColor, (Color?)value);
		}

		/// <inheritdoc/>
		public ConsoleWindowSystem? GetConsoleWindowSystem => Container?.GetConsoleWindowSystem;

		/// <inheritdoc/>
		public void Invalidate(Invalidation work, IWindowControl? callerControl = null)
		{
			Container?.Invalidate(work, callerControl ?? this);
		}

		/// <summary>
		/// Compatibility overload preserving the previous parameterless signature; equivalent to
		/// <c>Invalidate(Invalidation.Relayout)</c>. Declared here because this type's own
		/// <see cref="Invalidate(Invalidation, IWindowControl?)"/> hides the inherited overloads.
		/// </summary>
		public new void Invalidate() => Invalidate(Invalidation.Relayout);

		/// <summary>
		/// Compatibility overload preserving the previous boolean signature: <c>true</c> maps to
		/// <see cref="Invalidation.Relayout"/>, <c>false</c> to <see cref="Invalidation.Repaint"/>.
		/// </summary>
		/// <param name="redrawAll"><c>true</c> for a full re-layout, <c>false</c> for an appearance-only repaint.</param>
		public new void Invalidate(bool redrawAll) => Invalidate(redrawAll ? Invalidation.Relayout : Invalidation.Repaint);

		/// <inheritdoc/>
		public int? GetVisibleHeightForControl(IWindowControl control)
		{
			return Container?.GetVisibleHeightForControl(control);
		}

		#endregion

		#region IContainerControl Implementation

		/// <inheritdoc/>
		public IReadOnlyList<IWindowControl> GetChildren()
		{
			return new IWindowControl[] { _grid };
		}

		#endregion

		#region IWindowControl Overrides

		/// <inheritdoc/>
		public override IContainer? Container
		{
			get => base.Container;
			set
			{
				base.Container = value;
				_grid.Container = this;
			}
		}

		/// <inheritdoc/>
		public override int? ContentWidth =>
			(Width ?? _grid.ContentWidth) + Margin.Left + Margin.Right;

		/// <inheritdoc/>
		public override System.Drawing.Size GetLogicalContentSize()
		{
			int width = (Width ?? _grid.GetLogicalContentSize().Width) + Margin.Left + Margin.Right;
			int height = _grid.GetLogicalContentSize().Height + Margin.Top + Margin.Bottom;
			return new System.Drawing.Size(width, height);
		}

		/// <summary>
		/// Gets or sets whether removing this container from its window or parent also disposes everything
		/// inside it, nested containers included. By default its children stay in it, alive.
		/// </summary>
		public bool DisposeChildrenOnRemove
		{
			get => _disposeChildrenOnRemove;
			set => SetOption(ref _disposeChildrenOnRemove, value);
		}

		private bool _disposeChildrenOnRemove;

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			_widthAnimation?.Cancel();
			_widthAnimation = null;
			_portalPreviousFocus = null; // it is going away with the view
			CloseNavigationPortal();

			_grid.Dispose();
			if (ControlRemoval.KeepsChildren) return;

			// Whatever is not mounted at the moment is not in the grid. Disposing twice is harmless.
			_contentPanel.Dispose();
			foreach (var page in _directContent.Values)
				page.Dispose();
		}

		#endregion

		#region Content Toolbar

		/// <summary>
		/// Gets the content toolbar control for direct access.
		/// </summary>
		public ToolbarControl ContentToolbar => _contentToolbar;

		/// <summary>
		/// Adds a control to the content toolbar.
		/// </summary>
		public void AddContentToolbarItem(IWindowControl item)
		{
			_contentToolbar.AddItem(item);
			SyncToolbarVisibility();
		}

		/// <summary>
		/// Adds a button to the content toolbar with an optional click handler.
		/// </summary>
		public ButtonControl AddContentToolbarButton(string text, EventHandler<ButtonControl>? onClick = null)
		{
			var button = new ButtonControl { Text = text };
			if (onClick != null)
				button.Click += onClick;
			_contentToolbar.AddItem(button);
			SyncToolbarVisibility();
			return button;
		}

		/// <summary>
		/// Adds a vertical separator to the content toolbar.
		/// </summary>
		public void AddContentToolbarSeparator()
		{
			_contentToolbar.AddItem(new SeparatorControl());
			SyncToolbarVisibility();
		}

		/// <summary>
		/// Removes an item from the content toolbar.
		/// </summary>
		public void RemoveContentToolbarItem(IWindowControl item)
		{
			_contentToolbar.RemoveItem(item);
			SyncToolbarVisibility();
		}

		/// <summary>
		/// Clears all items from the content toolbar.
		/// </summary>
		public void ClearContentToolbar()
		{
			_contentToolbar.Clear();
			SyncToolbarVisibility();
		}

		private void SyncToolbarVisibility()
		{
			bool hasItems = _contentToolbar.Items.Any();
			_contentToolbar.Visible = hasItems;
			_contentHeaderToolbarColumn.Width = hasItems ? null : 0;
			Invalidate(Invalidation.Relayout);
		}

		#endregion

		#region Internal Helpers

		private void SyncInternalControls()
		{
			// Don't override nav column width during animation — the animation
			// controls _navColumn.Width directly via onUpdate callbacks.
			if (!_isAnimatingWidth)
				_navColumn.Width = _effectiveNavWidth;

			_contentPanel.BorderStyle = _contentBorderStyle;
			_contentPanel.Padding = _contentPadding;

			if (_contentBorderColor.HasValue)
				_contentPanel.BorderColor = _contentBorderColor;
			if (_contentBackgroundColor.HasValue)
				_contentPanel.BackgroundColor = _contentBackgroundColor.Value;
		}

		#endregion

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);
			base.DescribeState(w);

			int count;
			lock (_itemsLock) { count = _items.Count; }

			w.Selection(SelectedIndex, count);
			w.Text(StateVocabulary.Shorten(SelectedItem?.Text));
		}

	}
}
