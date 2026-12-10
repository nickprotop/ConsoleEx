// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Parsing
{
	/// <summary>How a policy rates a place the wrapper could break a row.</summary>
	public enum LineBreakOpportunity
	{
		/// <summary>The row may not end here.</summary>
		None,

		/// <summary>
		/// The row may end here only if it has no <see cref="Allowed"/> break within the width. Among
		/// fallback breaks the one nearest the width is used, as among allowed ones.
		/// </summary>
		Fallback,

		/// <summary>The row may end here.</summary>
		Allowed,
	}

	/// <summary>
	/// Decides where wrapped text may break. Install one through <see cref="MarkupParser.LineBreakPolicy"/>.
	/// The wrapper asks only where the answer is not already fixed: a break at a space is always
	/// <see cref="LineBreakOpportunity.Allowed"/> and a break inside a wide character never is. The row
	/// ends at the last allowed break that fits, else the last fallback break that fits, else at the width.
	/// </summary>
	public interface ILineBreakPolicy
	{
		/// <summary>How good a place it is to end the row before <see cref="LineBreakCandidate.After"/>.</summary>
		LineBreakOpportunity OpportunityBefore(in LineBreakCandidate candidate);
	}

	/// <summary>
	/// A place the wrapper could break a line: between <see cref="Before"/> and <see cref="After"/>.
	/// Offsets count cells, so a wide character's second cell reports the same rune as its first.
	/// </summary>
	public readonly ref struct LineBreakCandidate
	{
		private readonly MarkupParser.CellSlice _cells;

		internal LineBreakCandidate(MarkupParser.CellSlice cells, int index, int rowStart)
		{
			_cells = cells;
			Index = index;
			RowStart = rowStart;
		}

		/// <summary>Cell index, within the line, of the character that would start the next row.</summary>
		public int Index { get; }

		/// <summary>Cell index, within the line, where the row being filled starts.</summary>
		public int RowStart { get; }

		/// <summary>Number of cells in the line.</summary>
		public int Length => _cells.Count;

		/// <summary>The character that would end the row.</summary>
		public Rune Before => MarkupParser.BaseRuneOf(_cells, Index - 1);

		/// <summary>The character that would start the next row.</summary>
		public Rune After => MarkupParser.BaseRuneOf(_cells, Index);

		/// <summary>
		/// The character <paramref name="offset"/> cells from <see cref="After"/> (0 is <see cref="After"/>,
		/// -1 is <see cref="Before"/>), or null past either end of the line.
		/// </summary>
		public Rune? RuneAt(int offset)
		{
			int i = Index + offset;
			return i < 0 || i >= _cells.Count ? null : MarkupParser.BaseRuneOf(_cells, i);
		}
	}

	/// <summary>
	/// The default policy, and the rules wrapping has always used: the terminal-relevant subset of UAX #14
	/// (<see cref="LineBreakClassifier"/>), which also breaks after a hyphen, between CJK characters and
	/// at some punctuation. Derive from it to change one rule and fall back to <c>base</c> for the rest.
	/// </summary>
	public class UnicodeLineBreakPolicy : ILineBreakPolicy
	{
		/// <summary>The policy <see cref="MarkupParser.LineBreakPolicy"/> starts with.</summary>
		public static UnicodeLineBreakPolicy Default { get; } = new();

		/// <inheritdoc/>
		public virtual LineBreakOpportunity OpportunityBefore(in LineBreakCandidate candidate)
			=> LineBreaker.MayBreakBetween(
				LineBreakClassifier.Classify(candidate.Before),
				LineBreakClassifier.Classify(candidate.After))
				? LineBreakOpportunity.Allowed
				: LineBreakOpportunity.None;
	}

	/// <summary>
	/// Breaks only at spaces while the row has one, the way a terminal-width word wrap usually does
	/// (CSS <c>overflow-wrap: break-word</c> over <c>white-space</c> breaks). A row with no space
	/// within the width takes the <paramref name="fallback"/> policy's breaks instead, so a long URL or
	/// a CJK run still breaks somewhere better than the width; with no fallback it is cut at the width.
	/// </summary>
	/// <param name="fallback">Rates breaks for a row with no space; null cuts such a row at the width.</param>
	public class WhitespaceLineBreakPolicy(ILineBreakPolicy? fallback) : ILineBreakPolicy
	{
		/// <summary>Spaces, then the default rules for a row with none.</summary>
		public static WhitespaceLineBreakPolicy Default { get; } = new(UnicodeLineBreakPolicy.Default);

		/// <summary>Rates breaks for a row with no space; null when such a row is cut at the width.</summary>
		public ILineBreakPolicy? Fallback { get; } = fallback;

		/// <inheritdoc/>
		public virtual LineBreakOpportunity OpportunityBefore(in LineBreakCandidate candidate)
			=> Fallback?.OpportunityBefore(candidate) is LineBreakOpportunity.None or null
				? LineBreakOpportunity.None
				: LineBreakOpportunity.Fallback;
	}
}
