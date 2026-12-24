// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Layout
{
	/// <summary>
	/// Layout algorithm for <see cref="Controls.ScrollablePanelControl"/>. Stacks the panel's
	/// visible children vertically inside a clipped content viewport and offsets them by the
	/// panel's scroll position, so the scroll offset flows into each child's
	/// <see cref="LayoutNode.AbsoluteBounds"/> via the standard <see cref="LayoutNode.Arrange"/>.
	/// </summary>
	/// <remarks>
	/// This layout DOES NOT own scroll state — the panel remains the single source of truth for the
	/// scroll offset, viewport size and scrollbar reservation. ScrollLayout only READS those values
	/// (via internal accessors) and reuses the panel's shared Fill helpers
	/// (<c>ComputeFillMetrics</c>/<c>ComputeChildHeight</c>) so the arranged layout is byte-identical
	/// to the panel's existing self-paint. It mirrors <see cref="CollapsibleLayout"/>'s shape: a
	/// tree-participating container that reads its control's state and arranges a clipped region.
	///
	/// The crux: <see cref="ArrangeChildren"/> arranges each child at <c>y = -verticalOffset + cumH</c>;
	/// because <see cref="LayoutNode.Arrange"/> computes
	/// <c>AbsoluteBounds.Y = Parent.AbsoluteBounds.Y + finalRect.Y</c>, the negative scroll offset
	/// flows straight into the child's absolute bounds — no SPC-specific hit-test/cursor override
	/// is needed.
	/// </remarks>
	public class ScrollLayout : ILayoutContainer, IRegionClippingLayout
	{
		private static SharpConsoleUI.Controls.ScrollablePanelControl? Panel(LayoutNode node)
			=> node.Control as SharpConsoleUI.Controls.ScrollablePanelControl;

		/// <summary>
		/// Scroll state for a node that has no panel — the window root's body row. Null on the
		/// panel path, which is left exactly as it was.
		/// </summary>
		private readonly IScrollOrigin? _origin;

		// The pinned band rows, as the last arrange pass measured them. GetPaintClipRect needs them
		// once per child to inset the body's clip, and they are a property of the PANEL, not of the
		// child asking: recomputing them per child made the paint walk O(children^2) in TIME (four
		// million sibling visits per scroll at 2,000 children, 66% of the frame). Arrange already
		// computes both totals to place the bands, so it records them here and paint reads them.
		// Arrange always precedes paint for a given frame, so these are never read stale; a tree that
		// has not been arranged leaves them at zero, which is the no-bands case and the correct inset.
		private int _bandTopRows;
		private int _bandBottomRows;

		/// <summary>
		/// The last finite height this body was measured against — its real viewport. Kept because the
		/// grid re-measures cells at unbounded height to discover wrapped sizes, and a viewport asked
		/// to size itself against infinity would otherwise record infinity as its content extent.
		/// </summary>
		private int _lastBoundedHeight;

		/// <summary>The layout as it has always been: driven by the panel on the node.</summary>
		public ScrollLayout()
		{
		}

		/// <summary>
		/// A scroll layout for a node that is not a <c>ScrollablePanelControl</c> — the window
		/// root's body. The origin supplies the offsets the panel would otherwise provide.
		/// </summary>
		internal ScrollLayout(IScrollOrigin origin)
		{
			_origin = origin;
		}

		/// <summary>
		/// Measures the visible children at the content width and returns the VIEWPORT size as the
		/// node's desired size (NOT the full content extent). The panel computes the full content
		/// extent internally for scrollbar math; the layout slot only ever occupies the viewport.
		/// </summary>
		public LayoutSize MeasureChildren(LayoutNode node, LayoutConstraints constraints)
		{
			if (_origin != null)
				return MeasureFromOrigin(node, constraints);

			var panel = Panel(node);
			if (panel == null)
				return LayoutSize.Zero;

			// Register the persistent child nodes so the panel's content-height/Fill math reuses the
			// already-built subtrees (node.Children) instead of rebuilding throwaway subtrees per call.
			// Restored in finally so nested/overlapping passes are not disturbed.
			var previousResolver = panel.SetChildNodeResolver(BuildChildNodeResolver(node));
			try
			{
				return MeasureChildrenCore(node, constraints, panel);
			}
			finally
			{
				panel.SetChildNodeResolver(previousResolver);
			}
		}

		private LayoutSize MeasureChildrenCore(LayoutNode node, LayoutConstraints constraints, SharpConsoleUI.Controls.ScrollablePanelControl panel)
		{
			// Determine the panel's OUTER box. The window layout measures the panel with bounded
			// constraints when it dictates the slot (e.g. an explicit window region), but with an
			// UNBOUNDED MaxHeight/MaxWidth when the panel should auto-size to its content (the common
			// case for a panel with no explicit Height). In the unbounded case we must reproduce the
			// panel's own content-based auto-sizing — delegating to its MeasureDOM, which is the single
			// source of truth for that calculation — otherwise the panel would measure to zero height
			// (constraints.MinHeight) and never be arranged or painted.
			//
			// PERF: MeasureDOM runs the full O(children) content-height traversal. Its result is ONLY
			// consumed by the unbounded branches below (the bounded branches use the constraint extents
			// verbatim). So call it ONLY when a dimension is actually unbounded — in the common bounded
			// case (the window dictated a finite slot) it is pure waste that doubles the measure cost
			// (ResolveContentMetrics below performs the authoritative content measurement either way).
			bool widthUnbounded = constraints.IsWidthEffectivelyUnbounded;
			bool heightUnbounded = constraints.IsHeightEffectivelyUnbounded;

			// CRITICAL: when the incoming constraint is UNBOUNDED (int.MaxValue), the panel falls
			// back to its content-based desired size. That desired size must NEVER be allowed to
			// carry an unbounded/near-int.MaxValue value into the node's arranged bounds: a child
			// measured at int.MaxValue (e.g. a Fill child inside a nested ColumnContainer receiving
			// MaxHeight - fixed ≈ 2 billion) would otherwise make this node's Bottom hundreds of
			// millions, and an ancestor's per-row background-fill loop would iterate that many times
			// (an effective hang). The returned size IS the node's slot; clamp the unbounded fallback
			// to a finite, on-screen-sane bound. Bounded constraints are used verbatim (the window
			// layout already dictated a real finite slot).
			int outerW, outerH;
			if (widthUnbounded || heightUnbounded)
			{
				var desired = panel.MeasureDOM(constraints);
				outerW = widthUnbounded
					? Math.Min(desired.Width, LayoutDefaults.MaxSafeRenderWidth)
					: constraints.MaxWidth;
				outerH = heightUnbounded
					? Math.Min(desired.Height, LayoutDefaults.MaxUnboundedMeasureHeight)
					: constraints.MaxHeight;
			}
			else
			{
				outerW = constraints.MaxWidth;
				outerH = constraints.MaxHeight;
			}

			// Resolve the content region for the allocated outer box. This populates the panel's
			// viewport/content fields so the Fill helpers below and the arrange pass see consistent metrics.
			//
			// CRITICAL: this is a MEASURE pass, so it must NEVER clamp the persisted scroll offset — only
			// the arrange/paint passes (which receive the panel's REAL on-screen box) may clamp. The outer
			// box handed in here is whatever extent the parent allocates while sizing, which is NOT
			// guaranteed to be the visible viewport:
			//   • Unbounded constraint → the panel auto-sized to its content, so the derived viewport equals
			//     the content extent and the offset-max collapses to 0 — clamping would wipe the user's
			//     scroll on every re-layout (the original wheel-doesn't-scroll bug).
			//   • Bounded constraint from a container (e.g. a GridControl cell allotted its star-row height)
			//     can still exceed the window-clipped on-screen viewport. Clamping against that taller box
			//     caps the scroll partway: maxOffset = content − cellExtent instead of content − viewport,
			//     so the panel stops short of its real end (the SPC-in-grid-cell scroll-cap bug).
			// Arrange (ArrangeChildrenCore → ResolveContentMetrics(finalRect)) clamps against the true box,
			// which is both correct and sufficient, so suppress the clamp here unconditionally.
			var content = panel.ResolveContentMetrics(new LayoutRect(0, 0, outerW, outerH), clampOffsets: false);

			int contentWidth = content.Width;

			// Measure each visible child so its DesiredSize is current (the panel's content-height
			// math already ran inside ResolveContentMetrics; this primes the child nodes that the
			// arrange pass reads). Fill children measure against their per-Fill slot.
			int childLayoutWidth = ChildLayoutWidth(panel, contentWidth);

			// Measure the pinned bands first: they take their natural height off the top and
			// bottom, and what remains is the viewport the body's Fill children divide. Measuring
			// Fill against the whole content height would hand the body space the bands own.
			var (topBand, bodyChildren, bottomBand) = Bands(node);
			int bandHeight = 0;

			foreach (var band in new[] { topBand, bottomBand })
			{
				foreach (var child in band)
				{
					if (!child.IsVisible)
					{
						child.Measure(LayoutConstraints.Fixed(0, 0));
						continue;
					}

					child.Measure(new LayoutConstraints(1, childLayoutWidth, 1, int.MaxValue));
					bandHeight += BandHeight(child);
				}
			}

			int bodyViewport = Math.Max(0, content.Height - bandHeight);

			var fill = panel.ShareAmongFill(BodyControls(bodyChildren, panel), contentWidth, bodyViewport);

			foreach (var child in bodyChildren)
			{
				if (!child.IsVisible || child.Control == null)
				{
					child.Measure(LayoutConstraints.Fixed(0, 0));
					continue;
				}

				// A Fill child is normally measured at its Fill slot (perFillHeight). But a child that
				// reports a hard minimum when filled (IFillReportsMinimumHeight, e.g. GridControl with
				// fixed rows that neither shrink nor self-scroll) must be measured UNBOUNDED so its
				// DesiredSize captures that minimum; the arrange pass then takes Max(DesiredSize,
				// perFillHeight), so a tall viewport still fills and a short one scrolls instead of
				// squashing. Self-scrolling Fill children (nested panels/tables) are NOT marked and keep
				// measuring at the slot, so they stay self-scrolling.
				int slot = panel.NextFillSlot(ref fill, child.Control, contentWidth, bodyViewport);
				child.Measure(BodyConstraints(child, childLayoutWidth, slot));
			}

			// The slot the panel occupies is the full outer box (viewport + chrome). The window
			// layout engine sized it; we report that size back so the node is not resized smaller
			// than its allocation (matching the panel's own MeasureDOM, which returns the outer box).
			return new LayoutSize(outerW, outerH);
		}

		/// <summary>
		/// Arranges the visible children stacked vertically from <c>y = -verticalScrollOffset</c>
		/// (and <c>x = -horizontalScrollOffset</c>), each at its full measured height, within the
		/// content region. Off-viewport children are arranged too (correct bounds; paint culls them).
		/// </summary>
		public void ArrangeChildren(LayoutNode node, LayoutRect finalRect)
		{
			if (_origin != null)
			{
				ArrangeFromOrigin(node, finalRect);
				return;
			}

			var panel = Panel(node);
			if (panel == null)
				return;

			var previousResolver = panel.SetChildNodeResolver(BuildChildNodeResolver(node));
			try
			{
				ArrangeChildrenCore(node, finalRect, panel);
			}
			finally
			{
				panel.SetChildNodeResolver(previousResolver);
			}
		}

		private void ArrangeChildrenCore(LayoutNode node, LayoutRect finalRect, SharpConsoleUI.Controls.ScrollablePanelControl panel)
		{
			var content = panel.ResolveContentMetrics(finalRect);
			int contentWidth = content.Width;
			int contentViewportHeight = content.Height;
			int contentOriginX = content.X;
			int contentOriginY = content.Y;

			int childLayoutWidth = ChildLayoutWidth(panel, contentWidth);

			var (topBand, bodyChildren, bottomBand) = Bands(node);
			foreach (var band in new[] { topBand, bottomBand })
				foreach (var child in band)
					if (child.IsVisible)
						child.EnsureMeasured(BodyConstraints(child, childLayoutWidth, 0));

			int ChildWidth(LayoutNode c) =>
				(c.Control!.Width.HasValue && c.Control.Width.Value < childLayoutWidth)
					? c.Control.Width.Value
					: childLayoutWidth;

			// Bands are pinned to the content edges and do NOT take the scroll offset: not
			// scrolling is the whole of what a band is.
			int topY = contentOriginY;
			foreach (var child in topBand)
			{
				if (!child.IsVisible || child.Control == null)
				{
					child.Arrange(LayoutRect.Empty);
					continue;
				}

				int h = BandHeight(child);
				child.Arrange(new LayoutRect(contentOriginX, topY, ChildWidth(child), h));
				topY += h;
			}

			int bottomTotal = 0;
			foreach (var child in bottomBand)
				if (child.IsVisible && child.Control != null)
					bottomTotal += BandHeight(child);

			// Never above the top band: in a viewport too short for both, the bottom one is cut off.
			int bottomY = Math.Max(topY, contentOriginY + contentViewportHeight - bottomTotal);
			foreach (var child in bottomBand)
			{
				if (!child.IsVisible || child.Control == null)
				{
					child.Arrange(LayoutRect.Empty);
					continue;
				}

				int h = BandHeight(child);
				child.Arrange(new LayoutRect(contentOriginX, bottomY, ChildWidth(child), h));
				bottomY += h;
			}

			// Record for GetPaintClipRect (see the fields' note): the rows each band actually took.
			_bandTopRows = topY - contentOriginY;
			_bandBottomRows = bottomTotal;

			int bodyViewport = Math.Max(0, contentViewportHeight - (topY - contentOriginY) - bottomTotal);

			var fill = panel.ShareAmongFill(BodyControls(bodyChildren, panel), contentWidth, bodyViewport);

			int childX = contentOriginX - panel.HorizontalScrollOffsetInternal;
			// The body starts below the top band, and only the body carries the scroll offset.
			int currentY = topY - panel.VerticalScrollOffsetInternal;

			foreach (var child in bodyChildren)
			{
				if (!child.IsVisible || child.Control == null)
				{
					child.Arrange(LayoutRect.Empty);
					continue;
				}

				// The scrollbar decision measures the children at other widths, and the box given here is not
				// always the one they were measured for: what is arranged is measured for where it goes.
				int slot = panel.NextFillSlot(ref fill, child.Control, contentWidth, bodyViewport);
				child.EnsureMeasured(BodyConstraints(child, childLayoutWidth, slot));
				int childHeight = Math.Max(child.DesiredSize.Height, slot);

				// Arrange relative to the node (finalRect is node-local; LayoutNode.Arrange adds the
				// node's AbsoluteBounds), so the negative scroll offset flows into AbsoluteBounds.
				// Explicit Width on the child is respected, mirroring PaintDOM.
				child.Arrange(new LayoutRect(childX, currentY, ChildWidth(child), childHeight));

				currentY += childHeight;
			}
		}

		/// <summary>
		/// What a panel's child is measured against: the rows it fills, or no limit when it does not fill. A
		/// child that reports the least it needs when filled is not limited either, so that it can overflow.
		/// </summary>
		private static LayoutConstraints BodyConstraints(LayoutNode child, int width, int fillSlot) =>
			new(1, width, 1, fillSlot > 0 && child.Control is not IFillReportsMinimumHeight ? fillSlot : int.MaxValue);

		/// <summary>
		/// Restricts a child's paint area to the panel's content viewport (inside the scrollbar
		/// chrome), intersected with the parent clip. Scrolled-out rows are clipped away.
		/// </summary>
		public LayoutRect GetPaintClipRect(LayoutNode child, LayoutRect parentClipRect)
		{
			if (_origin != null)
			{
				// The body's viewport IS the node's box — there is no scrollbar chrome to inset,
				// so scrolled-out rows are clipped by the parent rect alone.
				var body = child.Parent;
				return body == null ? parentClipRect : parentClipRect.Intersect(body.AbsoluteBounds);
			}

			var panel = child.Parent != null ? Panel(child.Parent) : null;
			if (panel == null)
				return parentClipRect;

			var node = child.Parent!;
			var content = panel.ResolveContentMetrics(node.AbsoluteBounds.WithPosition(0, 0));

			// content.X / content.Y are relative to the node's outer box; offset by the node's
			// absolute origin to get the screen-space viewport rect.
			var viewportRect = new LayoutRect(
				node.AbsoluteBounds.X + content.X,
				node.AbsoluteBounds.Y + content.Y,
				content.Width,
				content.Height);

			// A pinned band owns its strip outright: scrolling body content must be clipped OUT
			// of those rows, or it paints over the band as soon as the body is long enough to
			// reach them. A band itself clips to the viewport like anything else.
			//
			// PERF: this runs ONCE PER CHILD during the paint walk, so it must do O(1) work and
			// allocate nothing. The band totals come from the arrange pass that preceded this paint
			// (see _bandTopRows), because they describe the PANEL and do not vary by child.
			var dock = child.Control?.Dock ?? Dock.None;
			if (dock is not (Dock.Top or Dock.Bottom) && (_bandTopRows > 0 || _bandBottomRows > 0))
			{
				viewportRect = new LayoutRect(
					viewportRect.X,
					viewportRect.Y + _bandTopRows,
					viewportRect.Width,
					Math.Max(0, viewportRect.Height - _bandTopRows - _bandBottomRows));
			}

			return parentClipRect.Intersect(viewportRect);
		}

		/// <summary>
		/// Splits a panel's children into pinned top bands, pinned bottom bands, and the scrolling
		/// body between them, by their <see cref="Dock"/> (which <c>StickyPosition</c> projects onto).
		/// </summary>
		/// <remarks>
		/// <para>
		/// This is the same partition the window root performs, applied one level down. A panel is
		/// the same shape as the root - a rectangle with optional pinned edges and a scrolling
		/// middle - and before this it was the one container that read <see cref="Dock"/> nowhere,
		/// which is why five comments across <c>Flows/</c> and <c>Dialogs/</c> documented "a ScrollablePanel does not
		/// honour StickyPosition" as a standing workaround.
		/// </para>
		/// <para>
		/// Only the vertical edges pin. <see cref="Dock.Left"/> and <see cref="Dock.Right"/> fall
		/// through to the body and scroll as ordinary children: a panel stacks vertically, so a
		/// horizontal edge has no band to claim. A caller wanting left/right docking inside a
		/// scrolling region nests a <c>GridControl</c>, which docks on both axes.
		/// </para>
		/// <para>
		/// Both band lists come back in AUTHOR order, and the arrange pass stacks each downward
		/// from its own edge. <see cref="DockAllocation.Order"/> is deliberately NOT used:
		/// it reverses a far-edge run because the dock root consumes strips off a shrinking
		/// rectangle, where reversing is what preserves author order. Stacking downward from a
		/// computed start is the opposite traversal, so applying it here would reverse a second
		/// time and put a help line above the rule declared before it.
		/// </para>
		/// </remarks>
		private static (List<LayoutNode> Top, List<LayoutNode> Body, List<LayoutNode> Bottom)
			Bands(LayoutNode node)
		{
			List<LayoutNode>? top = null, bottom = null;
			var body = new List<LayoutNode>(node.Children.Count);

			foreach (var child in node.Children)
			{
				switch (child.Control?.Dock ?? Dock.None)
				{
					case Dock.Top:
						(top ??= new List<LayoutNode>()).Add(child);
						break;

					case Dock.Bottom:
						(bottom ??= new List<LayoutNode>()).Add(child);
						break;

					default:
						body.Add(child);
						break;
				}
			}

			return (top ?? EmptyNodes, body, bottom ?? EmptyNodes);
		}

		private static readonly List<LayoutNode> EmptyNodes = new();

		/// <summary>
		/// The body children as controls, for the panel's Fill math.
		/// </summary>
		/// <remarks>
		/// The bands must NOT appear here. Their height is already taken off the viewport handed
		/// to <c>ComputeFillMetrics</c>, so leaving them in its snapshot would subtract them a
		/// second time as fixed height and starve every Fill child in the body.
		/// </remarks>
		private static IReadOnlyList<SharpConsoleUI.Controls.IWindowControl> BodyControls(
			List<LayoutNode> bodyChildren, SharpConsoleUI.Controls.ScrollablePanelControl panel)
		{
			// Fast path: nothing is docked, so the body IS the child list and the existing
			// snapshot can be reused untouched.
			if (bodyChildren.Count == panel.Children.Count)
				return panel.Children;

			var controls = new List<SharpConsoleUI.Controls.IWindowControl>(bodyChildren.Count);
			foreach (var child in bodyChildren)
				if (child.Control != null)
					controls.Add(child.Control);
			return controls;
		}

		/// <summary>
		/// The height a band child occupies: its measured height, never a Fill expansion. A band
		/// that filled would eat the body it is supposed to frame.
		/// </summary>
		private static int BandHeight(LayoutNode child) => Math.Max(0, child.DesiredSize.Height);

		/// <summary>
		/// The width children are laid out at. With horizontal scrolling enabled, children use their
		/// full content width so the overflow exists to scroll through (the viewport clip trims it);
		/// otherwise they are constrained to the visible content width. Mirrors PaintDOM.
		/// </summary>
		private static int ChildLayoutWidth(SharpConsoleUI.Controls.ScrollablePanelControl panel, int contentWidth)
		{
			return panel.HorizontalScrollEnabledInternal
				? Math.Max(contentWidth, panel.TotalContentWidthInternal)
				: contentWidth;
		}

		/// <summary>
		/// Measures children for an origin-driven body (a window root's star row). Each child is
		/// measured at the content width with unbounded height, because the body's whole job is to
		/// be taller than its viewport — that overflow is what there is to scroll through.
		/// </summary>
		/// <remarks>
		/// Returns the VIEWPORT height, not the content height, matching the panel path's contract:
		/// the slot the body occupies is the space it was given, however tall its content is. The
		/// full extent is recoverable from the arranged children.
		/// </remarks>
		private LayoutSize MeasureFromOrigin(LayoutNode node, LayoutConstraints constraints)
		{
			int width = constraints.MaxWidth;
			int contentHeight = 0;
			int widest = 0;

			// A viewport has no meaningful answer to "how tall are you against infinity". The grid
			// asks exactly that in its pass-2 wrap reflow, on the stated assumption that Fixed/Star
			// rows ignore the reported height - true for an ordinary control, but this node RECORDS
			// what it is measured against, and the unbounded pass would be the one that sticks.
			// So the last BOUNDED height wins: an unbounded ask reuses it, and flex children keep
			// being sized against the real viewport instead of collapsing to their own default cap.
			if (constraints.IsHeightEffectivelyUnbounded)
			{
				int viewport = _origin!.ViewportHeight;
				if (viewport <= 0)
					viewport = _lastBoundedHeight;
				if (viewport > 0)
					constraints = constraints.WithMaxHeight(viewport);
			}
			else
			{
				_lastBoundedHeight = constraints.MaxHeight;
			}

			// Pass one: everything that sizes to its own content. Measured unbounded, because the
			// overflow they produce is exactly what there is to scroll through.
			int flexCount = 0;
			foreach (var child in node.Children)
			{
				if (!child.IsVisible || child.Control == null)
					continue;

				if (IsFlexHeight(child))
				{
					flexCount++;
					continue;
				}

				var size = child.Measure(constraints.WithMaxHeight(int.MaxValue));
				contentHeight += size.Height;
				widest = Math.Max(widest, size.Width);
			}

			// Pass two: flex children share what is left of the VIEWPORT, not of infinity. Measuring
			// these unbounded is not merely wrong by a few rows - a Fill child asked to size itself
			// against int.MaxValue answers int.MaxValue, and the paint walk then runs two billion
			// rows. Found by ScrollbarControlFollowUpTests hanging the suite; see design.md.
			//
			// The shares are the ones arrange gives out, so a child is measured at the height it will be
			// arranged at. With no rows left to share, the window scrolls to them at their own height.
			var share = new FillShare(constraints.MaxHeight - contentHeight, flexCount);

			foreach (var child in node.Children)
			{
				if (!child.IsVisible || child.Control == null || !IsFlexHeight(child))
					continue;

				int ask = share.HasRoom
					? share.Next()
					: FillShare.HeightWithoutRoom(c => child.MeasureSize(c).Height, constraints.MaxWidth,
						child.VerticalAlignment == VerticalAlignment.Fill);

				var size = child.Measure(constraints.WithMaxHeight(ask));
				contentHeight += size.Height;
				widest = Math.Max(widest, size.Width);
			}

			ContentHeight = contentHeight;
			ContentWidth = widest;

			// Report the FULL allocation on BOTH axes, not the content size. The body is a
			// window-root viewport: it stretches to what it was given, the same way the panel path
			// reports its outer box (see the note above ArrangeChildrenCore's return).
			//
			// Width: reporting the widest child makes the grid size the body cell to that child - a
			// 1-column scrollbar gets a 1-column body, and a Stretch child never sees the window.
			//
			// Height: reporting the content height makes the grid treat it as the Star row's content
			// floor, so a body whose content is SHORTER than the viewport shrinks the viewport to
			// fit it. An empty Fill ScrollablePanel (content height 2, just its border rows) then
			// got a 2-row window instead of filling 20. The scrollable extent is published through
			// ContentHeight, which is what the window's scroll range reads; the measured size is the
			// slot, and the slot is the whole allocation.
			return new LayoutSize(width, constraints.MaxHeight);
		}

		/// <summary>
		/// Whether a body child shares the remaining viewport rather than sizing to its full content.
		/// </summary>
		/// <remarks>
		/// Kept identical to the rule the old window root used: an explicit <c>Height</c> opts out, and
		/// otherwise a <see cref="VerticalAlignment.Fill"/> child or any <see cref="IScrollableContainer"/>
		/// flexes. A scrollable container is self-bounding - it scrolls its own content inside the space
		/// it is given, so letting it grow would hand the same content to two scrollers.
		/// </remarks>
		private static bool IsFlexHeight(LayoutNode child)
			=> child.ExplicitHeight == null
				&& (child.VerticalAlignment == VerticalAlignment.Fill || child.Control is IScrollableContainer);

		/// <summary>
		/// The body's full content height as of the last origin-driven measure. The window's scroll
		/// range is derived from this.
		/// </summary>
		internal int ContentHeight { get; private set; }

		/// <summary>The widest child as of the last origin-driven measure.</summary>
		internal int ContentWidth { get; private set; }

		/// <summary>
		/// Stacks children from <c>-VerticalScrollOffset</c>, each at its full measured height.
		/// Mirrors <see cref="ArrangeChildrenCore"/> without the panel's content-metric inset and
		/// Fill helpers, which a window root has no equivalent of.
		/// </summary>
		private void ArrangeFromOrigin(LayoutNode node, LayoutRect finalRect)
		{
			var origin = _origin!;

			int childLayoutWidth = origin.HorizontalScrollEnabled
				? Math.Max(finalRect.Width, origin.TotalContentWidth)
				: finalRect.Width;

			// Flex children get a share of the viewport, recomputed here rather than read back from
			// DesiredSize: a Fill child's desired height is whatever it was last measured against,
			// and the arrange rectangle is the authority on how tall it actually gets to be.
			int fixedHeight = 0;
			int flexCount = 0;
			foreach (var child in node.Children)
			{
				if (!child.IsVisible || child.Control == null)
					continue;

				if (IsFlexHeight(child))
					flexCount++;
				else
					fixedHeight += child.DesiredSize.Height;
			}

			var share = new FillShare(finalRect.Height - fixedHeight, flexCount);

			int childX = -origin.HorizontalScrollOffset;
			int currentY = -origin.VerticalScrollOffset;

			foreach (var child in node.Children)
			{
				if (!child.IsVisible || child.Control == null)
				{
					child.Arrange(LayoutRect.Empty);
					continue;
				}

				int childHeight = share.HasRoom && IsFlexHeight(child) ? share.Next() : child.DesiredSize.Height;

				// Honour HorizontalAlignment, which the panel path does not: a panel stretches its
				// children unconditionally, but a window root positions Left/Center/Right children
				// at their own desired width.
				var (childX2, childWidth) = HorizontalPosition(child, childLayoutWidth);

				child.Arrange(new LayoutRect(childX + childX2, currentY, childWidth, childHeight));
				currentY += childHeight;
			}
		}

		/// <summary>
		/// X offset and width for a child of an origin-driven body, from its
		/// <see cref="HorizontalAlignment"/>. A window root places a Left, Center or Right child at
		/// its own desired width; only a Stretch child without an explicit width fills the body.
		/// </summary>
		private static (int X, int Width) HorizontalPosition(LayoutNode child, int availableWidth)
		{
			var alignment = child.Control?.HorizontalAlignment ?? HorizontalAlignment.Stretch;

			switch (alignment)
			{
				case HorizontalAlignment.Left:
					return (0, child.DesiredSize.Width);

				case HorizontalAlignment.Center:
					return (Math.Max(0, (availableWidth - child.DesiredSize.Width) / 2), child.DesiredSize.Width);

				case HorizontalAlignment.Right:
					return (Math.Max(0, availableWidth - child.DesiredSize.Width), child.DesiredSize.Width);

				case HorizontalAlignment.Stretch:
				default:
					// An explicit Width wins over full stretch.
					if (child.Control?.Width.HasValue == true)
						return (0, child.DesiredSize.Width);
					return (0, availableWidth);
			}
		}

		/// <summary>
		/// Builds a control→node lookup over the layout node's persistent children, so the panel's
		/// content-height/Fill helpers can measure the already-built child subtree instead of rebuilding
		/// a throwaway one. Each child control maps to its real <see cref="LayoutNode"/>.
		/// </summary>
		private static Func<SharpConsoleUI.Controls.IWindowControl, LayoutNode?> BuildChildNodeResolver(LayoutNode node)
		{
			Dictionary<SharpConsoleUI.Controls.IWindowControl, LayoutNode>? map = null;
			foreach (var child in node.Children)
			{
				if (child.Control == null)
					continue;
				map ??= new Dictionary<SharpConsoleUI.Controls.IWindowControl, LayoutNode>();
				map[child.Control] = child;
			}

			return ctrl => (map != null && map.TryGetValue(ctrl, out var n)) ? n : null;
		}
	}
}
