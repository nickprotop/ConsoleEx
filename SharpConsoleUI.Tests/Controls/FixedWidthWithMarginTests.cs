// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>A control's fixed width includes its margins, so what it draws must fit between them.</summary>
public class FixedWidthWithMarginTests
{
	private static (ConsoleWindowSystem System, Window Window) Show(IWindowControl control)
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver());
		var window = new Window(system) { Left = 0, Top = 0, Width = 30, Height = 10 };
		window.AddControl(control);
		system.AddWindow(window);
		system.Render.UpdateDisplay();
		return (system, window);
	}

	private static string Row(ConsoleWindowSystem system, Window window, int row)
	{
		var frame = system.ComposedSurface();
		int y = system.DesktopUpperLeft.Y + window.Top + window.InsetTop + row;
		return string.Concat(Enumerable.Range(window.Left + window.InsetLeft, 20).Select(x => frame[x, y].Character.ToString()));
	}

	[Theory]
	[InlineData(0, 0, "╭──────────────╮    ")]
	[InlineData(2, 0, "  ╭────────────╮    ")]
	[InlineData(0, 2, "╭────────────╮      ")]
	[InlineData(2, 2, "  ╭──────────╮      ")]
	public void Button_KeepsItsRightBorder(int left, int right, string expected)
	{
		var (system, window) = Show(new ButtonControl
		{
			Text = "Go",
			Width = 16,
			ButtonBorder = ButtonBorderStyle.Rounded,
			Margin = new Margin(left, 0, right, 0)
		});
		Assert.Equal(expected, Row(system, window, 0));
	}

	/// <summary>The right margin isn't part of the button, so a click there does nothing.</summary>
	[Theory]
	[InlineData(13, 1)]
	[InlineData(14, 0)]
	public void Button_IsClickedOnlyWhereItIsDrawn(int column, int expected)
	{
		var button = new ButtonControl { Text = "Go", Width = 16, Margin = new Margin(2, 0, 2, 0) };
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		var (system, window) = Show(button);
		var at = new Point(window.Left + window.InsetLeft + column, system.DesktopUpperLeft.Y + window.Top + window.InsetTop);
		system.Input.InjectMouseEvent([MouseFlags.Button1Pressed], at);
		system.Input.InjectMouseEvent([MouseFlags.Button1Released, MouseFlags.Button1Clicked], at);
		Assert.Equal(expected, clicks);
	}

	[Fact]
	public void Rule_StopsBeforeItsRightMargin()
	{
		var (system, window) = Show(new RuleControl
		{
			Width = 16,
			HorizontalAlignment = HorizontalAlignment.Left,
			Margin = new Margin(2, 0, 2, 0)
		});
		Assert.Equal("  ────────────      ", Row(system, window, 0));
	}
}
