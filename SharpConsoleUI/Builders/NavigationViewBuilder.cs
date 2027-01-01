// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Events;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Builders;

/// <summary>
/// Fluent builder for configuring items under a navigation header.
/// </summary>
public sealed class NavigationHeaderBuilder
{
	internal string Text { get; }
	internal Color? HeaderColor { get; private set; }
	internal readonly List<(NavigationItem item, Action<ScrollablePanelControl>? content, IWindowControl? directContent)> Items = new();

	internal NavigationHeaderBuilder(string text)
	{
		Text = text;
	}

	/// <summary>
	/// Sets the header color.
	/// </summary>
	public NavigationHeaderBuilder WithColor(Color color)
	{
		HeaderColor = color;
		return this;
	}

	/// <summary>
	/// Adds a child item under this header.
	/// </summary>
	public NavigationHeaderBuilder AddItem(string text, string? icon = null,
		string? subtitle = null, Action<ScrollablePanelControl>? content = null)
	{
		Items.Add((new NavigationItem(text, icon, subtitle), content, null));
		return this;
	}

	/// <summary>
	/// Adds a child item under this header.
	/// </summary>
	public NavigationHeaderBuilder AddItem(NavigationItem item, Action<ScrollablePanelControl>? content = null)
	{
		Items.Add((item, content, null));
		return this;
	}

	/// <summary>
	/// Adds a child item under this header whose page content is hosted directly via the given control,
	/// bypassing the built-in scrollable content panel (so a fill root fills the content area).
	/// </summary>
	public NavigationHeaderBuilder AddItem(string text, IWindowControl content,
		string? icon = null, string? subtitle = null)
	{
		Items.Add((new NavigationItem(text, icon, subtitle), null, content));
		return this;
	}

	/// <summary>
	/// Adds a child item under this header whose page content is hosted directly via the given control,
	/// bypassing the built-in scrollable content panel (so a fill root fills the content area).
	/// </summary>
	public NavigationHeaderBuilder AddItem(NavigationItem item, IWindowControl content)
	{
		Items.Add((item, null, content));
		return this;
	}
}

/// <summary>
/// Fluent builder for NavigationView controls.
/// </summary>
public sealed class NavigationViewBuilder : IControlBuilder<NavigationView>
{
	private readonly NavigationView _control = new();

	// Pending entries can be flat items or header groups
	private interface IPendingEntry { }
	private sealed class PendingItem : IPendingEntry
	{
		public NavigationItem Item { get; init; } = null!;
		public Action<ScrollablePanelControl>? Content { get; init; }
		public IWindowControl? DirectContent { get; init; }
	}
	private sealed class PendingHeader : IPendingEntry
	{
		public NavigationHeaderBuilder Builder { get; init; } = null!;
	}

	private readonly List<IPendingEntry> _pendingEntries = new();
	private int _initialSelectedIndex = 0;

	private HorizontalAlignment _alignment = HorizontalAlignment.Left;
	private VerticalAlignment _verticalAlignment = VerticalAlignment.Top;
	private Margin _margin = new(0, 0, 0, 0);
	private bool _visible = true;
	private string? _name;
	private object? _tag;
	private StickyPosition _stickyPosition = StickyPosition.None;

	#region Item Methods

	/// <summary>
	/// Adds a navigation item with optional content factory.
	/// </summary>
	public NavigationViewBuilder AddItem(string text, string? icon = null,
		string? subtitle = null, Action<ScrollablePanelControl>? content = null)
	{
		_pendingEntries.Add(new PendingItem
		{
			Item = new NavigationItem(text, icon, subtitle),
			Content = content
		});
		return this;
	}

	/// <summary>
	/// Adds a navigation item with optional content factory.
	/// </summary>
	public NavigationViewBuilder AddItem(NavigationItem item, Action<ScrollablePanelControl>? content = null)
	{
		_pendingEntries.Add(new PendingItem { Item = item, Content = content });
		return this;
	}

	/// <summary>
	/// Adds a navigation item whose page content is hosted directly via the given control, bypassing the
	/// built-in scrollable content panel — so a fill page root (e.g. a GridControl with
	/// VerticalAlignment.Fill) occupies the whole content area instead of collapsing inside the panel.
	/// </summary>
	public NavigationViewBuilder AddItem(string text, IWindowControl content,
		string? icon = null, string? subtitle = null)
	{
		_pendingEntries.Add(new PendingItem
		{
			Item = new NavigationItem(text, icon, subtitle),
			DirectContent = content
		});
		return this;
	}

	/// <summary>
	/// Adds a navigation item whose page content is hosted directly via the given control, bypassing the
	/// built-in scrollable content panel (so a fill page root fills the whole content area).
	/// </summary>
	public NavigationViewBuilder AddItem(NavigationItem item, IWindowControl content)
	{
		_pendingEntries.Add(new PendingItem { Item = item, DirectContent = content });
		return this;
	}

	/// <summary>
	/// Adds a header with child items configured via the nested builder.
	/// </summary>
	public NavigationViewBuilder AddHeader(string text, Action<NavigationHeaderBuilder> configure)
	{
		var builder = new NavigationHeaderBuilder(text);
		configure(builder);
		_pendingEntries.Add(new PendingHeader { Builder = builder });
		return this;
	}

	/// <summary>
	/// Adds a header with the specified color and child items.
	/// </summary>
	public NavigationViewBuilder AddHeader(string text, Color color, Action<NavigationHeaderBuilder> configure)
	{
		var builder = new NavigationHeaderBuilder(text);
		builder.WithColor(color);
		configure(builder);
		_pendingEntries.Add(new PendingHeader { Builder = builder });
		return this;
	}

	/// <summary>
	/// Sets the initially selected item index.
	/// </summary>
	public NavigationViewBuilder WithSelectedIndex(int index)
	{
		_initialSelectedIndex = index;
		return this;
	}

	#endregion

	#region Nav Pane Config

	/// <summary>
	/// Sets the width of the navigation pane.
	/// </summary>
	public NavigationViewBuilder WithNavWidth(int width)
	{
		_control.NavPaneWidth = width;
		return this;
	}

	/// <summary>
	/// Sets the pane header markup text.
	/// </summary>
	public NavigationViewBuilder WithPaneHeader(string markup)
	{
		_control.PaneHeader = markup;
		return this;
	}

	/// <summary>
	/// Sets the colors for the selected navigation item.
	/// </summary>
	public NavigationViewBuilder WithSelectedColors(Color foreground, Color background)
	{
		_control.SelectedItemForeground = foreground;
		_control.SelectedItemBackground = background;
		return this;
	}

	/// <summary>
	/// Sets the selection indicator character.
	/// </summary>
	public NavigationViewBuilder WithSelectionIndicator(char indicator)
	{
		_control.SelectionIndicator = indicator;
		return this;
	}

	#endregion

	#region Responsive Display Mode

	/// <summary>
	/// Sets the pane display mode.
	/// </summary>
	public NavigationViewBuilder WithPaneDisplayMode(NavigationViewDisplayMode mode)
	{
		_control.PaneDisplayMode = mode;
		return this;
	}

	/// <summary>
	/// Sets the width threshold at or above which Auto mode resolves to Expanded.
	/// </summary>
	public NavigationViewBuilder WithExpandedThreshold(int threshold)
	{
		_control.ExpandedThreshold = threshold;
		return this;
	}

	/// <summary>
	/// Sets the width threshold at or above which Auto mode resolves to Compact.
	/// </summary>
	public NavigationViewBuilder WithCompactThreshold(int threshold)
	{
		_control.CompactThreshold = threshold;
		return this;
	}

	/// <summary>
	/// Sets the width of the navigation pane in Compact display mode.
	/// </summary>
	public NavigationViewBuilder WithCompactPaneWidth(int width)
	{
		_control.CompactPaneWidth = width;
		return this;
	}

	/// <summary>
	/// Sets whether width transitions are animated.
	/// </summary>
	public NavigationViewBuilder WithAnimateTransitions(bool animate)
	{
		_control.AnimateTransitions = animate;
		return this;
	}

	#endregion

	private Action<ToolbarControl>? _contentToolbarConfigure;

	#region Content Pane Config

	/// <summary>
	/// Sets the content panel border style.
	/// </summary>
	public NavigationViewBuilder WithContentBorder(BorderStyle style)
	{
		_control.ContentBorderStyle = style;
		return this;
	}

	/// <summary>
	/// Sets the content panel border color.
	/// </summary>
	public NavigationViewBuilder WithContentBorderColor(Color color)
	{
		_control.ContentBorderColor = color;
		return this;
	}

	/// <summary>
	/// Sets the content panel background color.
	/// </summary>
	public NavigationViewBuilder WithContentBackground(Color color)
	{
		_control.ContentBackgroundColor = color;
		return this;
	}

	/// <summary>
	/// Sets the content panel padding.
	/// </summary>
	public NavigationViewBuilder WithContentPadding(int left, int top, int right, int bottom)
	{
		_control.ContentPadding = new Padding(left, top, right, bottom);
		return this;
	}

	/// <summary>
	/// Sets the space around the whole content side: the header, the toolbar and the content.
	/// </summary>
	/// <param name="left">Columns between the navigation pane and the content side.</param>
	/// <param name="top">Rows above the header.</param>
	/// <param name="right">Columns after the content side.</param>
	/// <param name="bottom">Rows below the content.</param>
	/// <returns>The builder for chaining.</returns>
	public NavigationViewBuilder WithContentMargin(int left, int top, int right, int bottom)
	{
		_control.ContentMargin = new Margin(left, top, right, bottom);
		return this;
	}

	/// <summary>
	/// Sets whether to show the content header.
	/// </summary>
	public NavigationViewBuilder WithContentHeader(bool show)
	{
		_control.ShowContentHeader = show;
		return this;
	}

	/// <summary>
	/// Configures the content toolbar in the header area.
	/// </summary>
	public NavigationViewBuilder WithContentToolbar(Action<ToolbarControl> configure)
	{
		_contentToolbarConfigure = configure;
		return this;
	}

	#endregion

	#region Events

	/// <summary>
	/// Attaches a handler for the SelectedItemChanged event.
	/// </summary>
	public NavigationViewBuilder OnSelectedItemChanged(EventHandler<NavigationItemChangedEventArgs> handler)
	{
		_control.SelectedItemChanged += handler;
		return this;
	}

	/// <summary>
	/// Attaches a handler for the SelectedItemChanging event.
	/// </summary>
	public NavigationViewBuilder OnSelectedItemChanging(EventHandler<NavigationItemChangingEventArgs> handler)
	{
		_control.SelectedItemChanging += handler;
		return this;
	}

	#endregion

	#region Standard Properties

	/// <summary>
	/// Sets the horizontal alignment.
	/// </summary>
	public NavigationViewBuilder WithAlignment(HorizontalAlignment alignment)
	{
		_alignment = alignment;
		return this;
	}

	/// <summary>
	/// Sets the vertical alignment.
	/// </summary>
	public NavigationViewBuilder WithVerticalAlignment(VerticalAlignment alignment)
	{
		_verticalAlignment = alignment;
		return this;
	}

	/// <summary>
	/// Makes the control fill the available vertical space.
	/// </summary>
	public NavigationViewBuilder Fill()
	{
		_verticalAlignment = VerticalAlignment.Fill;
		return this;
	}

	/// <summary>
	/// Sets the margin.
	/// </summary>
	public NavigationViewBuilder WithMargin(int left, int top, int right, int bottom)
	{
		_margin = new Margin(left, top, right, bottom);
		return this;
	}

	/// <summary>
	/// Sets the margin.
	/// </summary>
	public NavigationViewBuilder WithMargin(Margin margin)
	{
		_margin = margin;
		return this;
	}

	/// <summary>
	/// Sets the visibility.
	/// </summary>
	public NavigationViewBuilder Visible(bool visible = true)
	{
		_visible = visible;
		return this;
	}

	/// <summary>
	/// Sets the control name.
	/// </summary>
	public NavigationViewBuilder WithName(string name)
	{
		_name = name;
		return this;
	}

	/// <summary>Sets the control's semantic colour role, which tints the selected nav item accent.</summary>
	/// <param name="role">The semantic role determining the selected item's colours.</param>
	/// <param name="mode">Optional <see cref="Themes.ThemeMode"/> override for dark/light role-colour derivation. When null, the active theme's mode is used.</param>
	public NavigationViewBuilder WithColorRole(Themes.ColorRole role, Themes.ThemeMode? mode = null)
	{
		_control.ColorRole = role;
		_control.ColorRoleMode = mode;
		return this;
	}

	/// <summary>Renders the selected nav item in outline style (role colour on text, surface fill).</summary>
	/// <param name="outline">Whether to use outline style.</param>
	public NavigationViewBuilder Outline(bool outline = true)
	{
		_control.Outline = outline;
		return this;
	}

	/// <summary>
	/// Sets a tag object.
	/// </summary>
	public NavigationViewBuilder WithTag(object tag)
	{
		_tag = tag;
		return this;
	}

	/// <summary>
	/// Sets the sticky position.
	/// </summary>
	public NavigationViewBuilder WithStickyPosition(StickyPosition position)
	{
		_stickyPosition = position;
		return this;
	}

	/// <summary>
	/// Sets the width.
	/// </summary>
	public NavigationViewBuilder WithWidth(int width)
	{
		_control.Width = width;
		return this;
	}

	#endregion

	/// <summary>
	/// Builds the NavigationView control.
	/// </summary>
	public NavigationView Build()
	{
		_control.HorizontalAlignment = _alignment;
		_control.VerticalAlignment = _verticalAlignment;
		_control.Margin = _margin;
		_control.Visible = _visible;
		_control.Name = _name;
		_control.Tag = _tag;
		_control.StickyPosition = _stickyPosition;

		// Process pending entries (flat items + header groups)
		foreach (var entry in _pendingEntries)
		{
			if (entry is PendingItem pi)
			{
				_control.AddItem(pi.Item);
				if (pi.DirectContent != null)
					_control.SetItemContent(pi.Item, pi.DirectContent);
				else if (pi.Content != null)
					_control.SetItemContent(pi.Item, pi.Content);
			}
			else if (entry is PendingHeader ph)
			{
				var header = _control.AddHeader(ph.Builder.Text, ph.Builder.HeaderColor);
				foreach (var (childItem, childContent, childDirectContent) in ph.Builder.Items)
				{
					var child = _control.AddItemToHeader(header, childItem.Text, childItem.Icon, childItem.Subtitle);
					child.Tag = childItem.Tag;
					child.IsEnabled = childItem.IsEnabled;
					if (childDirectContent != null)
						_control.SetItemContent(child, childDirectContent);
					else if (childContent != null)
						_control.SetItemContent(child, childContent);
				}
			}
		}

		// Configure content toolbar
		if (_contentToolbarConfigure != null)
		{
			_contentToolbarConfigure(_control.ContentToolbar);
			_control.ContentToolbar.Visible = _control.ContentToolbar.Items.Any();
		}

		// Set initial selection (count only selectable items)
		int selectableCount = 0;
		foreach (var entry in _pendingEntries)
		{
			if (entry is PendingItem) selectableCount++;
			else if (entry is PendingHeader ph) selectableCount += ph.Builder.Items.Count;
		}

		if (_initialSelectedIndex >= 0 && _initialSelectedIndex < selectableCount)
		{
			// Find the Nth selectable item
			int seen = 0;
			for (int i = 0; i < _control.Items.Count; i++)
			{
				if (_control.Items[i].IsEnabled && _control.Items[i].ItemType == NavigationItemType.Item)
				{
					if (seen == _initialSelectedIndex)
					{
						_control.SelectedIndex = i;
						break;
					}
					seen++;
				}
			}
		}

		BindingHelper.ApplyDeferredBindings(this, _control);
		return _control;
	}

	/// <summary>
	/// Implicit conversion to NavigationView.
	/// </summary>
	public static implicit operator NavigationView(NavigationViewBuilder builder) => builder.Build();

	/// <summary>Sets whether an entry lights up under the mouse. It does by default.</summary>
	public NavigationViewBuilder WithHoverHighlighting(bool enabled = true)
	{
		_control.HoverEnabled = enabled;
		return this;
	}

	/// <summary>Sets the background of an entry under the mouse. Without it the theme decides.</summary>
	public NavigationViewBuilder WithHoverBackgroundColor(Color color)
	{
		_control.HoverBackgroundColor = color;
		return this;
	}

	/// <summary>Sets the text color of an entry under the mouse. Without it the text stays readable by itself.</summary>
	public NavigationViewBuilder WithHoverForegroundColor(Color color)
	{
		_control.HoverForegroundColor = color;
		return this;
	}

	/// <summary>Sets both colors of an entry under the mouse.</summary>
	public NavigationViewBuilder WithHoverColors(Color foregroundColor, Color backgroundColor)
	{
		_control.HoverForegroundColor = foregroundColor;
		_control.HoverBackgroundColor = backgroundColor;
		return this;
	}
}
