// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Helpers;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// Input as the pseudo console built into Windows delivers it after ESC[?9001h. The values were logged
/// on Windows 11 build 26200, directly and over SSH: arrows, pastes and the mouse used to arrive there
/// as typed characters.
/// </summary>
[Collection(SharpConsoleUI.Tests.Helpers.SharedMouseState.Name)]
public class PassedOnSequenceTests
{
	/// <summary>Each character of a sequence in a report of its own, as Windows wraps it.</summary>
	private static string Wrapped(string sequence) =>
		string.Concat(sequence.Select(c => $"\x1b[0;0;{(int)c};1;0;1_"));

	private static string Typed(int vk, int scan, char c) =>
		$"\x1b[{vk};{scan};{(int)c};1;0;1_\x1b[{vk};{scan};{(int)c};0;0;1_";

	private sealed class Script(string text) : NetConsoleDriver.IConsoleKeySource
	{
		private readonly Queue<char> _left = new(text);

		public bool KeyAvailable => _left.Count > 0;

		public bool TryReadKey(out ConsoleKeyInfo key)
		{
			key = default;
			if (!_left.TryDequeue(out char c)) return false;
			key = new ConsoleKeyInfo(c, ConsoleKey.None, false, false, false);
			return true;
		}
	}

	private static string ReadAll(string arriving)
	{
		var reader = new PassedOnSequenceReader(new Script(arriving));
		var read = new StringBuilder();
		while (reader.KeyAvailable && reader.TryReadFirstKey(out var key))
			read.Append(key.KeyChar);
		return read.ToString();
	}

	[Theory]
	[InlineData("\x1b[A")]
	[InlineData("\x1b[1;5C")]
	[InlineData("\x1bOP")]
	[InlineData("\x1b[15~")]
	[InlineData("\x1b[<0;10;5M")]
	[InlineData("\x1b[<0;10;5m")]
	[InlineData("\x1b" + "a")]
	[InlineData("\x1b")]
	public void AWrappedSequence_IsUnwrapped_AndWhatFollowsIsLeftAlone(string sequence)
	{
		string typed = Typed(219, 26, '[');

		Assert.Equal(sequence, ReadAll(Wrapped(sequence)));
		Assert.Equal(sequence + typed, ReadAll(Wrapped(sequence) + typed));
		Assert.Equal(sequence + sequence, ReadAll(Wrapped(sequence) + Wrapped(sequence)));
	}

	/// <summary>
	/// The window menu of conhost pastes the markers with a key up for each character as well.
	/// </summary>
	[Fact]
	public void MarkersThatComeWithKeyUps_FrameThePasteToo()
	{
		static string DownAndUp(string sequence) =>
			string.Concat(sequence.Select(c => $"\x1b[0;0;{(int)c};1;0;1_\x1b[0;0;{(int)c};0;0;1_"));

		string arriving = DownAndUp("\x1b[200~") + Typed(65, 30, 'a') + Typed(66, 48, 'b') + DownAndUp("\x1b[201~");
		var reader = new PassedOnSequenceReader(new Script(arriving));
		reader.TryReadKey(out var escape);
		reader.TryReadKey(out var bracket);

		Assert.Equal("\x1b[", $"{escape.KeyChar}{bracket.KeyChar}");
		Assert.Equal("200~", NetConsoleDriver.ReadAnsiSequence(reader, []));
		Assert.Equal("ab", NetConsoleDriver.ReadBracketedPastePayload(reader));
	}

	[Theory]
	[InlineData("\x1b[27;1;27;1;0;1_\x1b[27;1;27;0;0;1_")]    // Escape
	[InlineData("\x1b[38;72;0;1;256;1_\x1b[38;72;0;0;256;1_")] // Up, from a terminal that speaks the mode
	[InlineData("\x1b[0;0;233;1;0;1_\x1b[0;0;233;0;0;1_")]     // a letter the layout does not have
	[InlineData("\x1b[A")]
	[InlineData("\x1b[200~ab\x1b[201~")]
	[InlineData("\x1b\x1b")]
	[InlineData("a[0;0;27;1;0;1_")]
	public void EverythingElse_ArrivesAsItWas(string arriving)
	{
		Assert.Equal(arriving, ReadAll(arriving));
	}

	[Fact]
	public void AWrappedMouseReport_IsDecodedAsAMousePress()
	{
		var reader = new PassedOnSequenceReader(new Script(Wrapped("\x1b[<0;10;5M")));
		var keys = new List<ConsoleKeyInfo>();
		for (int i = 0; i < 2 && reader.TryReadKey(out var key); i++) keys.Add(key);
		NetConsoleDriver.ReadAnsiSequence(reader, keys);

		try
		{
			SequenceHelper.GetMouse(keys.ToArray(), out var flags, out var at, (_, _) => { });
			Assert.Contains(MouseFlags.Button1Pressed, flags);
			Assert.Equal(new System.Drawing.Point(9, 4), at);
		}
		finally
		{
			SequenceHelper.Reset();
		}
	}

	/// <summary>
	/// A character the keyboard cannot type is entered as Alt with numpad digits, and arrives when Alt
	/// is let go. An emoji is two of them.
	/// </summary>
	[Fact]
	public void APastedEmoji_ArrivesOnTheReleaseOfAlt()
	{
		static string AltCode(int code) =>
			"\x1b[18;56;0;1;2;1_\x1b[102;77;0;1;2;1_\x1b[102;77;0;0;2;1_" + $"\x1b[18;56;{code};0;0;1_";

		string arriving = Typed(65, 30, 'a') + AltCode(55357) + AltCode(56832) + Typed(66, 48, 'b')
			+ Wrapped("\x1b[201~");

		Assert.Equal("a\U0001F600b",
			NetConsoleDriver.ReadBracketedPastePayload(new PassedOnSequenceReader(new Script(arriving))));
	}

	[Fact]
	public void APasteOfKeyReports_BetweenWrappedMarkers_IsTheTextThatWasPasted()
	{
		string arriving = Wrapped("\x1b[200~")
			+ Typed(65, 30, 'a')
			+ "\x1b[16;42;0;1;16;1_" + Typed(0, 0, 'é') + "\x1b[16;42;0;0;0;1_"
			+ Typed(189, 12, '_')
			+ Typed(13, 28, '\r')
			+ Wrapped("\x1b[201~")
			+ Typed(66, 48, 'b');
		var reader = new PassedOnSequenceReader(new Script(arriving));
		var start = new List<ConsoleKeyInfo>();
		reader.TryReadKey(out _);
		reader.TryReadKey(out _);
		Assert.Equal("200~", NetConsoleDriver.ReadAnsiSequence(reader, start));

		Assert.Equal("aé_\r", NetConsoleDriver.ReadBracketedPastePayload(reader));

		Assert.True(reader.TryReadKey(out var next));
		Assert.Equal('\x1b', next.KeyChar); // the b typed afterwards is still there
	}
}
