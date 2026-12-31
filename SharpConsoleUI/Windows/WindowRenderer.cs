// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Rendering;

namespace SharpConsoleUI.Windows
{
	/// <summary>
	/// Coordinates window rendering operations for the DOM-based layout system.
	/// Extracted from Window class as part of Phase 3.2 refactoring.
	///
	/// Responsibilities:
	/// - DOM tree building and management
	/// - Three-stage layout (Measure, Arrange, Paint)
	/// - CharacterBuffer management
	/// - Visible region clipping
	/// - Hit testing
	/// </summary>
	public class WindowRenderer
	{
		private readonly Window _window;
		private readonly ILogService? _logService;

		// DOM state (owned by Window but managed here)
		private LayoutNode? _rootNode;

		// The last layout pass that measured: see LayoutNode.EnterPass.
		private long _layoutEpoch;
		private IWindowRootLayout? _rootLayout;
		private CharacterBuffer? _buffer;
		private readonly Dictionary<IWindowControl, LayoutNode> _controlToNodeMap = new();

		// Live window-renderer portals, tracked independently of the layout tree. Portals are attached
		// to _rootNode imperatively (CreatePortal), but RebuildDOMTree creates a fresh _rootNode from the
		// window's CONTROLS only — which would orphan every open portal on any structural relayout (the
		// exact thing the reactive model triggers constantly). Keeping the live set here lets the rebuild
		// re-attach them, so a portal lives from CreatePortal until RemovePortal regardless of relayouts.
		// Keyed by portal CONTENT control (stable across rebuilds; the LayoutNode is recreated each time).
		private readonly List<(IWindowControl Owner, IWindowControl Content)> _activePortals = new();

		/// <summary>
		/// Initializes a new instance of the WindowRenderer class.
		/// </summary>
		/// <param name="window">The window instance this renderer serves</param>
		/// <param name="logService">Optional log service for diagnostic logging</param>
		public WindowRenderer(
			Window window,
			ILogService? logService)
		{
			_window = window;
			_logService = logService;
		}

		#region Public Events

		/// <summary>
		/// Delegate for buffer painting events.
		/// </summary>
		/// <param name="buffer">The character buffer to paint to.</param>
		/// <param name="dirtyRegion">The region being painted (or full bounds if entire buffer).</param>
		/// <param name="clipRect">The clipping rectangle used during paint.</param>
		public delegate void BufferPaintDelegate(
			CharacterBuffer buffer,
			LayoutRect dirtyRegion,
			LayoutRect clipRect);

		/// <summary>
		/// Raised BEFORE painting controls to the buffer.
		/// </summary>
		/// <remarks>
		/// This event allows painting backgrounds, game graphics, or other content
		/// that should appear BEHIND the controls. Controls will paint on top.
		///
		/// Example use cases:
		/// - Game rendering (fractals, animations, sprites)
		/// - Custom backgrounds
		/// - Gradients or patterns behind UI
		/// </remarks>
		public event BufferPaintDelegate? PreBufferPaint;

		/// <summary>
		/// Raised AFTER painting controls to the buffer but before converting to ANSI strings.
		/// </summary>
		/// <remarks>
		/// This event allows custom effects, transitions, filters, or compositor-style
		/// manipulations on the rendered buffer. The buffer can be safely modified here.
		/// Content painted here will appear ON TOP of controls.
		///
		/// Example use cases:
		/// - Fade in/out transitions
		/// - Blur effects for modal backgrounds
		/// - Glow effects around focused controls
		/// - Custom overlays and effects
		/// </remarks>
		public event BufferPaintDelegate? PostBufferPaint;

		#endregion

		#region Public Properties

		/// <summary>
		/// Gets the root layout node of the DOM tree.
		/// </summary>
		public LayoutNode? RootLayoutNode => _rootNode;

		/// <summary>
		/// Creates the layout used as a window's root. Defaults to <see cref="DockRootLayout"/>.
		/// </summary>
		/// <remarks>
		/// A window's root was the last node in the engine chosen by type rather than by
		/// dispatch; every node below it is built through <see cref="LayoutNodeFactory"/>. This
		/// makes the root pluggable on the same terms. It is static because the choice is a
		/// property of the layout model in use, not of an individual window, and because the
		/// renderer rebuilds its root on every DOM rebuild.
		/// </remarks>
		public static Func<IWindowRootLayout> RootLayoutFactory { get; set; } = () => new DockRootLayout();

		/// <summary>
		/// Creates this window's root layout, overriding <see cref="RootLayoutFactory"/>. Null
		/// (the default) uses the global factory.
		/// </summary>
		/// <remarks>
		/// Internal because <see cref="Window.Root"/> is the way to set this. That property also
		/// rebuilds the DOM, which this one does not - assigning here alone would leave the window
		/// rendering with its previous root until something else happened to trigger a rebuild.
		/// </remarks>
		internal Func<IWindowRootLayout>? WindowRootLayoutFactory { get; set; }

		/// <summary>
		/// Gets or sets the scroll offset for the window content.
		/// </summary>
		public int ScrollOffset
		{
			get => _rootLayout?.ScrollOffset ?? 0;
			set
			{
				if (_rootLayout != null)
				{
					_rootLayout.ScrollOffset = value;
				}
			}
		}

		/// <summary>
		/// Gets the total height of scrollable content.
		/// </summary>
		public int ScrollableContentHeight => _rootLayout?.ScrollableContentHeight ?? 0;

		/// <summary>
		/// Gets the maximum scroll offset.
		/// </summary>
		public int MaxScrollOffset => _rootLayout?.MaxScrollOffset ?? 0;

		/// <summary>
		/// Scrolls by the specified delta.
		/// </summary>
		public void ScrollBy(int delta)
		{
			_rootLayout?.ScrollBy(delta);
		}

		/// <summary>
		/// Scrolls to the top of the content.
		/// </summary>
		public void ScrollToTop()
		{
			_rootLayout?.ScrollToTop();
		}

		/// <summary>
		/// Scrolls to the bottom of the content.
		/// </summary>
		public void ScrollToBottom()
		{
			_rootLayout?.ScrollToBottom();
		}

		/// <summary>
		/// Scrolls up by one page.
		/// </summary>
		public void PageUp()
		{
			_rootLayout?.PageUp();
		}

		/// <summary>
		/// Scrolls down by one page.
		/// </summary>
		public void PageDown()
		{
			_rootLayout?.PageDown();
		}

		/// <summary>
		/// Gets the current character buffer for this window.
		/// </summary>
		/// <remarks>
		/// CAUTION: Direct buffer manipulation should only be done via PostBufferPaint event
		/// to avoid race conditions. Reading is safe at any time.
		/// </remarks>
		public CharacterBuffer? Buffer => _buffer;

		#endregion

		#region DOM Tree Building

		/// <summary>
		/// Rebuilds the complete DOM tree from the control list.
		/// </summary>
		/// <param name="controls">The window's control list</param>
		/// <param name="contentWidth">Available content width</param>
		/// <param name="contentHeight">Available content height</param>
		public void RebuildDOMTree(IReadOnlyList<IWindowControl> controls, int contentWidth, int contentHeight)
		{
			if (_logService?.IsLevelEnabled(LogLevel.Debug) == true)
				_logService.LogDebug($"Rebuilding DOM tree for window '{_window.Title}' ({controls.Count} controls)", "Renderer");

			// Create the character buffer if needed
			if (_buffer == null || _buffer.Width != contentWidth || _buffer.Height != contentHeight)
			{
				_buffer = new CharacterBuffer(contentWidth, contentHeight);
			}

			// Create the root node from the configured root layout, preserving scroll offset.
			int previousScrollOffset = _rootLayout?.ScrollOffset ?? 0;
			_rootLayout = (WindowRootLayoutFactory ?? RootLayoutFactory)();
			_rootLayout.ScrollOffset = previousScrollOffset;
			_rootNode = new LayoutNode(null, _rootLayout);
			_controlToNodeMap.Clear();

			// Add ALL controls as children (not just visible ones)
			// The node's IsVisible property will control whether it participates in layout
			foreach (var control in controls)
			{
				var node = CreateLayoutNode(control);
				node.IsVisible = control.Visible; // Set visibility on the node
				_rootNode.AddChild(node);
				_controlToNodeMap[control] = node;
			}

			// Re-attach live portals to the fresh root so they survive this rebuild (portals are not part
			// of the window's control collection — they were attached imperatively via CreatePortal).
			ReattachPortals();

			// Perform initial layout
			PerformDOMLayout(contentWidth, contentHeight);
		}

		/// <summary>
		/// Creates a LayoutNode for a control, handling container controls recursively.
		/// </summary>
		private LayoutNode CreateLayoutNode(IWindowControl control)
		{
			// ScrollablePanel now participates in the layout tree like every other container:
			// LayoutNodeFactory builds a ScrollLayout node with the panel's children, the engine
			// measures/arranges/paints them (scroll offset flows via AbsoluteBounds), and the panel
			// paints only its chrome. No special-case needed.

			// Use shared factory for all control types
			var subtree = LayoutNodeFactory.CreateSubtree(control);

			// Register all nodes in the subtree in our control-to-node map
			RegisterSubtreeInMap(subtree);

			return subtree;
		}

		/// <summary>
		/// Recursively registers all nodes in a subtree in the control-to-node map.
		/// </summary>
		private void RegisterSubtreeInMap(LayoutNode node)
		{
			if (node.Control != null)
				_controlToNodeMap[node.Control] = node;
			foreach (var child in node.Children)
				RegisterSubtreeInMap(child);
		}

		#endregion

		#region Layout Operations

		/// <summary>
		/// Performs the measure and arrange passes on the DOM tree.
		/// </summary>
		/// <summary>
		/// Performs measure + arrange. Always measures — used for a fresh DOM tree where a measure is mandatory.
		/// Equivalent to <see cref="PerformDOMLayout(int,int,FrameWork)"/> with <see cref="FrameWork.Relayout"/>.
		/// </summary>
		public void PerformDOMLayout(int contentWidth, int contentHeight)
			=> PerformDOMLayout(contentWidth, contentHeight, FrameWork.Relayout);

		/// <summary>
		/// Performs the layout passes, gating Measure on the frame's pending work. On a
		/// <see cref="FrameWork.Repaint"/> frame the Measure pass is skipped (cached <c>DesiredSize</c> reused)
		/// UNLESS the node is structurally dirty (<c>NeedsMeasure</c>, e.g. a buffer resize). Arrange always runs
		/// (it consumes the live scroll offset).
		/// </summary>
		public void PerformDOMLayout(int contentWidth, int contentHeight, FrameWork work)
		{
			if (_rootNode == null) return;

			// Guarded: this runs on every layout pass, so the interpolation must not happen when Trace is off.
			if (_logService?.IsLevelEnabled(LogLevel.Trace) == true)
				_logService.LogTrace($"Performing layout for window '{_window.Title}' ({contentWidth}x{contentHeight}, {work})", "Renderer");

			// Sync node visibility with control visibility before layout
			SyncNodeVisibility();

			// Measure pass - use Loose constraints so children can measure smaller.
			// Skipped on a Repaint-only frame; the NeedsMeasure OR is the backstop for size changes
			// (buffer resize, fresh tree) that don't route through a Relayout request.
			var constraints = LayoutConstraints.Loose(contentWidth, contentHeight);
			bool measure = work == FrameWork.Relayout || _rootNode.NeedsMeasure;
			if (measure)
				_layoutEpoch = LayoutNode.NextEpoch();

			using var pass = LayoutNode.EnterPass(_layoutEpoch);
			if (measure)
				_rootNode.Measure(constraints);

			// A control's Measure may mutate the tree structure (e.g. LogViewerControl flushes queued
			// log entries into its inner panel during MeasureDOM, and the panel's AddControl calls
			// Window.ForceRebuildLayout(), which nulls _rootNode via InvalidateDOM). When that happens
			// there is no valid tree left to arrange this frame; the rebuild already raised a Relayout
			// request, so the next render re-measures and arranges the fresh tree. Bail instead of NRE'ing.
			if (_rootNode == null) return;

			// Arrange pass
			_rootNode.Arrange(new LayoutRect(0, 0, contentWidth, contentHeight));
			ArrangePortals();
		}

		/// <summary>
		/// Syncs all layout node properties with their corresponding control properties.
		/// This includes visibility and explicit width (important for dynamic sizing like splitters).
		/// </summary>
		private void SyncNodeVisibility()
		{
			foreach (var pair in _controlToNodeMap)
			{
				// Sync visibility
				pair.Value.IsVisible = pair.Key.Visible;

				// Sync explicit width (critical for splitter-resized columns!)
				pair.Value.ExplicitWidth = pair.Key.Width;

				// Sync explicit height (critical for horizontal-splitter-resized controls!)
				pair.Value.ExplicitHeight = pair.Key.Height;

				pair.Value.VerticalAlignment = pair.Key.VerticalAlignment;
			}
		}

		/// <summary>
		/// Invalidates the DOM layout, triggering a re-measure and re-arrange.
		/// </summary>
		public void InvalidateDOMLayout()
		{
			_rootNode?.InvalidateMeasure();
		}

		/// <summary>
		/// Invalidates the entire DOM tree, forcing a complete rebuild on next render.
		/// Called when controls are added, removed, or the window structure changes.
		/// </summary>
		public void InvalidateDOM()
		{
			_rootNode = null;
			_controlToNodeMap.Clear();
		}

		#endregion

		#region Painting Operations

		/// <summary>
		/// Paints the DOM tree to the character buffer.
		/// </summary>
		/// <param name="clipRect">The clipping rectangle in window-space coordinates. Only content within this rect will be painted.</param>
		/// <param name="backgroundColor">Window background color</param>
		public void PaintDOM(LayoutRect clipRect, Color backgroundColor)
		{
			if (_rootNode == null || _buffer == null) return;

			// Watchdog breadcrumb: name the window being painted so a render stall is reported in
			// BlockedIn. Window-level granularity only — per-control would be a hot-path allocation
			// (this runs once per window per frame; the DOM node paint loop must stay scope-free).
			using var _renderScope = new Core.UiCallbackScope(_window._windowSystem, _window, null, Core.UiOp.Render);

			// Clear buffer (could optimize to only clear clipRect region, but full clear is simpler)
			_buffer.Clear(backgroundColor);

			PaintDOMWithoutClear(clipRect);
		}

		/// <summary>
		/// Paints the DOM tree to the character buffer WITHOUT clearing first.
		/// Used internally when PreBufferPaint has already painted content to preserve.
		/// </summary>
		/// <param name="clipRect">The clipping rectangle in window-space coordinates.</param>
		private void PaintDOMWithoutClear(LayoutRect clipRect)
		{
			if (_rootNode == null || _buffer == null) return;

			// Paint the tree with the provided clip rect. Seed the default fg/bg from the window's
			// theme-resolved colors (NOT a hardcoded White/Black) so controls that don't set their
			// own foreground follow the active theme — e.g. switching to a light theme recolors text
			// to dark instead of leaving it stale-white-on-light (invisible).
			using (LayoutNode.EnterPass(_layoutEpoch))
				_rootNode.Paint(_buffer, clipRect, _window.ForegroundColor, _window.BackgroundColor);

			// Diagnostics: Capture CharacterBuffer snapshot after painting
			var diagnostics = _window._windowSystem?.RenderingDiagnostics;
			if (diagnostics?.IsEnabled == true && diagnostics.EnabledLayers.HasFlag(Configuration.DiagnosticsLayers.CharacterBuffer))
			{
				diagnostics.CaptureCharacterBuffer(_buffer);
			}
		}


		#endregion

		#region Hit Testing

		/// <summary>
		/// Performs hit testing to find the control at the specified position.
		/// </summary>
		/// <param name="x">X coordinate relative to window content area.</param>
		/// <param name="y">Y coordinate relative to window content area.</param>
		/// <returns>The control at the specified position, or null if none found.</returns>
		public IWindowControl? HitTestDOM(int x, int y)
		{
			if (_rootNode == null) return null;

			var hitNode = _rootNode.HitTest(x, y);
			return hitNode?.Control;
		}

		#endregion

		#region Visible Region Processing

		/// <summary>
		/// Converts screen-space visible regions to a window-space clipping rectangle.
		/// This optimization prevents painting occluded areas that are covered by overlapping windows.
		/// </summary>
		/// <param name="visibleRegions">Screen-space rectangles representing visible portions of the window.</param>
		/// <param name="windowLeft">Window left position</param>
		/// <param name="windowTop">Window top position</param>
		/// <param name="windowWidth">Window width</param>
		/// <param name="windowHeight">Window height</param>
		/// <param name="showTitle">Whether the window shows a title bar</param>
		/// <returns>A window-space LayoutRect representing the bounding box of all visible regions, or empty rect if nothing is visible.</returns>
		public LayoutRect ConvertVisibleRegionsToClipRect(
			List<Rectangle> visibleRegions,
			int windowLeft,
			int windowTop,
			int windowWidth,
			int windowHeight,
			bool showTitle)
		{
			if (visibleRegions == null || visibleRegions.Count == 0)
			{
				// No visible regions - return empty clipRect
				return new LayoutRect(0, 0, 0, 0);
			}

			// Convert screen-space rectangles to window-space coordinates
			// Screen coords: absolute positions on console
			// Window coords: relative to window content area (0,0 = top-left of content, excluding border)

			int windowContentLeft = windowLeft + _window.InsetLeft;  // inset for left border
			int windowContentTop = windowTop + _window.InsetTop;  // inset for border (title is inline with border)

			// Find bounding box of all visible regions in window space
			int minX = int.MaxValue;
			int minY = int.MaxValue;
			int maxX = int.MinValue;
			int maxY = int.MinValue;

			int contentWidth = windowWidth - _window.InsetLeft - _window.InsetRight;  // Available content width
			int contentHeight = windowHeight - _window.InsetTop - _window.InsetBottom;  // Available content height

			foreach (var region in visibleRegions)
			{
				// Convert to window-relative coordinates
				int relLeft = region.Left - windowContentLeft;
				int relTop = region.Top - windowContentTop;
				int relRight = relLeft + region.Width;
				int relBottom = relTop + region.Height;

				// Clamp to window content bounds
				relLeft = Math.Max(0, Math.Min(relLeft, contentWidth));
				relTop = Math.Max(0, Math.Min(relTop, contentHeight));
				relRight = Math.Max(0, Math.Min(relRight, contentWidth));
				relBottom = Math.Max(0, Math.Min(relBottom, contentHeight));

				// Skip if region has no area after clamping
				if (relLeft < relRight && relTop < relBottom)
				{
					minX = Math.Min(minX, relLeft);
					minY = Math.Min(minY, relTop);
					maxX = Math.Max(maxX, relRight);
					maxY = Math.Max(maxY, relBottom);
				}
			}

			if (minX == int.MaxValue)
			{
				// No valid regions after conversion
				return new LayoutRect(0, 0, 0, 0);
			}

			return new LayoutRect(minX, minY, maxX - minX, maxY - minY);
		}

		#endregion

		#region Complete Rendering Pipeline

		/// <summary>
		/// Rebuilds the content buffer using DOM-based layout.
		/// Performs DOM tree building, layout, and painting to the CharacterBuffer
		/// but does NOT convert to ANSI strings. The buffer is accessible via the Buffer property.
		/// </summary>
		/// <param name="controls">The window's control list</param>
		/// <param name="availableWidth">Available content width</param>
		/// <param name="availableHeight">Available content height</param>
		/// <param name="visibleRegions">Optional screen-space visible regions for clipping optimization</param>
		/// <param name="windowLeft">Window left position</param>
		/// <param name="windowTop">Window top position</param>
		/// <param name="showTitle">Whether the window shows a title bar</param>
		/// <param name="backgroundColor">Window background color</param>
		/// <param name="work"></param>
		/// <returns>True if the buffer was painted; false if completely occluded.</returns>
		public bool RebuildContentBuffer(
			IReadOnlyList<IWindowControl> controls,
			int availableWidth,
			int availableHeight,
			List<Rectangle>? visibleRegions,
			int windowLeft,
			int windowTop,
			bool showTitle,
			Color backgroundColor,
			FrameWork work = FrameWork.Relayout)
		{
			// Ensure DOM tree exists
			if (_rootNode == null)
			{
				RebuildDOMTree(controls, availableWidth, availableHeight);
			}

			// Ensure buffer is sized correctly - invalidate measure if size changed (text wrapping may change)
			if (_buffer == null || _buffer.Width != availableWidth || _buffer.Height != availableHeight)
			{
				_buffer = new CharacterBuffer(availableWidth, availableHeight);
				_rootNode?.InvalidateMeasure(); // Size changed, need to re-measure (text wrapping)
			}

			// Always perform layout (arrange pass uses scroll offset); Measure is gated on `work`.
			PerformDOMLayout(availableWidth, availableHeight, work);

			// Calculate clip rect from visible regions (optimization to avoid painting occluded areas)
			LayoutRect clipRect;
			if (visibleRegions != null && visibleRegions.Count > 0)
			{
				clipRect = ConvertVisibleRegionsToClipRect(
					visibleRegions,
					windowLeft,
					windowTop,
					// Convert content size back to window size by adding the per-side insets (frame +
					// padding). Was hardcoded "+2" (1-cell border each side); that is wrong once a window
					// has non-default Padding or is frameless, so derive it from the actual insets.
					availableWidth + _window.InsetLeft + _window.InsetRight,
					availableHeight + _window.InsetTop + _window.InsetBottom,
					showTitle);

				// If no visible area, skip painting entirely
				if (clipRect.Width == 0 || clipRect.Height == 0)
				{
					return false;
				}
			}
			else
			{
				// No visible regions provided - paint entire window (fallback for non-optimized calls)
				clipRect = new LayoutRect(0, 0, availableWidth, availableHeight);
			}

			// Clear buffer first (before any painting)
			_buffer.Clear(backgroundColor);

			// Apply gradient background if configured
			if (_window.BackgroundGradient is { } gradient)
			{
				var bufferRect = new LayoutRect(0, 0, _buffer.Width, _buffer.Height);
				GradientRenderer.FillGradientBackground(_buffer, bufferRect, gradient.Gradient, gradient.Direction);
			}

			// Fire pre-paint event for background rendering (games, custom backgrounds)
			if (PreBufferPaint != null)
			{
				var dirtyRegion = new LayoutRect(0, 0, _buffer.Width, _buffer.Height);
				PreBufferPaint.Invoke(_buffer, dirtyRegion, clipRect);
			}

			// Paint controls to buffer with clip rect (on top of pre-paint content)
			PaintDOMWithoutClear(clipRect);

			// Fire post-paint event for custom effects (e.g., transitions, filters)
			if (PostBufferPaint != null && _buffer != null)
			{
				var dirtyRegion = new LayoutRect(0, 0, _buffer.Width, _buffer.Height);
				PostBufferPaint.Invoke(_buffer, dirtyRegion, clipRect);
			}

			// Diagnostics: If ANSI line capture is enabled, generate lines for diagnostic snapshot only.
			// This is NOT used for rendering (the buffer path bypasses ANSI strings entirely).
			var diagnostics = _window._windowSystem?.RenderingDiagnostics;
			if (diagnostics?.IsEnabled == true &&
				diagnostics.EnabledLayers.HasFlag(Configuration.DiagnosticsLayers.AnsiLines) &&
				_buffer != null)
			{
				if (_buffer.Diagnostics == null)
					_buffer.Diagnostics = diagnostics;
				_buffer.ToLines(_window.ForegroundColor, backgroundColor);
			}

			return true;
		}


		#endregion

		#region Node Lookup

		/// <summary>
		/// Gets the layout node for a specific control.
		/// </summary>
		/// <param name="control">The control to look up</param>
		/// <returns>The layout node for the control, or null if not found</returns>
		public LayoutNode? GetLayoutNode(IWindowControl control)
		{
			if (_controlToNodeMap.TryGetValue(control, out var node))
				return node;

			// Map miss: fall back to the authoritative layout TREE (the same _rootNode that HitTestDOM
			// walks). The control→node map and the tree are rebuilt together, but a focus change mid
			// mouse-dispatch can InvalidateDOM (clearing the map until the next render) after a control
			// was already hit-tested — leaving it without a map entry. Searching the tree keeps node
			// lookups consistent with hit-testing for the rest of that dispatch.
			return _rootNode != null ? FindNodeInTree(_rootNode, control) : null;
		}

		/// <summary>Depth-first search for the node wrapping <paramref name="control"/> in a layout subtree.</summary>
		private static LayoutNode? FindNodeInTree(LayoutNode node, IWindowControl control)
		{
			if (ReferenceEquals(node.Control, control))
				return node;
			foreach (var child in node.Children)
			{
				var found = FindNodeInTree(child, control);
				if (found != null)
					return found;
			}
			foreach (var portal in node.PortalChildren)
			{
				var found = FindNodeInTree(portal, control);
				if (found != null)
					return found;
			}
			return null;
		}

		/// <summary>
		/// Updates the absolute bounds for a control managed by a self-painting container.
		/// Used by ScrollablePanelControl to register child bounds during PaintDOM.
		/// </summary>
		internal void UpdateChildBounds(IWindowControl child, LayoutRect bounds)
		{
			if (!_controlToNodeMap.TryGetValue(child, out var node))
			{
				// Child not yet registered (e.g., added after DOM build) — create a placeholder node
				node = new LayoutNode(child);
				_controlToNodeMap[child] = node;
			}
			node.SetAbsoluteBounds(bounds);
		}

		/// <summary>
		/// Creates a portal node for rendering external content within a control's bounds.
		/// </summary>
		/// <param name="ownerControl">The control that owns the portal</param>
		/// <param name="portalContent">The content to render in the portal</param>
		/// <returns>The created portal node, or null if the owner control has no layout node</returns>
		public LayoutNode? CreatePortal(IWindowControl ownerControl, IWindowControl portalContent)
		{
			// Note: ownerControl may be nested inside another control (e.g., dropdown inside toolbar)
			// and not directly registered in _controlToNodeMap. We don't actually need the owner node
			// for portal creation - the portal bounds come from the portal content itself.
			// So we allow portal creation even for nested controls.

			// Track the portal so RebuildDOMTree re-attaches it after a structural relayout (otherwise a
			// reactive state change would orphan it). Keyed by content; replace any prior entry for the
			// same content control so a re-created portal isn't double-tracked.
			_activePortals.RemoveAll(p => ReferenceEquals(p.Content, portalContent));
			_activePortals.Add((ownerControl, portalContent));

			return AttachPortalNode(portalContent);
		}

		/// <summary>
		/// Builds, measures, arranges and attaches a portal content node to the current <see cref="_rootNode"/>.
		/// Shared by <see cref="CreatePortal"/> and the rebuild path (<see cref="ReattachPortals"/>) so a
		/// re-attached portal is positioned identically to a freshly-created one against the live tree.
		/// </summary>
		private LayoutNode? AttachPortalNode(IWindowControl portalContent)
		{
			// Connect the portal content into the invalidation chain so that
			// child controls (e.g. ScrollablePanelControl) can trigger repaints.
			portalContent.Container = _window;

			var portalNode = new LayoutNode(portalContent);
			portalNode.IsVisible = true; // Ensure portal is visible

			// Measure the portal to get its size
			var contentWidth = _window.ContentWidth;
			var contentHeight = _window.ContentHeight;
			var constraints = LayoutConstraints.Loose(contentWidth, contentHeight);
			portalNode.Measure(constraints);

			// Get the portal's desired position
			// IHasPortalBounds allows any external portal content to supply its own bounds.
			// The existing specific-type checks are kept for backward compatibility.
			Rectangle portalBounds;
			if (portalContent is IHasPortalBounds positioned)
			{
				portalBounds = positioned.GetPortalBounds();
			}
			else if (portalContent is MenuPortalContent menuPortal)
			{
				portalBounds = menuPortal.GetPortalBounds();
			}
			else if (portalContent is Controls.DropdownPortalContent dropdownPortal)
			{
				portalBounds = dropdownPortal.GetPortalBounds();
			}
			else
			{
				// Fallback: position at (0,0) with measured size
				portalBounds = new Rectangle(0, 0, portalNode.DesiredSize.Width, portalNode.DesiredSize.Height);
			}

			var portalRect = new LayoutRect(portalBounds.X, portalBounds.Y, portalBounds.Width, portalBounds.Height);

			// Arrange the portal at its absolute position
			portalNode.Arrange(portalRect);

			// CRITICAL: Add portal to ROOT node, not owner node
			// This ensures portals paint AFTER all regular content
			if (_rootNode != null)
			{
				_rootNode.AddPortalChild(portalNode);
				_controlToNodeMap[portalContent] = portalNode;
			}

			return portalNode;
		}

		/// <summary>Follows the portals that have moved, because the window has another size or they were told to.</summary>
		private void ArrangePortals()
		{
			_window.PlaceOpenPortals();
			if (_activePortals.Count == 0) return;

			foreach (var (_, content) in _activePortals)
			{
				if (content is not IHasPortalBounds positioned || !_controlToNodeMap.TryGetValue(content, out var node)) continue;
				var at = positioned.GetPortalBounds();
				var bounds = new LayoutRect(at.X, at.Y, at.Width, at.Height);
				if (node.Bounds != bounds) node.Arrange(bounds);
			}
		}

		/// <summary>The topmost open portal that takes keys, or null.</summary>
		internal Controls.PortalContentBase? KeyPortal
		{
			get
			{
				for (int i = _activePortals.Count - 1; i >= 0; i--)
					if (_activePortals[i].Content is Controls.PortalContentBase { KeyMode: not Controls.PortalKeyMode.None, Visible: true } portal)
						return portal;
				return null;
			}
		}

		/// <summary>
		/// Re-attaches every tracked live portal to the freshly-rebuilt <see cref="_rootNode"/>. Called by
		/// <see cref="RebuildDOMTree"/> after the window's controls are added, so portals survive the
		/// structural relayouts that reactive state changes trigger. Portals removed via
		/// <see cref="RemovePortal"/> are no longer tracked, so they are not re-attached.
		/// </summary>
		private void ReattachPortals()
		{
			if (_activePortals.Count == 0)
				return;

			// Snapshot: AttachPortalNode does not mutate _activePortals, but guard against reentrancy.
			var portals = _activePortals.ToList();
			foreach (var (_, content) in portals)
			{
				AttachPortalNode(content);
			}
		}

		/// <summary>
		/// Removes a portal node from the DOM tree.
		/// </summary>
		/// <param name="ownerControl">The control that owns the portal</param>
		/// <param name="portalNode">The portal node to remove</param>
		public void RemovePortal(IWindowControl ownerControl, LayoutNode portalNode)
		{
			// The caller may hold a STALE node handle: a rebuild between CreatePortal and RemovePortal
			// re-creates the portal's node, so match on the content control (stable identity) and resolve
			// the live node, falling back to the passed handle. Stop tracking it so it is not re-attached.
			var content = portalNode.Control;
			if (content != null)
				_activePortals.RemoveAll(p => ReferenceEquals(p.Content, content));

			var liveNode = portalNode;
			if (content != null && _controlToNodeMap.TryGetValue(content, out var mapped))
				liveNode = mapped;

			if (_rootNode != null)
			{
				_rootNode.RemovePortalChild(liveNode);
				if (content != null)
				{
					// Disconnect from invalidation chain
					content.Container = null;
					_controlToNodeMap.Remove(content);
				}
			}
		}

		#endregion
	}
}
