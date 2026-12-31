// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Highlighting
{
	/// <summary>
	/// What code is drawn on: the palette of a theme, and the background.
	/// </summary>
	/// <remarks>
	/// The highlighters are shared by the whole program, and what they are asked for is not: two editors may
	/// have different backgrounds, and two window systems different themes. So whoever draws the code says it
	/// with each call, and the highlighter finds it in <see cref="Current"/>, also behind a wrapper of the
	/// application that knows nothing of it.
	/// </remarks>
	internal sealed record CodeSurface(SyntaxPalette Palette, Color Background)
	{
		[ThreadStatic] private static CodeSurface? _current;

		/// <summary>The surface of the call that is running on this thread, or null when the caller named none.</summary>
		public static CodeSurface? Current => _current;

		/// <summary>The surface for code in a window with this theme, or null without one.</summary>
		public static CodeSurface? For(ITheme? theme) =>
			theme == null ? null : new CodeSurface(SyntaxPalette.For(theme), theme.WindowBackgroundColor);

		/// <summary>Tokenizes one line for a surface, or as the highlighter does it on its own when there is none.</summary>
		public static (IReadOnlyList<SyntaxToken> Tokens, SyntaxLineState EndState) Tokenize(
			CodeSurface? surface, ISyntaxHighlighter highlighter, string line, int lineIndex, SyntaxLineState startState)
		{
			var before = _current;
			_current = surface;
			try
			{
				return highlighter.Tokenize(line, lineIndex, startState);
			}
			finally
			{
				_current = before;
			}
		}

		/// <summary>
		/// The color to draw a token in on the background that is really there. Only a color that came from
		/// the theme is changed: one that the application chose is its own choice.
		/// </summary>
		public static Color Readable(SyntaxToken token, Color background) => token.FollowsTheme
			? PaletteColors.EnsureContrastRatio(token.ForegroundColor, background, ControlDefaults.SyntaxMinimumContrastRatio)
			: token.ForegroundColor;
	}
}
