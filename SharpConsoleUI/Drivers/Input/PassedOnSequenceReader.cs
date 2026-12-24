// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Drivers.Input;

/// <summary>
/// Reads the Windows console and unwraps the escape sequences it merely passed on.
/// </summary>
/// <remarks>
/// <para>
/// Once win32-input-mode is asked for, the pseudo console built into Windows reports everything that
/// way, including an arrow, a paste marker or a mouse report it received as a plain escape sequence. It
/// wraps each character of the sequence in a report of its own, so Up arrives as three reports: ESC, [
/// and A. That is every terminal without win32-input-mode behind that pseudo console, SSH into Windows
/// among them.
/// </para>
/// <para>
/// Such a report has neither a virtual key nor a scan code. A typed Escape has both, so a wrapped
/// character 27 always begins a passed-on sequence. A letter the keyboard layout does not have is
/// reported without them as well, but never as character 27.
/// </para>
/// </remarks>
internal sealed class PassedOnSequenceReader : NetConsoleDriver.IConsoleKeySource
{
	private const char Escape = '\x1b';
	private const int ReportFields = 6;

	private readonly NetConsoleDriver.IConsoleKeySource _console;

	/// <summary>Read from the console, not yet handed on.</summary>
	private readonly Queue<ConsoleKeyInfo> _pending = new();

	internal PassedOnSequenceReader(NetConsoleDriver.IConsoleKeySource console) => _console = console;

	/// <inheritdoc/>
	public bool KeyAvailable => _pending.Count > 0 || _console.KeyAvailable;

	/// <inheritdoc/>
	public bool TryReadKey(out ConsoleKeyInfo key)
	{
		if (_pending.TryDequeue(out key)) return true;
		if (!_console.TryReadKey(out key)) return false;
		if (key.KeyChar == Escape) Unwrap();
		return true;
	}

	/// <summary>
	/// Reads the first key of whatever comes next. An Escape with nothing behind it is the Escape key,
	/// and is not held back to see whether more follows.
	/// </summary>
	internal bool TryReadFirstKey(out ConsoleKeyInfo key)
	{
		if (_pending.TryDequeue(out key)) return true;
		if (!_console.TryReadKey(out key)) return false;
		if (key.KeyChar == Escape && _console.KeyAvailable) Unwrap();
		return true;
	}

	/// <summary>
	/// Called with an ESC just read. Queues what follows it: the rest of the passed-on sequence, or
	/// exactly what was there if the ESC did not begin a wrapped one.
	/// </summary>
	private void Unwrap()
	{
		var report = new List<ConsoleKeyInfo>();
		if (ReadReport(report, out _) != Escape)
		{
			Queue(report);
			return;
		}

		// The ESC the caller holds stands for the wrapped one.
		report.Clear();
		var sequence = new List<char>();
		while (!IsComplete(sequence) && _console.TryReadKey(out var next))
		{
			bool isKeyUp = false;
			char? wrapped = next.KeyChar == Escape ? ReadReport(report, out isKeyUp) : null;
			if (isKeyUp)
			{
				report.Clear();
				continue;
			}
			if (wrapped is null)
			{
				// Something else came in between. It keeps its place after the characters so far.
				report.Insert(0, next);
				break;
			}

			sequence.Add(wrapped.Value);
			report.Clear();
		}

		foreach (char c in sequence)
			_pending.Enqueue(new ConsoleKeyInfo(c, ConsoleKey.None, false, false, false));
		Queue(report);
	}

	private void Queue(List<ConsoleKeyInfo> keys)
	{
		foreach (var key in keys) _pending.Enqueue(key);
	}

	/// <summary>
	/// Reads what follows an ESC into <paramref name="read"/>. Returns the character if it is a report
	/// of a passed-on one, and null if it is anything else.
	/// </summary>
	/// <param name="read">Receives the keys read.</param>
	/// <param name="isKeyUp">
	/// True for the release of such a character. The window menu of conhost sends one after each press.
	/// </param>
	private char? ReadReport(List<ConsoleKeyInfo> read, out bool isKeyUp)
	{
		isKeyUp = false;
		if (!_console.TryReadKey(out var bracket)) return null;
		read.Add(bracket);
		if (bracket.KeyChar != '[') return null;

		string report = NetConsoleDriver.ReadAnsiSequence(_console, read);
		if (!report.EndsWith('_')) return null;

		// Vk;Sc;Uc;Kd;Cs;Rc
		var fields = report[..^1].Split(';');
		if (fields.Length != ReportFields || fields[0] != "0" || fields[1] != "0"
			|| !ushort.TryParse(fields[2], out ushort character) || character == 0)
			return null;

		isKeyUp = fields[3] == "0";
		return isKeyUp ? null : (char)character;
	}

	/// <summary>Whether the characters after an ESC make a whole sequence.</summary>
	private static bool IsComplete(List<char> sequence) => sequence.Count switch
	{
		0 => false,
		1 => sequence[0] is not ('[' or 'O'),       // ESC and a key is Alt with that key
		>= NetConsoleDriver.MaxAnsiSequenceChars => true,
		_ => sequence[^1] is >= '@' and <= '~',
	};
}
