// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Configuration;

namespace SharpConsoleUI.Controls
{
	public partial class MultilineEditControl
	{
		#region Content CRUD

		/// <summary>
		/// Appends content to the end of the control and scrolls to make it visible.
		/// </summary>
		/// <param name="content">The content to append.</param>
		public void AppendContent(string content)
		{
			if (string.IsNullOrEmpty(content))
				return;

			content = SanitizeInputText(content);

			lock (_contentLock)
			{
				BeginChangeWithoutUndo();

				// Split the content into lines
				var newLines = content.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

				// If the last line in existing content is empty, replace it with first line of new content
				if (_lines.Count > 0 && string.IsNullOrEmpty(_lines[_lines.Count - 1]))
				{
					_lines[_lines.Count - 1] = newLines[0];

					// Add remaining lines
					for (int i = 1; i < newLines.Length; i++)
					{
						_lines.Add(newLines[i]);
					}
				}
				else
				{
					// If the last line isn't empty, append the first new line to it
					if (_lines.Count > 0 && newLines.Length > 0)
					{
						_lines[_lines.Count - 1] += newLines[0];

						// Add remaining lines
						for (int i = 1; i < newLines.Length; i++)
						{
							_lines.Add(newLines[i]);
						}
					}
					else
					{
						// Just add all lines if we don't have content yet
						_lines.AddRange(newLines);
					}
				}

				EndChangeWithoutUndo();
				InvalidateWrappedLinesCache();
			}

			// Reset flag to ensure scroll positions are updated properly
			_skipUpdateScrollPositionsInRender = false;

			// Force recalculation of scrollbars by invalidating
			Invalidate(Invalidation.Relayout);

			// Go to the end of the content
			GoToEnd();

			RefreshSearchMatches();

			// Notify that content has changed
			RaiseContentChanged();
		}

		/// <summary>
		/// Appends multiple lines to the end of the control and scrolls to make them visible.
		/// </summary>
		/// <param name="lines">The lines to append.</param>
		public void AppendContentLines(List<string> lines)
		{
			if (lines == null || lines.Count == 0)
				return;

			lines = lines.Select(SanitizeLine).ToList();

			lock (_contentLock)
			{
				BeginChangeWithoutUndo();

				// If the last line in existing content is empty, replace it with first line of new content
				if (_lines.Count > 0 && string.IsNullOrEmpty(_lines[_lines.Count - 1]))
				{
					if (lines.Count > 0)
					{
						_lines[_lines.Count - 1] = lines[0];

						// Add remaining lines
						for (int i = 1; i < lines.Count; i++)
						{
							_lines.Add(lines[i]);
						}
					}
				}
				else
				{
					// If the last line isn't empty, append the first new line to it
					if (_lines.Count > 0 && lines.Count > 0)
					{
						_lines[_lines.Count - 1] += lines[0];

						// Add remaining lines
						for (int i = 1; i < lines.Count; i++)
						{
							_lines.Add(lines[i]);
						}
					}
					else
					{
						// Just add all lines if we don't have content yet
						_lines.AddRange(lines);
					}
				}

				EndChangeWithoutUndo();
				InvalidateWrappedLinesCache();
			}

			// Reset flag to ensure scroll positions are updated properly
			_skipUpdateScrollPositionsInRender = false;

			// Force recalculation of scrollbars by invalidating
			Invalidate(Invalidation.Relayout);

			// Go to the end of the content
			GoToEnd();

			RefreshSearchMatches();

			// Notify that content has changed
			RaiseContentChanged();
		}

		/// <summary>
		/// Gets the text content as a single string with line breaks.
		/// </summary>
		/// <returns>The complete text content.</returns>
		public string GetContent()
		{
			List<string> linesSnapshot;
			lock (_contentLock) { linesSnapshot = _lines.ToList(); }
			return string.Join(Environment.NewLine, linesSnapshot);
		}

		/// <summary>
		/// Sets the text content from a string, splitting on line breaks.
		/// </summary>
		/// <param name="content">The text content to set.</param>
		public void SetContent(string content)
		{
			lock (_contentLock)
			{
				if (content == null)
				{
					_lines = new List<string>() { string.Empty };
				}
				else
				{
					content = SanitizeInputText(content);
					_lines = content.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None).ToList();
					if (_lines.Count == 0)
					{
						_lines.Add(string.Empty);
					}
				}

				InvalidateWrappedLinesCache();
				ClearSelection();
				ClearUndo();

				_cursorX = 0;
				_cursorY = 0;
				_horizontalScrollOffset = 0;
				_verticalScrollOffset = 0;
			}

			EnsureCursorVisible();
			RefreshSearchMatches();

			Invalidate(Invalidation.Relayout);

			_skipUpdateScrollPositionsInRender = false;

			// Notify that content has changed
			RaiseContentChanged();
		}

		/// <summary>
		/// Sets the content of the control using a list of strings, with each string representing a line.
		/// </summary>
		/// <param name="lines">The lines to set as content.</param>
		public void SetContentLines(List<string> lines)
		{
			lock (_contentLock)
			{
				if (lines == null || lines.Count == 0)
				{
					_lines = new List<string>() { string.Empty };
				}
				else
				{
					_lines = lines.Select(SanitizeLine).ToList();
					if (_lines.Count == 0)
					{
						_lines.Add(string.Empty);
					}
				}

				InvalidateWrappedLinesCache();
				ClearSelection();
				ClearUndo();

				_cursorX = 0;
				_cursorY = 0;
				_horizontalScrollOffset = 0;
				_verticalScrollOffset = 0;
			}

			EnsureCursorVisible();
			RefreshSearchMatches();

			Invalidate(Invalidation.Relayout);

			_skipUpdateScrollPositionsInRender = false;

			// Notify that content has changed
			RaiseContentChanged();
		}

		/// <summary>
		/// Insert text at the current cursor position
		/// </summary>
		public void InsertText(string text)
		{
			if (_readOnly || string.IsNullOrEmpty(text))
				return;

			text = SanitizeInputText(text);

			lock (_contentLock)
			{
				text = TruncateToMaxLength(text);
				if (text.Length == 0)
					return;

				BeginChangeWithoutUndo();
				InsertTextAtCursor(text);
				EndChangeWithoutUndo();
				InvalidateWrappedLinesCache();
			}

			EnsureCursorVisible();
			RefreshSearchMatches();
			Invalidate(Invalidation.Relayout);
			RaiseContentChanged();
		}

		/// <summary>Inserts pasted text as one atomic block (IPasteTarget). No per-line auto-indent.</summary>
		public void Paste(string text)
		{
			if (_readOnly || string.IsNullOrEmpty(text)) return;
			text = SanitizeInputText(text);
			lock (_contentLock)
			{
				BeginUndoAction();
				if (_hasSelection) DeleteSelectedText();
				InsertTextAtCursor(TruncateToMaxLength(text));
				if (!CommitUndoAction()) return;
				InvalidateWrappedLinesCache();
			}
			EnsureCursorVisible();
			Invalidate(Invalidation.Relayout);
			RaiseContentChanged();
		}

		/// <summary>
		/// Deletes up to <paramref name="count"/> characters immediately before the cursor on the current line.
		/// Stops at column 0 (does not merge lines).
		/// </summary>
		public void DeleteCharsBefore(int count)
		{
			if (_readOnly || count <= 0) return;

			lock (_contentLock)
			{
				int toDelete = Math.Min(count, _cursorX);
				if (toDelete == 0) return;

				BeginChangeWithoutUndo();
				_lines[_cursorY] = _lines[_cursorY].Remove(_cursorX - toDelete, toDelete);
				_cursorX -= toDelete;
				EndChangeWithoutUndo();
				InvalidateWrappedLinesCache();
			}

			EnsureCursorVisible();
			RefreshSearchMatches();
			Invalidate(Invalidation.Relayout);
			RaiseContentChanged();
		}

		/// <summary>
		/// Inserts text at the current cursor position without firing events or invalidating.
		/// Used internally by ProcessKey (Ctrl+V) where the caller manages events.
		/// </summary>
		private void InsertTextAtCursor(string text)
		{
			var textLines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

			if (textLines.Length == 1)
			{
				_lines[_cursorY] = _lines[_cursorY].Insert(_cursorX, textLines[0]);
				_cursorX += textLines[0].Length;
			}
			else
			{
				var currentLine = _lines[_cursorY];
				var beforeCursor = currentLine.Substring(0, _cursorX);
				var afterCursor = currentLine.Substring(_cursorX);

				_lines[_cursorY] = beforeCursor + textLines[0];

				_cursorX = textLines[^1].Length;
				textLines[^1] += afterCursor;
				_lines.InsertRange(_cursorY + 1, textLines[1..]);
				_cursorY += textLines.Length - 1;
			}
		}

		private void DeleteSelectedText()
		{
			if (!_hasSelection) return;
			if (_lines.Count == 0) return;

			var (startX, startY, endX, endY) = GetOrderedSelectionBounds();

			// Validate bounds
			if (startY < 0 || startY >= _lines.Count || endY < 0 || endY >= _lines.Count)
			{
				ClearSelection();
				return;
			}

			// Clamp X positions to line lengths
			startX = Math.Max(0, Math.Min(startX, _lines[startY].Length));
			endX = Math.Max(0, Math.Min(endX, _lines[endY].Length));

			if (startY == endY)
			{
				// Selection on the same line
				if (startX < endX)
				{
					_lines[startY] = _lines[startY].Remove(startX, endX - startX);
				}
			}
			else
			{
				// Selection spans multiple lines

				// Get the part before selection on the first line
				string firstLineStart = _lines[startY].Substring(0, startX);

				// Get the part after selection on the last line
				string lastLineEnd = _lines[endY].Substring(endX);

				// Create the joined line
				_lines[startY] = firstLineStart + lastLineEnd;

				// Remove the lines in between
				int linesToRemove = endY - startY;
				if (linesToRemove > 0 && startY + 1 < _lines.Count)
				{
					_lines.RemoveRange(startY + 1, Math.Min(linesToRemove, _lines.Count - startY - 1));
				}
			}

			// Move cursor to the selection start
			_cursorX = startX;
			_cursorY = startY;

			InvalidateWrappedLinesCache();
			// Clear the selection
			ClearSelection();
		}

		#endregion

		#region Input Validation

		/// <summary>
		/// Converts tabs to spaces and strips dangerous control characters from input text.
		/// Preserves newline characters (\n, \r) for line splitting.
		/// </summary>
		private string SanitizeInputText(string text)
		{
			text = text.Replace("\t", new string(' ', _tabSize));

			var sb = new StringBuilder(text.Length);
			foreach (char c in text)
			{
				if (c == '\n' || c == '\r' || !char.IsControl(c))
					sb.Append(c);
			}
			return sb.ToString();
		}

		/// <summary>
		/// Sanitizes each line individually (no newline handling needed).
		/// </summary>
		private string SanitizeLine(string line)
		{
			line = line.Replace("\t", new string(' ', _tabSize));

			var sb = new StringBuilder(line.Length);
			foreach (char c in line)
			{
				if (!char.IsControl(c))
					sb.Append(c);
			}
			return sb.ToString();
		}

		/// <summary>
		/// Returns the number of characters available for insertion before MaxLength is reached.
		/// Returns int.MaxValue if no limit is set.
		/// </summary>
		private int GetRemainingCapacity()
		{
			if (!_maxLength.HasValue)
				return int.MaxValue;

			int currentLength = 0;
			for (int i = 0; i < _lines.Count; i++)
			{
				currentLength += _lines[i].Length;
				if (i < _lines.Count - 1)
					currentLength += Environment.NewLine.Length;
			}
			return Math.Max(0, _maxLength.Value - currentLength);
		}

		/// <summary>
		/// Truncates text to fit within the remaining MaxLength capacity.
		/// Returns the truncated text, or the original if no limit or text fits.
		/// </summary>
		private string TruncateToMaxLength(string text)
		{
			int remaining = GetRemainingCapacity();
			if (remaining >= text.Length)
				return text;
			if (remaining <= 0)
				return string.Empty;
			return text.Substring(0, remaining);
		}

		#endregion
	}
}
