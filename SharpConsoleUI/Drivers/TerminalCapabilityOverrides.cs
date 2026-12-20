// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Drivers
{
	/// <summary>
	/// Terminal capabilities the application already knows, supplied instead of measured.
	/// </summary>
	/// <remarks>
	/// <para>
	/// At startup the Unix driver measures three things by writing a test glyph, asking the
	/// terminal where its cursor ended up (<c>ESC[6n</c>) and reading the reply. It is the only
	/// way to learn what a terminal really does with these characters, and getting it wrong
	/// misplaces every wide glyph on the screen.
	/// </para>
	/// <para>
	/// It is also three short bursts of bytes the application never asked to print, and up to
	/// 150ms of waiting each on a terminal that does not answer. An application that already
	/// knows its terminal — a test harness comparing captured output byte for byte, a CI job that
	/// pins <c>TERM</c>, an app with the answer in its own configuration — can say so here.
	/// </para>
	/// <para>
	/// A capability given a value is not probed: nothing is written for it and nothing is waited
	/// on. A capability left <c>null</c> is probed exactly as before, so supplying one value does
	/// not silence the other two. Supply all three and the driver writes nothing at startup.
	/// </para>
	/// <para>
	/// The values are carried rather than merely switched off because the fall-backs are
	/// assumptions, not facts: without a probe the library assumes VS16 widening and ZWJ
	/// ligation are supported and that Unicode 16.0 widths are not. A caller who knows better
	/// states what is true; a caller who knows nothing should leave the probe alone.
	/// </para>
	/// <para>
	/// These are process-wide, like the capabilities they stand in for: a second
	/// <see cref="ConsoleWindowSystem"/> in the same process sees whatever the first one set.
	/// </para>
	/// </remarks>
	/// <param name="VS16Widening">
	/// Whether the terminal widens an emoji followed by VS16 (U+FE0F) to two columns, or
	/// <c>null</c> to probe for it.
	/// </param>
	/// <param name="ZwjLigation">
	/// Whether the terminal draws a ZWJ emoji sequence as one two-column glyph rather than as its
	/// component emoji side by side, or <c>null</c> to probe for it. This is the probe that writes
	/// the family emoji.
	/// </param>
	/// <param name="Unicode16Widths">
	/// Whether the terminal gives two columns to characters Unicode 16.0 newly widened (such as
	/// U+2630), or <c>null</c> to probe for it.
	/// </param>
	/// <param name="KittyGraphics">
	/// Whether the terminal speaks the kitty graphics protocol, or <c>null</c> to probe for it.
	/// Unlike the other three this probe writes no visible glyph, but it is still a query and a
	/// wait, and a caller supplying the rest usually wants this one quiet as well.
	/// </param>
	public sealed record TerminalCapabilityOverrides(
		bool? VS16Widening = null,
		bool? ZwjLigation = null,
		bool? Unicode16Widths = null,
		bool? KittyGraphics = null);
}
