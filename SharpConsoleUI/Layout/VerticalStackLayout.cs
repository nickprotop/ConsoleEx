// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Layout
{
	/// <summary>
	/// Layout algorithm that stacks children vertically.
	/// Similar to ColumnContainer behavior.
	/// </summary>
	public class VerticalStackLayout : ILayoutContainer
	{
		/// <summary>
		/// Gets or sets the spacing between children.
		/// </summary>
		public int Spacing { get; set; } = 0;

		/// <summary>
		/// Measures all children and returns the total desired size.
		/// Width: maximum of all children widths.
		/// Height: sum of all children heights plus spacing.
		/// </summary>
		public LayoutSize MeasureChildren(LayoutNode node, LayoutConstraints constraints)
		{

			if (node.Children.Count == 0)
				return LayoutSize.Zero;

			var margin = MarginOf(node);
			int marginWidth = margin.Left + margin.Right;
			int marginHeight = margin.Top + margin.Bottom;
			constraints = constraints.SubtractWidth(marginWidth).SubtractHeight(marginHeight);

			int totalHeight = 0;
			int maxWidth = 0;
			double fillWeight = 0;

			// First pass: measure non-fill children
			// A Fill child with ExplicitHeight is treated as fixed (like HorizontalLayout does for ExplicitWidth)
			foreach (var child in node.Children)
			{
				if (!child.IsVisible)
					continue;

				if (child.VerticalAlignment == VerticalAlignment.Fill && child.ExplicitHeight == null)
				{
					fillWeight += child.FlexFactor;
					continue;
				}

				var childConstraints = constraints.WithMaxHeight(constraints.MaxHeight - totalHeight);
				var childSize = child.Measure(childConstraints);

				totalHeight += childSize.Height;
				maxWidth = Math.Max(maxWidth, childSize.Width);
			}

			// Second pass: measure fill children
			// When measuring with unbounded height (for scrollable areas), fill children
			// should report their actual content size, not try to fill infinite space.
			if (fillWeight > 0)
			{
				// If measuring with unbounded height, just measure fill children with unbounded constraints
				// They will return their actual content height
				bool isUnbounded = constraints.IsHeightEffectivelyUnbounded;

				// The shares arrange hands out, from what is left before any Fill child is counted.
				var share = new FillShare(constraints.MaxHeight - totalHeight, fillWeight);

				foreach (var child in node.Children)
				{
					if (!child.IsVisible || child.VerticalAlignment != VerticalAlignment.Fill || child.ExplicitHeight != null)
						continue;

					LayoutConstraints childConstraints;
					if (isUnbounded)
					{
						// For unbounded measurement, let fill children report their natural size
						childConstraints = constraints.WithMaxHeight(constraints.MaxHeight - totalHeight);
					}
					else
					{
						// For bounded measurement, distribute remaining space
						// Use Loose constraints (MinHeight=0) to allow flexible sizing
						childConstraints = LayoutConstraints.Loose(constraints.MaxWidth, share.Next(child.FlexFactor));
					}

					var childSize = child.Measure(childConstraints);
					totalHeight += childSize.Height;
					maxWidth = Math.Max(maxWidth, childSize.Width);
				}
			}

			return new LayoutSize(
				Math.Min(maxWidth, constraints.MaxWidth) + marginWidth,
				Math.Min(totalHeight, constraints.MaxHeight) + marginHeight
			);
		}

		/// <summary>
		/// Arranges children vertically within the given bounds.
		/// Fill children share remaining space proportionally.
		/// </summary>
		public void ArrangeChildren(LayoutNode node, LayoutRect finalRect)
		{

			if (node.Children.Count == 0)
				return;

			// The space inside the margin is what the children have.
			var margin = MarginOf(node);
			finalRect = new LayoutRect(margin.Left, margin.Top,
				Math.Max(0, finalRect.Width - margin.Left - margin.Right),
				Math.Max(0, finalRect.Height - margin.Top - margin.Bottom));

			// Calculate the fixed heights and what the Fill children weigh
			int fixedHeight = 0;
			double totalFlexFactor = 0;

			foreach (var child in node.Children)
			{
				if (!child.IsVisible)
					continue;

				// Fill children without explicit height flex to share remaining space.
				// Fill children WITH explicit height are treated as fixed (set by horizontal splitter).
				if (child.VerticalAlignment == VerticalAlignment.Fill && child.ExplicitHeight == null)
				{
					totalFlexFactor += child.FlexFactor;
				}
				else
				{
					fixedHeight += child.DesiredSize.Height;
				}
			}

			// Add spacing
			int visibleCount = node.Children.Count(c => c.IsVisible);
			if (visibleCount > 1)
			{
				fixedHeight += Spacing * (visibleCount - 1);
			}

			// Calculate height for fill children
			var fill = new FillShare(finalRect.Height - fixedHeight, totalFlexFactor);

			// Arrange children
			int currentY = finalRect.Y;
			bool isFirst = true;

			foreach (var child in node.Children)
			{
				if (!child.IsVisible)
					continue;

				// Add spacing (except before first)
				if (!isFirst && Spacing > 0)
				{
					currentY += Spacing;
				}
				isFirst = false;

				int childHeight;
				if (child.VerticalAlignment == VerticalAlignment.Fill && child.ExplicitHeight == null)
				{
					// Distribute remaining space by flex factor
					childHeight = fill.Next(child.FlexFactor);
				}
				else
				{
					childHeight = child.DesiredSize.Height;
				}

				// Calculate width based on horizontal alignment.
				//
				// A non-stretch (Left/Center/Right) child floats at its DESIRED width, but is never
				// arranged WIDER than the column it sits in: an oversized child is clamped to the column
				// width (and the column clip trims any overflow). This mirrors GridLayout.AlignAxis and the
				// WinUI/WPF arrange contract. It is load-bearing for self-bounding scrollers: a
				// ScrollablePanel / MultilineEdit defaults to Left alignment and can report a DesiredSize
				// width measured against the full grid width (e.g. inside a HorizontalGrid column narrower
				// than the grid). Without the clamp it is arranged at that too-wide desired width, so its
				// border + scrollbar paint past the column's right edge (invisible) even though it scrolls.
				int childWidth;
				int childX;

				switch (child.Control?.HorizontalAlignment ?? HorizontalAlignment.Stretch)
				{
					case HorizontalAlignment.Left:
						childWidth = Math.Min(child.DesiredSize.Width, finalRect.Width);
						childX = 0;
						break;
					case HorizontalAlignment.Center:
						childWidth = Math.Min(child.DesiredSize.Width, finalRect.Width);
						childX = Math.Max(0, (finalRect.Width - childWidth) / 2);
						break;
					case HorizontalAlignment.Right:
						childWidth = Math.Min(child.DesiredSize.Width, finalRect.Width);
						childX = Math.Max(0, finalRect.Width - childWidth);
						break;
					case HorizontalAlignment.Stretch:
					default:
						// If control has explicit Width, honour it over full stretch (still capped to the column).
						if (child.Control?.Width.HasValue == true)
						{
							childWidth = Math.Min(child.DesiredSize.Width, finalRect.Width);
							childX = 0;
						}
						else
						{
							childWidth = finalRect.Width;
							childX = 0;
						}
						break;
				}

				child.Arrange(new LayoutRect(finalRect.X + childX, currentY, childWidth, childHeight));
				currentY += childHeight;
			}
		}

		private static Controls.Margin MarginOf(LayoutNode node) => node.Control?.Margin ?? default;
	}
}
