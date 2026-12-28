// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	public partial class ScrollablePanelControl
	{
		#region Child Control Management

		/// <summary>
		/// Adds a child control to the panel.
		/// This method is not thread-safe and must be called from the UI thread.
		/// For multi-threaded scenarios, queue additions and process them during paint.
		/// </summary>
		public void AddControl(IWindowControl control)
		{
			lock (_childrenLock)
			{
				_children.Add(control);
			}
			control.Container = this;
			// If the panel has focus but no focused child yet, focus the new control
			// if it's focusable. Restores focus routing after ClearContents.
			if (HasFocus && GetFocusedChildFromCoordinator() == null &&
				control.Visible &&
				control is IFocusableControl fc && fc.CanReceiveFocus)
			{
				var w = this.GetParentWindow();
				if (w != null)
					w.FocusManager.SetFocus(fc, FocusReason.Programmatic);
				else
					fc.Container?.Invalidate(Invalidation.Repaint);
			}
			// SPC is a layout-tree participant: a new child must be built into the DOM tree
			// (a plain Invalidate only re-measures the existing tree, which would omit it).
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Inserts a child control at the specified index in the panel.
		/// This method is not thread-safe and must be called from the UI thread.
		/// </summary>
		/// <param name="index">The zero-based index at which to insert the control.</param>
		/// <param name="control">The control to insert.</param>
		public void InsertControl(int index, IWindowControl control)
		{
			lock (_childrenLock)
			{
				index = Math.Clamp(index, 0, _children.Count);
				_children.Insert(index, control);
			}
			control.Container = this;
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Removes a child control from the panel.
		/// This method is not thread-safe and must be called from the UI thread.
		/// </summary>
		public void RemoveControl(IWindowControl control)
		{
			// If removing the focused child, clear focus
			var focusedChild = GetFocusedChildFromCoordinator();
			if (focusedChild != null && focusedChild == control as IInteractiveControl)
			{
				var w1 = this.GetParentWindow();
				if (w1 != null) w1.FocusManager.SetFocus(null, FocusReason.Programmatic);
			}

			// Clear remembered child if it's being removed
			if (_lastInternalFocusedChild == control as IInteractiveControl)
				_lastInternalFocusedChild = null;

			bool removed;
			lock (_childrenLock)
			{
				removed = _children.Remove(control);
			}

			if (removed)
			{
				control.Container = null;

				// If we're no longer focusable (lost all children and no scrolling), lose focus
				if (HasFocus && !CanReceiveFocus)
				{
					this.GetParentWindow()?.FocusManager.SetFocus(null, FocusReason.Programmatic);
				}

				ControlRemoval.Release(control);
				this.GetParentWindow()?.ForceRebuildLayout();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Removes all child controls from the panel.
		/// </summary>
		public void ClearContents()
		{
			// If this panel or a child has focus, retain focus on the panel itself
			// (children are being removed, but the panel is still a valid focus target)
			var window = this.GetParentWindow();
			if (window?.FocusManager?.IsInFocusPath(this) == true)
				window.FocusManager.SetFocus(this, FocusReason.Programmatic);
			_lastInternalFocusedChild = null;

			List<IWindowControl> snapshot;
			lock (_childrenLock)
			{
				snapshot = new List<IWindowControl>(_children);
				_children.Clear();
			}

			foreach (var child in snapshot)
			{
				child.Container = null;
				ControlRemoval.Remove(child);
			}

			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Gets the collection of child controls.
		/// </summary>
		public IReadOnlyList<IWindowControl> Children
		{
			get { lock (_childrenLock) { return new List<IWindowControl>(_children); } }
		}

		/// <inheritdoc />
		void IControlHost.ClearControls() => ClearContents();

		#endregion

		#region Shared Child Layout

		/// <summary>
		/// Measures a single child at the given constraints and returns its desired height. Uses the
		/// persistent layout node from the current pass or the window's layout tree,
		/// so the child's already-built subtree is reused instead of rebuilt from scratch via
		/// <see cref="LayoutNodeFactory.CreateSubtree"/>. Falls back to building a throwaway subtree
		/// when no persistent node is available (detached / unit-test direct calls), preserving the
		/// original behavior of those paths. The measurement (constraints, width re-measure) is
		/// identical either way — only the subtree-build is avoided.
		/// </summary>
		private int MeasureChildHeight(IWindowControl child, LayoutConstraints constraints)
		{
			var node = _childNodeResolver?.Invoke(child);
			if (node == null)
			{
				var arrangedNode = this.GetParentWindow()?.Renderer?.GetLayoutNode(child);
				// Ignore bounds-only placeholders registered by self-painting containers. A real
				// child subtree is attached to this panel; structural changes clear the renderer map.
				if (arrangedNode != null && ReferenceEquals(arrangedNode.Parent?.Control, this))
				{
					node = arrangedNode;
					// Scroll methods can run after property changes but before the next layout pass.
					// Refresh the values a newly built subtree would have read from each control.
					RefreshMeasureProperties(node);
				}
			}

			node ??= LayoutNodeFactory.CreateSubtree(child);
			node.IsVisible = true;
			return node.MeasureSize(constraints).Height;
		}

		private static void RefreshMeasureProperties(LayoutNode node)
		{
			if (node.Control is { } control)
			{
				node.ExplicitWidth = control.Width;
				node.ExplicitHeight = control.Height;
				node.IsVisible = control.Visible;
				node.VerticalAlignment = control.VerticalAlignment;
				if (control is ColumnContainer column)
					node.FlexFactor = column.FlexFactor;
			}
			for (int i = 0; i < node.Children.Count; i++)
				RefreshMeasureProperties(node.Children[i]);
		}


		/// <summary>
		/// A visible child together with its content-space vertical position and the height
		/// it occupies in the panel's stacked layout.
		/// </summary>
		internal readonly struct ChildSlot
		{
			public ChildSlot(IWindowControl control, int top, int height, bool pinned = false)
			{
				Control = control;
				Top = top;
				Height = height;
				Pinned = pinned;
			}

			/// <summary>
			/// Whether the child is docked to the top or bottom edge. It does not scroll, so its
			/// <see cref="Top"/> is its row in the viewport.
			/// </summary>
			public bool Pinned { get; }

			/// <summary>The child control.</summary>
			public IWindowControl Control { get; }

			/// <summary>The child's top edge in content-space (before scroll offset is applied).</summary>
			public int Top { get; }

			/// <summary>The vertical space the child occupies in the stack.</summary>
			public int Height { get; }
		}

		/// <summary>
		/// Runs the first Fill pass: measures non-Fill children to get their total fixed
		/// height, counts Fill children, and derives the per-Fill-child height. This is the
		/// single definition of the Fill metrics shared by the paint pass and the hit-test
		/// layout, so the two can never disagree.
		/// </summary>
		/// <param name="snapshot">The children to measure.</param>
		/// <param name="contentWidth">Width children are measured at.</param>
		/// <param name="viewportHeight">
		/// The available height to distribute. Pass a value &gt; 0 to override
		/// <see cref="_viewportHeight"/> (used by the content-height measure when re-measuring at a
		/// reduced width for the scrollbar); pass -1 to use the current <see cref="_viewportHeight"/>.
		/// </param>
		internal (int fixedHeight, int fillCount, int perFillHeight) ComputeFillMetrics(
			IReadOnlyList<IWindowControl> snapshot, int contentWidth, int viewportHeight = -1)
		{
			int vh = viewportHeight >= 0 ? viewportHeight : _viewportHeight;

			// PERF: the per-Fill height is only derived from fixedHeight when there is at least one
			// Fill child; with zero Fill children perFillHeight == vh and fixedHeight is unused. So
			// scan for Fill children first (cheap, no measure) and only run the O(children) measuring
			// loop when it actually contributes. Callers all ignore fixedHeight/fillCount unless a
			// Fill child exists, so this is byte-identical (fixedHeight reported as 0 when no Fill).
			int fillCount = 0;
			foreach (var child in snapshot)
			{
				if (child.Visible && FillsHeight(child))
					fillCount++;
			}

			int fixedHeight = 0;
			if (vh > 0 && fillCount > 0)
			{
				foreach (var child in snapshot)
				{
					if (!child.Visible || FillsHeight(child)) continue;
					fixedHeight += MeasureChildHeight(child, new LayoutConstraints(1, contentWidth, 1, int.MaxValue));
				}
			}

			int perFillHeight = (vh > 0 && fillCount > 0)
				? Math.Max(0, (vh - fixedHeight) / fillCount) : vh;

			return (fixedHeight, fillCount, perFillHeight);
		}

		/// <summary>Whether a child takes a share of the height that is left. An explicit height is its own.</summary>
		internal static bool FillsHeight(IWindowControl child) =>
			child.VerticalAlignment == VerticalAlignment.Fill && child.Height == null;

		/// <summary>The rows the Fill children have between them, to be handed out with <see cref="NextFillSlot"/>.</summary>
		internal FillShare ShareAmongFill(IReadOnlyList<IWindowControl> children, int contentWidth, int viewportHeight = -1)
		{
			var (fixedHeight, fillCount, _) = ComputeFillMetrics(children, contentWidth, viewportHeight);
			return new FillShare((viewportHeight >= 0 ? viewportHeight : _viewportHeight) - fixedHeight, fillCount);
		}

		/// <summary>The rows of the next child when it fills, and 0 for one that does not.</summary>
		internal int NextFillSlot(ref FillShare share, IWindowControl child, int contentWidth, int viewportHeight = -1)
		{
			int vh = viewportHeight >= 0 ? viewportHeight : _viewportHeight;
			if (vh <= 0 || !FillsHeight(child)) return 0;
			return share.HasRoom
				? share.Next()
				: FillShare.HeightWithoutRoom(constraints => MeasureChildHeight(child, constraints), contentWidth, fills: true);
		}

		/// <summary>
		/// The height a single child occupies given the shared Fill metrics. A Fill child fills
		/// its allocated slot (<paramref name="perFillHeight"/>) even when its content is shorter;
		/// a content-sized child uses its measured DesiredSize so it can overflow and be scrolled.
		/// </summary>
		/// <param name="child">The child to measure.</param>
		/// <param name="contentWidth">Width the child is measured at.</param>
		/// <param name="perFillHeight">The per-Fill-child slot height from <see cref="ComputeFillMetrics"/>.</param>
		/// <param name="viewportHeight">Override for <see cref="_viewportHeight"/>; -1 uses the current value.</param>
		internal int ComputeChildHeight(IWindowControl child, int contentWidth, int perFillHeight, int viewportHeight = -1)
		{
			int vh = viewportHeight >= 0 ? viewportHeight : _viewportHeight;
			bool isFillChild = vh > 0 && FillsHeight(child);

			// A Fill child that reports a hard minimum when filled (IFillReportsMinimumHeight, e.g. a
			// GridControl whose fixed rows neither shrink nor self-scroll) is measured UNBOUNDED so its
			// true minimum is discovered; the Max below then keeps it at the slot when there is room and
			// lets it overflow (so this panel scrolls) when the viewport is shorter than that minimum.
			// Self-scrolling Fill children are not marked and keep measuring at the slot.
			bool reportsMinWhenFilled = child is IFillReportsMinimumHeight;
			int maxChildHeight = (isFillChild && !reportsMinWhenFilled) ? perFillHeight : int.MaxValue;

			int measuredHeight = MeasureChildHeight(child, new LayoutConstraints(1, contentWidth, 1, maxChildHeight));

			return isFillChild
				? Math.Max(measuredHeight, perFillHeight)
				: measuredHeight;
		}

		/// <summary>
		/// Computes the laid-out slot (top + height) of every visible child using the SAME
		/// two-pass Fill algorithm the paint pass uses. This is the single source of truth for
		/// child heights: paint, hit-testing, coordinate translation and scroll-into-view all
		/// consume it, so they can never disagree about where a child is.
		/// </summary>
		/// <param name="contentWidth">The content width children are measured at (must match paint).</param>
		internal List<ChildSlot> GetVisibleChildLayout(int contentWidth)
		{
			List<IWindowControl> snapshot;
			lock (_childrenLock) { snapshot = new List<IWindowControl>(_children); }

			var result = new List<ChildSlot>();
			var body = snapshot;
			int bodyViewport = -1;
			int currentY = 0;

			if (snapshot.Any(IsDockedToEdge))
			{
				// The same split ScrollLayout arranges: the top band from the first row down, the bottom band
				// ending on the last, and the body scrolling between them.
				body = snapshot.Where(child => !IsDockedToEdge(child)).ToList();
				currentY = AddBand(result, snapshot, Dock.Top, contentWidth, 0);

				int bottomRows = AddBand(new List<ChildSlot>(), snapshot, Dock.Bottom, contentWidth, 0);
				AddBand(result, snapshot, Dock.Bottom, contentWidth, Math.Max(currentY, VisibleContentHeight - bottomRows));
				bodyViewport = Math.Max(0, VisibleContentHeight - currentY - bottomRows);
			}

			var fill = ShareAmongFill(body, contentWidth, bodyViewport);

			// Assign each visible child its slot.
			foreach (var child in body)
			{
				if (!child.Visible) continue;

				int childHeight = ComputeChildHeight(child, contentWidth, NextFillSlot(ref fill, child, contentWidth, bodyViewport), bodyViewport);
				result.Add(new ChildSlot(child, currentY, childHeight));
				currentY += childHeight;
			}

			return result;
		}

		private static bool IsDockedToEdge(IWindowControl child) => child.Dock is Dock.Top or Dock.Bottom;

		/// <summary>Adds the slots of one docked band from a row down, and returns the row after it.</summary>
		private int AddBand(List<ChildSlot> slots, List<IWindowControl> children, Dock edge, int contentWidth, int top)
		{
			foreach (var child in children)
			{
				if (!child.Visible || child.Dock != edge) continue;

				int height = MeasureChildHeight(child, new LayoutConstraints(1, contentWidth, 1, int.MaxValue));
				slots.Add(new ChildSlot(child, top, height, pinned: true));
				top += height;
			}
			return top;
		}

		/// <summary>The slot drawn at a viewport row, or null for none.</summary>
		private static ChildSlot? SlotAtRow(List<ChildSlot> slots, int row, int scrollOffset)
		{
			// The bands are drawn over the body, so a row in one never reaches what is scrolled beneath.
			foreach (var slot in slots)
				if (slot.Pinned && row >= slot.Top && row < slot.Top + slot.Height) return slot;
			foreach (var slot in slots)
				if (!slot.Pinned && row + scrollOffset >= slot.Top && row + scrollOffset < slot.Top + slot.Height) return slot;
			return null;
		}

		/// <summary>The rows the docked bands take from the top and the bottom of the viewport.</summary>
		private static (int Top, int Bottom) BandRows(List<ChildSlot> slots)
		{
			int top = 0, bottom = 0;
			foreach (var slot in slots)
			{
				if (!slot.Pinned) continue;
				if (slot.Control.Dock == Dock.Top) top += slot.Height;
				else bottom += slot.Height;
			}
			return (top, bottom);
		}

		#endregion

	}
}
