# TableControl

Interactive data grid with virtual data support, sorting, inline editing, and multi-selection.

<!-- gallery -->

![TableControl](../images/controls/TableControl.png)


## Overview

TableControl renders tabular data with full keyboard and mouse interaction. It supports two data modes: **in-memory rows** for simple tables, and **ITableDataSource** for virtual/lazy data binding that handles millions of rows by querying only visible rows on demand.

By default, `ReadOnly = true` preserves backward-compatible static table rendering. Set `.Interactive()` to enable selection, navigation, editing, and all interactive features.

## Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `ReadOnly` | `bool` | `true` | When true, table is static display only |
| `AutoScroll` | `bool` | `false` | Set to `true` to keep the newest row in view as rows are added. Stops when the user scrolls or moves up, and starts again at the end |
| `SelectedRowIndex` | `int` | `-1` | Index of selected row (-1 = none) |
| `SelectedColumnIndex` | `int` | `-1` | Index of selected column in cell navigation mode |
| `CellNavigationEnabled` | `bool` | `false` | Enable Tab/Arrow cell-level navigation |
| `MultiSelectEnabled` | `bool` | `false` | Enable Ctrl+Click/Shift+Click multi-selection |
| `CheckboxMode` | `bool` | `false` | Show [x]/[ ] checkboxes (implies MultiSelect) |
| `ShowHeaderCheckbox` | `bool` | `false` | In checkbox mode, draw a checkbox in the header that checks or unchecks every row shown |
| `HeaderCheckState` | `TableCheckState` | `Unchecked` | What the header checkbox says: all, some or none of the rows shown are checked (read-only) |
| `RightClickExtendsSelection` | `bool` | `false` | Right-click extends the multi-selection from the anchor |
| `SortingEnabled` | `bool` | `false` | Enable column sorting by clicking headers |
| `ColumnResizeEnabled` | `bool` | `false` | Enable column resize by dragging borders |
| `InlineEditingEnabled` | `bool` | `false` | Enable F2/Enter/DblClick cell editing |
| `DataSource` | `ITableDataSource?` | `null` | Virtual data source for large datasets |
| `BorderStyle` | `BorderStyle` | `Single` | Border style (Single, DoubleLine, Rounded, None) |
| `ShowHeader` | `bool` | `true` | Show column header row |
| `ShowRowSeparators` | `bool` | `false` | Show horizontal lines between rows |
| `Title` | `string?` | `null` | Title text above the table |
| `VerticalScrollbarVisibility` | `ScrollbarVisibility` | `Auto` | When to show vertical scrollbar |
| `HorizontalScrollbarVisibility` | `ScrollbarVisibility` | `Auto` | When to show horizontal scrollbar |
| `BackgroundColor` | `Color?` | `Color.Default` | Background color (null to inherit gradient) |
| `ForegroundColor` | `Color?` | `Color.Default` | Text color |
| `HoverEnabled` | `bool` | `true` | Whether the row under the mouse lights up, with or without the focus. Also for the scrollbar |
| `HoverBackgroundColor` | `Color?` | `null` | Background of the row under the mouse. Null takes the color role, else the theme's `TableHoverBackgroundColor`, else a tint just strong enough to be seen |
| `HoverForegroundColor` | `Color?` | `null` | Text color of the row under the mouse. Null keeps the text readable |
| `DisabledForegroundColor` | `Color?` | `null` | Color of all text while disabled. Null takes the theme's `TableDisabledForegroundColor`, else fades what is drawn |
| `DisabledBackgroundColor` | `Color?` | `null` | Background while disabled. Null takes the theme's `TableDisabledBackgroundColor`, else fades what is drawn |
| `HeaderBackgroundColor` | `Color?` | `Color.Default` | Header row background |
| `HeaderForegroundColor` | `Color?` | `Color.Default` | Header row text color |
| `HasFocus` | `bool` | `false` | Whether table has keyboard focus |
| `IsEditing` | `bool` | `false` | Whether a cell is currently being edited |
| `FilteringEnabled` | `bool` | `false` | Enable inline filtering (press `/`) |
| `FuzzyFilterEnabled` | `bool` | `false` | Enable fuzzy matching as fallback |
| `AutoHighlightOnFocus` | `bool` | `true` | Auto-select first row on focus |
| `MinScrollbarThumbSize` | `int` | `1` | Minimum vertical scrollbar thumb height, in rows |
| `MouseWheelScrollSpeed` | `int` | `ControlDefaults.DefaultScrollWheelLines` (1) | Rows (or columns, with Shift+wheel) scrolled per wheel notch; values below 1 clamp to 1 |

## Events

| Event | Arguments | Description |
|-------|-----------|-------------|
| `SelectedRowChanged` | `EventHandler<int>` | Row selection changed |
| `SelectedRowItemChanged` | `EventHandler<TableRow?>` | Selected row object changed |
| `RowActivated` | `EventHandler<int>` | Row activated (Enter/double-click) |
| `CellActivated` | `EventHandler<(int Row, int Column)>` | Cell activated in cell navigation mode |
| `CellEditCompleted` | `EventHandler<(int Row, int Column, string OldValue, string NewValue)>` | Cell edit committed |
| `CellEditCancelled` | `EventHandler<(int Row, int Column)>` | Cell edit cancelled |
| `MouseRightClick` | `EventHandler<MouseEventArgs>` | Right-click (row/cell selected first) |
| `MouseClick` | `EventHandler<MouseEventArgs>` | Left click |
| `MouseDoubleClick` | `EventHandler<MouseEventArgs>` | Double click |
| `GotFocus` | `EventHandler` | Table received focus |
| `LostFocus` | `EventHandler` | Table lost focus |
| `TooltipRequested` | `EventHandler<TooltipRequestedEventArgs>` | Asks for the tooltip of a `TableHitTestResult` under the mouse. See [Tooltips](../CONTROLS.md#tooltips) |

## Creating Tables

### Static Table (ReadOnly)

```csharp
var table = Controls.Table()
    .AddColumn("Name")
    .AddColumn("Value", TextJustification.Right)
    .AddRow("CPU", "42%")
    .AddRow("Memory", "8.2 GB")
    .AddRow("Disk", "256 GB")
    .WithHeaderColors(Color.White, Color.DarkBlue)
    .Rounded()
    .Build();
```

### Interactive Table

```csharp
var table = Controls.Table()
    .AddColumn("Name")
    .AddColumn("Status")
    .AddColumn("Priority", TextJustification.Right)
    .AddRow("Task 1", "[green]Done[/]", "High")
    .AddRow("Task 2", "[yellow]In Progress[/]", "Medium")
    .AddRow("Task 3", "[red]Blocked[/]", "Low")
    .Interactive()
    .WithCellNavigation()
    .WithSorting()
    .WithHeaderColors(Color.White, Color.DarkBlue)
    .Rounded()
    .OnRowActivated((sender, rowIdx) =>
    {
        // Handle row activation
    })
    .Build();
```

### Interactive DataGrid with Virtual Data

```csharp
// Implement ITableDataSource for large datasets
public class ProductDataSource : ITableDataSource
{
    private readonly List<Product> _products;

    public int RowCount => _products.Count;
    public int ColumnCount => 4;

    public string GetColumnHeader(int col) => col switch
    {
        0 => "ID", 1 => "Name", 2 => "Price", 3 => "Status", _ => ""
    };

    public string GetCellValue(int row, int col) => col switch
    {
        0 => _products[row].Id.ToString(),
        1 => _products[row].Name,
        2 => $"${_products[row].Price:F2}",
        3 => _products[row].Status,
        _ => ""
    };

    public TextJustification GetColumnAlignment(int col) => col switch
    {
        0 => TextJustification.Right,
        2 => TextJustification.Right,
        _ => TextJustification.Left
    };

    // Optional: fixed column widths (null = auto)
    public int? GetColumnWidth(int col) => col switch
    {
        0 => 6, _ => null
    };

    // Optional: sorting support
    public bool CanSort(int col) => true;
    public void Sort(int col, SortDirection direction) { /* sort _products */ }

    public event EventHandler? DataChanged;
}

// Use it
var dataSource = new ProductDataSource(products);

var grid = Controls.Table()
    .WithTitle("Product Inventory (10,000 rows)")
    .WithDataSource(dataSource)
    .Interactive()
    .WithCellNavigation()
    .WithSorting()
    .WithColumnResize()
    .WithInlineEditing()
    .WithHeaderColors(Color.White, Color.DarkBlue)
    .Rounded()
    .WithVerticalAlignment(VerticalAlignment.Fill)
    .WithHorizontalAlignment(HorizontalAlignment.Stretch)
    .OnCellEditCompleted((sender, e) =>
    {
        dataSource.UpdateRecord(e.Row, e.Column, e.NewValue);
    })
    .Build();
```

## Keyboard Support

### Row Navigation

| Key | Action |
|-----|--------|
| **Up/Down Arrow** | Move selection up/down |
| **Page Up/Down** | Jump by visible row count |
| **Home** | Select first row |
| **End** | Select last row |
| **Enter** | Activate row (or edit cell if cell nav enabled) |
| **Escape** | Deselect cell (back to row mode) |

### Cell Navigation (when enabled)

| Key | Action |
|-----|--------|
| **Tab** | Move to next cell (wraps to next row) |
| **Shift+Tab** | Move to previous cell (wraps to previous row) |
| **Left/Right Arrow** | Move between cells in current row |
| **Enter** | Activate cell / begin edit |

### Inline Editing (when enabled)

| Key | Action |
|-----|--------|
| **F2** | Begin editing selected cell |
| **Enter** | Commit edit |
| **Escape** | Cancel edit |
| **Left/Right** | Move cursor within edit buffer |
| **Home/End** | Move cursor to start/end |
| **Backspace/Delete** | Delete character |

### Inline Filtering (when enabled)

| Key | Action |
|-----|--------|
| **/** | Enter filter mode |
| **Enter** | Confirm filter |
| **Escape** | Cancel/clear filter |
| **Left/Right** | Move cursor within filter |
| **Home/End** | Move cursor to start/end |
| **Backspace/Delete** | Delete character |

### Multi-Select

| Key | Action |
|-----|--------|
| **Ctrl+A** | Select all rows |
| **Space** | Toggle checkbox (checkbox mode) |

## Mouse Support

| Action | Result |
|--------|--------|
| **Left Click** | Select row (and cell if cell nav enabled) |
| **Double Click** | Activate row / begin cell edit |
| **Right Click** | Select row/cell, then fire MouseRightClick (extends the selection when `RightClickExtendsSelection`) |
| **Ctrl+Click** | Toggle row selection (multi-select) |
| **Shift+Click** | Select range (multi-select) |
| **Click Header** | Sort by column (toggles Asc/Desc/None) |
| **Click Header Checkbox** | Check every row shown, or uncheck them when all are checked (when `ShowHeaderCheckbox`) |
| **Mouse Wheel** | Vertical scroll |
| **Shift+Wheel** | Horizontal scroll |
| **Drag Column Border** | Resize column |
| **Click Scrollbar Track** | Page up/down or left/right |
| **Drag Scrollbar Thumb** | Smooth scroll |
| **Click Scrollbar Arrow** | Scroll by one row/column |

## Column Widths

A column is either **fixed** (an explicit `Width`) or **auto** (sized from its content). When the
auto columns do not fit, they are shrunk proportionally — which means one column holding a very
long value can squeeze its neighbors down to a couple of characters:

```
│St│Ti│Message
│RU│16│XXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX...
```

`MinWidth` sets a floor for an auto column so that cannot happen:

```csharp
var table = new TableControlBuilder()
    .AddColumn("Status",  TextJustification.Left, width: null, minWidth: 8)
    .AddColumn("Time",    TextJustification.Left, width: null, minWidth: 8)
    .AddColumn("Message", TextJustification.Left, width: null, minWidth: null)
    .WithHorizontalScrollbar(ScrollbarVisibility.Auto)
    .Build();
```

```
│Status  │Time    │Message
│RUNNING │16:29:00│XXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX...
```

Or on an existing column:

```csharp
table.Columns[0].MinWidth = 8;
```

Behavior worth knowing:

- **Fixed columns ignore `MinWidth`.** An explicit `Width` is already a decision; its floor stays 1.
- **`null`, `0` or a negative value all mean no floor** — the column can shrink to 1 character, which
  is how the table behaved before floors existed.
- **Floors can overflow the viewport.** When honoring every floor needs more room than there is, the
  table lets its total content width exceed the viewport and relies on the horizontal scrollbar to
  pan, rather than crushing a column below a usable width. Pair `MinWidth` with
  `WithHorizontalScrollbar(ScrollbarVisibility.Auto)` so the overflow is reachable.

For a virtual data source, return the floor from `GetColumnMinWidth` instead:

```csharp
public int? GetColumnMinWidth(int columnIndex) => columnIndex switch
{
    0 => 8,     // Status
    1 => 8,     // Time
    _ => null,  // no floor
};
```

## Wrapping Cells

A column can wrap its text onto further lines instead of clipping it at the column's edge. The
row then grows to its tallest wrapped cell. This is off by default: a table with no wrapping
column behaves and renders exactly as it always has.

```csharp
.AddColumn("ID", TextJustification.Right, 5)
.AddColumn("Summary", TextJustification.Left, 34, null, wrap: true)
```

Or on the column itself:

```csharp
var summary = new TableColumn("Summary", TextJustification.Left, 34)
{
    Wrap = true,
    MaxLines = 2,       // 0, the default, means no limit
};
```

The case this exists for is a narrow identifier beside a long description in a space too narrow
for both:

```
│   ID│Severity  │Summary                           │
│  411│high      │Hidden panels kept the status bar  │
│     │          │dirty forever, so an idle          │
│     │          │application rendered at the frame  │
│     │          │cap and burned a core.             │
│  413│low       │Short summary.                     │
```

**Give a wrapping column a width.** An auto-width column is sized from its content, so it has
nothing to wrap at until the columns no longer fit. Then the wrapping columns give up width first, down to
an equal share, so a short column beside them keeps its text.

### How it wraps

Wrapping follows the same rules as the rest of the library: it breaks on spaces, breaks inside a
word only when that word alone is wider than the column, measures in display columns rather than
characters (so wide and combining characters are counted correctly), and carries markup across
the break, so a colour opened on one line is still open on the next. Escaped brackets stay
escaped.

Text re-wraps when the column is resized, including by a `WithColumnResize()` drag, and when the
control's width changes.

### MaxLines and the ellipsis

`MaxLines` caps how many lines one cell may take. When a value needs more, the last line kept
ends with `…` so a truncated cell reads as truncated. A value that fits inside the limit gets no
ellipsis. `MaxLines = 1` behaves like no wrapping, plus the ellipsis.

### Other cells in a tall row

A cell that is not wrapping sits on the row's **first** line by default. `VerticalAlignment` moves
it, using the same `Top` / `Center` / `Bottom` enum every other control uses:

```csharp
table.CellVerticalAlignment = VerticalAlignment.Center;   // every column
table.Columns[3].VerticalAlignment = VerticalAlignment.Top;   // except this one
```

A column's own setting wins over the table's. `Fill` reads as `Top`, since a cell's text cannot
stretch to fill a height. A cell as tall as its row is unaffected, there being nowhere to move it
to, so the wrapping column itself always starts on the row's first line.

Via the builder:

```csharp
.AddColumn("ID", TextJustification.Right, 5, null, wrap: false,
           valign: VerticalAlignment.Center)
```

The selection highlight and the row background fill the whole height of the row, and an editing
cell stays on one line.

### What stays the same

- `SelectedRowIndex`, `SelectedDataIndex` and `ScrollOffset` are **row** indices, not line counts.
- Up and Down move one row, whatever its height; PageUp, PageDown and the scrollbar account for
  the varying heights.
- A click on any line of a tall row selects that row.
- `GetRowTagAt`, `RowActivated` and `SelectedRowChanged` keep their meanings.

### Cost

Each **visible** row of a wrapping column is measured on render, and the heights are cached by row
and column width. Only painted rows are ever measured, so a table of thousands of rows measures a
screenful per frame rather than all of them. A table with no wrapping column measures nothing and
runs the code it always did, which is why the default is off.

A wrapping table also reports its real height when measured, so it can be hosted in a
`ScrollablePanelControl` and the panel will scroll to the end of it. That height needs every row
wrapped once, and once more when the column widths or the cells change.

> `TableColumn.NoWrap` is the inverse of `Wrap` and shares one backing field with it. Before the
> release that added `Wrap`, `NoWrap` was read by nothing: it reported `false` while no column
> ever wrapped. It now defaults to `true`, which is what it always meant. No table renders
> differently; only the value the property reports changed.

See also: [TreeTableControl](TreeTableControl.md#wrapping-cells).

## ITableDataSource

The `ITableDataSource` interface enables virtual data binding for large datasets. Only visible rows are queried — the control never loads all data into memory.

> A `DataSource` table cannot wrap: wrapping is configured on `TableColumn`, and a data source
> supplies its columns through `ITableDataSource` rather than as `TableColumn` objects.

```csharp
public interface ITableDataSource : INotifyCollectionChanged
{
    int RowCount { get; }
    int ColumnCount { get; }
    string GetColumnHeader(int columnIndex);
    string GetCellValue(int rowIndex, int columnIndex);

    // Optional (default interface methods):
    TextJustification GetColumnAlignment(int columnIndex) => TextJustification.Left;
    int? GetColumnWidth(int columnIndex) => null;
    int? GetColumnMinWidth(int columnIndex) => null;
    Color? GetRowBackgroundColor(int rowIndex) => null;
    Color? GetRowForegroundColor(int rowIndex) => null;
    bool IsRowEnabled(int rowIndex) => true;
    object? GetRowTag(int rowIndex) => null;
    bool CanSort(int columnIndex) => false;
    void Sort(int columnIndex, SortDirection direction) { }
    void ClearSort() { }
    bool CanFilter => false;
    void ApplyFilter(string filterText, string? columnName, FilterOperator op) { }
    void ClearFilter() { }
}
```

When `DataSource` is set:
- Internal `_rows`/`_columns` lists are ignored
- Only visible rows are queried via `GetCellValue()`
- Column widths auto-measure from visible rows (see [Virtual Rendering](#virtual-rendering) for a table drawn at its full height)
- Sorting delegates to `DataSource.Sort()` if `CanSort()` returns true; clearing the sort calls `DataSource.ClearSort()` so the source can restore its own order
- Filtering is handed to the source when `CanFilter` is true — see [Letting the data source filter](#letting-the-data-source-filter)
- Raising `CollectionChanged` triggers re-measure and re-render; `Reset` also returns the selection to the first row
- When the number of rows isn't known up front, report the ones there are and raise `CollectionChanged` with `Add` as more arrive, on the UI thread
- A filter over the source follows its changes: a client-side filter reads only the rows that were added or removed when the event says which, and everything again otherwise; display rows supplied through `TryApplyFilterToDataSource` are asked for again, also after the source sorts itself
- `AddRow()`/`ClearRows()` throw if DataSource is set

## Builder Methods

### Data

| Method | Description |
|--------|-------------|
| `.AddColumn(header, alignment?, width?)` | Add a column |
| `.AddColumn(header, alignment, width, minWidth)` | Add a column with an auto-width floor ([Column Widths](#column-widths)) |
| `.WithColumns(headers...)` | Add multiple columns by name |
| `.AddRow(cells...)` | Add a data row |
| `.WithDataSource(source)` | Set virtual data source |

### Interactive Features

| Method | Description |
|--------|-------------|
| `.Interactive()` | Enable interactive mode (ReadOnly = false) |
| `.WithCellNavigation()` | Enable cell-level Tab/Arrow navigation |
| `.WithMultiSelect()` | Enable Ctrl+Click/Shift+Click multi-select |
| `.WithCheckboxMode()` | Enable checkbox multi-select |
| `.WithHeaderCheckbox()` | Add a "select all" checkbox to the header (implies checkbox mode) |
| `.WithRightClickExtendsSelection()` | Right-click extends the range (implies multi-select) |
| `.WithSorting()` | Enable click-header sorting |
| `.WithColumnResize()` | Enable drag-to-resize columns |
| `.WithInlineEditing()` | Enable F2/Enter cell editing |

### Appearance

| Method | Description |
|--------|-------------|
| `.WithTitle(text, alignment?)` | Set title above table |
| `.WithHeaderColors(fg, bg)` | Set header row colors |
| `.Rounded()` / `.DoubleLine()` / `.SingleLine()` / `.NoBorder()` | Border style |
| `.WithBorderColor(color)` | Set border color |
| `.ShowRowSeparators()` | Show lines between rows |
| `.WithVerticalScrollbar(visibility)` | Scrollbar visibility (Auto/Always/Never) |
| `.WithHorizontalScrollbar(visibility)` | Scrollbar visibility (Auto/Always/Never) |
| `.WithMinScrollbarThumbSize(size)` | Minimum vertical thumb height in rows (default 1) |
| `.WithMouseWheelScrollSpeed(speed)` | Rows/columns scrolled per wheel notch, min 1 (default: `ControlDefaults.DefaultScrollWheelLines`) |

### Events

| Method | Description |
|--------|-------------|
| `.OnSelectedRowChanged(handler)` | Wire selection event |
| `.OnRowActivated(handler)` | Wire row activation event |
| `.OnCellActivated(handler)` | Wire cell activation event |
| `.OnCellEditCompleted(handler)` | Wire cell edit commit event |
| `.OnRightClick(handler)` | Wire right-click event |

## Examples

### File Explorer Table

```csharp
var table = Controls.Table()
    .AddColumn("Name")
    .AddColumn("Size", TextJustification.Right, 10)
    .AddColumn("Modified", TextJustification.Right, 20)
    .Interactive()
    .WithSorting()
    .Rounded()
    .WithHeaderColors(Color.White, Color.DarkBlue)
    .WithVerticalAlignment(VerticalAlignment.Fill)
    .WithHorizontalAlignment(HorizontalAlignment.Stretch)
    .OnRowActivated((sender, rowIdx) =>
    {
        var row = ((TableControl)sender!).GetRow(rowIdx);
        var path = row?.Tag as string;
        if (path != null && Directory.Exists(path))
            NavigateTo(path);
    })
    .OnRightClick((sender, args) =>
    {
        ShowContextMenu(sender, args);
    })
    .Build();
```

### Editable Spreadsheet

```csharp
var table = Controls.Table()
    .AddColumn("A")
    .AddColumn("B")
    .AddColumn("C")
    .AddRow("1", "2", "3")
    .AddRow("4", "5", "6")
    .Interactive()
    .WithCellNavigation()
    .WithInlineEditing()
    .WithColumnResize()
    .OnCellEditCompleted((sender, e) =>
    {
        // e.Row, e.Column, e.OldValue, e.NewValue
        RecalculateFormulas();
    })
    .Build();
```

### Multi-Select with Checkboxes

```csharp
var table = Controls.Table()
    .AddColumn("Task")
    .AddColumn("Status")
    .AddRow("Write tests", "[yellow]Pending[/]")
    .AddRow("Code review", "[green]Done[/]")
    .AddRow("Deploy", "[red]Blocked[/]")
    .Interactive()
    .WithCheckboxMode()
    .Build();

// Later: get checked rows
var checkedRows = table.GetCheckedRows();
```

A row's checkbox is its selection, so `GetSelectedRows()` and `GetCheckedRows()` agree while every
row is shown. A filter leaves the checks alone: `GetSelectedRows()` then answers with the checked rows
it shows, `GetCheckedRows()` with all of them, and clearing the filter selects the others again.

### Select All in the Header

`.WithHeaderCheckbox()` turns checkbox mode on and adds a checkbox to the header:

```csharp
var table = Controls.Table()
    .AddColumn("Package")
    .AddColumn("Version")
    .AddRow("Serilog", "4.1.0")
    .AddRow("Dapper", "2.1.5")
    .Interactive()
    .WithHeaderCheckbox()
    .Build();
```

| Header | Means | A click |
|--------|-------|---------|
| `[ ]` | No row is checked | Checks them all |
| `[-]` | Some are | Checks them all |
| `[x]` | All are | Unchecks them all |

`[-]` is only ever computed, so the user cannot choose it. `HeaderCheckState` reads the same answer
from code, and `ToggleAllChecks()` does what the click does. Both work without the header checkbox,
in checkbox mode.

**With a filter on, it speaks for the rows shown.** Checking or unchecking all of them leaves the
hidden rows as they were, so a user cannot change a row they do not see. `GetCheckedRows()` still
reports a hidden row that was checked before.

A click on it does not sort and does not raise `HeaderClicked`; `MultiSelectionChanged` is raised
once for the whole change. From the keyboard, **Ctrl+A** checks every row. It works over a
`DataSource` too, where `GetSelectedIndices()` says which rows are checked.

### Gradient Background

TableControl preserves gradient backgrounds from parent windows when no explicit background color is set:

```csharp
var gradient = ColorGradient.FromColors(
    new Color(10, 10, 50),
    new Color(0, 50, 80),
    new Color(40, 10, 60));

var window = new WindowBuilder(ws)
    .WithBackgroundGradient(gradient, GradientDirection.Vertical)
    .AddControls(table)
    .BuildAndShow();
```

## Filtering

When `FilteringEnabled = true`, press `/` to enter filter mode. Type a filter expression and press Enter to confirm, or Escape to cancel.

### Filter Syntax

| Syntax | Meaning | Example |
|--------|---------|---------|
| `text` | Match any column containing text | `apple` |
| `col:value` | Match specific column | `category:fruit` |
| `col>value` | Numeric greater than | `price>500` |
| `col<value` | Numeric less than | `qty<10` |
| `term1 term2` | AND — all terms must match | `fruit NYC` |
| `a\|b` | OR — any alternative matches | `apple\|banana` |
| `col:a\|b` | OR within a column | `category:fruit\|vegetable` |

### Compound Expressions

Space-separated terms are combined with AND (all must match). Pipe-separated alternatives within a term are combined with OR (any must match).

```
category:electronics price>500          → category contains "electronics" AND price > 500
category:electronics|clothing           → category contains "electronics" OR "clothing"
category:electronics|clothing price>500 → (electronics OR clothing) AND price > 500
```

When using `|` with a column prefix, subsequent alternatives without their own prefix inherit the column and operator from the first:
- `category:fruit|vegetable` → both target "category" column
- `category:fruit|warehouse:NYC` → first targets "category", second targets "warehouse"

### Programmatic API

```csharp
// Simple text filter
table.ApplyFilter("fruit");

// Column-specific filter
table.FilterByColumn(1, "fruit");

// Compound expression
table.ApplyFilter("category:fruit|vegetable price>1.00");

// Clear filter
table.ClearFilter();

// Check filter state
bool isFiltering = table.IsFiltering;
string? filterText = table.ActiveFilterText;
```

### Letting the data source filter

An `ITableDataSource` that sets `CanFilter` is handed single-expression filters through
`ApplyFilter(text, column, op)`, and narrows itself rather than being scanned row by row. That hook
takes one condition, so compound `AND`/`OR` filters are applied by the table instead — correct, but
it means a source that could evaluate the whole expression never sees it.

Override `TryApplyFilterToDataSource` to receive the parsed filter whole:

```csharp
protected override TableFilterResult TryApplyFilterToDataSource(
    ITableDataSource dataSource, CompoundFilterExpression compound)
```

Return one of three answers:

| Result | Meaning |
|--------|---------|
| `TableFilterResult.NotHandled` | The table filters client-side, as it would by default |
| `TableFilterResult.SourceNarrowed` | The source narrowed its own `RowCount`; rows are read by identity |
| `TableFilterResult.WithDisplayRows(indices)` | The source names which rows to show, and keeps reporting all of them |

`SourceNarrowed` is what to use for large, remote or virtualized sources: nothing is materialized,
the table holds no map, and cells are read only for rows about to be painted.

`WithDisplayRows` is for a source whose visible set its own `RowCount` cannot express — a hierarchy
keeping a non-matching parent visible because a child matched, or any source wanting a display order
of its own. It costs one `int` per matching row, and the source must enumerate its complete match
set before the table paints, since the row count comes from the list length. Cell reads stay lazy
either way.

Everything after the hand-off — display map, selection, scroll position, the `FilterApplied` event —
stays with the control, so an override cannot skip it. Sorting a table whose source supplied display
rows asks the source to sort, rather than rebuilding the map and discarding its choice.

```csharp nocheck
protected override TableFilterResult TryApplyFilterToDataSource(
    ITableDataSource dataSource, CompoundFilterExpression compound)
{
    if (dataSource is not TreeSource tree)
        return base.TryApplyFilterToDataSource(dataSource, compound);

    // One value per term; each FilterExpression also carries ColumnName and Operator
    // when the user typed a "col:value" prefix.
    var needles = compound.Terms.Select(t => t.Alternatives[0].Value);
    return TableFilterResult.WithDisplayRows(tree.MatchesKeepingParents(needles));
}
```

### Builder Methods

| Method | Description |
|--------|-------------|
| `.WithFiltering()` | Enable inline filtering (also sets Interactive) |
| `.WithFuzzyFilter()` | Enable filtering with fuzzy fallback |

### Events

| Event | Description |
|-------|-------------|
| `FilterApplied` | Fired when filter is confirmed |
| `FilterCleared` | Fired when filter is cleared |
| `FilterTextChanged` | Fired during live typing |

## Sorting

When `SortingEnabled = true`, clicking a column header cycles through: Ascending -> Descending -> None. A sort indicator (up/down triangle) appears in the header.

For in-memory rows, sorting creates an internal index map. For `ITableDataSource`, sorting delegates to `DataSource.Sort()` if `CanSort()` returns true, and
clearing the sort, by a header click, `ClearSort()` or `SortingEnabled = false`, calls
`DataSource.ClearSort()` on a source that sorted itself.

How in-memory rows are ordered:

- A column's `CustomRowComparer` wins, then its `CustomComparer` (given the raw cell text), then an
  ordinal, case-insensitive comparison of the text the cell displays — markup is ignored, so
  `[red]Apple[/]` sorts under A.
- The sort is stable: rows that compare equal keep the order they were added in, ascending and
  descending alike.
- The same rules apply whether or not a filter is active.
- Rows added, inserted, removed or replaced while sorted take their sorted place; the sort stays on.
  Editing a cell does not re-sort, so an edited row does not jump away under the cursor.
- The selection stays on its rows when the order changes, and when the sort or a filter is cleared.

## Hit Testing

`HitTest(x, y)` says what part of the table a position falls on, in the same control-relative
coordinates `MouseEventArgs.Position` reports:

```csharp
table.MouseRightClick += (_, e) =>
{
    var hit = table.HitTest(e.Position.X, e.Position.Y);
    if (hit.Zone == TableHitZone.Cell)
        ShowCellMenu(table.GetRow(hit.DataRowIndex), hit.ColumnIndex);
};
```

`Zone` is one of `None`, `Title`, `Header`, `Cell`, `Row` (a data row's borders or gutter),
`Checkbox`, `EmptyDataArea`, `FilterBar`, `VerticalScrollbar` and `HorizontalScrollbar`. A hit on a
row reports it twice: `DisplayRowIndex`, as the selection counts rows, and `DataRowIndex`, as
`GetRow` counts them — they differ under a sort or a filter. `CellOffset` counts cells from the
column's left edge as laid out, so horizontal scrolling does not change it. Before the first paint
every position is `None`.

## Extending TableControl

`TableControl` can be subclassed. A derived table — one that nests rows, say — reuses the table's
painting, scrolling, selection, sorting and filtering, and supplies only what it knows that the table
cannot. Every member below is protected, and runs on the UI thread.
[TreeTableControl](TreeTableControl.md) is built on these members alone.

### Deciding which rows are displayed

| Member | What it is for |
|--------|----------------|
| `ComputeDisplayRows(TableDisplayQuery)` | Return the data rows to display, in order, or `null` for all rows in data order. Called after every change that can alter what is shown. The default applies the filter and a stable sort, kept up to date incrementally. |
| `RefreshDisplayRows()` | Ask again after state only the derived table knows about changed, such as a parent being expanded. The selection follows its rows. |
| `ResolveHiddenSelectedRow(int)` | Name the row the cursor moves to when its own row is still there but hidden. Default `-1`: the row now at its old position. |
| `ResolveRemovedSelectedRow(TableRow)` | Name the row the cursor moves to when its own row was removed. Default `-1`: the row now at its old position. |
| `RowMatchesFilter(int, CompoundFilterExpression)` | The table's own matching rules, fuzzy fallback included. |
| `CompareRows(...)`, `SortRowIndices(...)` | The table's own comparison, and the stable sort built on it, over a span. |
| `DataRowCount`, `GetDataRowIndex(int)`, `GetDisplayRowIndex(int)` | Map between data rows and display positions; `-1` for none. |
| `SyncRoot` | The lock that guards the rows. Guard any structure kept beside them with it. |

`RowCount` counts displayed rows; `DataRowCount` counts every row, and data indices — `GetRow`, the
cell accessors — run up to it.

### Changing rows

| Member | What it is for |
|--------|----------------|
| `InsertRowsCore`, `RemoveRowsCore`, `SetDataCore` | Every public row mutator funnels into one of these. Override to keep a structure of your own in step, and call the base to make the change. |
| `CreateRow(string[])` | The row the text overloads of `AddRow` and `InsertRow` create — return your own row type here. |
| `OnRowContentChanged(TableRow)` | Called after a row's cells change. The table does not re-sort on its own; call `RefreshDisplayRows` here if your order depends on content. |
| `ThrowIfComputingDisplayRows()` | Call before changing a structure kept beside the rows, so a display hook trying to change it is refused before anything has changed. |

Changing the rows, or calling `RefreshDisplayRows`, from inside `ComputeDisplayRows`,
`ResolveHiddenSelectedRow` or `ResolveRemovedSelectedRow` throws `InvalidOperationException` rather
than recursing.

### Drawing and input

| Member | What it is for |
|--------|----------------|
| `GetCellPrefixMarkup(int dataRow, int column)` | Markup drawn in front of a cell's value: guide lines, an expander, a glyph. Alignment, truncation, filter highlighting and editing apply to the value alone; auto width counts the prefix. |
| `InvalidateColumnWidths()` | Re-measure after a prefix changed width without the rows changing. |
| `TryHandleKey(ConsoleKeyInfo)` | Offered every key before navigation, after filter typing and editing. Return `true` to take it. |
| `TryHandleClick(TableHitTestResult, int clickCount, MouseEventArgs)` | Offered every completed left click before sorting, selection and double-click pairing. Return `true` to take it. |

The hooks are never called while `SyncRoot` is held, and none of them should block.

```csharp
// A table that hides rows tagged "draft" unless asked to show them, marks them with a
// glyph, and toggles them with D.
public sealed class DraftAwareTable : TableControl
{
    private bool _showDrafts;

    protected override int[]? ComputeDisplayRows(TableDisplayQuery query)
    {
        int[] rows = base.ComputeDisplayRows(query) ?? Enumerable.Range(0, DataRowCount).ToArray();
        return _showDrafts ? rows : rows.Where(r => GetRow(r).Tag is not "draft").ToArray();
    }

    protected override string? GetCellPrefixMarkup(int dataRowIndex, int columnIndex)
        => columnIndex == 0 && GetRow(dataRowIndex).Tag is "draft" ? "[dim]~ [/]" : null;

    protected override bool TryHandleKey(ConsoleKeyInfo key)
    {
        if (key.Key != ConsoleKey.D) return false;

        _showDrafts = !_showDrafts;
        RefreshDisplayRows();
        return true;
    }
}
```

## Virtual Rendering

Regardless of data mode or ReadOnly state, TableControl always uses virtual rendering: only visible rows are measured and painted. This means 10,000+ row tables render instantly with no performance penalty.

Column widths are computed using sample-based measurement (header + visible rows + a small buffer), cached and invalidated on significant scroll or data changes. Auto columns are shrunk proportionally to fit, subject to any `MinWidth` floor — see [Column Widths](#column-widths).

A table without `VerticalAlignment.Fill` or a `Height` can be drawn at its full height, and the window or panel around it scrolls. It still paints only the rows on screen. Its column widths come from all its rows up to 1,000 of them, and past that from the first rows, the last rows and the ones on screen. For large data, `VerticalAlignment.Fill` is the better choice: the table scrolls itself and its header stays in view.

## Scrollbars

- **Vertical scrollbar**: Appears when rows exceed viewport. Shows up/down arrows, draggable thumb, and clickable track for page scrolling.
- **Horizontal scrollbar**: Appears when total column width exceeds viewport. Same interaction model.
- Both support `ScrollbarVisibility.Auto` (default), `Always`, or `Never`.
- On a table with very many rows the proportional vertical thumb shrinks to a single row and becomes
  hard to grab. `MinScrollbarThumbSize` sets a floor for it.
- `MouseWheelScrollSpeed` sets how many rows (or columns, with Shift+wheel) move per wheel notch —
  it drives both scroll axes. It defaults to `ControlDefaults.DefaultScrollWheelLines`, so setting
  that once at startup changes the wheel step for every table that hasn't overridden it:

```csharp
// Change the wheel step everywhere, once at startup:
ControlDefaults.DefaultScrollWheelLines = 3;

// Or override it for just this table:
var table = Controls.Table()
    .WithMouseWheelScrollSpeed(5)
    .Build();
```
- A table whose columns carry `MinWidth` floors may deliberately overflow its viewport rather than
  crush a column — see [Column Widths](#column-widths). The horizontal scrollbar is how that
  overflow is reached, so leave it on `Auto`.

## See Also

- [ListControl](ListControl.md) - For simple item lists
- [TreeTableControl](TreeTableControl.md) - A table whose rows nest
- [Controls Reference](../CONTROLS.md) - All controls overview

---

[Back to Controls](../CONTROLS.md) | [Back to Main Documentation](https://nickprotop.github.io/ConsoleEx/)
