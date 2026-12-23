// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Helpers
{
	/// <summary>
	/// Moves a caret held as a UTF-16 index by one whole character, so an emoji, which takes two code
	/// units, is never left with one of them.
	/// </summary>
	internal static class CaretStep
	{
		/// <summary>The index one character before <paramref name="index"/>.</summary>
		public static int Back(string text, int index) =>
			index >= 2 && index <= text.Length && char.IsSurrogatePair(text[index - 2], text[index - 1])
				? index - 2
				: Math.Max(0, index - 1);

		/// <summary>The index one character after <paramref name="index"/>.</summary>
		public static int Forward(string text, int index) =>
			index + 1 < text.Length && char.IsSurrogatePair(text[index], text[index + 1])
				? index + 2
				: Math.Min(text.Length, index + 1);

		/// <summary>
		/// Whether <paramref name="next"/> completes the character before <paramref name="index"/>. A terminal
		/// delivers an emoji as two key presses, one for each code unit.
		/// </summary>
		public static bool Completes(string text, int index, char next) =>
			index > 0 && index <= text.Length && char.IsLowSurrogate(next) && char.IsHighSurrogate(text[index - 1]);
	}
}
