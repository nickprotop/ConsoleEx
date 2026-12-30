// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Drivers.Input;

/// <summary>Negotiates release reports for one raw terminal session without reading from stdin on the UI thread.</summary>
internal sealed class KittyKeyboardReporting
{
	private const string Query = "\x1b[?u";
	// Disambiguate escape codes, report event types, report all keys (including Enter and Space),
	// and say what text each key typed, since no key arrives as plain text any more.
	private const string Push = "\x1b[>27u";
	private const string Pop = "\x1b[<u";

	private volatile bool _queried;
	private volatile bool _supported;
	private volatile bool _enabled;

	internal bool Supported => _supported;
	internal bool Enabled => _enabled;

	/// <summary>Applies the focused control's request, probing at most once per session.</summary>
	/// <remarks>Call on the UI thread. A silent terminal stays in its original mode indefinitely.</remarks>
	/// <param name="requested">True while the window and focused control both request releases.</param>
	/// <param name="write">The terminal writer used for querying, pushing and restoring the keyboard flags.</param>
	internal void Update(bool requested, Action<string> write)
	{
		if (requested == _enabled) return;
		if (requested && !_supported)
		{
			if (!_queried)
			{
				_queried = true;
				write(Query);
			}
			return;
		}

		_enabled = requested;
		write(requested ? Push : Pop);
	}

	/// <summary>Consumes the numeric flags in a reply to our keyboard query.</summary>
	/// <remarks>Run on the input thread for CSI ? flags u only. Leave unrelated replies to the application.</remarks>
	/// <param name="flags">The decimal flags, including zero when no options were previously enabled.</param>
	internal bool AcceptReply(string flags)
	{
		if (!_queried || _supported || !uint.TryParse(flags, out _)) return false;
		_supported = true;
		return true;
	}
}
