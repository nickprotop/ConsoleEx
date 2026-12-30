// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;

namespace SharpConsoleUI.Drivers.Input
{
	/// <summary>
	/// Base type for parsed input events from raw stdin byte streams.
	/// </summary>
	internal abstract record InputEvent;

	/// <summary>
	/// A keyboard input event parsed from raw ANSI byte sequences.
	/// </summary>
	internal record KeyInputEvent(ConsoleKeyInfo KeyInfo, KeyPhase Phase = KeyPhase.Legacy) : InputEvent;

	internal enum KeyPhase { Legacy, Down, Repeat, Up }

	/// <summary>
	/// A mouse input event parsed from SGR or X10 ANSI mouse sequences.
	/// </summary>
	internal record MouseInputEvent(List<MouseFlags> Flags, Point Position) : InputEvent;

	/// <summary>
	/// An unrecognized byte sequence that could not be parsed.
	/// </summary>
	internal record UnknownSequenceEvent(byte[] Data) : InputEvent;

	/// <summary>A focus report from the terminal (<c>ESC [ I</c> in, <c>ESC [ O</c> out).</summary>
	internal record FocusInputEvent(bool Focused) : InputEvent;

	/// <summary>A bracketed-paste block delivered atomically (content between ESC[200~ and ESC[201~).</summary>
	internal record PasteInputEvent(string Text) : InputEvent;
}
