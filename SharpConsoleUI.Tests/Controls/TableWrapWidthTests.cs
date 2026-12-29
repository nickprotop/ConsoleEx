// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// When the columns do not fit, a column that wraps can give up width and still show all its text. One
/// that does not wrap would lose the end of every value.
/// </summary>
public class TableWrapWidthTests
{
	private const string Long = "some words that are long enough to wrap in a narrow column of a table";

	private static (TableControl Table, string Screen) Show(int width, params (string Text, bool Wrap)[] columns)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(100, 30);
		var window = new Window(system) { Left = 0, Top = 0, Width = width, Height = 20 };
		var table = new TableControl { HorizontalAlignment = HorizontalAlignment.Stretch };
		foreach (var (_, wrap) in columns) table.AddColumn(new TableColumn("H") { Wrap = wrap });
		table.AddRow(columns.Select(column => column.Text).ToArray());
		window.AddControl(table);
		system.AddWindow(window);
		return (table, ContainerTestHelpers.StripAnsiCodes(window.RenderAndGetVisibleContent()));
	}

	private static int[] Widths(TableControl table) => table.Columns.Select(column => column.RenderedWidth).ToArray();

	[Theory]
	[InlineData(60)]
	[InlineData(40)]
	[InlineData(30)]
	public void ShortColumnsKeepTheirText_NextToOneThatWraps(int width)
	{
		var (table, screen) = Show(width, ("q06", false), (Long, true), ("row 06", false));

		Assert.Contains("q06", screen);
		Assert.Contains("row 06", screen);
		Assert.Equal(width - 2 - 4, Widths(table).Sum());
	}

	[Fact]
	public void AWrappingColumn_KeepsItsFairShare()
	{
		var (table, _) = Show(47, (new string('n', 60), false), (Long, true));

		// 47 less the window's frame and three borders leaves 42.
		Assert.Equal([21, 21], Widths(table));
	}

	[Fact]
	public void ANarrowWrappingColumn_IsNotTakenFrom()
	{
		var withWrap = Widths(Show(47, (new string('n', 100), false), ("some short words", true)).Table);
		var without = Widths(Show(47, (new string('n', 100), false), ("some short words", false)).Table);

		Assert.Equal(without, withWrap);
	}
}
