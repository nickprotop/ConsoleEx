// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Highlighting;

namespace SharpConsoleUI.Controls
{
	public partial class MultilineEditControl
	{
		#region Syntax Colors

		// A line's colors depend on the state the line above it ends in - an open comment, say - and so on up
		// to the first line. Coloring the end of a large text is therefore coloring all of it, which can take
		// many seconds. So:
		//
		//   - Known lines are the first ones, without gaps, and are right.
		//   - A line a little below them is reached at once, as every line used to be.
		//   - A line far below them is drawn with a guess: colored from a few lines above it, as if nothing
		//     were open there. Meanwhile the known lines grow in short slices on the UI thread, where a
		//     highlighter has always been called, and the guess is replaced when they arrive.

		private readonly List<IReadOnlyList<SyntaxToken>> _lineTokens = new();

		/// <summary>The state each known line starts in, and the one the line after them does.</summary>
		private readonly List<SyntaxLineState> _lineStartStates = new();

		// What was known below an edit. Where a line starts in the same state again, all of it is right again.
		private int _knownBelowFrom;
		private List<IReadOnlyList<SyntaxToken>>? _knownBelowTokens;
		private List<SyntaxLineState>? _knownBelowStates;

		private int _guessFrom;
		private readonly List<IReadOnlyList<SyntaxToken>> _guessedTokens = new();
		private SyntaxLineState _guessState = SyntaxLineState.Initial;

		/// <summary>The lowest line drawn whose colors are not known, or -1.</summary>
		private int _syntaxWantedLine = -1;
		private bool _syntaxSliceComing;

		/// <summary>The syntax tokens of a line, right and not guessed. Test-visible.</summary>
		internal IReadOnlyList<SyntaxToken> TokensForTest(int line)
		{
			lock (_contentLock)
			{
				CatchUpWithLines();
				while (_lineTokens.Count <= line) ColorNextLine();
				return _lineTokens[line];
			}
		}

		// What the colors were made for, and those already moved to be readable where they are drawn
		private CodeSurface? _codeSurface;
		private readonly Dictionary<(Color Text, Color Background), Color> _readableColors = new();

		/// <summary>Drops the colors when the theme is another one than they were made for.</summary>
		private void FollowThemeColors()
		{
			if (_syntaxHighlighter == null) return;
			var surface = CodeSurface.For(Container?.GetConsoleWindowSystem?.Theme);
			lock (_contentLock)
			{
				if (surface == _codeSurface) return;
				_codeSurface = surface;
				_readableColors.Clear();
				ForgetSyntax();
			}
		}

		/// <summary>The color of a token on the background it is drawn on, which may let the window through.</summary>
		private Color ReadableSyntaxColor(SyntaxToken token, Color background, Color windowBackground)
		{
			if (!token.FollowsTheme) return token.ForegroundColor;

			var key = (token.ForegroundColor, background);
			if (!_readableColors.TryGetValue(key, out var color))
				_readableColors[key] = color = CodeSurface.Readable(token, Color.Blend(background, windowBackground));
			return color;
		}

		private SyntaxToken? GetSyntaxToken(int lineIndex, int charIndex)
		{
			if (_syntaxHighlighter == null) return null;
			var tokens = GetOrComputeTokens(lineIndex);
			foreach (var token in tokens)
				if (charIndex >= token.StartIndex && charIndex < token.StartIndex + token.Length)
					return token;
			return null;
		}

		private IReadOnlyList<SyntaxToken> GetOrComputeTokens(int lineIndex)
		{
			lock (_contentLock)
			{
				CatchUpWithLines();
				if (_syntaxHighlighter == null || lineIndex < 0) return Array.Empty<SyntaxToken>();

				// Without a window system there is nobody to go on later.
				if (lineIndex - _lineTokens.Count >= ControlDefaults.SyntaxLinesAtOnce && Container?.GetConsoleWindowSystem != null)
				{
					_syntaxWantedLine = Math.Max(_syntaxWantedLine, lineIndex);
					ColorOnInTheBackground();
					return GuessTokens(lineIndex);
				}

				while (_lineTokens.Count <= lineIndex) ColorNextLine();
				return _lineTokens[lineIndex];
			}
		}

		/// <summary>Colors the first line that is not known yet, and all below it when they are right again.</summary>
		private void ColorNextLine()
		{
			if (_lineStartStates.Count == 0)
				_lineStartStates.Add(SyntaxLineState.Initial);

			int line = _lineTokens.Count;
			if (TakeKnownBelow(line)) return;

			var (tokens, endState) = CodeSurface.Tokenize(_codeSurface, _syntaxHighlighter!, line < _lines.Count ? _lines[line] : string.Empty, line, _lineStartStates[line]);
			_lineTokens.Add(tokens);
			_lineStartStates.Add(endState);
		}

		private bool TakeKnownBelow(int line)
		{
			if (_knownBelowTokens == null || line < _knownBelowFrom) return false;

			int skip = line - _knownBelowFrom;
			if (skip >= _knownBelowTokens.Count)
			{
				_knownBelowTokens = null;
				_knownBelowStates = null;
				return false;
			}
			if (!_knownBelowStates![skip].Equals(_lineStartStates[line])) return false;

			_lineTokens.AddRange(_knownBelowTokens.Skip(skip));
			_lineStartStates.AddRange(_knownBelowStates.Skip(skip + 1));
			_knownBelowTokens = null;
			_knownBelowStates = null;
			return true;
		}

		/// <summary>Colors a line as if nothing above the last few lines mattered.</summary>
		private IReadOnlyList<SyntaxToken> GuessTokens(int lineIndex)
		{
			int next = _guessFrom + _guessedTokens.Count;
			if (lineIndex < _guessFrom || lineIndex > next + ControlDefaults.SyntaxGuessLinesAbove)
			{
				ForgetGuess();
				_guessFrom = next = lineIndex - ControlDefaults.SyntaxGuessLinesAbove; // far below the known lines, so not negative
			}

			for (; next <= lineIndex; next++)
			{
				var (tokens, endState) = CodeSurface.Tokenize(_codeSurface, _syntaxHighlighter!, next < _lines.Count ? _lines[next] : string.Empty, next, _guessState);
				_guessedTokens.Add(tokens);
				_guessState = endState;
			}
			return _guessedTokens[lineIndex - _guessFrom];
		}

		private void ForgetGuess()
		{
			_guessedTokens.Clear();
			_guessState = SyntaxLineState.Initial;
		}

		/// <summary>Asks for one slice of coloring, after a pause that lets keys and frames through.</summary>
		private void ColorOnInTheBackground()
		{
			if (_syntaxSliceComing || Container?.GetConsoleWindowSystem is not { } system) return;
			_syntaxSliceComing = true;

			// Not queued right away: the queue is run until it is empty, so a slice that queues the next one
			// would keep the UI thread to itself until the last line.
			Task.Delay(ControlDefaults.SyntaxSlicePauseMs).ContinueWith(
				_ => system.EnqueueOnUIThread(ColorOneSlice, "MultilineEdit: syntax colors"), TaskScheduler.Default);
		}

		private void ColorOneSlice()
		{
			bool arrived;
			lock (_contentLock)
			{
				_syntaxSliceComing = false;
				CatchUpWithLines();
				if (_syntaxHighlighter == null || Container == null || _syntaxWantedLine < 0) return;

				var slice = Stopwatch.StartNew();
				while (_lineTokens.Count <= _syntaxWantedLine && slice.ElapsedMilliseconds < ControlDefaults.SyntaxSliceMs)
					ColorNextLine();

				arrived = _lineTokens.Count > _syntaxWantedLine;
				if (arrived)
				{
					_syntaxWantedLine = -1;
					ForgetGuess();
				}
			}

			if (arrived)
				Invalidate(Invalidation.Repaint);
			else
				ColorOnInTheBackground();
		}

		/// <summary>Keeps the colors above a change, and those below it for when they are right again.</summary>
		private void UpdateSyntax(LineChange change)
		{
			if (_guessedTokens.Count > 0) ForgetGuess();
			if (_lineTokens.Count <= change.Start && _knownBelowTokens == null) return;

			// A highlighter is told the number of the line, so lines that moved are colored again.
			int below = change.Start + change.NewCount;
			if (change.OldCount != change.NewCount)
			{
				_knownBelowTokens = null;
				_knownBelowStates = null;
			}
			else if (_knownBelowTokens != null)
			{
				// From an edit before this one. It reaches further down than the lines known since.
				int gone = Math.Clamp(below - _knownBelowFrom, 0, _knownBelowTokens.Count);
				_knownBelowTokens.RemoveRange(0, gone);
				_knownBelowStates!.RemoveRange(0, gone);
				_knownBelowFrom += gone;
			}
			else if (_lineTokens.Count > below)
			{
				_knownBelowFrom = below;
				_knownBelowTokens = _lineTokens.GetRange(below, _lineTokens.Count - below);
				_knownBelowStates = _lineStartStates.GetRange(below, _lineStartStates.Count - below);
			}

			if (_lineTokens.Count > change.Start)
			{
				_lineTokens.RemoveRange(change.Start, _lineTokens.Count - change.Start);
				_lineStartStates.RemoveRange(change.Start + 1, _lineStartStates.Count - change.Start - 1);
			}
		}

		private void ForgetSyntax()
		{
			_lineTokens.Clear();
			_lineStartStates.Clear();
			_knownBelowTokens = null;
			_knownBelowStates = null;
			ForgetGuess();
		}

		#endregion
	}
}
