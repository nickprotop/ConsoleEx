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

namespace SharpConsoleUI.Helpers
{
	/// <summary>A part of a control that can have a tooltip of its own: a row, a cell, a tab.</summary>
	/// <param name="Part">What names it for the application.</param>
	/// <param name="Bounds">Where it is in the control.</param>
	/// <param name="AfterText">Whether the tooltip goes after the text of the part, on the same row, when there is room.</param>
	/// <param name="BesideAll">Whether the part is as wide as all there is, so that its tooltip may go on either side of it.</param>
	/// <param name="Text">The tooltip the part has by itself.</param>
	/// <param name="Row">The control that draws the part. Its place counts, and not <paramref name="Bounds"/>.</param>
	internal readonly record struct TooltipPart(object Part, LayoutRect Bounds, bool AfterText = false, bool BesideAll = false, string? Text = null, BaseControl? Row = null);

	/// <summary>Where a control drew the text of its rows, noted while it draws them.</summary>
	internal sealed class RowTexts
	{
		private readonly List<(object Row, LayoutRect Text, int End)> _lines = [];

		/// <summary>The control draws again.</summary>
		public void Clear() => _lines.Clear();

		/// <param name="row">The row, which may have several lines.</param>
		/// <param name="x">Where its text starts in the control.</param>
		/// <param name="y">The line in the control.</param>
		/// <param name="width">The columns of the text.</param>
		/// <param name="end">The column after the row, where a scrollbar may be.</param>
		public void Add(object row, int x, int y, int width, int end) => _lines.Add((row, new LayoutRect(x, y, Math.Max(1, width), 1), end));

		/// <summary>The row at a place, with the box around all its text, or null.</summary>
		public TooltipPart? At(Point position)
		{
			var hit = _lines.Find(line => line.Text.Y == position.Y && position.X >= 0 && position.X < line.End);
			if (hit.Row == null) return null;
			var lines = _lines.FindAll(line => ReferenceEquals(line.Row, hit.Row));
			int left = lines.Min(line => line.Text.X), top = lines.Min(line => line.Text.Y);
			return new TooltipPart(hit.Row, new LayoutRect(left, top, lines.Max(line => line.Text.Right) - left, lines.Max(line => line.Text.Bottom) - top), AfterText: true);
		}
	}
}
