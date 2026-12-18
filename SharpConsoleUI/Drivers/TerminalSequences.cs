// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;

namespace SharpConsoleUI.Drivers
{
	/// <summary>
	/// Builds the terminal sequences behind the driver's typed calls, kept apart so they can be
	/// tested without a terminal.
	/// </summary>
	internal static class TerminalSequences
	{
		/// <summary>Saves the window title on the terminal's title stack (XTWINOPS 22;2).</summary>
		public const string PushTitle = "\x1b[22;2t";

		/// <summary>Restores the window title from the terminal's title stack (XTWINOPS 23;2).</summary>
		public const string PopTitle = "\x1b[23;2t";

		/// <summary>Longest title written; a terminal truncates far sooner.</summary>
		public const int MaxTitleLength = 1024;

		/// <summary>Longest pointer name accepted; CSS names are far shorter.</summary>
		public const int MaxPointerNameLength = 64;

		/// <summary>
		/// OSC 2 with <paramref name="title"/>, its control characters removed so it cannot end the
		/// sequence early or start another.
		/// </summary>
		public static string Title(string title)
		{
			var sb = new StringBuilder(title.Length + 8);
			sb.Append("\x1b]2;");
			int kept = 0;
			foreach (char c in title)
			{
				if (kept >= MaxTitleLength) break;
				if (char.IsControl(c)) continue; // C0, DEL and C1, which includes ST and BEL
				sb.Append(c);
				kept++;
			}
			sb.Append("\x1b\\");
			return sb.ToString();
		}

		/// <summary>
		/// OSC 22 naming <paramref name="shape"/>, the reset form for <c>null</c>, or <c>null</c> when
		/// the name is not a plain CSS cursor name.
		/// </summary>
		public static string? PointerShape(string? shape)
		{
			if (shape == null) return "\x1b]22;\x1b\\";
			if (shape.Length == 0 || shape.Length > MaxPointerNameLength) return null;
			foreach (char c in shape)
			{
				bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-';
				if (!ok) return null;
			}
			return "\x1b]22;" + shape + "\x1b\\";
		}
	}
}
