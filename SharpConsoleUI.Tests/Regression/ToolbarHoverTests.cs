// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// The window knows a toolbar as one control, so the toolbar itself has to tell its items when the
/// mouse comes and goes. It told only the item under the mouse, and the one before stayed lit.
/// </summary>
public class ToolbarHoverTests : ControlAuditBase
{
	private readonly ButtonControl _open = Item("Open");
	private readonly ButtonControl _save = Item("Save");
	private ToolbarControl _bar = null!;

	private static ButtonControl Item(string text) => new() { Text = text, HoverBackgroundColor = Color.Red };

	/// <summary>A toolbar in the first row, a text below it.</summary>
	private void ShowBar()
	{
		_bar = new ToolbarControl { HorizontalAlignment = HorizontalAlignment.Stretch };
		_bar.AddItem(_open);
		_bar.AddItem(_save);
		Show(_bar);
		Window.AddControl(new MarkupControl(["text"]));
		Screen();
	}

	private void Move(int x, int y) => Mouse(x, y, MouseFlags.ReportMousePosition);

	private int X(string label) => Driver.CaptureComposed()!.ToLines().First().IndexOf(label, StringComparison.Ordinal);

	/// <summary>Renders without forcing a layout, so a missing repaint shows too.</summary>
	private bool Lit(string label) => Fill(label) == Color.Red;

	private Color Fill(string label)
	{
		Render();
		return System.ComposedSurface()[X(label), 0].Background;
	}

	[Fact]
	public void MovingToAnotherItem_PutsOutTheFirst()
	{
		ShowBar();
		Move(X("Open"), 0);
		Assert.True(Lit("Open"));
		Move(X("Save"), 0);
		Assert.False(Lit("Open"));
		Assert.True(Lit("Save"));
	}

	[Fact]
	public void MovingToTheEmptyPartOfTheToolbar_PutsOutTheItem()
	{
		ShowBar();
		Move(X("Save"), 0);
		Move(35, 0);
		Assert.False(Lit("Save"));
	}

	[Fact]
	public void LeavingTheToolbar_PutsOutTheItem()
	{
		ShowBar();
		Move(X("Save"), 0);
		Move(X("Save"), 1);
		Assert.False(Lit("Save"));
		Move(X("Save"), 0);
		Assert.True(Lit("Save"));
	}

	[Fact]
	public void LeavingTheWindow_PutsOutTheItem()
	{
		ShowBar();
		Move(X("Save"), 0);
		Window.EventDispatcher!.ClearHover();
		Assert.False(Lit("Save"));
	}

	[Fact]
	public void DraggingOffAPressedItem_PutsItOut_AndDoesNotClick()
	{
		ShowBar();
		int clicks = 0;
		_save.Click += (_, _) => clicks++;
		int x = X("Save");
		var resting = Fill("Save");
		Press(x, 0);
		Assert.NotEqual(resting, Fill("Save"));
		Drag(x, 5);
		Release(x, 5);
		Move(x, 5);
		Window.FocusManager.SetFocus(null, FocusReason.Programmatic);
		Assert.Equal(resting, Fill("Save"));
		Assert.Equal(0, clicks);
	}

	[Fact]
	public void DisablingTheToolbar_DoesNotLeaveAnItemLit()
	{
		ShowBar();
		Move(X("Save"), 0);
		_bar.IsEnabled = false;
		Move(X("Save"), 1);
		_bar.IsEnabled = true;
		Assert.False(Lit("Save"));
	}

	[Fact]
	public void EveryItemHearsOneEnterAndOneLeave()
	{
		ShowBar();
		var heard = new List<string>();
		_open.MouseEnter += (_, _) => heard.Add("open in");
		_open.MouseLeave += (_, _) => heard.Add("open out");
		_save.MouseEnter += (_, _) => heard.Add("save in");
		_save.MouseLeave += (_, _) => heard.Add("save out");
		int open = X("Open"), save = X("Save");
		Move(open, 0);
		Move(open + 1, 0);
		Move(save, 0);
		Move(save + 1, 0);
		Move(save, 1);
		Assert.Equal(["open in", "open out", "save in", "save out"], heard);
	}

	[Fact]
	public void ARemovedItem_IsForgotten()
	{
		ShowBar();
		var heard = new List<string>();
		Move(X("Save"), 0);
		_save.MouseLeave += (_, _) => heard.Add("save out");
		_bar.RemoveItem(_save);
		Move(X("Open"), 0);
		Assert.True(Lit("Open"));
		Assert.Empty(heard);
	}
}
