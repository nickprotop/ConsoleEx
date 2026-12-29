// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text.RegularExpressions;
using SharpConsoleUI;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// A default-aligned tree is as wide as its widest row. When a vertical scrollbar is showing,
/// that width must include the scrollbar column so the last character of each row stays visible.
/// </summary>
public class TreeControlScrollbarWidthTests
{
	private static (Window Window, TreeControl Tree) Show(TreeControl tree, int width = 40, int height = 16)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(width, height);
		var window = new Window(system)
		{
			Left = 0,
			Top = 0,
			Width = width,
			Height = height,
			BorderStyle = BorderStyle.Frameless
		};
		system.AddWindow(window);
		window.AddControl(tree);
		Render(window);
		return (window, tree);
	}

	private static string Render(Window window)
	{
		window.Invalidate(true);
		return Regex.Replace(string.Join("\n", window.RenderAndGetVisibleContent()), "\x1b\\[[0-9;]*m", "");
	}

	private static TreeControl Rows(int count)
	{
		var tree = new TreeControl { Height = 8 };
		for (int i = 0; i < count; i++) tree.AddRootNode($"row {i:00}");
		return tree;
	}

	[Fact]
	public void Scrollbar_LeavesTheWidestRowFullyDrawn()
	{
		var tree = Rows(100);
		var (window, _) = Show(tree);

		Assert.Equal(7, tree.ActualWidth);
		string first = Render(window);
		Assert.Contains("row 00", first);
		Assert.DoesNotContain("row 0▲", first);

		string second = Render(window);
		Assert.Equal(7, tree.ActualWidth);
		Assert.Contains("row 00", second);
		Assert.DoesNotContain("row 0▲", second);
	}

	[Fact]
	public void WithoutScrollbar_WidthStaysTheWidestRow()
	{
		var tree = Rows(5);
		var (window, _) = Show(tree);

		Assert.Equal(6, tree.ActualWidth);
		string first = Render(window);
		Assert.Contains("row 00", first);

		string second = Render(window);
		Assert.Equal(6, tree.ActualWidth);
		Assert.Contains("row 00", second);
	}

	[Fact]
	public void ExplicitWidth_StaysTheSameWhenTheScrollbarShows()
	{
		var tree = Rows(100);
		tree.Width = 10;
		var (window, _) = Show(tree);

		Assert.Equal(10, tree.ActualWidth);
		string first = Render(window);
		Assert.Contains("row 00", first);

		string second = Render(window);
		Assert.Equal(10, tree.ActualWidth);
		Assert.Contains("row 00", second);
	}

	[Fact]
	public void Stretch_FillsTheWindowWhenTheScrollbarShows()
	{
		var tree = Rows(100);
		tree.HorizontalAlignment = HorizontalAlignment.Stretch;
		var (window, _) = Show(tree, width: 20, height: 16);

		Assert.Equal(20, tree.ActualWidth);
		string first = Render(window);
		Assert.Contains("row 00", first);

		string second = Render(window);
		Assert.Equal(20, tree.ActualWidth);
		Assert.Contains("row 00", second);
	}
}
