// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using Xunit;
using Color = SharpConsoleUI.Color;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// Wrapping is decided at the width the editor is about to get, not the width it was last painted at,
/// and a viewport that grows scrolls back over the rows it can now show.
/// </summary>
public class MultilineEditViewportGrowTests
{
	private static CharacterBuffer Paint(MultilineEditControl editor, int width, int height)
	{
		var buffer = new CharacterBuffer(width + 2, height + 2);
		var bounds = new LayoutRect(0, 0, width, height);
		editor.PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
		return buffer;
	}

	[Fact]
	public void Paint_AfterTheViewportGrows_ScrollsBackOverTheRowsItCanShow()
	{
		var editor = new MultilineEditControl
		{
			WrapMode = WrapMode.Wrap,
			Content = "1\n2\n3\n4\n5",
			ViewportHeight = 1,
			VerticalScrollbarVisibility = ScrollbarVisibility.Never,
		};
		editor.SetCursorForTest(charX: 1, lineY: 4);
		Paint(editor, 10, 1);
		Assert.Equal(4, editor.VerticalScrollOffset);

		editor.ViewportHeight = 5;
		var buffer = Paint(editor, 10, 5);

		// The caret was still in view at offset 4, so nothing scrolled back: the editor showed
		// "5" and four blank rows while "1" to "4" were hidden above.
		Assert.Equal(0, editor.VerticalScrollOffset);
		Assert.Equal(new Rune('1'), buffer.GetCell(0, 0).Character);
		Assert.Equal(new Rune('5'), buffer.GetCell(0, 4).Character);
	}

	[Fact]
	public void Paint_AfterTheViewportGrowsPartway_KeepsTheLastRowAtTheBottom()
	{
		var editor = new MultilineEditControl
		{
			WrapMode = WrapMode.Wrap,
			Content = "1\n2\n3\n4\n5",
			ViewportHeight = 1,
			VerticalScrollbarVisibility = ScrollbarVisibility.Never,
		};
		editor.SetCursorForTest(charX: 1, lineY: 4);
		Paint(editor, 10, 1);

		editor.ViewportHeight = 3;
		Paint(editor, 10, 3);

		Assert.Equal(2, editor.VerticalScrollOffset);
	}
}
