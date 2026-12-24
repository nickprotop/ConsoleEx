// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SharpConsoleUI.Drivers.Input;

/// <summary>
/// Reads keys from the Windows console, many at a time when they are only characters.
/// </summary>
/// <remarks>
/// <see cref="Console.ReadKey(bool)"/> fetches one key per call. In win32-input-mode a paste of 20 KB
/// can arrive as a million characters, and fetching those one by one held up the application for
/// twenty seconds. Characters that carry nothing but themselves are therefore taken in one call. Any
/// other key is left to <see cref="Console.ReadKey(bool)"/>, which knows what to make of it.
/// </remarks>
internal sealed class WindowsConsoleKeySource : NetConsoleDriver.IConsoleKeySource
{
	/// <summary>Most records looked at in one call.</summary>
	private const int BatchSize = 1024;

	internal const ushort KeyEventType = 1;

	private readonly nint _input;
	private readonly int _patienceMs;
	private readonly InputRecord[] _records = new InputRecord[BatchSize];
	private readonly Queue<ConsoleKeyInfo> _read = new();

	/// <param name="input">The console's input handle.</param>
	/// <param name="patienceMs">How long <see cref="TryReadKey"/> waits for the next key.</param>
	internal WindowsConsoleKeySource(nint input, int patienceMs)
	{
		_input = input;
		_patienceMs = patienceMs;
	}

	/// <inheritdoc/>
	public bool KeyAvailable => _read.Count > 0 || Console.KeyAvailable;

	/// <inheritdoc/>
	public bool TryReadKey(out ConsoleKeyInfo key)
	{
		if (_read.TryDequeue(out key)) return true;

		// Wait briefly for the next byte of an in-flight sequence. A bracketed-paste start
		// marker (ESC[200~) can be split across console-input chunks, so we must not conclude
		// the sequence ended the instant KeyAvailable reads false: that split garbled
		// consecutive pastes (issue #42). Bounded, so a genuine lone ESC[ (e.g. Alt+[) and
		// malformed sequences terminate instead of hanging.
		var clock = Stopwatch.StartNew();
		while (clock.ElapsedMilliseconds < _patienceMs)
		{
			if (Console.KeyAvailable)
			{
				if (OperatingSystem.IsWindows()) ReadCharacters();
				if (!_read.TryDequeue(out key)) key = Console.ReadKey(true);
				return true;
			}
			Thread.Sleep(1);
		}
		key = default;
		return false;
	}

	/// <summary>Takes the characters at the head of the console's input, if there are several.</summary>
	private void ReadCharacters()
	{
		if (!PeekConsoleInputW(_input, _records, BatchSize, out uint waiting)) return;

		int characters = CountCharacters(_records.AsSpan(0, (int)waiting));
		if (characters < 2) return;

		if (!ReadConsoleInputW(_input, _records, (uint)characters, out uint taken)) return;
		foreach (ref readonly var record in _records.AsSpan(0, (int)taken))
			_read.Enqueue(new ConsoleKeyInfo((char)record.Character, ConsoleKey.None, false, false, false));
	}

	/// <summary>
	/// How many records from the start are a character and nothing more: pressed once, with no key,
	/// no scan code and no modifier.
	/// </summary>
	internal static int CountCharacters(ReadOnlySpan<InputRecord> records)
	{
		int count = 0;
		while (count < records.Length && records[count] is
			{
				EventType: KeyEventType, KeyDown: not 0, RepeatCount: 1,
				VirtualKey: 0, ScanCode: 0, ControlKeys: 0, Character: not 0
			})
			count++;
		return count;
	}

	/// <summary>INPUT_RECORD, as far as a KEY_EVENT_RECORD goes.</summary>
	[StructLayout(LayoutKind.Explicit, Size = 20)]
	internal struct InputRecord
	{
		[FieldOffset(0)] internal ushort EventType;
		[FieldOffset(4)] internal int KeyDown;
		[FieldOffset(8)] internal ushort RepeatCount;
		[FieldOffset(10)] internal ushort VirtualKey;
		[FieldOffset(12)] internal ushort ScanCode;
		[FieldOffset(14)] internal ushort Character;
		[FieldOffset(16)] internal uint ControlKeys;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool PeekConsoleInputW(nint console, [Out] InputRecord[] records, uint length, out uint read);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool ReadConsoleInputW(nint console, [Out] InputRecord[] records, uint length, out uint read);
}
