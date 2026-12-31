// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Configuration
{
	/// <summary>
	/// Centralized default values for layout measurement and rendering width limits.
	/// </summary>
	public static class LayoutDefaults
	{
		/// <summary>
		/// Width used by GetLogicalContentSize when no explicit width is set.
		/// Prevents unbounded allocation when measuring Spectre renderables.
		/// </summary>
		public const int DefaultUnboundedMeasureWidth = 1000;

		/// <summary>
		/// Extra width offered beyond a renderable's measured width when checking whether it draws
		/// wider than it measures (an expanded Panel, Columns). Kept small so the check never renders
		/// a probe-wide line, yet wide enough for renderables that measure a little narrower than they draw.
		/// </summary>
		public const int NaturalWidthProbeSlack = 80;

		/// <summary>
		/// Hard safety cap for a layout node's auto-measured DESIRED HEIGHT when the incoming
		/// constraints are unbounded (MaxHeight == int.MaxValue). A node's reported size becomes
		/// its arranged bounds; if an unbounded child measure (e.g. a Fill child receiving
		/// int.MaxValue - fixed ≈ 2 billion) leaks into the returned size, an ancestor container's
		/// row-fill loop would iterate hundreds of millions of times (effective hang). No real
		/// terminal viewport is anywhere near this tall, so clamping here is behavior-preserving
		/// for legitimate content while making a runaway extent impossible.
		/// </summary>
		public const int MaxUnboundedMeasureHeight = 10000;

		/// <summary>
		/// Hard safety cap for AnsiEmptySpace to prevent OOM from any caller
		/// passing an excessively large width.
		/// </summary>
		public const int MaxSafeRenderWidth = 10000;

		/// <summary>
		/// Width of the title bar corner that resizes a window instead of moving it.
		/// </summary>
		public const int TitleCornerWidth = 3;

		/// <summary>
		/// Width of one title bar button, brackets included.
		/// </summary>
		public const int TitleButtonWidth = 3;

		/// <summary>
		/// Draggable title bar cells that stay on screen when a window hangs over an edge of the desktop.
		/// </summary>
		public const int ReachableTitleCells = 4;
	}
}
