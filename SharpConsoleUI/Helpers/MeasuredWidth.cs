// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Parsing;

namespace SharpConsoleUI.Helpers;

/// <summary>
/// The width of one item's text, kept with the item so a control with many of them measures each once.
/// </summary>
/// <remarks>
/// A shared cache has a limit, and a control holding more items than that measured all of them again in
/// every layout. This one compares the text itself, so whoever changes it has nothing to announce.
/// </remarks>
internal struct MeasuredWidth
{
	private string? _text;
	private int _width;
	private int _terminal;

	/// <summary>
	/// What the terminal said about the characters whose width differs between terminals. It is asked at
	/// startup, which can be after an item was first measured.
	/// </summary>
	internal static int Terminal =>
		1 | (TerminalCapabilities.SupportsVS16Widening ? 2 : 0) | (TerminalCapabilities.SupportsUnicode16Widths ? 4 : 0)
		| (TerminalCapabilities.SupportsZwjLigation ? 8 : 0);

	/// <summary>The width of <paramref name="text"/> without its markup.</summary>
	/// <param name="text">The item's text now.</param>
	/// <param name="terminal"><see cref="Terminal"/>, read once by a caller that asks about many items.</param>
	/// <param name="measured">Counts the texts that really were measured. For tests.</param>
	internal int Of(string? text, int terminal, ref int measured)
	{
		if (string.IsNullOrEmpty(text)) return 0;
		if (ReferenceEquals(_text, text) && _terminal == terminal) return _width;

		_width = MarkupParser.StripLength(text);
		_terminal = terminal;
		_text = text;
		measured++;
		return _width;
	}
}
