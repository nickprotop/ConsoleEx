// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;

namespace SharpConsoleUI.Controls;

public partial class TableControl
{
	#region Header checkbox

	private bool _showHeaderCheckbox;

	/// <summary>
	/// Gets or sets whether the header draws a checkbox over the rows' own, which shows whether all,
	/// some or none of them are checked and checks or unchecks them all when clicked. Default false.
	/// Drawn in <see cref="CheckboxMode"/> only.
	/// </summary>
	/// <remarks>
	/// It speaks for the rows the filter shows and leaves the others alone, so a user cannot change a
	/// row they do not see. A click on it does not sort and does not raise <see cref="HeaderClicked"/>.
	/// </remarks>
	public bool ShowHeaderCheckbox
	{
		get => _showHeaderCheckbox;
		set
		{
			if (_showHeaderCheckbox == value) return;
			_showHeaderCheckbox = value;
			OnPropertyChanged();
			// The checkbox column is there either way, so only the header cell looks different.
			Invalidate(Invalidation.Repaint);
		}
	}

	/// <summary>
	/// Gets what the header checkbox says: <see cref="TableCheckState.Checked"/> when every row it
	/// speaks for is checked, <see cref="TableCheckState.Indeterminate"/> when only some are, and
	/// <see cref="TableCheckState.Unchecked"/> when none is or there are no rows.
	/// </summary>
	/// <remarks>
	/// Computed from the rows each time it is read, whether or not <see cref="ShowHeaderCheckbox"/> is on.
	/// </remarks>
	public TableCheckState HeaderCheckState => _checkboxMode ? ComputeHeaderCheckState() : TableCheckState.Unchecked;

	/// <summary>
	/// Does what a click on the header checkbox does: unchecks every row it speaks for when they are
	/// all checked, and checks them all otherwise. Does nothing without <see cref="CheckboxMode"/>.
	/// </summary>
	public void ToggleAllChecks()
	{
		if (_checkboxMode)
			SetAllChecks(HeaderCheckState != TableCheckState.Checked);
	}

	/// <summary>What the rows the header checkbox speaks for add up to.</summary>
	private protected virtual TableCheckState ComputeHeaderCheckState()
	{
		int count = RowCount;

		// A data source has no rows to hold a check, so there the selection is the check.
		if (_dataSource != null)
			return CombineChecks(_selectedRowIndices.Count, count);

		lock (_tableLock)
			return CombineChecks(ShownRows(count).Select(row => row.IsChecked ? TableCheckState.Checked : TableCheckState.Unchecked));
	}

	/// <summary>Checks or unchecks every row the header checkbox speaks for.</summary>
	private protected virtual void SetAllChecks(bool isChecked)
	{
		int count = RowCount;
		if (count == 0) return;

		if (_dataSource != null || ChecksFollowSelection)
		{
			_selectedRowIndices.Clear();
			if (isChecked)
				_selectedRowIndices.UnionWith(Enumerable.Range(0, count));
		}

		if (_dataSource == null)
		{
			lock (_tableLock)
			{
				foreach (var row in ShownRows(count))
					row.IsChecked = isChecked;
			}
		}

		Invalidate(Invalidation.Repaint);
		RaiseMultiSelectionChanged();
	}

	/// <summary>The in-memory rows displayed. Callers hold the table's lock.</summary>
	private IEnumerable<TableRow> ShownRows(int count)
	{
		for (int display = 0; display < count; display++)
		{
			int data = MapDisplayToData(display);
			if (data >= 0 && data < _rows.Count)
				yield return _rows[data];
		}
	}

	private static TableCheckState CombineChecks(int checkedCount, int count) =>
		checkedCount == 0 || count == 0 ? TableCheckState.Unchecked
			: checkedCount >= count ? TableCheckState.Checked
			: TableCheckState.Indeterminate;

	/// <summary>
	/// One state for many: checked when they all are, unchecked when none is, indeterminate otherwise.
	/// Stops at the first two that disagree.
	/// </summary>
	private protected static TableCheckState CombineChecks(IEnumerable<TableCheckState> states)
	{
		TableCheckState? all = null;
		foreach (var state in states)
		{
			if (state == TableCheckState.Indeterminate || (all is { } seen && seen != state))
				return TableCheckState.Indeterminate;
			all = state;
		}
		return all ?? TableCheckState.Unchecked;
	}

	/// <summary>The checkbox cell's text for a state.</summary>
	private protected static string CheckboxMarkupOf(TableCheckState state) => state switch
	{
		TableCheckState.Checked => ControlDefaults.TableCheckboxChecked,
		TableCheckState.Indeterminate => ControlDefaults.TableCheckboxIndeterminate,
		_ => ControlDefaults.TableCheckboxUnchecked,
	};

	/// <summary>What the header draws over the checkbox column: the checkbox, or nothing.</summary>
	private string HeaderCheckboxCell() => _showHeaderCheckbox ? CheckboxMarkupOf(HeaderCheckState) : string.Empty;

	/// <summary>Takes a click on the header checkbox. False when there is none at that position.</summary>
	private bool TryToggleFromHeader(int x)
	{
		if (!_showHeaderCheckbox || !IsClickOnCheckbox(x)) return false;
		ToggleAllChecks();
		return true;
	}

	#endregion
}
