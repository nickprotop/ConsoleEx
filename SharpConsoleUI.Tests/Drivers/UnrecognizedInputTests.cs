// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// A sequence the parser cannot decode reaches <see cref="IConsoleDriver.UnrecognizedInput"/> rather
/// than vanishing, and the kitty keyboard protocol can be asked for.
/// </summary>
public class UnrecognizedInputTests
{
	private sealed record Read(List<ConsoleKeyInfo> Keys, List<string> Unknown);

	/// <summary>Runs the real Unix reader over <paramref name="input"/> until the stream ends.</summary>
	private static Read ReadAll(string input)
	{
		var keys = new List<ConsoleKeyInfo>();
		var unknown = new List<string>();
		using var stream = new MemoryStream(Encoding.Latin1.GetBytes(input));
		using var reader = new UnixStdinReader(stream, new AnsiInputParser());
		reader.ReadLoop(CancellationToken.None,
			onKey: keys.Add,
			onMouse: (_, _) => { },
			onPaste: _ => { },
			continuousButtonPressedHandler: (_, _) => { },
			onUnknown: bytes => unknown.Add(Encoding.Latin1.GetString(bytes)));
		return new Read(keys, unknown);
	}

	[Fact]
	public void An_undecodable_sequence_is_handed_on_with_its_bytes()
	{
		// A focus-out report and a device-attributes reply: the parser decodes neither.
		var read = ReadAll("a\x1b[Ob\x1b[?62;4c");

		Assert.Equal(new[] { "\x1b[O", "\x1b[?62;4c" }, read.Unknown);
		Assert.Equal("ab", string.Concat(read.Keys.ConvertAll(k => k.KeyChar)));
	}

	[Fact]
	public void What_the_parser_decodes_is_not_handed_on()
	{
		var read = ReadAll("x\x1b[13;5u\x1b[A");

		Assert.Empty(read.Unknown);
		Assert.Equal(3, read.Keys.Count);
		Assert.Equal(ConsoleKey.Enter, read.Keys[1].Key);
		Assert.True(read.Keys[1].Modifiers.HasFlag(ConsoleModifiers.Control));
	}

	[Fact]
	public void A_reader_with_no_handler_still_drops_them_quietly()
	{
		using var stream = new MemoryStream(Encoding.Latin1.GetBytes("\x1b[O"));
		using var reader = new UnixStdinReader(stream, new AnsiInputParser());
		reader.ReadLoop(CancellationToken.None, _ => { }, (_, _) => { }, _ => { }, (_, _) => { });
	}

	[Fact]
	public void The_headless_driver_raises_it_for_tests()
	{
		var driver = new HeadlessConsoleDriver(20, 5);
		UnrecognizedInputEventArgs? seen = null;
		driver.UnrecognizedInput += (_, e) => seen = e;

		driver.SimulateUnrecognizedInput("\x1b[?62;4c");

		Assert.NotNull(seen);
		Assert.Equal("\x1b[?62;4c", seen!.Text);
		Assert.Equal(0x1b, seen.Data[0]);
	}

	[Fact]
	public void The_kitty_keyboard_protocol_is_off_unless_asked_for()
	{
		var options = new NetConsoleDriverOptions();

		Assert.False(options.KittyKeyboard);
		Assert.Null(options.KeyboardEnableSequence);
		Assert.Null(options.KeyboardDisableSequence);
	}

	[Fact]
	public void Asking_for_it_pushes_level_one_and_pops_it()
	{
		var options = new NetConsoleDriverOptions { KittyKeyboard = true };

		Assert.Equal("\x1b[>1u", options.KeyboardEnableSequence);
		Assert.Equal("\x1b[<u", options.KeyboardDisableSequence);
	}

	[Theory]
	[InlineData("\x1b[13;5u", ConsoleKey.Enter, ConsoleModifiers.Control)]
	[InlineData("\x1b[13;2u", ConsoleKey.Enter, ConsoleModifiers.Shift)]
	[InlineData("\x1b[105;5u", ConsoleKey.I, ConsoleModifiers.Control)]
	[InlineData("\x1b[104;5u", ConsoleKey.H, ConsoleModifiers.Control)]
	[InlineData("\x1b[27u", ConsoleKey.Escape, (ConsoleModifiers)0)]
	public void Keys_the_legacy_encoding_merges_arrive_apart_under_it(string sequence, ConsoleKey key, ConsoleModifiers modifiers)
	{
		var read = ReadAll(sequence);

		Assert.Empty(read.Unknown);
		var only = Assert.Single(read.Keys);
		Assert.Equal(key, only.Key);
		Assert.Equal(modifiers, only.Modifiers);
	}
}
