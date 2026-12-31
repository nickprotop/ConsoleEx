// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Drawing;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	/// <summary>The menu a narrow <see cref="NavigationView"/> opens over its page: the entries, and a line on the right.</summary>
	internal sealed class NavigationPopup : PortalContentContainer
	{
		/// <summary>The column the line takes.</summary>
		public const int EdgeWidth = 1;

		/// <summary>The color of the line.</summary>
		public Color EdgeColor { get; set; }

		/// <inheritdoc/>
		protected override void PaintPortalContent(CharacterBuffer buffer, LayoutRect bounds,
			LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			int width = Math.Max(0, bounds.Width - EdgeWidth);
			base.PaintPortalContent(buffer, new LayoutRect(bounds.X, bounds.Y, width, bounds.Height), clipRect, defaultFg, defaultBg);

			int edge = bounds.X + width;
			if (edge < clipRect.X || edge >= clipRect.Right) return;
			for (int y = Math.Max(bounds.Y, clipRect.Y); y < Math.Min(bounds.Bottom, clipRect.Bottom); y++)
				buffer.SetNarrowCell(edge, y, BoxChars.Single.Vertical, EdgeColor, BackgroundColor);
		}
	}
}
