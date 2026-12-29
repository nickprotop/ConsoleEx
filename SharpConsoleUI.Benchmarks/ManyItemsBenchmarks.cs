// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Specialized;
using BenchmarkDotNet.Attributes;
using SharpConsoleUI;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Logging;

namespace SharpConsoleUI.Benchmarks;

/// <summary>A control that holds many items, in the way an application most often uses it.</summary>
public enum ManyItemsControl
{
	/// <summary>A table over a data source, filling its window and scrolling itself.</summary>
	TableSource,

	/// <summary>The same table at its full height, scrolled by the window.</summary>
	TableTall,

	/// <summary>A table holding its own rows.</summary>
	TableRows,

	/// <summary>A table with a wrapping column.</summary>
	TableWrap,

	/// <summary>A tree of root nodes.</summary>
	Tree,

	/// <summary>A list.</summary>
	List,

	/// <summary>A text editor, one item a line.</summary>
	Editor,

	/// <summary>A log viewer whose buffer is full.</summary>
	LogViewer,
}

/// <summary>Builds each <see cref="ManyItemsControl"/> with a number of items, and changes one of them.</summary>
internal sealed class ManyItems
{
	private readonly LogService _log = new() { MinimumLevel = LogLevel.Trace };
	private int _changes;

	internal BaseControl Control { get; }

	/// <summary>Changes, adds or types one item, whichever is common for the control.</summary>
	internal Action ChangeOne { get; }

	internal ManyItems(ManyItemsControl kind, int items)
	{
		switch (kind)
		{
			case ManyItemsControl.TableSource:
			case ManyItemsControl.TableTall:
				var source = new Source(items);
				Control = new TableControl
				{
					ReadOnly = false,
					DataSource = source,
					VerticalAlignment = kind == ManyItemsControl.TableTall ? VerticalAlignment.Top : VerticalAlignment.Fill,
				};
				ChangeOne = source.Append;
				break;

			case ManyItemsControl.TableRows:
			case ManyItemsControl.TableWrap:
				var table = new TableControl { ReadOnly = false, VerticalAlignment = VerticalAlignment.Fill };
				table.AddColumn(new TableColumn("Id"));
				table.AddColumn(new TableColumn("Text", TextJustification.Left, 30) { Wrap = kind == ManyItemsControl.TableWrap });
				table.SetData(Enumerable.Range(0, items).Select(i => new TableRow($"{i}", $"a value with some words, long enough to wrap {i}")));
				Control = table;
				ChangeOne = () => table.UpdateCell(5, 0, $"{++_changes}");
				break;

			case ManyItemsControl.Tree:
				var tree = new TreeControl { VerticalAlignment = VerticalAlignment.Fill };
				for (int i = 0; i < items; i++) tree.AddRootNode($"node {i}");
				var node = tree.RootNodes[5];
				Control = tree;
				ChangeOne = () => node.IsExpanded = !node.IsExpanded;
				break;

			case ManyItemsControl.List:
				var list = new ListControl(Enumerable.Range(0, items).Select(i => $"item {i}")) { VerticalAlignment = VerticalAlignment.Fill };
				Control = list;
				ChangeOne = () => list.Items[5].Text = $"item {++_changes}";
				break;

			case ManyItemsControl.Editor:
				var editor = new MultilineEditControl(string.Join('\n', Enumerable.Range(0, items).Select(i => $"line {i} of the text")))
				{
					VerticalAlignment = VerticalAlignment.Fill,
					IsEditing = true,
				};
				Control = editor;
				ChangeOne = () =>
				{
					// Typed and taken back, so the text stays the same size however long the run is.
					editor.ProcessKey(new ConsoleKeyInfo('x', ConsoleKey.X, false, false, false));
					editor.ProcessKey(new ConsoleKeyInfo('\b', ConsoleKey.Backspace, false, false, false));
				};
				break;

			default:
				_log.MaxBufferSize = items;
				for (int i = 0; i < items; i++) _log.LogInfo($"line {i}", "Category");
				Control = new LogViewerControl(_log) { VerticalAlignment = VerticalAlignment.Fill };
				ChangeOne = () => _log.LogInfo($"line {++_changes}", "Category");
				break;
		}
	}

	private sealed class Source(int rows) : ITableDataSource
	{
		public event NotifyCollectionChangedEventHandler? CollectionChanged;
		public int RowCount { get; private set; } = rows;
		public int ColumnCount => 3;
		public string GetColumnHeader(int column) => $"Column {column}";
		public string GetCellValue(int row, int column) => $"r{row}c{column}";

		public void Append() =>
			CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new object[1], RowCount++));
	}
}

/// <summary>
/// What a key and a change cost in a control that holds many items.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read the shape, not the numbers.</b> Only a screenful is ever shown, so a frame should cost about
/// the same whatever the control holds. A row at 100,000 items that is far above the same row at 1,000
/// means something goes through all of them again, and it shows without an older run to compare with.
/// </para>
/// <para>
/// <b>Why this exists.</b> Nothing here held more than 2,000 of anything until 2.16.2. A table then read
/// every cell before its first frame, and a tree measured every node on every key.
/// </para>
/// <para>
/// A frame is <see cref="ConsoleWindowSystem.ProcessOnce"/>, the real loop's own step, so only the work
/// that was asked for is measured.
/// </para>
/// </remarks>
[MemoryDiagnoser]
public class ManyItemsBenchmarks
{
	private ConsoleWindowSystem _system = null!;
	private ManyItems _items = null!;
	private bool _down;

	/// <summary>The control under test.</summary>
	[ParamsAllValues]
	public ManyItemsControl Control;

	/// <summary>A screen or two, and far more than anyone scrolls through.</summary>
	[Params(1_000, 100_000)]
	public int Items;

	[GlobalSetup]
	public void Setup()
	{
		_items = new ManyItems(Control, Items);
		_system = ManyItemsFirstFrameBenchmarks.Show(_items);
	}

	/// <summary>An arrow key and the frame after it. It goes down and up in turns, so it never reaches an end.</summary>
	[Benchmark]
	public void PressArrowKey()
	{
		_down = !_down;
		var key = _down ? ConsoleKey.DownArrow : ConsoleKey.UpArrow;
		((IInteractiveControl)_items.Control).ProcessKey(new ConsoleKeyInfo('\0', key, false, false, false));
		_system.ProcessOnce();
	}

	/// <summary>One item changed or added, and the frame after it.</summary>
	[Benchmark]
	public void ChangeOneItem()
	{
		_items.ChangeOne();
		_system.ProcessOnce();
	}

	/// <summary>A new layout with nothing changed: what every resize step and every sibling's change costs.</summary>
	[Benchmark]
	public void LayOutAgain()
	{
		_items.Control.Invalidate(Invalidation.Relayout);
		_system.ProcessOnce();
	}
}

/// <summary>What it takes to show a control that is already full, up to its first frame.</summary>
/// <remarks>Building the items is not timed. One run is one window, so the numbers move more than elsewhere.</remarks>
[MemoryDiagnoser]
public class ManyItemsFirstFrameBenchmarks
{
	private ManyItems _items = null!;

	/// <summary>The control under test.</summary>
	[ParamsAllValues]
	public ManyItemsControl Control;

	/// <summary>A screen or two, and far more than anyone scrolls through.</summary>
	[Params(1_000, 100_000)]
	public int Items;

	[IterationSetup]
	public void Setup() => _items = new ManyItems(Control, Items);

	/// <summary>A new window system, the control in a window, and one frame.</summary>
	[Benchmark]
	public ConsoleWindowSystem ShowIt() => Show(_items);

	internal static ConsoleWindowSystem Show(ManyItems items)
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(120, 40));
		var window = new Window(system) { Width = 120, Height = 40 };
		system.AddWindow(window);
		window.AddControl(items.Control);
		window.FocusManager.SetFocus((IFocusableControl)items.Control, FocusReason.Programmatic);
		system.ProcessOnce();
		return system;
	}
}

/// <summary>Filling a control one item at a time, the way a loop over a folder or a query does it.</summary>
/// <remarks>
/// Ten times the items should take about ten times as long. A hundred times means each item goes through
/// the ones before it.
/// </remarks>
[MemoryDiagnoser]
public class FillOneByOneBenchmarks
{
	/// <summary>How many items are added.</summary>
	[Params(1_000, 10_000)]
	public int Items;

	[Benchmark]
	public TreeControl TreeRoots()
	{
		var tree = new TreeControl();
		for (int i = 0; i < Items; i++) tree.AddRootNode($"node {i}");
		return tree;
	}

	[Benchmark]
	public TreeControl TreeChildren()
	{
		var tree = new TreeControl();
		var root = tree.AddRootNode("root");
		for (int i = 0; i < Items; i++) root.AddChild($"node {i}");
		return tree;
	}

	[Benchmark]
	public ListControl List()
	{
		var list = new ListControl();
		for (int i = 0; i < Items; i++) list.AddItem($"item {i}");
		return list;
	}

	[Benchmark]
	public TableControl TableRows()
	{
		var table = new TableControl();
		table.AddColumn("Name");
		for (int i = 0; i < Items; i++) table.AddRow($"row {i}");
		return table;
	}

	/// <summary>Rows added to a table that keeps itself sorted.</summary>
	[Benchmark]
	public TableControl SortedTableRows()
	{
		var table = new TableControl { SortingEnabled = true };
		table.AddColumn("Name");
		table.SortByColumn(0);
		for (int i = 0; i < Items; i++) table.AddRow($"row {i * 7919 % Items}");
		return table;
	}

	[Benchmark]
	public MultilineEditControl EditorLines()
	{
		var editor = new MultilineEditControl();
		for (int i = 0; i < Items; i++) editor.AppendContent($"line {i}\n");
		return editor;
	}
}
