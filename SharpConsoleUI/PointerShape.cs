// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI;

/// <summary>Mouse pointer shapes that terminals supporting OSC 22 can display.</summary>
/// <remarks>Leave a control's shape null to inherit. Use Default to request the normal arrow explicitly.</remarks>
public enum PointerShape
{
	/// <summary>The normal arrow, even within a parent that specifies a different shape.</summary>
	Default,
	/// <summary>A pointing hand for links and actions.</summary>
	Hand,
	/// <summary>A text insertion cursor.</summary>
	Text,
	/// <summary>A precise cell selection cursor.</summary>
	Crosshair,
	/// <summary>A move handle.</summary>
	Move,
	/// <summary>A busy cursor.</summary>
	Wait,
	/// <summary>An unavailable action.</summary>
	NotAllowed,
	/// <summary>A divider between columns.</summary>
	ColumnResize,
	/// <summary>A divider between rows.</summary>
	RowResize,
	/// <summary>The left or right edge.</summary>
	HorizontalResize,
	/// <summary>The top or bottom edge.</summary>
	VerticalResize,
	/// <summary>The top-left or bottom-right corner.</summary>
	DiagonalResizeNWSE,
	/// <summary>The top-right or bottom-left corner.</summary>
	DiagonalResizeNESW,
}

internal static class PointerShapeNames
{
	private static readonly Dictionary<PointerShape, string> Names = new()
	{
		[PointerShape.Default] = "default",
		[PointerShape.Hand] = "pointer",
		[PointerShape.Text] = "text",
		[PointerShape.Crosshair] = "crosshair",
		[PointerShape.Move] = "move",
		[PointerShape.Wait] = "wait",
		[PointerShape.NotAllowed] = "not-allowed",
		[PointerShape.ColumnResize] = "col-resize",
		[PointerShape.RowResize] = "row-resize",
		[PointerShape.HorizontalResize] = "ew-resize",
		[PointerShape.VerticalResize] = "ns-resize",
		[PointerShape.DiagonalResizeNWSE] = "nwse-resize",
		[PointerShape.DiagonalResizeNESW] = "nesw-resize",
	};

	/// <summary>Returns the CSS cursor name accepted by the terminal driver.</summary>
	/// <remarks>Use at the driver boundary. Unset or unknown shapes restore the terminal default.</remarks>
	/// <param name="shape">The shape selected for the current mouse position, or null on leave.</param>
	internal static string? ToCssName(this PointerShape? shape) =>
		shape.HasValue ? Names.GetValueOrDefault(shape.Value) : null;
}
