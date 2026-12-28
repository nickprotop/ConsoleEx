// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// Unit tests for <see cref="TableControl.AutoScroll"/> — the detach-on-scroll-up /
/// re-attach-at-bottom rule ported from <c>ScrollablePanelControl.AutoScroll</c>.
/// </summary>
public class TableAutoScrollTests
{
	private static TableControl BuildTable(int rows, int height)
	{
		var table = new TableControl { Height = height, ShowHeader = false, BorderStyle = BorderStyle.None };
		table.AddColumn(new TableColumn("Col"));
		for (int i = 0; i < rows; i++)
			table.AddRow(new TableRow(new List<string> { $"R{i}" }));
		return table;
	}

	[Fact]
	public void AutoScroll_DefaultsToFalse_NoBehaviorChangeForExistingUsers()
	{
		var table = BuildTable(rows: 50, height: 10);
		Assert.False(table.AutoScroll);
	}

	[Fact]
	public void AutoScroll_DetachesWhenScrolledUp()
	{
		var table = BuildTable(rows: 50, height: 10);
		int maxOffset = Math.Max(0, table.RowCount - table.GetVisibleRowCount());

		table.ScrollOffset = maxOffset;   // at the bottom
		table.AutoScroll = true;

		table.ScrollOffset = maxOffset - 3;   // user scrolls UP

		Assert.False(table.AutoScroll);
	}

	[Fact]
	public void AutoScroll_ReattachesWhenScrolledBackToBottom()
	{
		var table = BuildTable(rows: 50, height: 10);
		int maxOffset = Math.Max(0, table.RowCount - table.GetVisibleRowCount());

		table.ScrollOffset = maxOffset;
		table.AutoScroll = true;
		table.ScrollOffset = maxOffset - 3;   // detach
		Assert.False(table.AutoScroll);

		table.ScrollOffset = maxOffset;       // back to the bottom

		Assert.True(table.AutoScroll);
	}

	[Fact]
	public void AutoScroll_DownwardMoveShortOfBottom_DoesNotReattach()
	{
		var table = BuildTable(rows: 50, height: 10);
		int maxOffset = Math.Max(0, table.RowCount - table.GetVisibleRowCount());

		table.ScrollOffset = maxOffset;
		table.AutoScroll = true;
		table.ScrollOffset = 0;               // detach (moved up)
		Assert.False(table.AutoScroll);

		table.ScrollOffset = maxOffset - 2;   // down, but NOT to the bottom

		Assert.False(table.AutoScroll);
	}

	[Fact]
	public void AutoScroll_PinningToBottom_DoesNotSelfDetach()
	{
		// The log viewer pins the tail by writing ScrollOffset = maxOffset. That is the RE-ATTACH
		// branch, never the detach branch — the control must not be able to detach itself.
		var table = BuildTable(rows: 50, height: 10);
		int maxOffset = Math.Max(0, table.RowCount - table.GetVisibleRowCount());

		table.ScrollOffset = maxOffset;
		table.AutoScroll = true;

		table.ScrollOffset = maxOffset;   // idempotent pin
		table.ScrollOffset = maxOffset;

		Assert.True(table.AutoScroll);
	}

	[Fact]
	public void AutoScroll_ThumbDragUp_Detaches()
	{
		// Thumb drag used to write _scrollOffset directly, bypassing the setter (and therefore the
		// detach rule). Driving the offset down-then-up through the public property is the same
		// mutation the drag handler now performs.
		var table = BuildTable(rows: 50, height: 10);
		int maxOffset = Math.Max(0, table.RowCount - table.GetVisibleRowCount());

		table.ScrollOffset = maxOffset;
		table.AutoScroll = true;

		table.ScrollOffset = maxOffset / 2;   // drag the thumb upward

		Assert.False(table.AutoScroll);
		Assert.Equal(maxOffset / 2, table.ScrollOffset);
	}

	#region Following new rows

	private static int End(TableControl table) => Math.Max(0, table.RowCount - table.GetVisibleRowCount());

	[Fact]
	public void AutoScroll_FollowsRowsAsTheyAreAdded()
	{
		var table = BuildTable(rows: 50, height: 10);
		table.AutoScroll = true;
		Assert.Equal(End(table), table.ScrollOffset);

		table.AddRow("one");
		Assert.Equal(End(table), table.ScrollOffset);

		table.AddRows(new[] { new TableRow("two"), new TableRow("three") });
		Assert.Equal(End(table), table.ScrollOffset);
		Assert.True(table.AutoScroll);
	}

	[Fact]
	public void AutoScroll_LeavesAReaderWhoScrolledUpAlone_AndFollowsAgainFromTheEnd()
	{
		var table = BuildTable(rows: 50, height: 10);
		table.AutoScroll = true;
		table.ScrollOffset = 5;

		table.AddRow("one");
		Assert.Equal(5, table.ScrollOffset);

		table.ScrollOffset = End(table);
		table.AddRow("two");
		Assert.Equal(End(table), table.ScrollOffset);
	}

	[Fact]
	public void ATableThatNeverAsked_DoesNotFollow_EvenAfterItsUserScrolledToTheEnd()
	{
		var table = BuildTable(rows: 50, height: 10);
		int end = End(table);
		table.ScrollOffset = end;
		Assert.True(table.AutoScroll);   // the flag says "at the end", as it always has

		table.AddRow("one");

		Assert.Equal(end, table.ScrollOffset);
	}

	[Fact]
	public void SelectingARowAbove_StopsFollowing_AndSelectingTheLastRowResumes()
	{
		var table = BuildTable(rows: 50, height: 10);
		table.AutoScroll = true;

		table.SelectedRowIndex = 20;
		table.AddRow("one");
		Assert.Equal(20, table.ScrollOffset);

		table.SelectedRowIndex = table.RowCount - 1;
		table.AddRow("two");
		Assert.Equal(End(table), table.ScrollOffset);
	}

	private sealed class GrowingSource : ITableDataSource
	{
		public event System.Collections.Specialized.NotifyCollectionChangedEventHandler? CollectionChanged;
		public int RowCount { get; private set; } = 50;
		public int ColumnCount => 1;
		public string GetColumnHeader(int columnIndex) => "Only";
		public string GetCellValue(int rowIndex, int columnIndex) => $"row {rowIndex}";
		public void Grow()
		{
			RowCount++;
			CollectionChanged?.Invoke(this, new(System.Collections.Specialized.NotifyCollectionChangedAction.Add, "row", RowCount - 1));
		}
	}

	[Fact]
	public void AutoScroll_FollowsADataSource()
	{
		var source = new GrowingSource();
		var table = new TableControl { DataSource = source, Height = 10, AutoScroll = true };

		source.Grow();

		Assert.Equal(End(table), table.ScrollOffset);
	}

	/// <summary>
	/// The real use, on a screen: a log in a grid cell of a short window. New rows show, a filter keeps to
	/// the end, a smaller window still shows the last row, and a reader who leaves the end is left alone.
	/// </summary>
	[Fact]
	public void OnScreen_InAGridCell_TheNewestRowStaysInView()
	{
		var table = SharpConsoleUI.Builders.Controls.Table().AddColumn("Name").Interactive().WithFiltering()
			.WithVerticalAlignment(SharpConsoleUI.Layout.VerticalAlignment.Fill).Build();
		table.AutoScroll = true;
		var grid = SharpConsoleUI.Builders.Controls.Grid()
			.Columns(SharpConsoleUI.Layout.GridLength.Cells(8), SharpConsoleUI.Layout.GridLength.Star(1)).Rows(SharpConsoleUI.Layout.GridLength.Star(1))
			.Place(SharpConsoleUI.Builders.Controls.Markup("side").Build(), 0, 0).Place(table, 0, 1)
			.WithAlignment(SharpConsoleUI.Layout.HorizontalAlignment.Stretch).WithVerticalAlignment(SharpConsoleUI.Layout.VerticalAlignment.Fill).Build();
		var system = new ConsoleWindowSystem(new SharpConsoleUI.Drivers.HeadlessConsoleDriver(60, 24),
			SharpConsoleUI.Configuration.ConsoleWindowSystemOptions.Create() with { PipedInput = new SharpConsoleUI.Configuration.PipedInputOptions(Enabled: false) });
		var window = new SharpConsoleUI.Builders.WindowBuilder(system).WithTitle("W").WithSize(34, 12).AddControl(grid).BuildAndShow();

		string Screen()
		{
			system.Render.UpdateDisplay();
			return SharpConsoleUI.Surfaces.SurfaceExport.ToText(SharpConsoleUI.Surfaces.CellSurface.ComposedSurface(system));
		}

		for (int i = 0; i < 40; i++) table.AddRow($"row {i}.");
		Assert.Contains("row 39.", Screen());
		table.AddRow("row 40.");
		Assert.Contains("row 40.", Screen());

		window.Height = 9;
		Assert.Contains("row 40.", Screen());

		table.ApplyFilter("3");
		Assert.Contains("row 39.", Screen());
		table.ClearFilter();
		Assert.Contains("row 40.", Screen());

		// The keyboard takes the reader away from the end, and new rows leave them there.
		window.FocusManager.SetFocus(table, SharpConsoleUI.Controls.FocusReason.Keyboard);
		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', ConsoleKey.Home, false, false, false));
		system.Input.ProcessInput();
		table.AddRow("row 41.");
		Assert.Contains("row 0.", Screen());
		Assert.DoesNotContain("row 41.", Screen());
	}

	#endregion
}
