// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	public partial class MultilineEditControl
	{
		#region Undo/Redo Infrastructure

		// WHAT IS KEPT IS WHAT CHANGED. Each step used to hold the whole text twice, before and after, so
		// sixty letters typed into a large file kept more than a gigabyte.
		//
		// A step can then only be undone on the exact text it left behind, and text also arrives without a
		// step: AppendContent, InsertText and DeleteCharsBefore are not undoable. What they changed is kept
		// too, in _sinceLastStep, and given to the next step as its Before. Undoing takes it back first, so
		// undo and redo still lead to the same texts as when each step held them whole.
		//
		//   text after step 1  --Before of step 2-->  text before step 2  --Edit of step 2-->  text after it

		/// <summary>Lines that took the place of others.</summary>
		private sealed record LineEdit(int Start, string[] Removed, string[] Added);

		private sealed class UndoAction
		{
			/// <summary>What changed without a step of its own since the step before this one.</summary>
			public required List<LineEdit> Before { get; init; }
			public required LineEdit Edit { get; init; }
			public required int CursorXBefore { get; init; }
			public required int CursorYBefore { get; init; }
			public required int CursorXAfter { get; init; }
			public required int CursorYAfter { get; init; }
		}

		/// <summary>What changed without a step since the last step that is done.</summary>
		private List<LineEdit> _sinceLastStep = new();

		/// <summary>The lines when the edit in progress began. Kept and filled again, so a key copies no text.</summary>
		private readonly List<string> _linesBeforeEdit = new();
		private bool _editInProgress;

		/// <summary>The characters held by all undo steps. Test-visible.</summary>
		internal long UndoneCharactersForTest =>
			_undoStack.Sum(step => step.Before.Append(step.Edit).Sum(edit => edit.Removed.Concat(edit.Added).Sum(line => (long)line.Length)));

		private void RememberLines()
		{
			_linesBeforeEdit.Clear();
			_linesBeforeEdit.AddRange(_lines);
			_editInProgress = true;
		}

		/// <summary>What changed since <see cref="RememberLines"/>, or null when nothing did.</summary>
		private LineEdit? TakeEdit()
		{
			if (!_editInProgress) return null;
			_editInProgress = false;

			var change = FindChange(_linesBeforeEdit, _lines);
			return change.IsNone
				? null
				: new LineEdit(change.Start,
					_linesBeforeEdit.GetRange(change.Start, change.OldCount).ToArray(),
					_lines.GetRange(change.Start, change.NewCount).ToArray());
		}

		private void BeginUndoAction()
		{
			RememberLines();
			_pendingCursorXBefore = _cursorX;
			_pendingCursorYBefore = _cursorY;
		}

		/// <returns>Whether anything changed since <see cref="BeginUndoAction"/>.</returns>
		private bool CommitUndoAction()
		{
			if (TakeEdit() is not { } edit) return false;

			_undoStack.Push(new UndoAction
			{
				Before = _sinceLastStep,
				Edit = edit,
				CursorXBefore = _pendingCursorXBefore,
				CursorYBefore = _pendingCursorYBefore,
				CursorXAfter = _cursorX,
				CursorYAfter = _cursorY
			});
			_sinceLastStep = new List<LineEdit>();

			// Trim stack to limit
			if (_undoStack.Count > _undoLimit)
			{
				var temp = _undoStack.ToArray();
				_undoStack.Clear();
				for (int i = _undoLimit - 1; i >= 0; i--) // newest first in the array, so it goes back last
					_undoStack.Push(temp[i]);
			}

			_redoStack.Clear();
			_isModified = !IsSavedText();
			return true;
		}

		/// <summary>Begins a change that is not a step of its own. Without any step there is nothing to keep it for.</summary>
		private void BeginChangeWithoutUndo()
		{
			if (_undoStack.Count > 0 || _redoStack.Count > 0)
				RememberLines();
			else
				_editInProgress = false;
		}

		private void EndChangeWithoutUndo()
		{
			if (TakeEdit() is { } edit)
				_sinceLastStep.Add(edit);
		}

		/// <summary>Takes back the last step. Called inside <c>_contentLock</c>, with a step there is.</summary>
		private void UndoStep()
		{
			var step = _undoStack.Pop();
			TakeBack(_sinceLastStep);
			TakeBack(step.Edit);

			// The text before the step is the one after the step before it, and what changed since.
			_sinceLastStep = new List<LineEdit>(step.Before);
			_redoStack.Push(step);
			ShowStep(step.CursorXBefore, step.CursorYBefore);
		}

		/// <summary>Does the last step taken back again. Called inside <c>_contentLock</c>, with a step there is.</summary>
		private void RedoStep()
		{
			var step = _redoStack.Pop();
			TakeBack(_sinceLastStep);
			foreach (var edit in step.Before) Apply(edit);
			Apply(step.Edit);

			_sinceLastStep = new List<LineEdit>();
			_undoStack.Push(step);
			ShowStep(step.CursorXAfter, step.CursorYAfter);
		}

		private void ShowStep(int cursorX, int cursorY)
		{
			_editInProgress = false;
			InvalidateWrappedLinesCache();
			_cursorX = cursorX;
			_cursorY = cursorY;
			ClearSelection();
			_isModified = !IsSavedText();
		}

		private void Apply(LineEdit edit) => Swap(edit.Start, edit.Removed, edit.Added);

		private void TakeBack(LineEdit edit) => Swap(edit.Start, edit.Added, edit.Removed);

		private void TakeBack(List<LineEdit> edits)
		{
			for (int i = edits.Count - 1; i >= 0; i--) TakeBack(edits[i]);
		}

		private void Swap(int start, string[] present, string[] wanted)
		{
			_lines.RemoveRange(start, present.Length);
			_lines.InsertRange(start, wanted);
		}

		/// <summary>Forgets every step, for a text that has nothing to do with the one before it.</summary>
		private void ClearUndo()
		{
			_undoStack.Clear();
			_redoStack.Clear();
			_sinceLastStep = new List<LineEdit>();
			_editInProgress = false;
			_isModified = false;
			_savedLines = null;
		}

		/// <summary>Whether the text is the one that was marked as saved.</summary>
		private bool IsSavedText() => _savedLines != null && FindChange(_savedLines, _lines).IsNone;

		/// <summary>
		/// Marks the current content as the saved state for IsModified tracking.
		/// </summary>
		public void MarkAsSaved()
		{
			lock (_contentLock) { _savedLines = _lines.ToList(); }
			_isModified = false;
		}

		#endregion
	}
}
