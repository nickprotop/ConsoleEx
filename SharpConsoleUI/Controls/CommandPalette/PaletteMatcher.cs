// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Globalization;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Finds what is typed in a <see cref="PaletteItem"/>. Each word typed has to be found, in any order: "gi co" finds
	/// "Commit" of the category "Git".
	/// </summary>
	internal static class PaletteMatcher
	{
		/// <param name="Score">How well it matches: more is better.</param>
		/// <param name="Text">The places of the matching letters in the text.</param>
		/// <param name="Category">The places of the matching letters in the category.</param>
		internal readonly record struct Match(int Score, IReadOnlySet<int> Text, IReadOnlySet<int> Category);

		internal static readonly Match Everything = new(0, new HashSet<int>(), new HashSet<int>());

		// A word found in the text, by where it is; then in the category; then in what is not highlighted.
		private const int AtTheStart = 100, AtAWord = 80, Inside = 60, Scattered = 40;
		private const int CategoryStart = 50, CategoryInside = 30, Hidden = 20;
		private const int WholeQueryBonus = 20, PerGap = 4;

		public static string[] Words(string query) => query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

		public static Match? Find(PaletteItem item, string[] words)
		{
			if (words.Length == 0) return Everything;

			int score = 0;
			var text = new HashSet<int>();
			var category = new HashSet<int>();
			foreach (string word in words)
			{
				var inText = Locate(item.Text, word, AtTheStart, AtAWord, Inside) ?? Scatter(item.Text, word);
				var inCategory = item.Category == null ? null : Locate(item.Category, word, CategoryStart, CategoryInside, CategoryInside);

				if (inText is { } t && t.Score >= (inCategory?.Score ?? 0))
				{
					score += t.Score;
					text.UnionWith(t.Places);
				}
				else if (inCategory is { } c)
				{
					score += c.Score;
					category.UnionWith(c.Places);
				}
				else if (IsIn(item.Keywords, word) || IsIn(item.Shortcut, word) || IsIn(item.Description, word)) score += Hidden;
				else return null;
			}

			if (words.Length > 1 && Locate(item.Text, string.Join(' ', words), 1, 1, 1) != null) score += WholeQueryBonus;
			return new Match(score, text, category);
		}

		private static bool IsIn(string? text, string word) => text != null && Locate(text, word, 1, 1, 1) != null;

		/// <summary>The word as it is: best at the start, then at the start of another word.</summary>
		private static (int Score, IEnumerable<int> Places)? Locate(string text, string word, int atStart, int atWord, int inside)
		{
			(int Score, int At)? best = null;
			for (int i = 0; i + word.Length <= text.Length; i++)
			{
				int same = 0;
				while (same < word.Length && Same(text[i + same], word[same])) same++;
				if (same < word.Length) continue;

				int score = i == 0 ? atStart : StartsWord(text, i) ? atWord : inside;
				if (best == null || score > best.Value.Score) best = (score, i);
			}
			return best is { } found ? (found.Score, Enumerable.Range(found.At, word.Length)) : null;
		}

		/// <summary>
		/// The letters of the word one after another with others between them, as in "gco" for "Git: Check out". The first
		/// has to start a word, and few gaps may be in the middle of one: otherwise a few letters find half the list.
		/// </summary>
		private static (int Score, IEnumerable<int> Places)? Scatter(string text, string word)
		{
			if (word.Length < 2) return null;
			(int Score, IEnumerable<int> Places)? best = null;
			for (int start = 0; start < text.Length; start++)
			{
				if (!StartsWord(text, start) || !Same(text[start], word[0])) continue;

				var places = new List<int> { start };
				int gaps = 0;
				foreach (char wanted in word.Skip(1))
				{
					int at = Next(text, places[^1] + 1, wanted);
					if (at < 0) break;
					if (at != places[^1] + 1) gaps += StartsWord(text, at) ? 1 : 3;
					places.Add(at);
				}

				int score = Scattered - gaps * PerGap;
				if (places.Count == word.Length && score > 0 && score > (best?.Score ?? 0)) best = (score, places);
			}
			return best;
		}

		/// <summary>Where a letter comes next: right here, or at the start of a word, or anywhere.</summary>
		private static int Next(string text, int from, char wanted)
		{
			if (from < text.Length && Same(text[from], wanted)) return from;
			int first = -1;
			for (int i = from; i < text.Length; i++)
			{
				if (!Same(text[i], wanted)) continue;
				if (StartsWord(text, i)) return i;
				if (first < 0) first = i;
			}
			return first;
		}

		private static bool StartsWord(string text, int at) =>
			at == 0 || (char.IsLetterOrDigit(text[at]) && !char.IsLetterOrDigit(text[at - 1]))
			|| (char.IsUpper(text[at]) && char.IsLower(text[at - 1]));

		/// <summary>The same letter, whatever its case or accent: "εναρξη" finds "Έναρξη".</summary>
		private static bool Same(char a, char b)
		{
			if (a == b) return true;
			if (char.IsAscii(a) && char.IsAscii(b)) return char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
			return !char.IsSurrogate(a) && !char.IsSurrogate(b) && CultureInfo.InvariantCulture.CompareInfo.Compare(
				new string(a, 1), new string(b, 1), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;
		}
	}
}
