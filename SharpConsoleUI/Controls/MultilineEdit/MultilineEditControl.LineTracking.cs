// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Runtime.InteropServices;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class MultilineEditControl
	{
		#region What Is Known About The Lines

		// The rows, the widths and the colors of the lines are all worked out from the text, and an edit
		// changes a line or two of it. So an edit only marks them as behind, and whoever needs one of them
		// next finds what changed by comparing the lines with the ones they were worked out from. That is
		// one pass over references, far cheaper than wrapping, measuring or coloring a large text again, and
		// it cannot miss an edit that forgot to say what it did.

		/// <summary>The lines that the rows, widths and colors below belong to.</summary>
		private readonly List<string> _knownLines = new();
		private bool _knownLinesBehind = true;

		/// <summary>The width of each known line in columns, or null when nobody asked yet.</summary>
		private int[]? _lineWidths;
		private int _lineWidthsTerminal;
		private int _widestLine;

		private int _processedLines;

		/// <summary>How many lines were wrapped or measured since the editor was created. Test-visible.</summary>
		internal int ProcessedLineCountForTest => _processedLines;

		/// <summary>A run of lines that took the place of another.</summary>
		/// <param name="Start">The first line that differs.</param>
		/// <param name="OldCount">How many lines there were.</param>
		/// <param name="NewCount">How many lines there are in their place.</param>
		private readonly record struct LineChange(int Start, int OldCount, int NewCount)
		{
			internal bool IsNone => OldCount == 0 && NewCount == 0;
		}

		/// <summary>Finds the one run of lines that holds every difference between two texts.</summary>
		private static LineChange FindChange(List<string> before, List<string> after)
		{
			var old = CollectionsMarshal.AsSpan(before);
			var now = CollectionsMarshal.AsSpan(after);
			int shared = Math.Min(old.Length, now.Length);

			int start = 0;
			while (start < shared && old[start] == now[start]) start++;

			int end = 0;
			while (end < shared - start && old[^(end + 1)] == now[^(end + 1)]) end++;

			return new LineChange(start, old.Length - start - end, now.Length - start - end);
		}

		/// <summary>
		/// Brings what is known about the lines up to date with the text. Called inside <c>_contentLock</c>.
		/// </summary>
		private void CatchUpWithLines()
		{
			if (!_knownLinesBehind) return;
			_knownLinesBehind = false;

			var change = FindChange(_knownLines, _lines);
			if (change.IsNone) return;

			UpdateWrappedLines(change);
			UpdateLineWidths(change);
			UpdateSyntax(change);

			_knownLines.Clear();
			_knownLines.AddRange(_lines);
		}

		/// <summary>Wraps the changed lines and keeps the rows of the others.</summary>
		private void UpdateWrappedLines(LineChange change)
		{
			if (_wrappedLinesCache is not { } rows) return;

			// When most of it is new there is little to keep.
			if (change.NewCount > _lines.Count / 2 || _wrappedLinesCacheMode != _wrapMode)
			{
				_wrappedLinesCache = null;
				return;
			}

			int firstRow = FirstRowOfLine(rows, change.Start);
			int rowAfter = FirstRowOfLine(rows, change.Start + change.OldCount);

			// A new list rather than this one changed in place: a paint may still be reading it.
			var updated = new List<WrappedLineInfo>(rows.Count + change.NewCount);
			updated.AddRange(CollectionsMarshal.AsSpan(rows)[..firstRow]);
			AppendWrappedLines(updated, change.Start, change.NewCount, _wrappedLinesCacheWidth);
			int moved = updated.Count;
			updated.AddRange(CollectionsMarshal.AsSpan(rows)[rowAfter..]);

			int shift = change.NewCount - change.OldCount;
			if (shift != 0)
			{
				foreach (ref var row in CollectionsMarshal.AsSpan(updated)[moved..])
					row = row with { SourceLineIndex = row.SourceLineIndex + shift };
			}

			_wrappedLinesCache = updated;
		}

		/// <summary>The first row that belongs to a line, or the number of rows when there is no such line.</summary>
		private static int FirstRowOfLine(List<WrappedLineInfo> rows, int line)
		{
			int low = 0;
			int high = rows.Count;
			while (low < high)
			{
				int middle = low + ((high - low) >> 1);
				if (rows[middle].SourceLineIndex < line)
					low = middle + 1;
				else
					high = middle;
			}
			return low;
		}

		/// <summary>Measures the changed lines and keeps the widths of the others.</summary>
		private void UpdateLineWidths(LineChange change)
		{
			if (_lineWidths is not { } widths) return;

			var updated = new int[_lines.Count];
			widths.AsSpan(0, change.Start).CopyTo(updated);
			widths.AsSpan(change.Start + change.OldCount).CopyTo(updated.AsSpan(change.Start + change.NewCount));
			MeasureLines(updated, change.Start, change.NewCount);
			SetLineWidths(updated);
		}

		private void MeasureLines(int[] widths, int start, int count)
		{
			for (int i = start; i < start + count; i++)
				widths[i] = UnicodeWidth.GetStringWidth(_lines[i]);
			_processedLines += count;
		}

		private void SetLineWidths(int[] widths)
		{
			_lineWidths = widths;
			int widest = 0;
			foreach (int width in widths) widest = Math.Max(widest, width);
			_widestLine = widest;
		}

		// Returns the maximum line DISPLAY WIDTH (terminal columns), not char count.
		// All call sites compare this against contentWidth/effectiveWidth (columns) or use
		// it for horizontal scrollbar thumb sizing and arrow-scroll clamping, all of which
		// are column-based — so this must measure display width, not string.Length.
		private int GetMaxLineLength()
		{
			lock (_contentLock)
			{
				CatchUpWithLines();

				int terminal = MeasuredWidth.Terminal;
				if (_lineWidths == null || _lineWidthsTerminal != terminal)
				{
					var widths = new int[_lines.Count];
					MeasureLines(widths, 0, widths.Length);
					SetLineWidths(widths);
					_lineWidthsTerminal = terminal;
				}
				return _widestLine;
			}
		}

		#endregion
	}
}
