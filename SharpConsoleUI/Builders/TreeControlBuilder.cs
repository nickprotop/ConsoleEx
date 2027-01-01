// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using TreeNode = SharpConsoleUI.Controls.TreeNode;

namespace SharpConsoleUI.Builders;

/// <summary>
/// Fluent builder for tree controls
/// </summary>
public sealed class TreeControlBuilder : IControlBuilder<TreeControl>
{
	private readonly List<TreeNode> _rootNodes = new();
	private Color? _hoverBackgroundColor;
	private Color? _hoverForegroundColor;
	private bool? _hoverHighlighting;
	private Color? _disabledForegroundColor;
	private Color? _disabledBackgroundColor;
	private TreeGuide _guide = TreeGuide.Line;
	private string _indent = "  ";
	private string? _expandedIndicator;
	private string? _collapsedIndicator;
	private int? _maxVisibleItems;
	private Color? _backgroundColor;
	private Color? _foregroundColor;
	private Color _highlightBackgroundColor;
	private Color _highlightForegroundColor;
	private bool _explicitHighlightColors = false;
	private Themes.ColorRole _role = Themes.ColorRole.Default;
	private Themes.ThemeMode? _colorRoleMode;
	private bool _outline = false;
	private HorizontalAlignment _horizontalAlignment = HorizontalAlignment.Left;
	private VerticalAlignment _verticalAlignment = VerticalAlignment.Top;
	private Margin _margin = new(0, 0, 0, 0);
	private bool _visible = true;
	private bool _isEnabled = true;
	private int? _width;
	private int? _height;
	private StickyPosition _stickyPosition = StickyPosition.None;
	private ScrollbarVisibility _scrollbarVisibility = ScrollbarVisibility.Auto;
	private int _mouseWheelScrollSpeed = ControlDefaults.DefaultScrollWheelLines;
	private string? _name;
	private object? _tag;

	// Event handlers
	private EventHandler<TreeNodeEventArgs>? _nodeExpandCollapseHandler;
	private EventHandler<TreeNodeEventArgs>? _selectedNodeChangedHandler;
	private EventHandler? _gotFocusHandler;
	private EventHandler? _lostFocusHandler;
	private WindowEventHandler<TreeNodeEventArgs>? _nodeExpandCollapseWithWindowHandler;
	private WindowEventHandler<TreeNodeEventArgs>? _selectedNodeChangedWithWindowHandler;
	private WindowEventHandler<EventArgs>? _gotFocusWithWindowHandler;
	private WindowEventHandler<EventArgs>? _lostFocusWithWindowHandler;

	/// <summary>
	/// Adds a root node to the tree
	/// </summary>
	/// <param name="node">The node to add</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder AddRootNode(TreeNode node)
	{
		if (node != null)
			_rootNodes.Add(node);
		return this;
	}

	/// <summary>
	/// Adds a root node with the specified text
	/// </summary>
	/// <param name="text">The text for the node</param>
	/// <returns>The newly created node (for chaining node operations)</returns>
	public TreeNode AddRootNode(string text)
	{
		var node = new TreeNode(text);
		_rootNodes.Add(node);
		return node;
	}

	/// <summary>
	/// Adds multiple root nodes to the tree
	/// </summary>
	/// <param name="nodes">The nodes to add</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder AddRootNodes(params TreeNode[] nodes)
	{
		foreach (var node in nodes)
		{
			if (node != null)
				_rootNodes.Add(node);
		}
		return this;
	}

	/// <summary>
	/// Adds multiple root nodes to the tree
	/// </summary>
	/// <param name="nodes">The nodes to add</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder AddRootNodes(IEnumerable<TreeNode> nodes)
	{
		foreach (var node in nodes)
		{
			if (node != null)
				_rootNodes.Add(node);
		}
		return this;
	}

	/// <summary>
	/// Sets the tree guide style
	/// </summary>
	/// <param name="guide">The guide style</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithGuide(TreeGuide guide)
	{
		_guide = guide;
		return this;
	}

	/// <summary>
	/// Sets the indent string for each level
	/// </summary>
	/// <param name="indent">The indent string</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithIndent(string indent)
	{
		_indent = indent ?? "  ";
		return this;
	}

	/// <summary>
	/// Sets the text drawn in front of a node that has children, for each state.
	/// </summary>
	/// <param name="expanded">Indicator for an expanded node. Defaults to "[-] " when null.</param>
	/// <param name="collapsed">Indicator for a collapsed node. Defaults to "[+] " when null.</param>
	/// <returns>The builder for chaining</returns>
	/// <remarks>
	/// Both are set together because they must share a display width: that width is what node
	/// content is indented by and what a click on the expander is hit-tested against, so a
	/// mismatched pair makes the two states shift and the click target mis-aim. Prefer narrow
	/// glyphs - several obvious candidates (U+25BC, U+25B2) are East Asian Ambiguous and render
	/// 2-wide on some terminals, while their small forms (U+25BE, U+25B4) are reliably 1-wide.
	/// </remarks>
	public TreeControlBuilder WithExpanderIndicators(string? expanded, string? collapsed)
	{
		_expandedIndicator = expanded;
		_collapsedIndicator = collapsed;
		return this;
	}

	/// <summary>
	/// Sets the maximum number of visible items
	/// </summary>
	/// <param name="count">The maximum visible items</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithMaxVisibleItems(int count)
	{
		_maxVisibleItems = count;
		return this;
	}

	/// <summary>
	/// Sets the background and foreground colors
	/// </summary>
	/// <param name="foreground">The foreground color</param>
	/// <param name="background">The background color</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithColors(Color foreground, Color background)
	{
		_foregroundColor = foreground;
		_backgroundColor = background;
		return this;
	}

	/// <summary>
	/// Sets the background color
	/// </summary>
	/// <param name="color">The background color</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithBackgroundColor(Color color)
	{
		_backgroundColor = color;
		return this;
	}

	/// <summary>
	/// Sets the foreground color
	/// </summary>
	/// <param name="color">The foreground color</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithForegroundColor(Color color)
	{
		_foregroundColor = color;
		return this;
	}

	/// <summary>
	/// Sets the highlight colors for selected items
	/// </summary>
	/// <param name="foreground">The highlight foreground color</param>
	/// <param name="background">The highlight background color</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithHighlightColors(Color foreground, Color background)
	{
		_highlightForegroundColor = foreground;
		_highlightBackgroundColor = background;
		_explicitHighlightColors = true;
		return this;
	}

	/// <summary>
	/// Sets the control's semantic colour role (drives the selected-node accent colour).
	/// </summary>
	/// <param name="role">The semantic role determining the selection accent colour.</param>
	/// <param name="mode">Optional <see cref="Themes.ThemeMode"/> override for dark/light role-colour derivation. When null, the active theme's mode is used.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithColorRole(Themes.ColorRole role, Themes.ThemeMode? mode = null)
	{
		_role = role;
		_colorRoleMode = mode;
		return this;
	}

	/// <summary>
	/// Renders the role accent in outline style.
	/// </summary>
	/// <param name="outline">Whether to use outline style.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder Outline(bool outline = true)
	{
		_outline = outline;
		return this;
	}

	/// <summary>
	/// Sets the horizontal alignment
	/// </summary>
	/// <param name="alignment">The horizontal alignment</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithAlignment(HorizontalAlignment alignment)
	{
		_horizontalAlignment = alignment;
		return this;
	}

	/// <summary>
	/// Centers the tree horizontally
	/// </summary>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder Centered()
	{
		_horizontalAlignment = HorizontalAlignment.Center;
		return this;
	}

	/// <summary>
	/// Sets the vertical alignment
	/// </summary>
	/// <param name="alignment">The vertical alignment</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithVerticalAlignment(VerticalAlignment alignment)
	{
		_verticalAlignment = alignment;
		return this;
	}

	/// <summary>
	/// Sets the margin
	/// </summary>
	/// <param name="left">Left margin</param>
	/// <param name="top">Top margin</param>
	/// <param name="right">Right margin</param>
	/// <param name="bottom">Bottom margin</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithMargin(int left, int top, int right, int bottom)
	{
		_margin = new Margin(left, top, right, bottom);
		return this;
	}

	/// <summary>
	/// Sets uniform margin
	/// </summary>
	/// <param name="margin">The margin value for all sides</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithMargin(int margin)
	{
		_margin = new Margin(margin, margin, margin, margin);
		return this;
	}

	/// <summary>
	/// Sets the width
	/// </summary>
	/// <param name="width">The control width</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithWidth(int width)
	{
		_width = width;
		return this;
	}

	/// <summary>
	/// Sets the height
	/// </summary>
	/// <param name="height">The control height</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithHeight(int height)
	{
		_height = height;
		return this;
	}

	/// <summary>
	/// Sets the sticky position
	/// </summary>
	/// <param name="position">The sticky position</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithStickyPosition(StickyPosition position)
	{
		_stickyPosition = position;
		return this;
	}

	/// <summary>
	/// Sets the scrollbar visibility mode
	/// </summary>
	/// <param name="visibility">The scrollbar visibility mode</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithScrollbarVisibility(ScrollbarVisibility visibility)
	{
		_scrollbarVisibility = visibility;
		return this;
	}

	/// <summary>
	/// Sets the number of lines scrolled per mouse wheel notch.
	/// Default: <see cref="ControlDefaults.DefaultScrollWheelLines"/>.
	/// </summary>
	public TreeControlBuilder WithMouseWheelScrollSpeed(int speed)
	{
		_mouseWheelScrollSpeed = Math.Max(1, speed);
		return this;
	}

	/// <summary>
	/// Sets the visibility
	/// </summary>
	/// <param name="visible">Whether the control is visible</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder Visible(bool visible = true)
	{
		_visible = visible;
		return this;
	}

	/// <summary>
	/// Sets the enabled state
	/// </summary>
	/// <param name="enabled">Whether the control is enabled</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder Enabled(bool enabled = true)
	{
		_isEnabled = enabled;
		return this;
	}

	/// <summary>
	/// Disables the tree control
	/// </summary>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder Disabled()
	{
		_isEnabled = false;
		return this;
	}

	/// <summary>
	/// Sets the control name for lookup
	/// </summary>
	/// <param name="name">The control name</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithName(string name)
	{
		_name = name;
		return this;
	}

	/// <summary>
	/// Sets a tag object
	/// </summary>
	/// <param name="tag">The tag object</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithTag(object tag)
	{
		_tag = tag;
		return this;
	}

	/// <summary>
	/// Sets the node expand/collapse event handler
	/// </summary>
	/// <param name="handler">The event handler</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnNodeExpandCollapse(EventHandler<TreeNodeEventArgs> handler)
	{
		_nodeExpandCollapseHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the node expand/collapse event handler with window access
	/// </summary>
	/// <param name="handler">Handler that receives sender, event data, and window</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnNodeExpandCollapse(WindowEventHandler<TreeNodeEventArgs> handler)
	{
		_nodeExpandCollapseWithWindowHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the selected node changed event handler
	/// </summary>
	/// <param name="handler">The event handler</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnSelectedNodeChanged(EventHandler<TreeNodeEventArgs> handler)
	{
		_selectedNodeChangedHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the selected node changed event handler with window access
	/// </summary>
	/// <param name="handler">Handler that receives sender, event data, and window</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnSelectedNodeChanged(WindowEventHandler<TreeNodeEventArgs> handler)
	{
		_selectedNodeChangedWithWindowHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the got focus event handler
	/// </summary>
	/// <param name="handler">The event handler</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnGotFocus(EventHandler handler)
	{
		_gotFocusHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the got focus event handler with window access
	/// </summary>
	/// <param name="handler">Handler that receives sender, event data, and window</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnGotFocus(WindowEventHandler<EventArgs> handler)
	{
		_gotFocusWithWindowHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the lost focus event handler
	/// </summary>
	/// <param name="handler">The event handler</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnLostFocus(EventHandler handler)
	{
		_lostFocusHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the lost focus event handler with window access
	/// </summary>
	/// <param name="handler">Handler that receives sender, event data, and window</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder OnLostFocus(WindowEventHandler<EventArgs> handler)
	{
		_lostFocusWithWindowHandler = handler;
		return this;
	}

	/// <summary>
	/// Builds the tree control
	/// </summary>
	/// <returns>The configured tree control</returns>
	public TreeControl Build()
	{
		var tree = new TreeControl
		{
			Guide = _guide,
			Indent = _indent,
			ExpandedIndicator = _expandedIndicator ?? Configuration.ControlDefaults.TreeExpandedIndicator,
			CollapsedIndicator = _collapsedIndicator ?? Configuration.ControlDefaults.TreeCollapsedIndicator,
			MaxVisibleItems = _maxVisibleItems,
			HorizontalAlignment = _horizontalAlignment,
			VerticalAlignment = _verticalAlignment,
			Margin = _margin,
			Visible = _visible,
			IsEnabled = _isEnabled,
			Width = _width,
			Height = _height,
			StickyPosition = _stickyPosition,
			ScrollbarVisibility = _scrollbarVisibility,
			MouseWheelScrollSpeed = _mouseWheelScrollSpeed,
			Name = _name,
			Tag = _tag,
			ColorRole = _role,
			ColorRoleMode = _colorRoleMode,
			Outline = _outline
		};

		// Without a choice of the application the role or the theme decides.
		if (_explicitHighlightColors)
		{
			tree.HighlightBackgroundColor = _highlightBackgroundColor;
			tree.HighlightForegroundColor = _highlightForegroundColor;
		}

		// Set optional colors
		if (_backgroundColor.HasValue)
			tree.BackgroundColor = _backgroundColor.Value;
		if (_foregroundColor.HasValue)
			tree.ForegroundColor = _foregroundColor.Value;

		// Add root nodes
		foreach (var node in _rootNodes)
		{
			tree.AddRootNode(node);
		}

		// Attach standard event handlers
		if (_nodeExpandCollapseHandler != null)
			tree.NodeExpandCollapse += _nodeExpandCollapseHandler;
		if (_selectedNodeChangedHandler != null)
			tree.SelectedNodeChanged += _selectedNodeChangedHandler;
		if (_gotFocusHandler != null)
			tree.GotFocus += _gotFocusHandler;
		if (_lostFocusHandler != null)
			tree.LostFocus += _lostFocusHandler;

		// Attach window-aware event handlers
		if (_nodeExpandCollapseWithWindowHandler != null)
		{
			tree.NodeExpandCollapse += (sender, args) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_nodeExpandCollapseWithWindowHandler(sender, args, window);
			};
		}
		if (_selectedNodeChangedWithWindowHandler != null)
		{
			tree.SelectedNodeChanged += (sender, args) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_selectedNodeChangedWithWindowHandler(sender, args, window);
			};
		}
		if (_gotFocusWithWindowHandler != null)
		{
			tree.GotFocus += (sender, args) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_gotFocusWithWindowHandler(sender, args, window);
			};
		}
		if (_lostFocusWithWindowHandler != null)
		{
			tree.LostFocus += (sender, args) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_lostFocusWithWindowHandler(sender, args, window);
			};
		}

		BindingHelper.ApplyDeferredBindings(this, tree);
		tree.DisabledForegroundColor = _disabledForegroundColor;
		tree.DisabledBackgroundColor = _disabledBackgroundColor;

		tree.HoverBackgroundColor = _hoverBackgroundColor;
		tree.HoverForegroundColor = _hoverForegroundColor;
		if (_hoverHighlighting is { } hover) tree.HoverEnabled = hover;

		return tree;
	}

	/// <summary>
	/// Implicit conversion to TreeControl
	/// </summary>
	/// <param name="builder">The builder</param>
	/// <returns>The built tree control</returns>
	public static implicit operator TreeControl(TreeControlBuilder builder) => builder.Build();

	/// <summary>
	/// Sets the color of everything written in the control while it is disabled. Without it the theme decides.
	/// </summary>
	/// <param name="color">The text color.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithDisabledForegroundColor(Color color)
	{
		_disabledForegroundColor = color;
		return this;
	}

	/// <summary>
	/// Sets the background of the control while it is disabled. Without it the theme decides.
	/// </summary>
	/// <param name="color">The background color.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithDisabledBackgroundColor(Color color)
	{
		_disabledBackgroundColor = color;
		return this;
	}

	/// <summary>
	/// Sets the background of the node under the mouse. Without it the theme decides.
	/// </summary>
	/// <param name="color">The background color.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithHoverBackgroundColor(Color color)
	{
		_hoverBackgroundColor = color;
		return this;
	}

	/// <summary>
	/// Sets the text color of the node under the mouse. Without it the text stays readable by itself.
	/// </summary>
	/// <param name="color">The text color.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithHoverForegroundColor(Color color)
	{
		_hoverForegroundColor = color;
		return this;
	}

	/// <summary>
	/// Sets both colors of the node under the mouse.
	/// </summary>
	/// <param name="foregroundColor">The text color.</param>
	/// <param name="backgroundColor">The background color.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithHoverColors(Color foregroundColor, Color backgroundColor)
	{
		_hoverForegroundColor = foregroundColor;
		_hoverBackgroundColor = backgroundColor;
		return this;
	}

	/// <summary>
	/// Sets whether the node under the mouse lights up. It does by default.
	/// </summary>
	/// <param name="enabled">False to leave it as it is.</param>
	/// <returns>The builder for chaining</returns>
	public TreeControlBuilder WithHoverHighlighting(bool enabled = true)
	{
		_hoverHighlighting = enabled;
		return this;
	}
}
