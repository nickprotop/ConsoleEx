// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls;

public partial class TableControl
{
	#region Selection Events

	/// <summary>
	/// Occurs when the selected row index changes.
	/// </summary>
	public event EventHandler<int>? SelectedRowChanged;

	/// <summary>Async counterpart of <see cref="SelectedRowChanged"/>.</summary>
	public event Core.AsyncEventHandler<int>? SelectedRowChangedAsync;

	/// <summary>
	/// Fired when multi-selection changes (checkbox toggled, selection cleared, select all).
	/// Argument is the current count of selected rows.
	/// </summary>
	public event EventHandler<int>? MultiSelectionChanged;

	/// <summary>Async counterpart of <see cref="MultiSelectionChanged"/>.</summary>
	public event Core.AsyncEventHandler<int>? MultiSelectionChangedAsync;

	/// <summary>
	/// Occurs when the selected row item changes.
	/// </summary>
	public event EventHandler<TableRow?>? SelectedRowItemChanged;

	/// <summary>Async counterpart of <see cref="SelectedRowItemChanged"/>.</summary>
	public event Core.AsyncEventHandler<TableRow?>? SelectedRowItemChangedAsync;

	/// <summary>
	/// Occurs when a row is activated (Enter key or double-click).
	/// </summary>
	public event EventHandler<int>? RowActivated;

	/// <summary>Async counterpart of <see cref="RowActivated"/>.</summary>
	public event Core.AsyncEventHandler<int>? RowActivatedAsync;

	/// <summary>
	/// Occurs when a cell is activated (Enter key in cell navigation mode).
	/// </summary>
	public event EventHandler<(int Row, int Column)>? CellActivated;

	/// <summary>Async counterpart of <see cref="CellActivated"/>.</summary>
	public event Core.AsyncEventHandler<(int Row, int Column)>? CellActivatedAsync;

	/// <summary>Occurs when a column header is LEFT-clicked; the payload is the column index. Fires after
	/// the built-in sort (when sorting is enabled) and also when sorting is disabled.</summary>
	public event EventHandler<int>? HeaderClicked;

	/// <summary>Async counterpart of <see cref="HeaderClicked"/>.</summary>
	public event Core.AsyncEventHandler<int>? HeaderClickedAsync;

	/// <summary>Occurs when a column header is RIGHT-clicked; the payload is the column index. Intended for a
	/// header context menu. The generic <see cref="MouseRightClick"/> still fires as well.</summary>
	public event EventHandler<int>? HeaderRightClicked;

	/// <summary>Async counterpart of <see cref="HeaderRightClicked"/>.</summary>
	public event Core.AsyncEventHandler<int>? HeaderRightClickedAsync;

	#endregion

	#region Selection Properties

	/// <summary>
	/// Gets or sets the selected row index. -1 means no selection.
	/// </summary>
	public int SelectedRowIndex
	{
		get => _selectedRowIndex;
		set => SetSelectedRow(value);
	}

	/// <summary>
	/// Gets the currently selected row, or null if no selection.
	/// </summary>
	public TableRow? SelectedRow
	{
		get
		{
			if (_dataSource != null || _selectedRowIndex < 0) return null;
			int dataIndex = MapDisplayToData(_selectedRowIndex);
			lock (_tableLock)
			{
				return dataIndex >= 0 && dataIndex < _rows.Count ? _rows[dataIndex] : null;
			}
		}
	}

	/// <summary>
	/// Gets the data row index of the selected row, or -1 if there is no selection.
	/// </summary>
	/// <remarks>
	/// <para>
	/// USE THIS, NOT <see cref="SelectedRowIndex"/>, TO IDENTIFY THE SELECTED ROW. The two differ
	/// whenever rows are filtered or hidden: <see cref="SelectedRowIndex"/> counts displayed rows,
	/// so under a filter showing three of forty rows it is 0, 1 or 2, while this property is the
	/// index of that row among all the rows there are. Only this one indexes
	/// <see cref="GetRowTagAt"/>, <see cref="ITableDataSource.GetRowTag"/> and the other data-index
	/// members.
	/// </para>
	/// <para>
	/// The two agree when nothing is filtered, and when a data source applied the filter itself
	/// (<see cref="ITableDataSource.CanFilter"/>) — such a source reports only the matching rows, so
	/// its own indices already are the displayed ones. They diverge when the table does the
	/// filtering: a compound AND/OR expression, or any filter over a source that cannot take one.
	/// </para>
	/// </remarks>
	public int SelectedDataIndex
	{
		get
		{
			int display = _selectedRowIndex;
			if (display < 0) return -1;
			return display < RowCount ? MapDisplayToData(display) : -1;
		}
	}

	/// <summary>
	/// Gets the <see cref="TableRow.Tag"/> of the selected row — or, in data-source mode, the tag
	/// <see cref="ITableDataSource.GetRowTag"/> returns for it — and null if there is no selection.
	/// </summary>
	/// <remarks>
	/// This works in both modes, unlike <see cref="SelectedRow"/>, which is null for a data source
	/// because a data source has no <see cref="TableRow"/> to hand back. It resolves the display
	/// index through <see cref="SelectedDataIndex"/>, so it names the highlighted row under a filter
	/// as well.
	/// </remarks>
	public object? SelectedRowTag
	{
		get
		{
			int dataIndex = SelectedDataIndex;
			return dataIndex >= 0 ? GetRowTagAt(dataIndex) : null;
		}
	}

	/// <summary>
	/// Gets or sets the selected column index for cell navigation. -1 means no column selected.
	/// </summary>
	public int SelectedColumnIndex
	{
		get => _cellNavigationEnabled ? _selectedColumnIndex : -1;
		set
		{
			if (!_cellNavigationEnabled) return;
			int colCount = ColumnCount;
			_selectedColumnIndex = Math.Clamp(value, -1, colCount - 1);
			OnPropertyChanged();
			Invalidate(Invalidation.Repaint);
		}
	}

	/// <summary>
	/// Gets or sets whether cell-level navigation is enabled (Tab/Left/Right to move between cells).
	/// </summary>
	public bool CellNavigationEnabled
	{
		get => _cellNavigationEnabled;
		set
		{
			if (!SetProperty(ref _cellNavigationEnabled, value) || value) return;
			CancelEdit();
			_selectedColumnIndex = -1;
		}
	}

	private Color? _hoverBackgroundColor;
	private Color? _hoverForegroundColor;

	/// <summary>
	/// Gets or sets the background of the row under the mouse. Null, the default, takes the color role, else the
	/// theme, else a tint that is just strong enough to be seen.
	/// </summary>
	public Color? HoverBackgroundColor
	{
		get => _hoverBackgroundColor;
		set => SetAppearance(ref _hoverBackgroundColor, value);
	}

	/// <summary>
	/// Gets or sets the text color of the row under the mouse. Null, the default, keeps its text readable on
	/// <see cref="HoverBackgroundColor"/>.
	/// </summary>
	public Color? HoverForegroundColor
	{
		get => _hoverForegroundColor;
		set => SetAppearance(ref _hoverForegroundColor, value);
	}

	/// <summary>
	/// Gets or sets whether mouse hover highlighting is enabled. Default: true.
	/// </summary>
	public bool HoverEnabled
	{
		get => _hoverEnabled;
		set => SetAppearance(ref _hoverEnabled, value);
	}

	/// <summary>
	/// Gets or sets whether multi-selection is enabled.
	/// </summary>
	public bool MultiSelectEnabled
	{
		get => _multiSelectEnabled;
		set
		{
			if (!SetProperty(ref _multiSelectEnabled, value) || value) return;
			_selectedRowIndices.Clear();
			CheckboxMode = false;
		}
	}

	/// <summary>
	/// Gets or sets whether right-click extends the multi-selection from the anchor to the clicked
	/// row. Requires <see cref="MultiSelectEnabled"/>.
	/// </summary>
	/// <remarks>
	/// Off by default: right-click otherwise selects the clicked row and fires
	/// <see cref="MouseRightClick"/>, which is what a context menu acting on the current selection
	/// expects — extending the range would replace that selection underneath it.
	///
	/// <para>Intended for terminals that never deliver Shift+Click. Windows Terminal and VS Code
	/// bind it to their own text selection and do not forward the modifier, which leaves the mouse
	/// with no native range gesture; turning this on restores one.</para>
	/// </remarks>
	public bool RightClickExtendsSelection
	{
		get => _rightClickExtendsSelection;
		set { if (_rightClickExtendsSelection == value) return; _rightClickExtendsSelection = value; OnPropertyChanged(); }
	}

	/// <summary>
	/// Gets or sets whether checkbox mode is enabled (shows [x]/[ ] before each row).
	/// Requires MultiSelectEnabled = true.
	/// </summary>
	public bool CheckboxMode
	{
		get => _checkboxMode;
		set { if (SetProperty(ref _checkboxMode, value) && value) MultiSelectEnabled = true; }
	}

	/// <summary>
	/// Gets or sets whether to auto-highlight the first row when the control gains focus.
	/// Default: true.
	/// </summary>
	public bool AutoHighlightOnFocus
	{
		get => _autoHighlightOnFocus;
		set => SetOption(ref _autoHighlightOnFocus, value);
	}

	#endregion

	#region Selection Methods

	/// <summary>
	/// Sets the selected row, clamping to valid range and firing events.
	/// </summary>
	internal void SetSelectedRow(int index)
	{
		int rowCount = RowCount;
		int newIndex = rowCount == 0 ? -1 : Math.Clamp(index, -1, rowCount - 1);

		// Skip disabled rows (search forward)
		if (newIndex >= 0)
		{
			int dataIndex = MapDisplayToData(newIndex);
			if (_dataSource != null)
			{
				if (!_dataSource.IsRowEnabled(dataIndex))
				{
					// Try to find next enabled row
					int direction = newIndex > _selectedRowIndex ? 1 : -1;
					int original = newIndex;
					while (newIndex >= 0 && newIndex < rowCount && !_dataSource.IsRowEnabled(MapDisplayToData(newIndex)))
						newIndex += direction;
					if (newIndex < 0 || newIndex >= rowCount)
						newIndex = _selectedRowIndex; // stay at current
				}
			}
			else
			{
				lock (_tableLock)
				{
					if (dataIndex >= 0 && dataIndex < _rows.Count && !_rows[dataIndex].IsEnabled)
					{
						int direction = newIndex > _selectedRowIndex ? 1 : -1;
						while (newIndex >= 0 && newIndex < rowCount)
						{
							int di = MapDisplayToData(newIndex);
							if (di >= 0 && di < _rows.Count && _rows[di].IsEnabled) break;
							newIndex += direction;
						}
						if (newIndex < 0 || newIndex >= rowCount)
							newIndex = _selectedRowIndex;
					}
				}
			}
		}

		if (newIndex == _selectedRowIndex) return;

		int oldIndex = _selectedRowIndex;
		_selectedRowIndex = newIndex;

		EnsureSelectedRowVisible();
		RaiseSelectedRowChanged();
		Invalidate(Invalidation.Relayout);
	}

	/// <summary>
	/// Moves the selection to the first row there is, or to none when there are none, and says so
	/// if that changed which row is selected.
	/// </summary>
	/// <remarks>
	/// WHAT A FILTER DOES TO THE SELECTION IS STILL A SELECTION CHANGE. Applying, retyping or
	/// clearing a filter re-seats the cursor on the first matching row, and a consumer tracking the
	/// selection through <see cref="SelectedRowChanged"/> has no other way to learn that: the filter
	/// events say the filter changed, not that a different row is now highlighted. Leaving it
	/// unraised let a consumer act on the row it last heard about while the table highlighted
	/// another one.
	/// <para>
	/// Call this only once the table's state is consistent — the display map recomputed, the source
	/// told, the row count final — because a handler reads <see cref="SelectedRowIndex"/>,
	/// <see cref="SelectedDataIndex"/> and <see cref="SelectedRowTag"/> back synchronously.
	/// </para>
	/// </remarks>
	/// <param name="resetScroll">
	/// Whether to scroll back to the top as well. False where the rows changed under a viewport the
	/// user had scrolled themselves — a log view at its buffer capacity rebuilds on every append,
	/// and scrolling such a view to the top on each new line yanks it out from under them.
	/// </param>
	/// <remarks>
	/// A FILTER SEATS THE CURSOR EVEN WHEN NOTHING WAS SELECTED, which is long-standing behaviour:
	/// arrow-down after typing a filter goes to the second match, not the first. A Reset does not,
	/// because it is also how an evicting buffer rebuilds — see the caller in
	/// <c>OnDataSourceCollectionChanged</c>.
	/// </remarks>
	private void ResetSelectionToFirstRow(bool resetScroll = true)
	{
		int newIndex = RowCount > 0 ? 0 : -1;

		if (resetScroll)
			_scrollOffset = 0;

		if (newIndex == _selectedRowIndex)
			return;

		_selectedRowIndex = newIndex;
		RaiseSelectedRowChanged();
	}

	/// <summary>
	/// Raises what a change of the selected row raises: property-changed for
	/// <see cref="SelectedRowIndex"/>, <see cref="SelectedRowChanged"/>, and for in-memory rows
	/// <see cref="SelectedRowItemChanged"/> with the row now selected.
	/// </summary>
	private void RaiseSelectedRowChanged()
	{
		int newIndex = _selectedRowIndex;

		// INPC for SelectedRowIndex so data binding sees selection changes (property + key/mouse all route here).
		OnPropertyChanged(nameof(SelectedRowIndex));
		Core.AsyncEvent.Raise(SelectedRowChanged, SelectedRowChangedAsync, this, newIndex, Container?.GetConsoleWindowSystem?.LogService);

		if (_dataSource == null)
		{
			int dataIdx = newIndex >= 0 ? MapDisplayToData(newIndex) : -1;
			TableRow? row = null;
			lock (_tableLock)
			{
				if (dataIdx >= 0 && dataIdx < _rows.Count)
					row = _rows[dataIdx];
			}
			Core.AsyncEvent.Raise(SelectedRowItemChanged, SelectedRowItemChangedAsync, this, row, Container?.GetConsoleWindowSystem?.LogService);
		}
	}

	/// <summary>
	/// Selects all rows (multi-select mode).
	/// </summary>
	public void SelectAll()
	{
		if (!_multiSelectEnabled) return;
		int count = RowCount;
		_selectedRowIndices.Clear();
		for (int i = 0; i < count; i++)
		{
			_selectedRowIndices.Add(i);
			if (_checkboxMode)
				SyncCheckboxState(i);
		}
		Invalidate(Invalidation.Repaint);
		Core.AsyncEvent.Raise(MultiSelectionChanged, MultiSelectionChangedAsync, this, _selectedRowIndices.Count, Container?.GetConsoleWindowSystem?.LogService);
	}

	/// <summary>
	/// Whether checking a row is the same thing as multi-selecting it. True here, because the flat
	/// table's checkbox is a view of its selection.
	/// </summary>
	/// <remarks>
	/// A table whose rows nest overrides this to false: there, checking answers "which rows do I
	/// act on" and selection answers "where is the cursor", and the two have to move
	/// independently. While this is false the selection APIs leave check state alone.
	/// </remarks>
	protected virtual bool ChecksFollowSelection => true;

	/// <summary>
	/// Whether the rows' checkboxes and the multi-selection are one thing, kept in two places: the
	/// rows' own <see cref="TableRow.IsChecked"/>, and the display positions selected.
	/// </summary>
	private bool ChecksAreSelection => _checkboxMode && _dataSource == null && ChecksFollowSelection;

	/// <summary>
	/// Empties the multi-selection after the filter changed which rows are shown, and in checkbox mode
	/// selects the checked ones among them again. The positions name other rows now, but the checks
	/// stay on their rows and stay drawn, and a row drawn as checked has to be selected.
	/// </summary>
	/// <returns>
	/// Whether the number of selected rows changed and has to be reported, which is left to the caller
	/// so a handler sees the cursor settled too. Always false when the selection was only emptied: that
	/// has never been reported.
	/// </returns>
	private bool ReselectCheckedRows()
	{
		int before = _selectedRowIndices.Count;
		_selectedRowIndices.Clear();
		if (!ChecksAreSelection) return false;

		_selectedRowIndices.UnionWith(CheckedPositions());
		return _selectedRowIndices.Count != before;
	}

	/// <summary>The display positions of the checked rows that are shown.</summary>
	private List<int> CheckedPositions()
	{
		int count = RowCount;
		var positions = new List<int>();
		lock (_tableLock)
		{
			for (int display = 0; display < count; display++)
			{
				int data = MapDisplayToData(display);
				if (data >= 0 && data < _rows.Count && _rows[data].IsChecked)
					positions.Add(display);
			}
		}
		return positions;
	}

	private void RaiseMultiSelectionChanged() =>
		Core.AsyncEvent.Raise(MultiSelectionChanged, MultiSelectionChangedAsync, this, _selectedRowIndices.Count, Container?.GetConsoleWindowSystem?.LogService);

	/// <summary>
	/// Clears all selection (multi-select mode).
	/// </summary>
	public void ClearSelection()
	{
		if (_checkboxMode && _dataSource == null && ChecksFollowSelection)
		{
			lock (_tableLock)
			{
				foreach (var row in _rows)
					row.IsChecked = false;
			}
		}
		_selectedRowIndices.Clear();
		Invalidate(Invalidation.Repaint);
		Core.AsyncEvent.Raise(MultiSelectionChanged, MultiSelectionChangedAsync, this, 0, Container?.GetConsoleWindowSystem?.LogService);
	}

	/// <summary>Returns the multi-selected row indices (test-only observation seam).</summary>
	internal List<int> SelectedRowIndicesForTest() => new List<int>(_selectedRowIndices);

	/// <summary>
	/// Drives the right-click selection path for the row at <paramref name="rowIndex"/> exactly as
	/// <c>ProcessMouseEvent</c> does, without needing a laid-out control to hit-test against
	/// (test-only seam).
	/// </summary>
	internal void RightClickRowForTest(int rowIndex)
	{
		if (_multiSelectEnabled && _rightClickExtendsSelection)
		{
			int anchor = RangeAnchor(rowIndex);
			_selectionAnchorRowIndex = anchor;
			ResetSelectedRows();
			SelectRange(anchor, rowIndex);
		}
		SetSelectedRow(rowIndex);
	}

	/// <summary>
	/// Gets all selected rows in multi-select mode.
	/// </summary>
	public List<TableRow> GetSelectedRows()
	{
		if (_dataSource != null) return new List<TableRow>();
		var result = new List<TableRow>();
		lock (_tableLock)
		{
			foreach (int displayIdx in _selectedRowIndices.OrderBy(i => i))
			{
				int dataIdx = MapDisplayToData(displayIdx);
				if (dataIdx >= 0 && dataIdx < _rows.Count)
					result.Add(_rows[dataIdx]);
			}
		}
		return result;
	}

	/// <summary>
	/// Gets all checked rows (checkbox mode).
	/// </summary>
	public List<TableRow> GetCheckedRows()
	{
		lock (_tableLock)
		{
			return _rows.Where(r => r.IsChecked).ToList();
		}
	}

	/// <summary>
	/// Gets the display indices of all selected/checked rows in multi-select mode.
	/// Works in both row-based and DataSource modes.
	/// </summary>
	public List<int> GetSelectedIndices()
	{
		return _selectedRowIndices.OrderBy(i => i).ToList();
	}

	/// <summary>
	/// Toggles selection of a row in multi-select mode (Ctrl+Click).
	/// </summary>
	public void ToggleRowSelection(int displayIndex)
	{
		if (!_multiSelectEnabled || displayIndex < 0 || displayIndex >= RowCount) return;
		if (_selectedRowIndices.Contains(displayIndex))
			_selectedRowIndices.Remove(displayIndex);
		else
			_selectedRowIndices.Add(displayIndex);

		// Sync checkbox state
		if (_checkboxMode)
			SyncCheckboxState(displayIndex);

		Invalidate(Invalidation.Repaint);
		Core.AsyncEvent.Raise(MultiSelectionChanged, MultiSelectionChangedAsync, this, _selectedRowIndices.Count, Container?.GetConsoleWindowSystem?.LogService);
	}

	/// <summary>
	/// The row a range is extended from: the anchor, else the selected row, else the row being extended to.
	/// </summary>
	private int RangeAnchor(int target)
	{
		if (_selectionAnchorRowIndex >= 0) return _selectionAnchorRowIndex;
		return _selectedRowIndex >= 0 ? _selectedRowIndex : target;
	}

	/// <summary>Empties the multi-selection before a new one is made, and unchecks the rows that were in it.</summary>
	private void ResetSelectedRows()
	{
		var previous = _selectedRowIndices.ToList();
		_selectedRowIndices.Clear();
		if (!_checkboxMode) return;
		foreach (int row in previous)
			SyncCheckboxState(row);
	}

	private void RestoreSelectedRows(IEnumerable<int> rows)
	{
		foreach (int row in rows)
		{
			_selectedRowIndices.Add(row);
			if (_checkboxMode) SyncCheckboxState(row);
		}
	}

	/// <summary>
	/// Selects a range of rows in multi-select mode (Shift+Click).
	/// </summary>
	internal void SelectRange(int fromDisplayIndex, int toDisplayIndex)
	{
		if (!_multiSelectEnabled) return;
		int start = Math.Max(0, Math.Min(fromDisplayIndex, toDisplayIndex));
		int end = Math.Min(RowCount - 1, Math.Max(fromDisplayIndex, toDisplayIndex));
		for (int i = start; i <= end; i++)
		{
			_selectedRowIndices.Add(i);
			if (_checkboxMode)
				SyncCheckboxState(i);
		}
		Invalidate(Invalidation.Repaint);
		Core.AsyncEvent.Raise(MultiSelectionChanged, MultiSelectionChangedAsync, this, _selectedRowIndices.Count, Container?.GetConsoleWindowSystem?.LogService);
	}

	/// <summary>
	/// Syncs the IsChecked property of a row with its selection state.
	/// </summary>
	private void SyncCheckboxState(int displayIndex)
	{
		if (_dataSource != null || !ChecksFollowSelection) return;
		lock (_tableLock)
		{
			int dataIdx = MapDisplayToData(displayIndex);
			if (dataIdx >= 0 && dataIdx < _rows.Count)
				_rows[dataIdx].IsChecked = _selectedRowIndices.Contains(displayIndex);
		}
	}

	/// <summary>
	/// Returns whether a display row index is selected (in multi-select mode) or is the current selected row.
	/// </summary>
	/// <summary>
	/// Returns whether a row at the given display index is currently selected.
	/// </summary>
	public bool IsRowSelected(int displayIndex)
	{
		if (_multiSelectEnabled && _selectedRowIndices.Contains(displayIndex))
			return true;
		return displayIndex == _selectedRowIndex;
	}

	#endregion
}
