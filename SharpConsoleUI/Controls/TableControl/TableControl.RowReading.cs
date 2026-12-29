// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls;

/// <summary>
/// Reading the rows over a whole measure or paint, while another thread may change them.
/// </summary>
/// <remarks>
/// A frame needs rows that stay as they are until it ends. Copying the list for that costs as much as
/// there are rows, on every frame, so the frame reads the list itself and says so. A change that arrives
/// meanwhile goes to a copy, and the frame keeps the list it began with. No copy is made otherwise.
/// </remarks>
public partial class TableControl
{
	/// <summary>How many frames are reading <see cref="_rows"/> now. Guarded by <see cref="_tableLock"/>.</summary>
	private int _rowReaders;

	/// <summary>
	/// The rows as they are now, unchanged until the result is disposed. The caller must hold
	/// <see cref="_tableLock"/>.
	/// </summary>
	internal RowReading ReadRowsLocked()
	{
		_rowReaders++;
		return new RowReading(this, _rows);
	}

	/// <summary>
	/// The columns and the rows as they are now, taken together so they agree. With a data source there
	/// are neither, and nothing to dispose.
	/// </summary>
	private RowReading ReadForFrame(out int columnCount, out List<TableColumn>? columns, out List<TableRow>? rows)
	{
		if (_dataSource is { } source)
		{
			columnCount = source.ColumnCount;
			columns = null;
			rows = null;
			return default;
		}

		lock (_tableLock)
		{
			columns = _columns.ToList();
			columnCount = columns.Count;
			rows = _rows;
			return ReadRowsLocked();
		}
	}

	/// <summary>
	/// Makes <see cref="_rows"/> safe to change in place. Every change to the list calls this first,
	/// holding <see cref="_tableLock"/>.
	/// </summary>
	private void PrepareRowsForChangeLocked()
	{
		if (_rowReaders > 0)
			ReplaceRowsLocked(new List<TableRow>(_rows));
	}

	/// <summary>Puts another list in place of <see cref="_rows"/>, which nobody reads yet.</summary>
	private void ReplaceRowsLocked(List<TableRow> rows)
	{
		_rows = rows;
		_rowReaders = 0;
	}

	/// <summary>The rows one frame reads. Dispose it exactly once, when the frame ends.</summary>
	internal readonly struct RowReading(TableControl table, List<TableRow> rows) : IDisposable
	{
		/// <summary>The rows. Never change this list.</summary>
		public List<TableRow> Rows => rows;

		/// <inheritdoc/>
		public void Dispose()
		{
			// Nothing was read, as with a data source.
			if (table == null) return;

			lock (table._tableLock)
			{
				// A list that was replaced meanwhile has no other use, so nothing has to be counted.
				if (ReferenceEquals(table._rows, rows))
					table._rowReaders--;
			}
		}
	}
}
