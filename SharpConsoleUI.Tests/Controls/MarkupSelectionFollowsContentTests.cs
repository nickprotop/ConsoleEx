// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;
using Color = SharpConsoleUI.Color;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// Ctrl+A in the editor takes the window's one selection, as every other way of selecting there
/// does; and replacing a markup control's content drops a selection that no longer covers what
/// was selected, as appending already did.
/// </summary>
public class MarkupSelectionFollowsContentTests
{
	private static MouseEventArgs Mouse(int x, int y, params MouseFlags[] flags)
	{
		var p = new System.Drawing.Point(x, y);
		return new MouseEventArgs(flags.ToList(), p, p, p);
	}

	private static void Paint(MarkupControl control)
	{
		var buffer = new CharacterBuffer(45, 15);
		var bounds = new LayoutRect(0, 0, 40, 10);
		control.PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
	}

	private static MarkupControl Selected(string line)
	{
		var markup = new MarkupControl(new List<string> { line }) { EnableSelection = true };
		Paint(markup);
		markup.ProcessMouseEvent(Mouse(0, 0, MouseFlags.Button1Pressed));
		markup.ProcessMouseEvent(Mouse(4, 0, MouseFlags.Button1Dragged));
		markup.ProcessMouseEvent(Mouse(4, 0, MouseFlags.Button1Released));
		Assert.True(markup.HasSelection);
		return markup;
	}

	[Fact]
	public void SetContent_WithNewLines_DropsTheSelection()
	{
		var markup = Selected("Hello World");

		markup.SetContent(new List<string> { "Goodbye all" });

		Assert.False(markup.HasSelection);
		Assert.Equal(string.Empty, markup.GetSelectedText());
	}

	[Fact]
	public void SetContent_WithTheSameLines_KeepsTheSelection()
	{
		var markup = Selected("Hello World");

		markup.SetContent(new List<string> { "Hello World" });

		Assert.True(markup.HasSelection);
	}

	[Fact]
	public void SettingText_DropsTheSelection()
	{
		var markup = Selected("Hello World");

		markup.Text = "Goodbye all";

		Assert.False(markup.HasSelection);
	}

	[Fact]
	public void SetContent_RaisesSelectionChangedWhenItDrops()
	{
		var markup = Selected("Hello World");
		string? said = null;
		markup.SelectionChanged += (_, text) => said = text;

		markup.SetContent(new List<string> { "Goodbye all" });

		Assert.Equal(string.Empty, said);
	}
}
