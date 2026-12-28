// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using Xunit;
using ControlsFactory = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// In a flat table a row's checkbox is its selection. A filter used to empty the selection and leave
/// the checks, so a row drawn as checked was not selected and took two presses to uncheck.
/// </summary>
public class TableFilterChecksTests
{
	private static TableControl Fruit(params int[] selected)
	{
		var t = ControlsFactory.Table().AddColumn("Name")
			.AddRow("banana").AddRow("apple").AddRow("cherry").AddRow("apricot")
			.Interactive().WithCheckboxMode().WithFiltering().Build();
		foreach (int row in selected) t.ToggleRowSelection(row);
		return t;
	}

	private static string Names(IEnumerable<TableRow> rows) =>
		string.Join(",", rows.Select(r => r.Cells[0]).OrderBy(n => n, StringComparer.Ordinal));

	private static void Type(TableControl t, string text)
	{
		foreach (char c in text)
			t.ProcessFilterKey(new ConsoleKeyInfo(c, ConsoleKey.None, false, false, false));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AFilter_KeepsTheCheckedRowsItShowsSelected_AndClearingItBringsTheOthersBack(bool typed)
	{
		var t = Fruit(0, 1);   // banana, apple
		var counts = new List<int>();
		t.MultiSelectionChanged += (_, count) => counts.Add(count);

		if (typed) { t.EnterFilterMode(); Type(t, "ap"); }
		else t.ApplyFilter("ap");

		Assert.Equal("apple", Names(t.GetSelectedRows()));
		Assert.Equal("apple,banana", Names(t.GetCheckedRows()));

		t.ClearFilter();

		Assert.Equal("apple,banana", Names(t.GetSelectedRows()));
		Assert.Equal(new[] { 1, 2 }, counts.Where((c, i) => i == 0 || counts[i - 1] != c));
	}

	[Fact]
	public void BackspacingTheFilterToEmpty_BringsTheSelectionBack()
	{
		var t = Fruit(0, 1);
		t.EnterFilterMode();
		Type(t, "p");
		Assert.Equal("apple", Names(t.GetSelectedRows()));

		t.ProcessFilterKey(new ConsoleKeyInfo('\0', ConsoleKey.Backspace, false, false, false));

		Assert.Equal("apple,banana", Names(t.GetSelectedRows()));
	}

	[Fact]
	public void ARowChangedWhileFiltered_IsSelectedOnceItShows()
	{
		var t = Fruit(0);
		t.ApplyFilter("ap");
		Assert.Empty(t.GetSelectedRows());

		t.Rows[0].Cells[0] = "apple banana";
		t.AddRow("grape");   // the view is computed again

		Assert.Equal("apple banana", Names(t.GetSelectedRows()));
	}

	[Fact]
	public void TheHandler_SeesTheCursorAlreadyOnTheFirstMatch()
	{
		var t = Fruit(0, 3);
		t.SelectedRowIndex = 3;
		int cursor = -1;
		t.MultiSelectionChanged += (_, _) => cursor = t.SelectedRowIndex;

		t.ApplyFilter("ap");

		Assert.Equal(0, cursor);
	}

	[Fact]
	public void WithoutCheckboxes_AFilterStillEmptiesTheSelection_AndSaysNothing()
	{
		var t = Fruit();
		t.CheckboxMode = false;
		t.ToggleRowSelection(1);
		int raised = 0;
		t.MultiSelectionChanged += (_, _) => raised++;

		t.ApplyFilter("ap");

		Assert.Empty(t.GetSelectedRows());
		Assert.Equal(0, raised);
	}

	/// <summary>The real use: check a row, filter from the keyboard, uncheck it with one press.</summary>
	[Fact]
	public void OnScreen_InAGridCell_OnePressOfSpaceUnchecksARowTheFilterKept()
	{
		var t = Fruit();
		t.VerticalAlignment = VerticalAlignment.Fill;
		var grid = ControlsFactory.Grid()
			.Columns(GridLength.Cells(8), GridLength.Star(1)).Rows(GridLength.Star(1))
			.Place(ControlsFactory.Markup("side").Build(), 0, 0)
			.Place(t, 0, 1)
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill)
			.Build();
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(60, 16),
			ConsoleWindowSystemOptions.Create() with { PipedInput = new PipedInputOptions(Enabled: false) });
		var window = new WindowBuilder(system).WithTitle("W").WithSize(34, 8).AddControl(grid).BuildAndShow();
		window.FocusManager.SetFocus(t, FocusReason.Programmatic);
		system.Render.UpdateDisplay();

		void Press(char c, ConsoleKey key)
		{
			system.InputStateService.EnqueueKey(new ConsoleKeyInfo(c, key, false, false, false));
			system.Input.ProcessInput();
			system.Render.UpdateDisplay();
		}

		Press('\0', ConsoleKey.DownArrow);
		t.SelectedRowIndex = 1;
		Press(' ', ConsoleKey.Spacebar);
		Assert.Equal("apple", Names(t.GetCheckedRows()));

		Press('/', ConsoleKey.Oem2);
		Press('a', ConsoleKey.A);
		Press('p', ConsoleKey.P);
		Press('\r', ConsoleKey.Enter);
		Assert.Equal(2, t.RowCount);
		Assert.Equal("apple", Names(t.GetSelectedRows()));

		Press(' ', ConsoleKey.Spacebar);

		Assert.Empty(t.GetCheckedRows());
		Assert.Empty(t.GetSelectedRows());
	}
}
