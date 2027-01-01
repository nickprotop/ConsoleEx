// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Layout
{
	/// <summary>
	/// Represents a node in the layout DOM tree.
	/// Wraps an IWindowControl and manages layout state (measure/arrange/paint).
	/// </summary>
	public class LayoutNode
	{
		private readonly List<LayoutNode> _children = new();
		private readonly List<LayoutNode> _portalChildren = new();

		/// <summary>
		/// Gets the parent node, if any.
		/// </summary>
		public LayoutNode? Parent { get; internal set; }

		/// <summary>
		/// Gets the children of this node.
		/// </summary>
		public IReadOnlyList<LayoutNode> Children => _children;

		/// <summary>
		/// Gets the portal children (render on top, for dropdowns/overlays).
		/// </summary>
		public IReadOnlyList<LayoutNode> PortalChildren => _portalChildren;

		/// <summary>
		/// Gets the control this node represents.
		/// </summary>
		public IWindowControl? Control { get; }

		/// <summary>
		/// Gets or sets the layout container that determines how children are arranged.
		/// </summary>
		public ILayoutContainer? Layout { get; set; }

		/// <summary>
		/// Gets a unique identifier for this node.
		/// </summary>
		public Guid Id { get; } = Guid.NewGuid();

		/// <summary>
		/// Gets or sets the vertical alignment within the parent container.
		/// </summary>
		public VerticalAlignment VerticalAlignment { get; set; } = VerticalAlignment.Top;

		/// <summary>
		/// Gets or sets the flex factor for proportional sizing (default 1.0).
		/// </summary>
		public double FlexFactor { get; set; } = 1.0;

		/// <summary>
		/// Gets or sets an explicit width for this node (null = auto).
		/// </summary>
		public int? ExplicitWidth { get; set; }

		/// <summary>
		/// Gets or sets an explicit height for this node (null = auto).
		/// </summary>
		public int? ExplicitHeight { get; set; }

		/// <summary>
		/// Gets the desired size calculated during the measure pass.
		/// </summary>
		public LayoutSize DesiredSize { get; private set; }

		/// <summary>
		/// Gets the bounds relative to the parent node.
		/// </summary>
		public LayoutRect Bounds { get; private set; }

		/// <summary>
		/// Gets the absolute bounds (screen coordinates) for rendering and hit testing.
		/// </summary>
		public LayoutRect AbsoluteBounds { get; private set; }

		/// <summary>
		/// Sets the absolute bounds externally for nodes managed by self-painting containers
		/// (e.g., ScrollablePanelControl children that are not part of DOM layout).
		/// </summary>
		internal void SetAbsoluteBounds(LayoutRect bounds)
		{
			AbsoluteBounds = bounds;
		}

		/// <summary>
		/// Gets whether this node needs to be measured.
		/// </summary>
		public bool NeedsMeasure { get; set; } = true;

		/// <summary>
		/// Gets whether this node needs to be arranged.
		/// </summary>
		public bool NeedsArrange { get; set; } = true;

		/// <summary>
		/// Gets whether this node needs to be painted.
		/// </summary>
		public bool NeedsPaint { get; set; } = true;

		/// <summary>
		/// Gets or sets whether this node is visible (participates in layout).
		/// </summary>
		public bool IsVisible { get; set; } = true;

		/// <summary>
		/// Creates a new layout node for the specified control.
		/// </summary>
		public LayoutNode(IWindowControl? control, ILayoutContainer? layout = null)
		{
			Control = control;
			Layout = layout;

			// Initialize from control properties if available
			if (control != null)
			{
				ExplicitWidth = control.Width;
				ExplicitHeight = control.Height;
				IsVisible = control.Visible;
				VerticalAlignment = control.VerticalAlignment;
			}
		}

		/// <summary>
		/// Creates a new container layout node (no control, just layout).
		/// </summary>
		public LayoutNode(ILayoutContainer layout) : this(null, layout)
		{
		}

		/// <summary>
		/// Adds a child node.
		/// </summary>
		public void AddChild(LayoutNode child)
		{
			child.Parent = this;
			_children.Add(child);
			InvalidateMeasure();
		}

		/// <summary>
		/// Inserts a child node at the specified index.
		/// </summary>
		public void InsertChild(int index, LayoutNode child)
		{
			child.Parent = this;
			_children.Insert(index, child);
			InvalidateMeasure();
		}

		/// <summary>
		/// Removes a child node.
		/// </summary>
		public bool RemoveChild(LayoutNode child)
		{
			if (_children.Remove(child))
			{
				child.Parent = null;
				InvalidateMeasure();
				return true;
			}
			return false;
		}

		/// <summary>
		/// Clears all children.
		/// </summary>
		public void ClearChildren()
		{
			foreach (var child in _children)
			{
				child.Parent = null;
			}
			_children.Clear();
			InvalidateMeasure();
		}

		/// <summary>
		/// Adds a portal child (renders on top, for dropdowns/overlays).
		/// </summary>
		public void AddPortalChild(LayoutNode child)
		{
			child.Parent = this;
			_portalChildren.Add(child);
			InvalidatePaint();
		}

		/// <summary>
		/// Removes a portal child.
		/// </summary>
		public bool RemovePortalChild(LayoutNode child)
		{
			if (_portalChildren.Remove(child))
			{
				child.Parent = null;
				InvalidatePaint();
				return true;
			}
			return false;
		}

		/// <summary>
		/// Test-only counter incremented on every <see cref="Measure"/> entry. Lets tests assert deterministically
		/// whether the Measure pass ran for a frame (the paint-only-invalidation gate). Not used in production.
		/// </summary>
		internal static long MeasureInvocationCount;

		/// <summary>One link in a measure cascade: a container, and what it offered.</summary>
		/// <param name="Layout">The layout that narrowed the offer, or null at the root.</param>
		/// <param name="Control">The control at that level, when there is one.</param>
		/// <param name="MaxWidth">The widest it passed down.</param>
		/// <param name="MaxHeight">The tallest it passed down.</param>
		/// <param name="Id">
		/// What another verb accepts for that control: its name, or its type
		/// and instance. A cascade names the container that decided a size,
		/// and that container is the next thing a reader asks about - a bare
		/// type cannot be handed back once an application has two of them.
		/// </param>
		public readonly record struct MeasureLink(
			string? Layout, string? Control, int MaxWidth, int MaxHeight, string? Id = null);

		/// <summary>Which ancestor's offer a control's final size came from.</summary>
		/// <param name="Width">The cascade index that set the width ceiling, or -1.</param>
		/// <param name="Height">The cascade index that set the height ceiling, or -1.</param>
		/// <remarks>
		/// "Why is this forty wide" has an answer, and it is usually a container
		/// several levels up rather than the control itself. The deciding link is
		/// the OUTERMOST one offering the same ceiling the control finally got:
		/// anything narrower below it would have narrowed the result too.
		/// </remarks>
		public readonly record struct MeasureDecidedBy(int Width, int Height);

		/// <summary>
		/// One recorded measure: what a control asked for, and the chain of offers
		/// that got it there.
		/// </summary>
		/// <param name="Control">The control's name, or its type when it has none.</param>
		/// <param name="MaxWidth">The widest it was allowed to be.</param>
		/// <param name="MaxHeight">The tallest it was allowed to be.</param>
		/// <param name="DesiredWidth">The width it asked for.</param>
		/// <param name="DesiredHeight">The height it asked for.</param>
		/// <param name="Cascade">
		/// The containers above it, outermost first, each with the offer it made.
		/// Reading down the chain shows WHERE a size was decided, in the way a
		/// browser's rule cascade shows which rule won.
		/// </param>
		/// <param name="DecidedBy">Which link in the cascade set each ceiling.</param>
		/// <param name="Id"></param>
		public readonly record struct MeasureEntry(
			string? Control, int MaxWidth, int MaxHeight, int DesiredWidth, int DesiredHeight,
			System.Collections.Generic.IReadOnlyList<MeasureLink> Cascade,
			MeasureDecidedBy DecidedBy,
			string? Id = null);

		/// <summary>How many measures the trace keeps before dropping the oldest.</summary>
		private const int MeasureTraceLimit = 1024;

		/// <summary>
		/// The recorded measures, per thread.
		/// </summary>
		/// <remarks>
		/// Per thread rather than shared, because measure tracing is scoped by
		/// whoever asked and two scopes can be open at once - two windows being
		/// probed, or two tests running in parallel. A shared buffer would hand
		/// each of them the other's entries, which is worse than no answer: the
		/// numbers would look plausible and belong to a different window.
		/// <para>
		/// Layout runs on the thread that asked for it, so per-thread is also
		/// per-probe without needing a handle to pass around.
		/// </para>
		/// </remarks>
		[ThreadStatic]
		private static System.Collections.Generic.Queue<MeasureEntry>? _measureTrace;

		/// <summary>How many live systems have asked for measure tracing.</summary>
		/// <remarks>
		/// A count rather than a flag, and static rather than a reference to the
		/// system, because a layout node has no system to ask and
		/// <see cref="Measure"/> runs for every node on every relayout - one
		/// volatile read is the whole cost when nothing is tracing.
		/// <para>
		/// Counting matters because the switch is process-wide: a flag set by one
		/// system would stay on after it was gone, and every other system in the
		/// process would quietly start paying for diagnostics it never asked for.
		/// </para>
		/// </remarks>
		[ThreadStatic]
		private static int _measureTracers;

		/// <summary>Whether THIS thread is recording measures.</summary>
		internal static bool TraceMeasures => _measureTracers > 0;

		/// <summary>
		/// Starts recording measures, until the returned token is disposed.
		/// </summary>
		/// <returns>A token that stops recording when disposed.</returns>
		/// <remarks>
		/// Scoped by the CALLER rather than switched on for a system's lifetime.
		/// Measure runs for every node on every relayout, and a trace left on is
		/// a cost paid by every window in the process - including ones that never
		/// asked. A probe turns it on around the frames it wants and off again.
		/// </remarks>
		public static IDisposable BeginMeasureTracing() => new MeasureTracingToken();

		private sealed class MeasureTracingToken : IDisposable
		{
			private bool _released;

			internal MeasureTracingToken() => _measureTracers++;

			public void Dispose()
			{
				if (_released) return;
				_released = true;
				_measureTracers--;
			}
		}

		#region Layout pass

		[ThreadStatic]
		private static long _currentEpoch;

		private static long _lastEpoch;

		private LayoutConstraints _lastConstraints;
		private long _measuredEpoch;
		private List<(LayoutConstraints Constraints, LayoutSize Size)>? _otherSizes;

		/// <summary>
		/// The layout pass running on this thread, or 0 outside of one. Nothing a control is measured from
		/// changes within a pass, so a size worked out once holds until the next.
		/// </summary>
		internal static long CurrentEpoch => _currentEpoch;

		/// <summary>A number for a new layout pass.</summary>
		internal static long NextEpoch() => System.Threading.Interlocked.Increment(ref _lastEpoch);

		/// <summary>
		/// Runs until disposed as part of a layout pass. The frames that only repaint, and the painting of any
		/// frame, belong to the last pass that measured.
		/// </summary>
		internal static PassScope EnterPass(long epoch) => new(epoch);

		internal readonly struct PassScope : IDisposable
		{
			private readonly long _outer;

			internal PassScope(long epoch)
			{
				_outer = _currentEpoch;
				_currentEpoch = epoch;
			}

			public void Dispose() => _currentEpoch = _outer;
		}

		private bool IsMeasuredThisPass => _currentEpoch != 0 && _measuredEpoch == _currentEpoch && !NeedsMeasure;

		/// <summary>Keeps the current size as an answer for <see cref="MeasureSize"/> before another replaces it.</summary>
		private void RememberSize()
		{
			if (IsMeasuredThisPass)
				(_otherSizes ??= new()).Add((_lastConstraints, DesiredSize));
			else
				_otherSizes?.Clear();
		}

		/// <summary>
		/// The size this node would have under some constraints. Unlike <see cref="Measure"/> it may leave the
		/// node measured for others, so whoever arranges it calls <see cref="EnsureMeasured"/> first. A
		/// container that tries several widths asks here, or each level of nesting multiplies the work.
		/// </summary>
		internal LayoutSize MeasureSize(LayoutConstraints constraints)
		{
			if (IsMeasuredThisPass && _otherSizes != null)
			{
				foreach (var (tried, size) in _otherSizes)
					if (tried == constraints) return size;
			}
			return Measure(constraints);
		}

		/// <summary>
		/// Where this node goes in a row that is otherwise all its own: an explicit width narrows it, and its
		/// alignment then places it.
		/// </summary>
		internal (int X, int Width) HorizontalSlot(int available)
		{
			if (ExplicitWidth == null || DesiredSize.Width >= available)
				return (0, available);

			int width = DesiredSize.Width;
			return Control?.HorizontalAlignment switch
			{
				HorizontalAlignment.Center => ((available - width) / 2, width),
				HorizontalAlignment.Right => (available - width, width),
				_ => (0, width)
			};
		}

		/// <summary>
		/// Leaves this node measured for the constraints it is about to be arranged for, measuring it again
		/// only if the last ones were others.
		/// </summary>
		internal void EnsureMeasured(LayoutConstraints constraints)
		{
			if (NeedsMeasure || _lastConstraints != constraints)
				Measure(constraints);
		}

		#endregion

		/// <summary>Records a measure and the offers that led to it, when tracing is on.</summary>
		/// <remarks>
		/// Only LEAF measures are recorded. Every container measures too, and
		/// recording those as well would bury the controls a reader is looking
		/// for under the scaffolding that holds them - the containers appear in
		/// each leaf's cascade instead, which is where they answer something.
		/// </remarks>
		private void RecordMeasure(LayoutConstraints constraints, LayoutSize desired)
		{
			if (!TraceMeasures) return;
			if (Control == null) return;

			// Outermost first, so reading down the list follows the offer as it
			// narrows - the order a cascade is read in.
			var cascade = new System.Collections.Generic.List<MeasureLink>();
			for (var node = Parent; node != null; node = node.Parent)
			{
				cascade.Add(new MeasureLink(
					node.Layout?.GetType().Name,
					node.Control?.Name ?? node.Control?.GetType().Name,
					node.LastOfferedWidth, node.LastOfferedHeight,
					node.Control is { } c ? Diagnostics.Socket.DiagnosticsSerializer.ControlId(c) : null));
			}
			cascade.Reverse();

			// The NARROWEST ancestor is the one that bounded the result. An earlier
			// version looked for the outermost link whose offer EQUALLED the final
			// ceiling, which silently named nobody whenever the innermost container
			// narrowed further than it had been offered - subtracting its own
			// padding, say. A real chart came back offered 85 inside a panel
			// offering 88, and every link read "did not set this", so the cascade
			// showed the chain and never answered the question it exists for.
			//
			// Later links win ties, so the innermost container that bounded the
			// value is credited rather than a distant ancestor that happened to
			// offer the same number.
			int widthFrom = -1, heightFrom = -1;
			for (int i = 0; i < cascade.Count; i++)
			{
				if (widthFrom < 0 || cascade[i].MaxWidth <= cascade[widthFrom].MaxWidth)
					widthFrom = i;
				if (heightFrom < 0 || cascade[i].MaxHeight <= cascade[heightFrom].MaxHeight)
					heightFrom = i;
			}

			var trace = _measureTrace ??= new System.Collections.Generic.Queue<MeasureEntry>();
			{
				if (trace.Count >= MeasureTraceLimit) trace.Dequeue();

				trace.Enqueue(new MeasureEntry(
					Control.Name ?? Control.GetType().Name,
					constraints.MaxWidth, constraints.MaxHeight,
					desired.Width, desired.Height,
					cascade,
					new MeasureDecidedBy(widthFrom, heightFrom),
					Diagnostics.Socket.DiagnosticsSerializer.ControlId(Control)));
			}
		}

		/// <summary>The width this node was last offered, for a child's cascade.</summary>
		internal int LastOfferedWidth { get; private set; }

		/// <summary>The height this node was last offered, for a child's cascade.</summary>
		internal int LastOfferedHeight { get; private set; }

		/// <summary>Empties the trace without reading it.</summary>
		public static void ClearMeasureTrace() => _measureTrace?.Clear();

		/// <summary>
		/// Returns the measures recorded since the last call, and clears them.
		/// </summary>
		/// <remarks>
		/// The layout tree reports desired against arranged, which says a control
		/// wanted one size and got another - without saying what it was ALLOWED
		/// to want. A chart measuring itself at int.MaxValue rows is obvious once
		/// you can see it was handed an unbounded height, and a puzzle until then.
		/// </remarks>
		public static System.Collections.Generic.IReadOnlyList<MeasureEntry> ConsumeMeasureTrace()
		{
			if (_measureTrace == null) return Array.Empty<MeasureEntry>();

			var snapshot = _measureTrace.ToArray();
			_measureTrace.Clear();
			return snapshot;
		}

		/// <summary>
		/// Measures this node and all its children.
		/// Returns the desired size based on content and constraints.
		/// </summary>
		public LayoutSize Measure(LayoutConstraints constraints)
		{
			if (IsMeasuredThisPass && _lastConstraints == constraints)
				return DesiredSize;

			RememberSize();
			System.Threading.Interlocked.Increment(ref MeasureInvocationCount);
			_lastConstraints = constraints;
			_measuredEpoch = _currentEpoch;

			if (!IsVisible)
			{
				DesiredSize = LayoutSize.Zero;
				NeedsMeasure = false;
				return DesiredSize;
			}

			// Apply explicit sizes to constraints
			var effectiveConstraints = constraints;
			if (ExplicitWidth.HasValue)
			{
				var clampedWidth = Math.Clamp(ExplicitWidth.Value, effectiveConstraints.MinWidth, effectiveConstraints.MaxWidth);
				effectiveConstraints = effectiveConstraints
					.WithMinWidth(clampedWidth)
					.WithMaxWidth(clampedWidth);
			}
			if (ExplicitHeight.HasValue)
			{
				var clampedHeight = Math.Clamp(ExplicitHeight.Value, effectiveConstraints.MinHeight, effectiveConstraints.MaxHeight);
				effectiveConstraints = effectiveConstraints
					.WithMinHeight(clampedHeight)
					.WithMaxHeight(clampedHeight);
			}

			LastOfferedWidth = effectiveConstraints.MaxWidth;
			LastOfferedHeight = effectiveConstraints.MaxHeight;

			LayoutSize desiredSize;

			if (LayoutHasWork)
			{
				// Container with children - use layout algorithm
				desiredSize = Layout.MeasureChildren(this, effectiveConstraints);
			}
			else if (Control != null)
			{
				// Leaf node - measure control content
				desiredSize = MeasureControl(effectiveConstraints);
			}
			else
			{
				// Empty container
				desiredSize = LayoutSize.Zero;
			}

			// Constrain to bounds
			DesiredSize = effectiveConstraints.Constrain(desiredSize);
			NeedsMeasure = false;

			RecordMeasure(effectiveConstraints, DesiredSize);

			return DesiredSize;
		}

		/// <summary>
		/// Whether the layout has anything to place. A grid can: cells with a border or background but
		/// no content are drawn too, and have no child node to stand for them.
		/// </summary>
		private bool LayoutHasWork => Layout != null && (_children.Count > 0 || Layout is GridLayout);

		/// <summary>
		/// Measures the control's content to determine its desired size.
		/// </summary>
		protected virtual LayoutSize MeasureControl(LayoutConstraints constraints)
		{
			if (Control == null)
				return LayoutSize.Zero;

			// Use native DOM measurement if available
			if (Control is IDOMMeasurable measurable)
			{
				return measurable.MeasureDOM(constraints);
			}

			// Use native DOM painting interface if available (it also measures)
			if (Control is IDOMPaintable paintable)
			{
				return paintable.MeasureDOM(constraints);
			}

			// All controls must implement IDOMPaintable
			throw new NotSupportedException($"Control {Control.GetType().Name} must implement IDOMPaintable or IDOMMeasurable for DOM-based layout.");
		}

		/// <summary>
		/// Arranges this node and all its children within the given bounds.
		/// </summary>
		public void Arrange(LayoutRect finalRect)
		{
			if (!IsVisible)
			{
				Bounds = LayoutRect.Empty;
				AbsoluteBounds = LayoutRect.Empty;
				NeedsArrange = false;
				return;
			}

			Bounds = finalRect;

			// Calculate absolute bounds
			if (Parent != null)
			{
				AbsoluteBounds = new LayoutRect(
					Parent.AbsoluteBounds.X + finalRect.X,
					Parent.AbsoluteBounds.Y + finalRect.Y,
					finalRect.Width,
					finalRect.Height);
			}
			else
			{
				AbsoluteBounds = finalRect;
			}

			// Arrange children using layout algorithm
			if (LayoutHasWork)
			{
				Layout.ArrangeChildren(this, new LayoutRect(0, 0, finalRect.Width, finalRect.Height));
			}

			NeedsArrange = false;
			NeedsPaint = true;
		}

		/// <summary>
		/// Paints this node and all its children to the buffer.
		/// </summary>
		public void Paint(CharacterBuffer buffer, LayoutRect clipRect)
		{
			if (!IsVisible)
			{
				return;
			}

			// Calculate visible area (intersection of our bounds with clip rect)
			var visibleBounds = AbsoluteBounds.Intersect(clipRect);
			if (visibleBounds.IsEmpty)
			{
				return;
			}

			// Paint control content
			if (Control != null)
			{
				PaintControl(buffer, visibleBounds);
			}

			// Paint children
			foreach (var child in _children)
			{
				// Use region-specific clipping if the layout supports it
				var childClipRect = visibleBounds;
				if (Layout is IRegionClippingLayout regionLayout)
				{
					childClipRect = regionLayout.GetPaintClipRect(child, visibleBounds);
				}
				child.Paint(buffer, childClipRect);
			}

			// Paint portal children last (on top)
			foreach (var portal in _portalChildren)
			{
				portal.Paint(buffer, clipRect); // Portals clip to full area, not our bounds
			}

			NeedsPaint = false;
		}

		/// <summary>
		/// Paints this node and all its children to the buffer with specified default colors.
		/// Used by ScrollablePanelControl to propagate resolved fg/bg colors through subtrees.
		/// </summary>
		public void Paint(CharacterBuffer buffer, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			if (!IsVisible)
			{
				return;
			}

			// Calculate visible area (intersection of our bounds with clip rect)
			var visibleBounds = AbsoluteBounds.Intersect(clipRect);
			if (visibleBounds.IsEmpty)
			{
				return;
			}

			// Paint control content with specified colors
			if (Control != null)
			{
				PaintControl(buffer, visibleBounds, defaultFg, defaultBg);
			}

			// Paint children
			foreach (var child in _children)
			{
				var childClipRect = visibleBounds;
				if (Layout is IRegionClippingLayout regionLayout)
				{
					childClipRect = regionLayout.GetPaintClipRect(child, visibleBounds);
				}
				child.Paint(buffer, childClipRect, defaultFg, defaultBg);
			}

			// Paint portal children last (on top)
			foreach (var portal in _portalChildren)
			{
				portal.Paint(buffer, clipRect, defaultFg, defaultBg);
			}

			NeedsPaint = false;
		}

		/// <summary>
		/// Paints the control's content to the buffer.
		/// </summary>
		protected virtual void PaintControl(CharacterBuffer buffer, LayoutRect clipRect)
		{
			PaintControl(buffer, clipRect, Color.White, Color.Black);
		}

		/// <summary>
		/// Paints the control's content to the buffer with specified default colors.
		/// </summary>
		protected virtual void PaintControl(CharacterBuffer buffer, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			if (Control == null)
				return;

			// Use native DOM painting if available
			if (Control is IDOMPaintable paintable)
			{
				// The buffer holds the control to its area, so a paint that ignores clipRect
				// cannot draw over a neighbour.
				var outer = buffer.NarrowWriteClip(clipRect);
				try
				{
					paintable.PaintDOM(buffer, AbsoluteBounds, clipRect, defaultFg, defaultBg);
					Helpers.DisabledLook.Apply(Control, buffer, AbsoluteBounds, clipRect);
				}
				finally
				{
					buffer.RestoreWriteClip(outer);
				}
				return;
			}

			// All controls must implement IDOMPaintable
			throw new NotSupportedException($"Control {Control.GetType().Name} must implement IDOMPaintable for DOM-based layout.");
		}

		/// <summary>
		/// Invalidates measure for this node and propagates up to ancestors.
		/// </summary>
		public void InvalidateMeasure()
		{
			NeedsMeasure = true;
			NeedsArrange = true;
			NeedsPaint = true;
			Parent?.InvalidateMeasure();
		}

		/// <summary>
		/// Invalidates arrange for this node and propagates down to descendants.
		/// </summary>
		public void InvalidateArrange()
		{
			NeedsArrange = true;
			NeedsPaint = true;
			foreach (var child in _children)
			{
				child.InvalidateArrange();
			}
		}

		/// <summary>
		/// Invalidates paint for this node only.
		/// </summary>
		public void InvalidatePaint()
		{
			NeedsPaint = true;
		}

		/// <summary>
		/// Finds a node by its control.
		/// </summary>
		public LayoutNode? FindByControl(IWindowControl control)
		{
			if (Control == control)
				return this;

			foreach (var child in _children)
			{
				var found = child.FindByControl(control);
				if (found != null)
					return found;
			}

			foreach (var portal in _portalChildren)
			{
				var found = portal.FindByControl(control);
				if (found != null)
					return found;
			}

			return null;
		}

		/// <summary>
		/// Performs hit testing to find the node at the specified absolute position.
		/// </summary>
		public virtual LayoutNode? HitTest(int x, int y)
			=> HitTest(x, y, LayoutRect.Infinite);

		/// <summary>
		/// Hit-tests within an inherited clip rectangle that accumulates each ancestor's visible region,
		/// mirroring the way <see cref="Paint(CharacterBuffer, LayoutRect)"/> threads a clip rect down the
		/// tree. A node is only hittable where it is actually VISIBLE: the intersection of its own bounds
		/// with the inherited clip. This keeps hit-testing SYMMETRIC with paint, so a child painted clipped
		/// to its container's region (e.g. a Left-aligned control wider than its grid cell, clipped to the
		/// cell) is also HIT only within that region — it can no longer steal a click aimed at a sibling
		/// cell it visually overflows (the GridControl-in-HGC overlap that broke bordered-header clicks).
		/// </summary>
		public virtual LayoutNode? HitTest(int x, int y, LayoutRect clipRect)
		{
			if (!IsVisible)
				return null;

			// The node's visible area is its bounds intersected with the inherited clip. A hit must land
			// inside that visible area (matching paint's visibleBounds = AbsoluteBounds ∩ clipRect).
			var visibleBounds = AbsoluteBounds.Intersect(clipRect);
			if (visibleBounds.IsEmpty)
				return null;

			// Portal children clip to the full area, not our bounds (matching paint), so they are asked
			// before a point outside our bounds is turned away.
			for (int i = _portalChildren.Count - 1; i >= 0; i--)
			{
				var hit = _portalChildren[i].HitTest(x, y, clipRect);
				if (hit != null)
					return hit;
			}

			if (!visibleBounds.Contains(x, y))
				return null;

			// Children in reverse order (last painted = on top). Each child inherits this node's visible
			// region, narrowed by region-specific clipping when the layout supplies it (same call paint
			// makes via GetPaintClipRect), so the child can never be hit outside where it can paint.
			var regionLayout = Layout as IRegionClippingLayout;
			for (int i = _children.Count - 1; i >= 0; i--)
			{
				var childClip = regionLayout != null
					? regionLayout.GetPaintClipRect(_children[i], visibleBounds)
					: visibleBounds;
				var hit = _children[i].HitTest(x, y, childClip);
				if (hit != null)
					return hit;
			}

			// Return this node if we have a control
			return Control != null ? this : null;
		}

		/// <summary>
		/// Gets the depth of this node in the tree (root = 0).
		/// </summary>
		public int GetDepth()
		{
			int depth = 0;
			var current = Parent;
			while (current != null)
			{
				depth++;
				current = current.Parent;
			}
			return depth;
		}

		/// <summary>
		/// Gets the root node of this tree.
		/// </summary>
		public LayoutNode GetRoot()
		{
			var current = this;
			while (current.Parent != null)
			{
				current = current.Parent;
			}
			return current;
		}

		/// <summary>
		/// Visits all nodes in the tree (depth-first).
		/// </summary>
		public void Visit(Action<LayoutNode> action)
		{
			action(this);
			foreach (var child in _children)
			{
				child.Visit(action);
			}
			foreach (var portal in _portalChildren)
			{
				portal.Visit(action);
			}
		}

		/// <summary>
		/// Returns a debug string representation of the node tree.
		/// </summary>
		public string ToDebugString(int indent = 0)
		{
			var prefix = new string(' ', indent * 2);
			var name = Control?.GetType().Name ?? "Container";
			var result = $"{prefix}{name} desired={DesiredSize.Width}x{DesiredSize.Height} bounds=({AbsoluteBounds.X},{AbsoluteBounds.Y} {AbsoluteBounds.Width}x{AbsoluteBounds.Height})";

			var sb = new System.Text.StringBuilder(result);
			foreach (var child in _children)
			{
				sb.Append('\n').Append(child.ToDebugString(indent + 1));
			}

			foreach (var portal in _portalChildren)
			{
				sb.Append('\n').Append(prefix).Append("  [Portal]").Append(portal.ToDebugString(indent + 2));
			}

			return sb.ToString();
		}
	}
}
