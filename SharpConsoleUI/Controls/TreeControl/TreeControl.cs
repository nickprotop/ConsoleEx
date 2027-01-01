// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Drawing;
using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Sub-region gesture ownership for <see cref="TreeControl"/> mouse handling. A fresh Button1 press
	/// hit-tests one of these regions and captures it; every subsequent resent press/drag routes to the
	/// captured region without re-hit-testing (SGR re-sends Button1Pressed on motion).
	/// </summary>
	internal enum TreeGestureRegion
	{
		/// <summary>
		/// No region. Must stay first so <c>default(TreeGestureRegion)</c> is never a real region:
		/// <see cref="Helpers.MouseGestureCapture{TRegion}.Route"/> returns <c>default</c> together
		/// with <see cref="Helpers.GesturePhase.None"/> for an uncaptured bare click, and a region
		/// worth 0 would make that read as a genuine hit.
		/// </summary>
		None = 0,

		/// <summary>The vertical scrollbar column.</summary>
		Scrollbar,

		/// <summary>The tree node area.</summary>
		Content
	}

	/// <summary>
	/// A hierarchical tree control that displays nodes in a collapsible tree structure with keyboard navigation.
	/// </summary>
	public partial class TreeControl : BaseControl, IFocusRows, IInteractiveControl, IFocusableControl, IMouseAwareControl, IColorRoleableControl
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

		private readonly List<TreeNode> _rootNodes = new();
		private Color? _backgroundColorValue;
		private Color? _highlightBackgroundColorValue;
		private Color? _highlightForegroundColorValue;
		private int? _calculatedMaxVisibleItems;
		private List<TreeNode> _flattenedNodes = new();

		// Thread-safety: _rootNodes and _flattenedNodes may be modified from background threads
		// while the render loop reads from the main thread.
		private readonly object _treeLock = new();

		/// <summary>Held by a node while it changes its children, which this control walks to draw.</summary>
		internal object SyncRoot => _treeLock;
		private Color? _foregroundColorValue;
		private TreeGuide _guide = TreeGuide.Line;
		private int? _height;
		private string _indent = ControlDefaults.DefaultTreeIndent;
		private bool _isEnabled = true;

		// Local selection state
		private int _selectedIndex = 0;
		private int _scrollOffset = 0;
		private int _mouseWheelScrollSpeed = ControlDefaults.DefaultScrollWheelLines;

		// Scrollbar state
		private ScrollbarVisibility _scrollbarVisibility = ScrollbarVisibility.Auto;

		// Mouse gesture capture: a fresh Button1 press captures one sub-region; every subsequent
		// resent press/drag routes to it without re-hit-testing (SGR re-sends Button1Pressed on
		// motion). Replaces the former _isScrollbarDragging latch, which released only on
		// Button1Released and could leak a captured drag into content when the pointer left the bar.
		private readonly MouseGestureCapture<TreeGestureRegion> _gesture = new();
		private bool _thumbDragging = false;
		private int _scrollbarDragStartY;
		private int _scrollbarDragStartOffset;

		// Mouse interaction state
		private HoverPart<TreeNode>? _hoverPart;
		private HoverPart<TreeNode> _hover => _hoverPart ??= new HoverPart<TreeNode>(this);
		private bool _hoverEnabled = true;
		private int? _maxVisibleItems;
		private bool _selectOnRightClick = false;
		private TreeNode? _lastRightClickedNode;
		private readonly object _clickLock = new object();

		// Performance: Cache for expensive text measurement operations
		private readonly TextMeasurementCache _textMeasurementCache = new(Parsing.MarkupParser.StripLength);

		// Pooled StringBuilder to avoid per-node allocations during tree prefix building
		private readonly System.Text.StringBuilder _prefixBuilder = new();

		// Read-only helpers
		private int CurrentSelectedIndex => _selectedIndex;
		private int CurrentScrollOffset => _scrollOffset;

		/// <summary>
		/// Initializes a new instance of the TreeControl class.
		/// </summary>
		public TreeControl()
		{
		}

		// Helper to get cached text length (expensive operation)
		private int GetCachedTextLength(string text)
		{
			return _textMeasurementCache.GetCachedLength(text);
		}

		internal bool ShouldShowScrollbar(int totalItems, int visibleItems)
		{
			return _scrollbarVisibility switch
			{
				ScrollbarVisibility.Always => true,
				ScrollbarVisibility.Never => false,
				_ => totalItems > visibleItems
			};
		}

		/// <summary>
		/// Gets the actual rendered width in characters.
		/// </summary>
		public override int? ContentWidth
		{
			get
			{
				List<TreeNode> snapshot;
				lock (_treeLock) { snapshot = _flattenedNodes.ToList(); }

				if (snapshot.Count == 0) return Margin.Left + Margin.Right;

				return WidestNode(snapshot, " [[-]]") + Margin.Left + Margin.Right;
			}
		}

		/// <summary>
		/// Gets or sets the background color of the tree control.
		/// </summary>
		public Color? BackgroundColor
		{
			get => _backgroundColorValue;
			set => SetAppearance(ref _backgroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the foreground color of the tree control.
		/// </summary>
		public Color ForegroundColor
		{
			get => _foregroundColorValue ?? Container?.GetConsoleWindowSystem?.Theme?.WindowForegroundColor ?? Color.White;
			set => SetAppearance(ref _foregroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the tree guide style used for drawing the tree structure.
		/// </summary>
		public TreeGuide Guide
		{
			get => _guide;
			set => SetProperty(ref _guide, value);
		}

		/// <inheritdoc/>
		public bool HasFocus
		{
			get => ComputeHasFocus();
		}

		/// <summary>
		/// Gets or sets the explicit height of the control.
		/// If null, control height is based on content until available height.
		/// </summary>
		public override int? Height
		{
			get => _height;
			set => SetProperty(ref _height, value, v => v.HasValue ? Math.Max(0, v.Value) : v);
		}

		/// <summary>
		/// Gets or sets the background color for highlighted items
		/// </summary>
		public Color? HighlightBackgroundColor
		{
			get => _highlightBackgroundColorValue;
			set => SetAppearance(ref _highlightBackgroundColorValue, (Color?)value);
		}

		/// <summary>White, or what can be read on the selection when white cannot.</summary>
		private Color TextOnSelection
		{
			get
			{
				Color selection = Color.Blend(
					ColorResolver.ResolveTreeSelectionBackground(_highlightBackgroundColorValue, Container), ColorResolver.SurfaceBehind(this));
				return PaletteColors.ContrastRatio(Color.White, selection) >= PaletteColors.TextContrast
					? Color.White : PaletteColors.TextOnFill(selection);
			}
		}

		/// <summary>
		/// Gets or sets the foreground color for highlighted items
		/// </summary>
		public Color HighlightForegroundColor
		{
			get => _highlightForegroundColorValue
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, mode: ColorRoleMode)
				?? TextOnSelection;
			set => SetAppearance(ref _highlightForegroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the indent string for each level
		/// </summary>
		public string Indent
		{
			get => _indent;
			set => SetProperty(ref _indent, value);
		}

		/// <summary>
		/// Gets or sets whether the tree control is enabled and can be interacted with.
		/// </summary>
		public bool IsEnabled
		{
			get => _isEnabled;
			set => SetAppearance(ref _isEnabled, value);
		}

		/// <summary>
		/// Resolves the scrollbar thumb/track colors via the shared <see cref="ScrollbarPaletteResolver"/>,
		/// so Tree follows the same theme cascade (and unfocused/disabled dimming) as every other
		/// scrollbar-bearing control, instead of the hardcoded Cyan1/Grey it used to paint regardless
		/// of the active theme.
		/// </summary>
		internal ScrollbarPalette ResolveScrollbarPalette()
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
		/// Gets or sets the maximum number of items to display at once.
		/// If null, shows as many as will fit in available height.
		/// </summary>
		public int? MaxVisibleItems
		{
			get => _maxVisibleItems;
			set => SetProperty(ref _maxVisibleItems, value);
		}

		/// <summary>
		/// Gets or sets whether a right-click selects the node under the mouse cursor
		/// before firing the <see cref="MouseRightClick"/> event.
		/// Default: false (preserves backward compatibility).
		/// </summary>
		public bool SelectOnRightClick
		{
			get => _selectOnRightClick;
			set => SetOption(ref _selectOnRightClick, value);
		}

		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>
		/// Gets or sets the background of the node under the mouse. Null, the default, takes the color role, else the
		/// theme, else a tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of the node under the mouse. Null, the default, keeps its text readable on
		/// <see cref="HoverBackgroundColor"/>.
		/// </summary>
		public Color? HoverForegroundColor
		{
			get => _hoverForegroundColor;
			set => SetAppearance(ref _hoverForegroundColor, value);
		}

		/// <summary>
		/// Gets or sets whether mouse hover highlighting is enabled. Default: true.
		/// </summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets the node that was under the cursor during the most recent right-click.
		/// Set before <see cref="MouseRightClick"/> fires, regardless of <see cref="SelectOnRightClick"/>.
		/// </summary>
		public TreeNode? LastRightClickedNode => _lastRightClickedNode;

		/// <inheritdoc/>
		public ScrollbarVisibility ScrollbarVisibility
		{
			get => _scrollbarVisibility;
			set => SetProperty(ref _scrollbarVisibility, value);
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
		/// Event that fires when a tree node is expanded or collapsed.
		/// </summary>
		public event EventHandler<TreeNodeEventArgs>? NodeExpandCollapse;

		/// <summary>Async counterpart of <see cref="NodeExpandCollapse"/>.</summary>
		public event Core.AsyncEventHandler<TreeNodeEventArgs>? NodeExpandCollapseAsync;

		/// <summary>
		/// Event that fires when the selected node changes.
		/// </summary>
		public event EventHandler<TreeNodeEventArgs>? SelectedNodeChanged;

		/// <summary>Async counterpart of <see cref="SelectedNodeChanged"/>.</summary>
		public event Core.AsyncEventHandler<TreeNodeEventArgs>? SelectedNodeChangedAsync;

		/// <summary>
		/// Event that fires when a node is activated (double-clicked or Enter pressed on a leaf node).
		/// </summary>
		public event EventHandler<TreeNodeEventArgs>? NodeActivated;

		/// <summary>Async counterpart of <see cref="NodeActivated"/>.</summary>
		public event Core.AsyncEventHandler<TreeNodeEventArgs>? NodeActivatedAsync;

		/// <summary>
		/// Gets the collection of root nodes in the tree.
		/// </summary>
		public ReadOnlyCollection<TreeNode> RootNodes { get { lock (_treeLock) { return _rootNodes.ToList().AsReadOnly(); } } }

		/// <summary>
		/// Gets or sets the currently selected node index in the flattened nodes list.
		/// </summary>
		public int SelectedIndex
		{
			get => CurrentSelectedIndex;
			set
			{
				TreeNodeEventArgs? eventArgs = null;
				lock (_treeLock)
				{
					if (_flattenedNodes.Count > 0)
					{
						int newValue = Math.Max(0, Math.Min(value, _flattenedNodes.Count - 1));
						int currentSel = CurrentSelectedIndex;
						if (currentSel != newValue)
						{
							int oldIndex = _selectedIndex;
							_selectedIndex = newValue;
							OnPropertyChanged();
							if (oldIndex != _selectedIndex)
							{
								var selectedNode = _selectedIndex >= 0 && _selectedIndex < _flattenedNodes.Count ? _flattenedNodes[_selectedIndex] : null;
								eventArgs = new TreeNodeEventArgs(selectedNode);
							}
							EnsureSelectedItemVisible();
							Invalidate(Invalidation.Relayout);
						}
					}
				}
				if (eventArgs != null) Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, eventArgs, Container?.GetConsoleWindowSystem?.LogService);
			}
		}

		/// <summary>
		/// Gets the currently selected node.
		/// </summary>
		public TreeNode? SelectedNode
		{
			get
			{
				lock (_treeLock)
				{
					int idx = CurrentSelectedIndex;
					return _flattenedNodes.Count > 0 && idx >= 0 && idx < _flattenedNodes.Count
						? _flattenedNodes[idx]
						: null;
				}
			}
		}

		/// <summary>
		/// Adds a root node to the tree control.
		/// </summary>
		/// <param name="node">The node to add.</param>
		public void AddRootNode(TreeNode node)
		{
			if (node == null)
				return;

			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				// Attach the whole subtree to this control. Done directly (not via
				// OnNodeStructureChanged) because this method already flattens + invalidates;
				// routing through OnNodeStructureChanged would double the work.
				node.SetOwnerRecursive(this);
				_rootNodes.Add(node);
				ListAddedNode(_rootNodes, parent: null);
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Adds a root node with the specified text.
		/// </summary>
		/// <param name="text">Text for the new node.</param>
		/// <returns>The newly created node.</returns>
		public TreeNode AddRootNode(string text)
		{
			var node = new TreeNode(text);
			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				node.SetOwnerRecursive(this);
				_rootNodes.Add(node);
				ListAddedNode(_rootNodes, parent: null);
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
			Invalidate(Invalidation.Relayout);
			return node;
		}

		/// <summary>
		/// Called by an owned <see cref="TreeNode"/> when its child collection changes
		/// (child added, removed, or cleared) via direct node mutation. Rebuilds the flattened
		/// cache and requests a relayout so the consumer does not have to call
		/// <c>Invalidate()</c> manually.
		/// </summary>
		/// <remarks>
		/// Mirrors <see cref="AddRootNode(TreeNode)"/>'s discipline: <see cref="UpdateFlattenedNodes"/>
		/// runs inside <c>_treeLock</c>; <c>Container?.Invalidate</c> (lock-free) runs outside it.
		/// </remarks>
		/// <param name="addedTo">The node that got a new last child, or null for any other change.</param>
		internal void OnNodeStructureChanged(TreeNode? addedTo = null)
		{
			// Re-entrancy guard: if this thread already holds _treeLock, the control is performing
			// its own mutation (e.g. AddRootNode, CollapseAll) and will flatten + invalidate itself.
			// Only genuine external/consumer mutations (which do not hold the lock) reach here to act.
			if (System.Threading.Monitor.IsEntered(_treeLock))
				return;

			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				if (addedTo != null)
					ListAddedNode(addedTo.ChildList, addedTo);
				else
					UpdateFlattenedNodes();
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Called by an owned <see cref="TreeNode"/> when one of its properties changes.
		/// Expansion changes (<see cref="TreeNode.IsExpanded"/>) alter the visible/flattened set,
		/// so they re-flatten and request a relayout; appearance-only properties (text, colour, tag)
		/// keep the same node count and only request a repaint.
		/// </summary>
		/// <param name="propertyName">The name of the property that changed.</param>
		internal void OnNodePropertyChanged(string? propertyName)
		{
			// Re-entrancy guard: control-internal mutations (interactive expand/collapse,
			// ExpandAll/CollapseAll, EnsureNodeVisible) set node properties while holding _treeLock
			// and handle flatten + invalidate themselves. Skip those; act only on external mutations.
			if (System.Threading.Monitor.IsEntered(_treeLock))
				return;

			if (propertyName == nameof(TreeNode.IsExpanded))
			{
				_deferredSelectionChanged = null;
				lock (_treeLock)
				{
					UpdateFlattenedNodes();
				}
				if (_deferredSelectionChanged != null)
					Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
				Invalidate(Invalidation.Relayout);
			}
			else
			{
				// Text/colour/tag: same node count, no re-flatten needed.
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Clears all nodes from the tree.
		/// </summary>
		public void Clear()
		{
			bool fireEvent = false;
			lock (_treeLock)
			{
				// Detach all subtrees from this control before dropping them.
				foreach (var root in _rootNodes)
					root.SetOwnerRecursive(null);
				_rootNodes.Clear();
				_flattenedNodes.Clear();
				_textMeasurementCache.InvalidateCache(); // Clear cache when tree cleared

				// Clear state via services (single source of truth)
				int oldIndex = _selectedIndex;
				_selectedIndex = -1;
				fireEvent = oldIndex != _selectedIndex;
				_scrollOffset = 0;
			}

			if (fireEvent) Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, new TreeNodeEventArgs(null), Container?.GetConsoleWindowSystem?.LogService);
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Collapses all nodes in the tree.
		/// </summary>
		public void CollapseAll()
		{
			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				CollapseNodes(_rootNodes);
				UpdateFlattenedNodes();
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
			Invalidate(Invalidation.Relayout);
		}

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			// Clear all event handlers to prevent memory leaks
			NodeExpandCollapse = null;
			NodeExpandCollapseAsync = null;
			SelectedNodeChanged = null;
			SelectedNodeChangedAsync = null;
			NodeActivated = null;
			NodeActivatedAsync = null;
			MouseClick = null;
			MouseDoubleClick = null;
			MouseRightClick = null;
			MouseEnter = null;
			MouseLeave = null;
			MouseMove = null;

			// Clear collections and cache under lock
			lock (_treeLock)
			{
				_rootNodes.Clear();
				_flattenedNodes.Clear();
				_textMeasurementCache.InvalidateCache();
			}
		}

		/// <summary>
		/// Ensures a node is visible by expanding all its parent nodes.
		/// </summary>
		/// <param name="targetNode">The node to make visible.</param>
		/// <returns>True if the node was found and made visible, false otherwise.</returns>
		public bool EnsureNodeVisible(TreeNode targetNode)
		{
			if (targetNode == null)
				return false;

			bool result = false;
			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				// Try to find the node and its path in the tree
				var path = new Stack<TreeNode>();
				if (FindNodePath(targetNode, _rootNodes, path))
				{
					// Expand all parent nodes
					while (path.Count > 0)
					{
						var node = path.Pop();
						node.IsExpanded = true;
					}

					UpdateFlattenedNodes();
					Invalidate(Invalidation.Relayout);
					result = true;
				}
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);

			return result;
		}

		/// <summary>
		/// Expands all nodes in the tree.
		/// </summary>
		public void ExpandAll()
		{
			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				ExpandNodes(_rootNodes);
				UpdateFlattenedNodes();
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Finds a node by its associated tag object.
		/// </summary>
		/// <param name="tag">The tag object to search for.</param>
		/// <returns>The first node found with matching tag, or null if not found.</returns>
		public TreeNode? FindNodeByTag(object tag)
		{
			if (tag == null)
				return null;

			lock (_treeLock)
			{
				return FindNodeByTagRecursive(tag, _rootNodes);
			}
		}

		/// <summary>
		/// Finds a node by its text content (exact match).
		/// </summary>
		/// <param name="text">The text to search for.</param>
		/// <param name="searchRoot">Optional root to search from; searches all nodes if null.</param>
		/// <returns>The first node found with matching text, or null if not found.</returns>
		public TreeNode? FindNodeByText(string text, TreeNode? searchRoot = null)
		{
			if (string.IsNullOrEmpty(text))
				return null;

			if (searchRoot != null)
			{
				// Search within a specific node and its children
				if (searchRoot.Text == text)
					return searchRoot;

				foreach (var child in searchRoot.Children)
				{
					var found = FindNodeByText(text, child);
					if (found != null)
						return found;
				}
				return null;
			}
			else
			{
				lock (_treeLock)
				{
					// Search all nodes
					foreach (var node in _rootNodes)
					{
						var found = FindNodeByText(text, node);
						if (found != null)
							return found;
					}
				}
				return null;
			}
		}

		/// <inheritdoc/>
		public override System.Drawing.Size GetLogicalContentSize()
		{
			System.Drawing.Size size;
			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				UpdateFlattenedNodes();
				int width = ContentWidth ?? 0;
				int height = _flattenedNodes.Count + Margin.Top + Margin.Bottom;
				size = new System.Drawing.Size(width, height);
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
			return size;
		}

		/// <summary>
		/// Removes a root node from the tree.
		/// </summary>
		/// <param name="node">The node to remove.</param>
		/// <returns>True if the node was found and removed, false otherwise.</returns>
		public bool RemoveRootNode(TreeNode node)
		{
			if (node == null)
				return false;

			bool result;
			_deferredSelectionChanged = null;
			lock (_treeLock)
			{
				if (!_rootNodes.Contains(node))
					return false;

				result = _rootNodes.Remove(node);
				if (result)
				{
					node.SetOwnerRecursive(null);
					UpdateFlattenedNodes();
				}
			}
			if (_deferredSelectionChanged != null)
				Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, _deferredSelectionChanged, Container?.GetConsoleWindowSystem?.LogService);
			if (result)
			{
				Invalidate(Invalidation.Relayout);
			}
			return result;
		}

		/// <summary>
		/// Selects a specific node in the tree.
		/// </summary>
		/// <param name="node">The node to select.</param>
		/// <returns>True if the node was found and selected, false otherwise.</returns>
		public bool SelectNode(TreeNode node)
		{
			if (node == null)
				return false;

			TreeNodeEventArgs? eventArgs = null;
			bool result = false;

			lock (_treeLock)
			{
				// Make sure the node is in our flattened list (which means it's visible)
				int index = _flattenedNodes.IndexOf(node);
				if (index >= 0)
				{
					if (_selectedIndex != index)
					{
						_selectedIndex = index;
						eventArgs = new TreeNodeEventArgs(node);
					}
					EnsureSelectedItemVisible();
					Invalidate(Invalidation.Relayout);
					result = true;
				}
				else
				{
					// Node might be hidden (collapsed parent), try to expand parents
					var path = new Stack<TreeNode>();
					if (FindNodePath(node, _rootNodes, path))
					{
						// Expand all parent nodes
						while (path.Count > 0)
						{
							var parentNode = path.Pop();
							parentNode.IsExpanded = true;
						}

						UpdateFlattenedNodes();

						// Try to find the node again
						index = _flattenedNodes.IndexOf(node);
						if (index >= 0)
						{
							int oldIndex = _selectedIndex;
							_selectedIndex = index;
							if (oldIndex != _selectedIndex)
							{
								var selectedNode = _selectedIndex >= 0 && _selectedIndex < _flattenedNodes.Count ? _flattenedNodes[_selectedIndex] : null;
								eventArgs = new TreeNodeEventArgs(selectedNode);
							}
							EnsureSelectedItemVisible();
							Invalidate(Invalidation.Relayout);
							result = true;
						}
					}
				}
			}

			if (eventArgs != null) Core.AsyncEvent.Raise(SelectedNodeChanged, SelectedNodeChangedAsync, this, eventArgs, Container?.GetConsoleWindowSystem?.LogService);
			return result;
		}

		// IFocusableControl implementation
		/// <inheritdoc/>
		public bool CanReceiveFocus => IsEnabled;


		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			base.DescribeState(w);

			int visible;
			lock (_treeLock) { visible = _flattenedNodes.Count; }

			// The FLATTENED count, not the root count: the selected index addresses
			// the visible run, so pairing it with anything else cannot be read.
			w.Selection(SelectedIndex, visible);
			w.Scroll(CurrentScrollOffset, ActualHeight, visible);
		}

	}
}
