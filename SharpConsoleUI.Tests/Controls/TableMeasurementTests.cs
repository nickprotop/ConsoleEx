// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Tests.Regression;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// Changing a cell works the column widths out again, but reads only the new text. Measuring a text means
/// parsing its markup, and a table that changes all the time paid for every cell in sight on each change.
/// </summary>
public class TableMeasurementTests : ControlAuditBase
{
	private TableControl Table()
	{
		var table = new TableControl();
		table.AddColumn("Name");
		table.AddColumn("Price");
		for (int i = 0; i < 20; i++) table.AddRow($"[bold]item {i}[/]", $"[green]{i} EUR[/]");
		Show(table, 60, 30);
		Render();
		return table;
	}

	[Theory]
	[InlineData("update")]
	[InlineData("cell")]
	public void ChangingACellMeasuresOnlyTheNewText(string way)
	{
		var table = Table();
		int measured = table.MeasuredTexts;
		Assert.True(measured >= 40);

		if (way == "update") table.UpdateCell(3, 1, "[red]new[/]");
		else table.Rows[3].Cells[1] = "[red]new[/]";

		Assert.InRange(table.MeasuredTexts, measured - 1, measured);
		Render();
		Assert.InRange(table.MeasuredTexts, measured, measured + 1);
	}

	[Fact]
	public void AColumnStillGrowsAndShrinksWithItsCells()
	{
		var table = Table();
		int Edge() => Screen().First(line => line.Contains("item 3")).LastIndexOf("EUR", StringComparison.Ordinal);
		int before = Edge();

		table.UpdateCell(5, 0, "[bold]a much longer name[/]");
		Assert.True(Edge() > before);

		table.UpdateCell(5, 0, "[bold]item 5[/]");
		Assert.Equal(before, Edge());
	}
}
