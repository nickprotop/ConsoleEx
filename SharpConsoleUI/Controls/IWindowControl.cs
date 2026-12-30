// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Core;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Specifies whether a control should stick to the top or bottom of its container during scrolling.
	/// </summary>
	public enum StickyPosition
	{
		/// <summary>The control scrolls normally with other content.</summary>
		None,
		/// <summary>The control remains fixed at the top of the visible area.</summary>
		Top,
		/// <summary>The control remains fixed at the bottom of the visible area.</summary>
		Bottom
	}

	/// <summary>
	/// Represents a UI control that can be displayed within a window or container.
	/// </summary>
	public interface IWindowControl : IDisposable
	{
		/// <summary>Gets the requested mouse pointer. Null inherits the container's shape.</summary>
		PointerShape? PointerShape => null;

		/// <summary>Returns the mouse pointer to display at a position inside this control.</summary>
		/// <remarks>Override for interactive regions. Return null to inherit or Default to force the arrow.</remarks>
		/// <param name="position">The cell relative to the control's top-left corner, including margins.</param>
		PointerShape? GetPointerShape(Point position) => PointerShape;

		/// <summary>
		/// Gets the minimum width needed to display the control's content, including margins.
		/// Returns null if width cannot be determined. This is calculated based on content
		/// (text length, child controls, etc.) and represents the natural/intrinsic size.
		/// </summary>
		int? ContentWidth { get; }

		/// <summary>Gets or sets the horizontal alignment of the control within its container.</summary>
		HorizontalAlignment HorizontalAlignment { get; set; }

		/// <summary>Gets or sets the vertical alignment of the control within its container.</summary>
		VerticalAlignment VerticalAlignment { get; set; }

		/// <summary>Gets or sets the parent container that hosts this control.</summary>
		IContainer? Container { get; set; }

		/// <summary>Gets or sets the margin (spacing) around the control.</summary>
		Margin Margin { get; set; }

		/// <summary>Gets or sets whether this control should stick to the top or bottom during scrolling.</summary>
		StickyPosition StickyPosition { get; set; }

		/// <summary>
		/// Gets or sets the edge this control claims from its container, or
		/// <see cref="Layout.Dock.None"/> to share the remaining space.
		/// </summary>
		/// <remarks>
		/// <see cref="StickyPosition"/> is sugar over this: setting it to
		/// <see cref="StickyPosition.Top"/> or <see cref="StickyPosition.Bottom"/> sets
		/// <see cref="Dock"/> to the matching edge, and reading it reports <c>Top</c> or
		/// <c>Bottom</c> when that is where the control is docked. They are one value, so the two
		/// cannot disagree. <see cref="Layout.Dock.Left"/> and <see cref="Layout.Dock.Right"/> have
		/// no sticky equivalent and read back as <see cref="StickyPosition.None"/>.
		/// <para>
		/// Defaulted so that adding it does not break an existing implementer of this interface.
		/// The default projects onto <see cref="StickyPosition"/>, which every implementer already
		/// has, so a control written before docking existed keeps working and still honours
		/// sticky; it simply cannot claim the horizontal edges until it overrides this.
		/// </para>
		/// </remarks>
		Layout.Dock Dock
		{
			get => StickyPosition switch
			{
				StickyPosition.Top => Layout.Dock.Top,
				StickyPosition.Bottom => Layout.Dock.Bottom,
				_ => Layout.Dock.None,
			};
			set => StickyPosition = value switch
			{
				Layout.Dock.Top => StickyPosition.Top,
				Layout.Dock.Bottom => StickyPosition.Bottom,
				_ => StickyPosition.None,
			};
		}

		/// <summary>Gets or sets the unique name identifier for this control, used for lookup.</summary>
		string? Name { get; set; }

		/// <summary>Gets or sets an arbitrary object value that can be used to store custom data.</summary>
		object? Tag { get; set; }

		/// <summary>Gets or sets whether this control is visible.</summary>
		bool Visible { get; set; }

		/// <summary>Gets or sets the explicit width of the control, or null for automatic sizing.</summary>
		int? Width { get; set; }

		/// <summary>Gets or sets the explicit height of the control, or null for automatic sizing.</summary>
		int? Height { get; set; }

		/// <summary>
		/// Gets the actual X coordinate where the control was last rendered.
		/// Returns 0 if the control has not been rendered yet.
		/// </summary>
		int ActualX { get; }

		/// <summary>
		/// Gets the actual Y coordinate where the control was last rendered.
		/// Returns 0 if the control has not been rendered yet.
		/// </summary>
		int ActualY { get; }

		/// <summary>
		/// Gets the actual width at which the control was last rendered.
		/// Returns 0 if the control has not been rendered yet.
		/// </summary>
		int ActualWidth { get; }

		/// <summary>
		/// Gets the actual height at which the control was last rendered.
		/// Returns 0 if the control has not been rendered yet.
		/// </summary>
		int ActualHeight { get; }

		/// <summary>
		/// Gets the logical size of the control's content without rendering.
		/// </summary>
		/// <returns>The size representing the content's natural dimensions.</returns>
		Size GetLogicalContentSize();

		/// <summary>
		/// Marks this control as needing the specified work on the next frame.
		/// </summary>
		/// <param name="work"><see cref="Invalidation.Repaint"/> (appearance-only) or
		/// <see cref="Invalidation.Relayout"/> (size/position-affecting).</param>
		void Invalidate(Invalidation work);

		/// <summary>
		/// Marks this control as needing a full re-layout on the next frame. Compatibility overload
		/// preserving the previous parameterless signature; equivalent to
		/// <c>Invalidate(Invalidation.Relayout)</c>.
		/// </summary>
		void Invalidate() => Invalidate(Invalidation.Relayout);

		/// <summary>
		/// Marks this control as needing work on the next frame. Compatibility overload preserving the
		/// previous boolean signature: <c>true</c> maps to <see cref="Invalidation.Relayout"/>,
		/// <c>false</c> to <see cref="Invalidation.Repaint"/>.
		/// </summary>
		/// <param name="redrawAll"><c>true</c> for a full re-layout, <c>false</c> for an appearance-only repaint.</param>
		void Invalidate(bool redrawAll) => Invalidate(redrawAll ? Invalidation.Relayout : Invalidation.Repaint);

	}

	/// <summary>
	/// Represents spacing around a control's content.
	/// </summary>
	public struct Margin
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="Margin"/> struct.
		/// </summary>
		/// <param name="left">The left margin in characters.</param>
		/// <param name="top">The top margin in lines.</param>
		/// <param name="right">The right margin in characters.</param>
		/// <param name="bottom">The bottom margin in lines.</param>
		public Margin(int left, int top, int right, int bottom)
		{
			Left = left;
			Top = top;
			Right = right;
			Bottom = bottom;
		}

		/// <summary>Gets or sets the bottom margin in lines.</summary>
		public int Bottom { get; set; }

		/// <summary>Gets or sets the left margin in characters.</summary>
		public int Left { get; set; }

		/// <summary>Gets or sets the right margin in characters.</summary>
		public int Right { get; set; }

		/// <summary>Gets or sets the top margin in lines.</summary>
		public int Top { get; set; }
	}

	/// <summary>
	/// Optional interface for controls that participate in layout negotiation.
	/// Controls implementing this interface can express their sizing requirements
	/// and receive notifications when their allocated space changes.
	/// </summary>
	public interface ILayoutAware
	{
		/// <summary>
		/// Gets the control's layout requirements.
		/// Called during the measure phase before painting.
		/// </summary>
		LayoutRequirements GetLayoutRequirements();

		/// <summary>
		/// Notifies the control of its layout allocation.
		/// Called after layout calculation, before painting.
		/// </summary>
		void OnLayoutAllocated(LayoutAllocation allocation);
	}

	/// <summary>
	/// Interface for controls that can provide logical cursor positions.
	/// </summary>
	public interface ILogicalCursorProvider
	{
		/// <summary>
		/// Gets the logical cursor position within the control's content coordinate system.
		/// This should be the raw position without any visual adjustments for margins, scrolling, etc.
		/// </summary>
		/// <returns>Logical cursor position or null if no cursor.</returns>
		Point? GetLogicalCursorPosition();

		/// <summary>
		/// Sets the logical cursor position within the control's content coordinate system.
		/// </summary>
		void SetLogicalCursorPosition(Point position);
	}
}
