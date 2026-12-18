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
public class MultilineEditWrapWidthTests
{
	private static CharacterBuffer Paint(MultilineEditControl editor, int width, int height)
	{
		var buffer = new CharacterBuffer(width + 2, height + 2);
		var bounds = new LayoutRect(0, 0, width, height);
		editor.PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
		return buffer;
	}

	[Fact]
	public void GetWrappedLineCount_AnswersForTheWidthAsked()
	{
		var editor = new MultilineEditControl { WrapMode = WrapMode.Wrap, Content = "abcdefghijkl" };

		Assert.Equal(3, editor.GetWrappedLineCount(4));
		Assert.Equal(1, editor.GetWrappedLineCount(12));
		Assert.Equal(12, editor.GetWrappedLineCount(0)); // below 1 is 1
	}

	[Fact]
	public void GetWrappedLineCount_IsNotTheLastPaintsWidth()
	{
		var editor = new MultilineEditControl { WrapMode = WrapMode.Wrap, Content = "abcdefghijkl", ViewportHeight = 3 };
		Paint(editor, 40, 3);

		// GetLogicalContentSize answers at the painted width; the new method at the width asked.
		Assert.Equal(1, editor.GetLogicalContentSize().Height);
		Assert.Equal(3, editor.GetWrappedLineCount(4));
	}

	[Fact]
	public void GetWrappedLineCount_FollowsAnEdit()
	{
		var editor = new MultilineEditControl { WrapMode = WrapMode.Wrap, Content = "abcd" };
		Assert.Equal(1, editor.GetWrappedLineCount(4));

		editor.Content = "abcdefgh";

		Assert.Equal(2, editor.GetWrappedLineCount(4));
	}

	[Fact]
	public void GetWrappedLineCount_WithoutWrapping_IsTheLineCount()
	{
		var editor = new MultilineEditControl { WrapMode = WrapMode.NoWrap, Content = "abcdefgh\nij" };

		Assert.Equal(2, editor.GetWrappedLineCount(3));
	}

	[Fact]
	public void Paint_AfterANarrowingResize_DecidesTheScrollbarAtTheNewWidth()
	{
		var editor = new MultilineEditControl
		{
			WrapMode = WrapMode.Wrap,
			Content = "abcdefghijklmnopqrstuvwxy",
			ViewportHeight = 2,
		};

		// Wide: one row, no scrollbar.
		Paint(editor, 40, 2);

		// Narrow: 25 characters at 10 columns is three rows in a two-row viewport, so the
		// scrollbar takes the last column. Decided at the old width, it was left out, and the
		// tenth character sat where the scrollbar belongs.
		var buffer = Paint(editor, 10, 2);

		Assert.NotEqual(new Rune('j'), buffer.GetCell(9, 0).Character);
		Assert.Equal(new Rune('i'), buffer.GetCell(8, 0).Character);
	}
}
