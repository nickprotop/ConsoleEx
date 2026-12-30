// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace SharpConsoleUI.Drivers.Input;

/// <summary>What a key reported as <c>CSI code ; modifiers ; text u</c> is, and what it types.</summary>
/// <remarks>
/// The code names the key without Shift or Caps Lock, so it isn't what the user typed: only the keyboard
/// layout knows that, and the terminal sends it as the text. Keys that have no character, such as the
/// keypad's arrows, have numbers from a private range that must never be typed.
/// </remarks>
internal static class KittyKey
{
	private const int CapsLockModifier = 64;
	private const int FirstLockKey = 57358;
	private const int LastLockKey = 57360;
	private const int FirstModifierKey = 57441;
	private const int LastModifierKey = 57454;
	private const int FirstFunctionalKey = 57344;
	private const int LastFunctionalKey = 63743;
	private const int KeypadEnter = 57414;

	/// <summary>Shift, Control, Caps Lock and the like, which do nothing on their own.</summary>
	internal static bool IsModifierOrLock(int code) =>
		code is (>= FirstLockKey and <= LastLockKey) or (>= FirstModifierKey and <= LastModifierKey);

	/// <summary>A key with a private number, or none at all. The number isn't a character.</summary>
	internal static bool HasNoCharacter(int code) => code is <= 0 or (>= FirstFunctionalKey and <= LastFunctionalKey);

	/// <summary>The keypad's Enter is Enter. Any other key stays as it is.</summary>
	internal static int WithoutKeypadEnter(int code) => code == KeypadEnter ? '\r' : code;

	/// <summary>The key a keypad key stands for while Num Lock is off, or null for any other key.</summary>
	internal static ConsoleKey? KeypadNavigation(int code) => code switch
	{
		57417 => ConsoleKey.LeftArrow,
		57418 => ConsoleKey.RightArrow,
		57419 => ConsoleKey.UpArrow,
		57420 => ConsoleKey.DownArrow,
		57421 => ConsoleKey.PageUp,
		57422 => ConsoleKey.PageDown,
		57423 => ConsoleKey.Home,
		57424 => ConsoleKey.End,
		57425 => ConsoleKey.Insert,
		57426 => ConsoleKey.Delete,
		_ => null
	};

	/// <summary>The text the terminal says the key typed, or an empty string when it doesn't say.</summary>
	/// <param name="parameters">The sequence's parameters, with their sub-parameters.</param>
	internal static string TypedText(string parameters)
	{
		var fields = parameters.Split(';');
		if (fields.Length < 3 || fields[2].Length == 0) return string.Empty;

		var text = new StringBuilder();
		foreach (var part in fields[2].Split(':'))
		{
			if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int code)
				&& Rune.TryCreate(code, out var rune) && !Rune.IsControl(rune))
				text.Append(rune.ToString());
		}
		return text.ToString();
	}

	/// <summary>The character of a letter key when the terminal sends no text: Shift and Caps Lock make a capital, both together don't.</summary>
	/// <param name="code">The key, without Shift.</param>
	/// <param name="modifiers">The modifier field of the sequence.</param>
	/// <param name="shift">Whether Shift is down.</param>
	/// <param name="command">Whether Control or Alt is down. Caps Lock doesn't change those.</param>
	internal static int WithCapital(int code, string modifiers, bool shift, bool command)
	{
		bool capsLock = !command && int.TryParse(modifiers, out int value) && ((value - 1) & CapsLockModifier) != 0;
		return shift != capsLock && Rune.TryCreate(code, out var rune) && Rune.IsLower(rune)
			? Rune.ToUpperInvariant(rune).Value
			: code;
	}
}
