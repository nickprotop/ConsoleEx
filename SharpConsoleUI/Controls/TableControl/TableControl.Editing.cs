// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls;

public partial class TableControl
{
	#region Editing Events

	/// <summary>
	/// Occurs when a cell edit is committed (Enter key).
	/// </summary>
	public event EventHandler<(int Row, int Column, string OldValue, string NewValue)>? CellEditCompleted;

	/// <summary>Async counterpart of <see cref="CellEditCompleted"/>.</summary>
	public event Core.AsyncEventHandler<(int Row, int Column, string OldValue, string NewValue)>? CellEditCompletedAsync;

	/// <summary>
	/// Occurs when a cell edit is cancelled (Escape key).
	/// </summary>
	public event EventHandler<(int Row, int Column)>? CellEditCancelled;

	/// <summary>Async counterpart of <see cref="CellEditCancelled"/>.</summary>
	public event Core.AsyncEventHandler<(int Row, int Column)>? CellEditCancelledAsync;

	#endregion

	#region Editing Properties

	/// <summary>
	/// Gets or sets whether inline cell editing is enabled (F2 to edit, Enter to commit, Escape to cancel).
	/// Requires CellNavigationEnabled = true.
	/// </summary>
	public bool InlineEditingEnabled
	{
		get => _inlineEditingEnabled;
		set
		{
			_inlineEditingEnabled = value;
			if (!value) CancelEdit();
			OnPropertyChanged();
			if (value) _cellNavigationEnabled = true;
		}
	}

	/// <summary>
	/// Gets whether the control is currently in cell editing mode.
	/// </summary>
	public bool IsEditing => _isEditing;

	/// <summary>
	/// Gets or sets whether column resizing by dragging column borders is enabled.
	/// </summary>
	public bool ColumnResizeEnabled
	{
		get => _columnResizeEnabled;
		set => SetProperty(ref _columnResizeEnabled, value);
	}

	/// <summary>
	/// Optional character drawn between columns when borders are disabled.
	/// </summary>
	public char? ColumnSeparator
	{
		get => _columnSeparator;
		set => SetProperty(ref _columnSeparator, value);
	}

	/// <summary>
	/// Color for the column separator character. Falls back to border color if null.
	/// </summary>
	public Color? ColumnSeparatorColor
	{
		get => _columnSeparatorColor;
		set { if (_columnSeparatorColor == value) return; _columnSeparatorColor = value; OnPropertyChanged(); Invalidate(Invalidation.Repaint); }
	}

	/// <summary>
	/// When <c>true</c>, the column separator is drawn with one space on each side (<c>" │ "</c>)
	/// for breathing room instead of flush against the adjacent cell text. Only applies when
	/// <see cref="ColumnSeparator"/> is set and borders are disabled. Defaults to <c>false</c>,
	/// preserving the original single-cell-wide separator.
	/// </summary>
	public bool ColumnSeparatorPadded
	{
		get => _columnSeparatorPadded;
		set => SetProperty(ref _columnSeparatorPadded, value);
	}

	/// <summary>
	/// When <c>true</c>, reserves a one-cell blank gutter between the column content and the
	/// vertical scrollbar so a right-aligned final column does not sit flush against the scrollbar.
	/// Only has effect when a vertical scrollbar is shown. Defaults to <c>false</c>, preserving the
	/// original flush-to-scrollbar layout.
	/// </summary>
	public bool ScrollbarGutter
	{
		get => _scrollbarGutter;
		set => SetProperty(ref _scrollbarGutter, value);
	}

	#endregion

	#region Editing Methods

	/// <summary>
	/// Begins editing the currently selected cell.
	/// </summary>
	internal void BeginCellEdit()
	{
		if (!_inlineEditingEnabled || !_cellNavigationEnabled) return;
		if (_selectedRowIndex < 0 || _selectedColumnIndex < 0) return;
		if (_readOnly) return;

		int dataIdx = MapDisplayToData(_selectedRowIndex);
		string currentValue;

		if (_dataSource != null)
		{
			if (dataIdx < 0 || dataIdx >= _dataSource.RowCount) return;
			if (_selectedColumnIndex >= _dataSource.ColumnCount) return;
			currentValue = _dataSource.GetCellValue(dataIdx, _selectedColumnIndex);
		}
		else
		{
			lock (_tableLock)
			{
				if (dataIdx < 0 || dataIdx >= _rows.Count) return;
				if (_selectedColumnIndex >= _rows[dataIdx].Cells.Count) return;
				currentValue = _rows[dataIdx].Cells[_selectedColumnIndex];
			}
		}

		// Strip markup for editing
		_editBuffer = Parsing.MarkupParser.Remove(currentValue);
		_editCursorPosition = _editBuffer.Length;
		_isEditing = true;
		Invalidate(Invalidation.Relayout);
	}

	/// <summary>
	/// Commits the current cell edit.
	/// </summary>
	internal void CommitEdit()
	{
		if (!_isEditing) return;

		int dataIdx = MapDisplayToData(_selectedRowIndex);
		int editedRow = _selectedRowIndex;
		int editedColumn = _selectedColumnIndex;
		string oldValue;
		TableRow? target = null;

		if (_dataSource != null)
		{
			if (dataIdx < 0 || dataIdx >= _dataSource.RowCount || _selectedColumnIndex >= _dataSource.ColumnCount)
			{
				_isEditing = false;
				return;
			}
			oldValue = _dataSource.GetCellValue(dataIdx, _selectedColumnIndex);
		}
		else
		{
			lock (_tableLock)
			{
				if (dataIdx < 0 || dataIdx >= _rows.Count)
				{
					_isEditing = false;
					return;
				}
				if (_selectedColumnIndex >= _rows[dataIdx].Cells.Count)
				{
					_isEditing = false;
					return;
				}

				target = _rows[dataIdx];
				oldValue = target.Cells[_selectedColumnIndex];
			}
		}

		_isEditing = false;
		string committedValue = _editBuffer;
		_editBuffer = string.Empty;
		_editCursorPosition = 0;

		// Written after the edit has ended and outside the lock: the change notifies
		// OnRowContentChanged, and a derived table re-sorting from there must neither find an edit
		// still open nor be called with the lock held. The event still names the cell as edited.
		if (target != null)
			target.Cells[editedColumn] = committedValue;

		InvalidateColumnWidths();
		_measurementCache.InvalidateCachedEntry(committedValue);
		Core.AsyncEvent.Raise(CellEditCompleted, CellEditCompletedAsync, this, (editedRow, editedColumn, oldValue, committedValue), Container?.GetConsoleWindowSystem?.LogService);
		Invalidate(Invalidation.Relayout);
	}

	/// <summary>
	/// Cancels the current cell edit.
	/// </summary>
	internal void CancelEdit()
	{
		if (!_isEditing) return;
		_isEditing = false;
		_editBuffer = string.Empty;
		_editCursorPosition = 0;
		Core.AsyncEvent.Raise(CellEditCancelled, CellEditCancelledAsync, this, (_selectedRowIndex, _selectedColumnIndex), Container?.GetConsoleWindowSystem?.LogService);
		Invalidate(Invalidation.Relayout);
	}

	/// <summary>Inserts pasted text into the inline cell editor (IPasteTarget). No-op unless editing a cell.</summary>
	public void Paste(string text)
	{
		if (!_isEditing || string.IsNullOrEmpty(text)) return;
		text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
		_editBuffer = _editBuffer.Insert(_editCursorPosition, text);
		_editCursorPosition += text.Length;
		Invalidate(Invalidation.Relayout);
	}

	/// <summary>
	/// Processes a key while in edit mode.
	/// </summary>
	internal bool ProcessEditKey(ConsoleKeyInfo key)
	{
		bool ctrl = key.Modifiers.HasFlag(ConsoleModifiers.Control);

		// Ctrl combinations (readline-style)
		if (ctrl)
		{
			switch (key.Key)
			{
				case ConsoleKey.A: // move to start (no selection model in inline editor)
					_editCursorPosition = 0;
					Invalidate(Invalidation.Repaint);
					return true;

				case ConsoleKey.E: // move to end
					_editCursorPosition = _editBuffer.Length;
					Invalidate(Invalidation.Repaint);
					return true;

				case ConsoleKey.K: // kill to end
					if (_editCursorPosition < _editBuffer.Length)
					{
						_editBuffer = _editBuffer.Substring(0, _editCursorPosition);
						Invalidate(Invalidation.Relayout);
					}
					return true;

				case ConsoleKey.U: // kill to start
					if (_editCursorPosition > 0)
					{
						_editBuffer = _editBuffer.Substring(_editCursorPosition);
						_editCursorPosition = 0;
						Invalidate(Invalidation.Relayout);
					}
					return true;

				case ConsoleKey.W: // kill word backward
					if (_editCursorPosition > 0)
					{
						int i = _editCursorPosition - 1;
						while (i > 0 && char.IsWhiteSpace(_editBuffer[i])) i--;
						while (i > 0 && !char.IsWhiteSpace(_editBuffer[i - 1])) i--;
						_editBuffer = _editBuffer.Remove(i, _editCursorPosition - i);
						_editCursorPosition = i;
						Invalidate(Invalidation.Relayout);
					}
					return true;

				case ConsoleKey.C: // copy all edit buffer
					if (!string.IsNullOrEmpty(_editBuffer))
						Helpers.ClipboardHelper.SetText(_editBuffer);
					return true;

				case ConsoleKey.X: // cut (copy + clear)
					if (!string.IsNullOrEmpty(_editBuffer))
					{
						Helpers.ClipboardHelper.SetText(_editBuffer);
						_editBuffer = string.Empty;
						_editCursorPosition = 0;
						Invalidate(Invalidation.Relayout);
					}
					return true;

				case ConsoleKey.LeftArrow: // word left
					if (_editCursorPosition > 0)
					{
						int i = _editCursorPosition - 1;
						while (i > 0 && char.IsWhiteSpace(_editBuffer[i])) i--;
						while (i > 0 && !char.IsWhiteSpace(_editBuffer[i - 1])) i--;
						_editCursorPosition = i;
						Invalidate(Invalidation.Repaint);
					}
					return true;

				case ConsoleKey.RightArrow: // word right
					if (_editCursorPosition < _editBuffer.Length)
					{
						int i = _editCursorPosition;
						while (i < _editBuffer.Length && !char.IsWhiteSpace(_editBuffer[i])) i++;
						while (i < _editBuffer.Length && char.IsWhiteSpace(_editBuffer[i])) i++;
						_editCursorPosition = i;
						Invalidate(Invalidation.Repaint);
					}
					return true;
			}
			return true; // consume other Ctrl combos in edit mode
		}

		switch (key.Key)
		{
			case ConsoleKey.Enter:
				CommitEdit();
				return true;

			case ConsoleKey.Escape:
				CancelEdit();
				return true;

			case ConsoleKey.Backspace:
				if (_editCursorPosition > 0)
				{
					int previous = CaretStep.Back(_editBuffer, _editCursorPosition);
					_editBuffer = _editBuffer.Remove(previous, _editCursorPosition - previous);
					_editCursorPosition = previous;
					Invalidate(Invalidation.Relayout);
				}
				return true;

			case ConsoleKey.Delete:
				if (_editCursorPosition < _editBuffer.Length)
				{
					_editBuffer = _editBuffer.Remove(_editCursorPosition, CaretStep.Forward(_editBuffer, _editCursorPosition) - _editCursorPosition);
					Invalidate(Invalidation.Relayout);
				}
				return true;

			case ConsoleKey.LeftArrow:
				if (_editCursorPosition > 0)
				{
					_editCursorPosition = CaretStep.Back(_editBuffer, _editCursorPosition);
					Invalidate(Invalidation.Repaint);
				}
				return true;

			case ConsoleKey.RightArrow:
				if (_editCursorPosition < _editBuffer.Length)
				{
					_editCursorPosition = CaretStep.Forward(_editBuffer, _editCursorPosition);
					Invalidate(Invalidation.Repaint);
				}
				return true;

			case ConsoleKey.Home:
				_editCursorPosition = 0;
				Invalidate(Invalidation.Repaint);
				return true;

			case ConsoleKey.End:
				_editCursorPosition = _editBuffer.Length;
				Invalidate(Invalidation.Repaint);
				return true;

			default:
				if (!char.IsControl(key.KeyChar))
				{
					_editBuffer = _editBuffer.Insert(_editCursorPosition, key.KeyChar.ToString());
					_editCursorPosition++;
					Invalidate(Invalidation.Relayout);
					return true;
				}
				return false; // let unrecognized keys bubble up
		}
	}

	#endregion
}
