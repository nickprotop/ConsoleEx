// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text.RegularExpressions;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// A grid row can have its height before its cells are asked for theirs. A control that is taller than such
/// a row has to know, because it may need a scrollbar and the width for it.
/// </summary>
public class GridTallCellTests
{
	private const int Width = 40;
	private const int Height = 22;

	private static TreeControl Tree(int rows = 30)
	{
		var tree = new TreeControl { VerticalAlignment = VerticalAlignment.Fill };
		for (int i = 0; i < rows; i++) tree.AddRootNode($"row {i:00}");
		return tree;
	}

	private static Window Show(IWindowControl control)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(60, 40);
		var window = new Window(system) { Left = 0, Top = 0, Width = Width, Height = Height };
		window.AddControl(control);
		system.AddWindow(window);
		return window;
	}

	private static void AssertRowsAreWhole(Window window, params string[] alsoShown)
	{
		// The first frame counts, and the next ones must not change it.
		for (int frame = 0; frame < 3; frame++)
		{
			string screen = ContainerTestHelpers.StripAnsiCodes(window.RenderAndGetVisibleContent());
			Assert.Contains("row 00", screen);
			Assert.False(Regex.IsMatch(screen, @"row \d\D"), $"frame {frame}:\n{screen}");
			foreach (string text in alsoShown) Assert.Contains(text, screen);
			window.Invalidate(true);
		}
	}

	[Theory]
	[InlineData(12)]
	[InlineData(18)]
	[InlineData(30)]
	public void ATreeInAStarRow_HasRoomForItsScrollbar(int rows)
	{
		var grid = Ctl.Grid().Columns(GridLength.Star(1)).Rows(GridLength.Star(1), GridLength.Star(1))
			.Place(Tree(rows), 0, 0).Place(Tree(rows), 1, 0).Build();
		grid.VerticalAlignment = VerticalAlignment.Fill;

		AssertRowsAreWhole(Show(grid));
	}

	[Fact]
	public void ATreeInAFixedRow_HasRoomForItsScrollbar()
	{
		var grid = Ctl.Grid().Columns(GridLength.Star(1)).Rows(GridLength.Cells(6), GridLength.Auto())
			.Place(Tree(), 0, 0).Place(new MarkupControl(["below"]), 1, 0).Build();

		AssertRowsAreWhole(Show(grid), "below");
	}

	[Theory]
	[InlineData(12)]
	[InlineData(30)]
	public void AnAutoColumn_IsWideEnoughForTheScrollbar(int rows)
	{
		var grid = Ctl.Grid().Columns(GridLength.Auto(), GridLength.Star(1)).Rows(GridLength.Star(1), GridLength.Star(1))
			.Place(Tree(rows), 0, 0).Place(Tree(rows), 1, 0).Place(new MarkupControl(["beside"]), 0, 1).Build();
		grid.VerticalAlignment = VerticalAlignment.Fill;

		AssertRowsAreWhole(Show(grid), "beside");
	}

	[Fact]
	public void ACellAsWideAsTheGrid_DoesNotGrowPastIt()
	{
		var tree = Tree();
		tree.HorizontalAlignment = HorizontalAlignment.Stretch;
		var grid = Ctl.Grid().Columns(GridLength.Auto()).Rows(GridLength.Star(1)).Place(tree, 0, 0).Build();
		grid.VerticalAlignment = VerticalAlignment.Fill;

		var window = Show(grid);
		window.RenderAndGetVisibleContent();

		Assert.Equal(Width - 2, tree.ActualWidth);
	}

	[Fact]
	public void AGridAsWideAsItsContent_IsWideEnoughForTheScrollbar()
	{
		var grid = Ctl.Grid().Columns(GridLength.Auto()).Rows(GridLength.Star(1), GridLength.Star(1))
			.Place(Tree(12), 0, 0).Place(Tree(12), 1, 0).Build();
		grid.VerticalAlignment = VerticalAlignment.Fill;
		grid.HorizontalAlignment = HorizontalAlignment.Left;

		AssertRowsAreWhole(Show(grid));
	}

	[Fact]
	public void ATreeInAStarRowAfterAnAutoRow_HasRoomForItsScrollbar()
	{
		var grid = Ctl.Grid().Columns(GridLength.Auto(), GridLength.Star(1)).Rows(GridLength.Auto(), GridLength.Star(1))
			.Place(new MarkupControl(["one", "two", "three"]), 0, 0).Place(Tree(19), 1, 0).Build();
		grid.VerticalAlignment = VerticalAlignment.Fill;

		AssertRowsAreWhole(Show(grid), "three");
	}

	[Fact]
	public void AnAutoRow_StillGrowsWithTextThatWraps()
	{
		var grid = Ctl.Grid().Columns(GridLength.Star(1)).Rows(GridLength.Auto(), GridLength.Star(1))
			.Place(new MarkupControl(["many words that need more than one line of this small window to be read"]) { Wrap = true }, 0, 0)
			.Place(Tree(), 1, 0).Build();
		grid.VerticalAlignment = VerticalAlignment.Fill;

		AssertRowsAreWhole(Show(grid), "many words", "read");
	}

	[Theory]
	[InlineData(0, HorizontalAlignment.Left)]
	[InlineData(0, HorizontalAlignment.Stretch)]
	[InlineData(1, HorizontalAlignment.Stretch)]
	public void ATreeInAHorizontalGrid_HasRoomForItsScrollbar(int treeFlex, HorizontalAlignment alignment)
	{
		var grid = Ctl.HorizontalGrid()
			.Column(column => column.Flex(treeFlex).Add(Tree()))
			.Column(column => column.Flex().Add(new MarkupControl(["beside"])))
			.WithAlignment(alignment).WithVerticalAlignment(VerticalAlignment.Fill).Build();

		AssertRowsAreWhole(Show(grid), "beside");
	}
}
