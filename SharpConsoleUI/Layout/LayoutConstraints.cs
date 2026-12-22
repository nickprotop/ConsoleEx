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
	/// Represents layout constraints for measuring controls.
	/// Defines minimum and maximum width/height bounds.
	/// </summary>
	/// <remarks>
	/// The <see cref="MaxWidth"/>/<see cref="MaxHeight"/> bounds are normalized on construction to never fall
	/// below their corresponding minimum: a degenerate constraint (e.g. <c>Min=1, Max=0</c>, which can arise
	/// when a hosting cell collapses to zero — such as a grid track animated to 0 width) is clamped to
	/// <c>Max = Min</c>. This guarantees <c>Min &lt;= Max</c> for every consumer, so controls can safely call
	/// <c>Math.Clamp(value, MinWidth, MaxWidth)</c> without it throwing (CLAUDE.md: never feed Math.Clamp a
	/// min greater than its max). The positional parameter names are retained for source compatibility.
	/// </remarks>
	public readonly record struct LayoutConstraints
	{
		/// <summary>The minimum width, in cells.</summary>
		public int MinWidth { get; init; }

		/// <summary>The maximum width, in cells. Never less than <see cref="MinWidth"/>.</summary>
		public int MaxWidth { get; init; }

		/// <summary>The minimum height, in cells.</summary>
		public int MinHeight { get; init; }

		/// <summary>The maximum height, in cells. Never less than <see cref="MinHeight"/>.</summary>
		public int MaxHeight { get; init; }

		/// <summary>
		/// Creates layout constraints, normalizing each maximum up to its corresponding minimum so the
		/// resulting bounds always satisfy <c>Min &lt;= Max</c>.
		/// </summary>
		public LayoutConstraints(int MinWidth, int MaxWidth, int MinHeight, int MaxHeight)
		{
			this.MinWidth = MinWidth;
			this.MaxWidth = System.Math.Max(MinWidth, MaxWidth);
			this.MinHeight = MinHeight;
			this.MaxHeight = System.Math.Max(MinHeight, MaxHeight);
		}

		/// <summary>
		/// Gets unbounded constraints (0 to MaxValue).
		/// </summary>
		public static LayoutConstraints Unbounded =>
			new(0, int.MaxValue, 0, int.MaxValue);

		/// <summary>
		/// Threshold above which a Max bound is treated as "effectively unbounded".
		/// An unbounded constraint starts at <see cref="int.MaxValue"/>, but operations like
		/// <see cref="SubtractHeight"/>/<see cref="SubtractWidth"/> erode it by a few rows/columns
		/// (e.g. margins), so an exact <c>== int.MaxValue</c> check is unreliable. No real terminal
		/// viewport is anywhere near a billion cells, so any Max bound this large means "no real
		/// upper bound was supplied".
		/// </summary>
		public const int UnboundedThreshold = 1_000_000_000;

		/// <summary>
		/// Gets whether the maximum height is effectively unbounded (no real finite slot supplied).
		/// </summary>
		public bool IsHeightEffectivelyUnbounded => MaxHeight >= UnboundedThreshold;

		/// <summary>
		/// Gets whether the maximum width is effectively unbounded (no real finite slot supplied).
		/// </summary>
		public bool IsWidthEffectivelyUnbounded => MaxWidth >= UnboundedThreshold;

		/// <summary>
		/// Gets zero-size constraints.
		/// </summary>
		public static LayoutConstraints Zero =>
			new(0, 0, 0, 0);

		/// <summary>
		/// Creates constraints with fixed width and height.
		/// </summary>
		public static LayoutConstraints Fixed(int width, int height) =>
			new(width, width, height, height);

		/// <summary>
		/// Creates constraints with fixed size.
		/// </summary>
		public static LayoutConstraints Fixed(LayoutSize size) =>
			Fixed(size.Width, size.Height);

		/// <summary>
		/// Creates constraints with maximum bounds but no minimum.
		/// </summary>
		public static LayoutConstraints Loose(int maxWidth, int maxHeight) =>
			new(0, maxWidth, 0, maxHeight);

		/// <summary>
		/// Creates constraints with maximum bounds but no minimum.
		/// </summary>
		public static LayoutConstraints Loose(LayoutSize maxSize) =>
			Loose(maxSize.Width, maxSize.Height);

		/// <summary>
		/// Creates tight constraints where min equals max.
		/// </summary>
		public static LayoutConstraints Tight(int width, int height) =>
			new(width, width, height, height);

		/// <summary>
		/// Creates tight constraints where min equals max.
		/// </summary>
		public static LayoutConstraints Tight(LayoutSize size) =>
			Tight(size.Width, size.Height);

		/// <summary>
		/// Gets whether the width is tightly constrained (min == max).
		/// </summary>
		public bool HasTightWidth => MinWidth == MaxWidth;

		/// <summary>
		/// Gets whether the height is tightly constrained (min == max).
		/// </summary>
		public bool HasTightHeight => MinHeight == MaxHeight;

		/// <summary>
		/// Gets whether both dimensions are tightly constrained.
		/// </summary>
		public bool IsTight => HasTightWidth && HasTightHeight;

		/// <summary>
		/// Gets the maximum size from these constraints.
		/// </summary>
		public LayoutSize MaxSize => new(MaxWidth, MaxHeight);

		/// <summary>
		/// Gets the minimum size from these constraints.
		/// </summary>
		public LayoutSize MinSize => new(MinWidth, MinHeight);

		/// <summary>
		/// Returns constraints with a new maximum width.
		/// </summary>
		public LayoutConstraints WithMaxWidth(int maxWidth) =>
			this with { MaxWidth = Math.Max(MinWidth, maxWidth) };

		/// <summary>
		/// Returns constraints with a new maximum height.
		/// </summary>
		public LayoutConstraints WithMaxHeight(int maxHeight) =>
			this with { MaxHeight = Math.Max(MinHeight, maxHeight) };

		/// <summary>
		/// Returns constraints with a new minimum width.
		/// </summary>
		public LayoutConstraints WithMinWidth(int minWidth) =>
			this with { MinWidth = Math.Min(minWidth, MaxWidth) };

		/// <summary>
		/// Returns constraints with a new minimum height.
		/// </summary>
		public LayoutConstraints WithMinHeight(int minHeight) =>
			this with { MinHeight = Math.Min(minHeight, MaxHeight) };

		/// <summary>
		/// Returns constraints with the maximum height reduced by the specified amount.
		/// </summary>
		public LayoutConstraints SubtractHeight(int height) =>
			WithLoweredMax(MaxWidth, Math.Max(0, MaxHeight - height));

		/// <summary>
		/// Returns constraints with the maximum width reduced by the specified amount.
		/// </summary>
		public LayoutConstraints SubtractWidth(int width) =>
			WithLoweredMax(Math.Max(0, MaxWidth - width), MaxHeight);

		/// <summary>Lowers the maximums, taking a minimum that no longer fits down with them.</summary>
		private LayoutConstraints WithLoweredMax(int maxWidth, int maxHeight) => this with
		{
			MinWidth = Math.Min(MinWidth, maxWidth),
			MaxWidth = maxWidth,
			MinHeight = Math.Min(MinHeight, maxHeight),
			MaxHeight = maxHeight
		};

		/// <summary>
		/// Constrains a size to fit within these bounds.
		/// </summary>
		public LayoutSize Constrain(LayoutSize size) =>
			new(
				Math.Clamp(size.Width, MinWidth, Math.Max(MinWidth, MaxWidth)),
				Math.Clamp(size.Height, MinHeight, Math.Max(MinHeight, MaxHeight))
			);

		/// <summary>
		/// Constrains dimensions to fit within these bounds.
		/// </summary>
		public LayoutSize Constrain(int width, int height) =>
			Constrain(new LayoutSize(width, height));

		/// <summary>
		/// Returns whether a size satisfies these constraints.
		/// </summary>
		public bool IsSatisfiedBy(LayoutSize size) =>
			size.Width >= MinWidth && size.Width <= MaxWidth &&
			size.Height >= MinHeight && size.Height <= MaxHeight;

		/// <summary>
		/// Returns constraints that are the intersection of this and another.
		/// </summary>
		public LayoutConstraints Intersect(LayoutConstraints other) =>
			new(
				Math.Max(MinWidth, other.MinWidth),
				Math.Min(MaxWidth, other.MaxWidth),
				Math.Max(MinHeight, other.MinHeight),
				Math.Min(MaxHeight, other.MaxHeight)
			);

		/// <summary>Returns a string representation of these layout constraints.</summary>
		public override string ToString() =>
			$"Constraints(W: {MinWidth}-{(MaxWidth == int.MaxValue ? "∞" : MaxWidth)}, H: {MinHeight}-{(MaxHeight == int.MaxValue ? "∞" : MaxHeight)})";
	}
}
