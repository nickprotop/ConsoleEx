// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Specialized;
using System.Drawing;
using System.Text;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Diagnostics.Socket;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using Xunit;
using ControlsFactory = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// The checkbox in a table's header: what it says about the rows, and what a click on it does.
/// </summary>
public class TableHeaderCheckboxTests
{
	#region Helpers

	private const TableCheckState None = TableCheckState.Unchecked;
	private const TableCheckState All = TableCheckState.Checked;
	private const TableCheckState Some = TableCheckState.Indeterminate;

	private static TableControl Flat(params string[] names)
	{
		var builder = ControlsFactory.Table().AddColumn("Package").Interactive().WithHeaderCheckbox().WithSorting().WithName("t");
		foreach (var name in names) builder = builder.AddRow(name);
		return builder.Build();
	}

	/// <summary>Kitchen > (Mugs, Plates); Office > (Pens).</summary>
	private static TreeTableControl Tree(bool cascade = true)
	{
		var builder = ControlsFactory.TreeTable().AddColumn("Item").Interactive().WithHeaderCheckbox().WithName("t");
		if (cascade) builder = builder.WithCascadingChecks();
		var table = builder.Build();
		var kitchen = table.AddRootRow("Kitchen");
		kitchen.AddChild("Mugs");
		kitchen.AddChild("Plates");
		table.AddRootRow("Office").AddChild("Pens");
		return table;
	}

	private static TreeTableRow Child(TreeTableControl t, int root, int child) =>
		((TreeTableRow)t.RootRows[root]).Children[child];

	private static string Names(IEnumerable<TableRow> rows) =>
		string.Join(",", rows.Select(r => r.Cells[0]).OrderBy(n => n, StringComparer.Ordinal));

	private sealed class Source(int rows) : ITableDataSource
	{
		public event NotifyCollectionChangedEventHandler? CollectionChanged { add { } remove { } }
		public int RowCount => rows;
		public int ColumnCount => 1;
		public string GetColumnHeader(int columnIndex) => "Only";
		public string GetCellValue(int rowIndex, int columnIndex) => $"row {rowIndex}";
	}

	/// <summary>A window on a headless screen, driven with real clicks and keys and read back from the screen.</summary>
	private sealed class Screen
	{
		private readonly HeadlessConsoleDriver _driver = new(80, 24);
		private readonly TableControl _table;
		private readonly Window _window;
		private readonly ConsoleWindowSystem _system;

		internal Screen(TableControl table, IWindowControl? content = null, int width = 40, int height = 12)
		{
			_table = table;
			_system = new ConsoleWindowSystem(_driver, ConsoleWindowSystemOptions.Create() with { PipedInput = new PipedInputOptions(Enabled: false) });
			_system.Input.RegisterEventHandlers((_, key) => _system.InputStateService.EnqueueKey(key));   // Run() does this in an app
			_window = new WindowBuilder(_system).WithTitle("W").WithSize(width, height).AtPosition(5, 2)
				.AddControl(content ?? table).BuildAndShow();
			_window.FocusManager.SetFocus(table, FocusReason.Programmatic);
			Paint();
		}

		private void Paint() => _system.Render.UpdateDisplay();

		private Point Origin
		{
			get
			{
				var at = DiagnosticsSerializer.Control(_window, "t")!["absolute"]!;
				return new Point(at["x"]!.GetValue<int>(), at["y"]!.GetValue<int>());
			}
		}

		/// <summary>The header row as it is on the screen.</summary>
		internal string Header
		{
			get
			{
				var surface = _system.ComposedSurface()!;
				var text = new StringBuilder();
				for (int x = Origin.X; x < _window.Left + _window.Width - 1; x++)
					text.Append(surface[x, Origin.Y + _table.HeaderRowYForTest()].Character.ToString());
				return text.ToString();
			}
		}

		/// <summary>Clicks a header cell, by its offset from the first cell after the border.</summary>
		internal void ClickHeader(int offset = 1) => Click(offset, _table.HeaderRowYForTest());

		internal void ClickRowBox(int displayRow) => Click(1, _table.RowYForTest(displayRow));

		private void Click(int offset, int y)
		{
			_driver.SimulateClick(new Point(Origin.X + 1 + offset, Origin.Y + y));
			_system.Input.ProcessInput();
			Paint();
		}

		internal void Key(ConsoleKeyInfo key)
		{
			_system.InputStateService.EnqueueKey(key);
			_system.Input.ProcessInput();
			Paint();
		}
	}

	private static readonly ConsoleKeyInfo CtrlA = new('\u0001', ConsoleKey.A, false, false, true);

	#endregion

	#region State

	[Fact]
	public void State_FollowsTheRows()
	{
		var t = Flat("a", "b");
		Assert.Equal(None, t.HeaderCheckState);

		t.Rows[0].IsChecked = true;
		Assert.Equal(Some, t.HeaderCheckState);

		t.Rows[1].IsChecked = true;
		Assert.Equal(All, t.HeaderCheckState);
	}

	[Fact]
	public void State_OfAnEmptyTable_IsUnchecked_AndTogglingDoesNothing()
	{
		var t = Flat();
		int raised = 0;
		t.MultiSelectionChanged += (_, _) => raised++;

		t.ToggleAllChecks();

		Assert.Equal(None, t.HeaderCheckState);
		Assert.Equal(0, raised);
	}

	[Fact]
	public void WithoutCheckboxMode_NothingIsChecked()
	{
		var t = Flat("a");
		t.CheckboxMode = false;

		t.ToggleAllChecks();

		Assert.False(t.Rows[0].IsChecked);
		Assert.Equal(None, t.HeaderCheckState);
	}

	#endregion

	#region Toggle

	[Fact]
	public void Toggle_FromSome_ChecksAll_ThenUnchecksAll_RaisingOnceEach()
	{
		var t = Flat("a", "b", "c");
		t.ToggleRowSelection(1);
		var counts = new List<int>();
		t.MultiSelectionChanged += (_, count) => counts.Add(count);

		t.ToggleAllChecks();
		Assert.Equal(All, t.HeaderCheckState);
		Assert.Equal("a,b,c", Names(t.GetCheckedRows()));
		Assert.Equal("a,b,c", Names(t.GetSelectedRows()));

		t.ToggleAllChecks();
		Assert.Equal(None, t.HeaderCheckState);
		Assert.Empty(t.GetCheckedRows());
		Assert.Empty(t.GetSelectedRows());

		Assert.Equal(new[] { 3, 0 }, counts);
	}

	[Fact]
	public void Toggle_UnderAFilter_TouchesOnlyTheRowsShown()
	{
		var t = Flat("apple", "banana", "apricot");
		t.FilteringEnabled = true;
		t.Rows[1].IsChecked = true;
		t.ApplyFilter("ap");
		Assert.Equal(None, t.HeaderCheckState);

		t.ToggleAllChecks();
		Assert.Equal(All, t.HeaderCheckState);
		Assert.Equal("apple,apricot,banana", Names(t.GetCheckedRows()));

		t.ToggleAllChecks();
		Assert.Equal("banana", Names(t.GetCheckedRows()));
	}

	[Fact]
	public void Toggle_AfterAFilter_StillKnowsTheRowsAreChecked()
	{
		var t = Flat("apple", "apricot");
		t.FilteringEnabled = true;
		t.ToggleAllChecks();
		t.ApplyFilter("ap");

		Assert.Equal(All, t.HeaderCheckState);
		t.ToggleAllChecks();
		Assert.Empty(t.GetCheckedRows());
	}

	[Fact]
	public void DataSource_GoesByTheSelectedIndices()
	{
		var t = ControlsFactory.Table().WithDataSource(new Source(3)).Interactive().WithHeaderCheckbox().Build();
		t.ToggleRowSelection(1);
		Assert.Equal(Some, t.HeaderCheckState);

		t.ToggleAllChecks();
		Assert.Equal(All, t.HeaderCheckState);
		Assert.Equal(new[] { 0, 1, 2 }, t.GetSelectedIndices());

		t.ToggleAllChecks();
		Assert.Empty(t.GetSelectedIndices());
	}

	#endregion

	#region Tree

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Tree_IncludesCollapsedRows_AndRaisesOncePerRow(bool cascade)
	{
		var t = Tree(cascade);
		t.CollapseAll();
		var changed = new List<string>();
		t.CheckChanged += (_, row) => changed.Add(row.Cells[0]);

		t.ToggleAllChecks();

		Assert.Equal(All, t.HeaderCheckState);
		Assert.Equal("Kitchen,Mugs,Office,Pens,Plates", Names(t.GetCheckedRows()));
		Assert.Equal("Kitchen,Mugs,Office,Pens,Plates", string.Join(",", changed.OrderBy(n => n, StringComparer.Ordinal)));

		t.ToggleAllChecks();
		Assert.Empty(t.GetCheckedRows());
	}

	[Fact]
	public void Tree_SkipsRowsWithoutACheckbox()
	{
		var t = Tree();
		Child(t, 0, 0).ShowCheckbox = false;

		t.ToggleAllChecks();

		// Mugs is locked, so its parent is honest about it; everything the user can check is checked.
		Assert.Equal("Office,Pens,Plates", Names(t.GetCheckedRows()));
		Assert.Equal(Some, t.GetCheckState(t.RootRows[0]));
		Assert.Equal(All, t.HeaderCheckState);

		t.ToggleAllChecks();
		Assert.Equal(None, t.HeaderCheckState);
	}

	[Fact]
	public void Tree_WithParentsHidden_GoesByTheLeaves()
	{
		var t = Tree(cascade: false);
		t.ShowParentCheckboxes = false;

		t.ToggleAllChecks();

		Assert.Equal("Mugs,Pens,Plates", Names(t.GetCheckedRows()));
		Assert.Equal(All, t.HeaderCheckState);
	}

	[Fact]
	public void Tree_WhereOnlyTheParentsHaveACheckbox_CarriesTheirChildren()
	{
		var t = Tree();
		foreach (var root in t.RootRows.Cast<TreeTableRow>())
			foreach (var child in root.Children) child.ShowCheckbox = false;

		t.ToggleAllChecks();

		Assert.Equal(All, t.HeaderCheckState);
		Assert.Equal("Kitchen,Mugs,Office,Pens,Plates", Names(t.GetCheckedRows()));
	}

	[Theory]
	[InlineData(true, "Plates")]
	[InlineData(false, "Kitchen,Plates")]
	public void Tree_UnderAFilter_LeavesHiddenRowsAlone(bool cascade, string expected)
	{
		var t = Tree(cascade);
		t.FilteringEnabled = true;
		t.ApplyFilter("plates");

		t.ToggleAllChecks();

		Assert.Equal(All, t.HeaderCheckState);
		Assert.Equal(expected, Names(t.GetCheckedRows()));
	}

	#endregion

	#region On screen

	[Fact]
	public void Off_TheHeaderCellStaysEmpty_AndAClickThereChecksNothing()
	{
		var t = Flat("a", "b");
		t.ShowHeaderCheckbox = false;
		var screen = new Screen(t);

		Assert.DoesNotContain("[", screen.Header);
		screen.ClickHeader();
		Assert.Empty(t.GetCheckedRows());
	}

	[Fact]
	public void AClickOnTheBox_ChecksAndDraws_WithoutSorting()
	{
		var t = Flat("b", "a");
		int headerClicks = 0;
		t.HeaderClicked += (_, _) => headerClicks++;
		var screen = new Screen(t);
		Assert.Contains("[ ] ", screen.Header);

		screen.ClickRowBox(0);
		Assert.Contains("[-] ", screen.Header);

		screen.ClickHeader();
		Assert.Contains("[x] ", screen.Header);

		screen.ClickHeader();
		Assert.Contains("[ ] ", screen.Header);

		// Three quick clicks are three clicks, not a click and a double click.
		screen.ClickHeader();
		Assert.Contains("[x] ", screen.Header);

		Assert.Equal(-1, t.SortColumnIndex);
		Assert.Equal(0, headerClicks);

		// The cell beside it still sorts.
		screen.ClickHeader(offset: 6);
		Assert.Equal(0, t.SortColumnIndex);
	}

	[Fact]
	public void AClickOnTheBox_OfATree_ChecksTheTree()
	{
		var t = Tree();
		var screen = new Screen(t);

		screen.ClickRowBox(1);
		Assert.Contains("[-] ", screen.Header);

		screen.ClickHeader();
		Assert.Contains("[x] ", screen.Header);
		Assert.Equal(5, t.GetCheckedRows().Count);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void CtrlA_InATree_IsTheHeaderBox_OnlyWhenItIsOn(bool on)
	{
		var t = Tree();
		t.ShowHeaderCheckbox = on;
		var screen = new Screen(t);

		screen.Key(CtrlA);

		Assert.Equal(on ? 5 : 0, t.GetCheckedRows().Count);
	}

	/// <summary>The real use: a long table in a grid cell of a short window, scrolled, then all checked.</summary>
	[Fact]
	public void InAGridCell_Scrolled_TheBoxReachesEveryRow_AndSurvivesARepaint()
	{
		var t = Flat(Enumerable.Range(0, 40).Select(i => $"row {i}").ToArray());
		t.VerticalAlignment = VerticalAlignment.Fill;
		var grid = ControlsFactory.Grid()
			.Columns(GridLength.Cells(8), GridLength.Star(1)).Rows(GridLength.Star(1))
			.Place(ControlsFactory.Markup("side").Build(), 0, 0)
			.Place(t, 0, 1)
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill)
			.Build();
		var screen = new Screen(t, grid, width: 34, height: 9);

		screen.Key(new ConsoleKeyInfo('\0', ConsoleKey.End, false, false, false));
		screen.ClickHeader();
		Assert.Contains("[x] ", screen.Header);
		Assert.Equal(40, t.GetCheckedRows().Count);

		screen.Key(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));
		Assert.Contains("[-] ", screen.Header);
		Assert.Equal(39, t.GetCheckedRows().Count);
	}

	#endregion
}
