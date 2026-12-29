// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Generic;
using System.Text;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using Xunit;

namespace SharpConsoleUI.Tests.Helpers;

/// <summary>
/// An application that already knows its terminal can say so instead of being measured.
///
/// <para>Probing writes three DSR queries to the terminal and waits up to 150ms for each reply.
/// The bytes are visible to anything reading the stream (a PTY harness sees them as output the
/// app never meant to print) and the waits are startup latency on a terminal that stays quiet.
/// A caller that supplies a capability suppresses that capability's probe: nothing is written
/// for it and nothing is waited on.</para>
///
/// <para>The values are carried rather than switched off, because the fallbacks are assumptions
/// (VS16 and ZWJ default to true, Unicode 16.0 to false). A caller who knows better states the
/// truth; a caller who supplies nothing is probed exactly as before.</para>
/// </summary>
[Collection("EnvSerial")] // shares the static state of TerminalCapabilities
public class TerminalCapabilityOverrideTests
{
	/// <summary>The ZWJ probe's test glyph: the family emoji, man-woman-girl-boy joined by ZWJ.</summary>
	private const string FamilySequence =
		"\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466";

	/// <summary>Records what probing wrote, and answers every read with "nothing there".</summary>
	private sealed class SilentTerminal
	{
		private readonly StringBuilder _written = new();

		public int Reads { get; private set; }

		public string Written => _written.ToString();

		public void Write(string text) => _written.Append(text);

		public int ReadByte()
		{
			Reads++;
			return -1;
		}
	}

	[Fact]
	public void SupplyingEveryCapability_WritesNothingAndReadsNothing()
	{
		TerminalCapabilities.Reset();
		var term = new SilentTerminal();

		TerminalCapabilities.Probe(
			write: term.Write,
			readByte: term.ReadByte,
			overrides: new TerminalCapabilityOverrides(
				VS16Widening: false,
				ZwjLigation: false,
				Unicode16Widths: true,
				KittyGraphics: false));

		Assert.Equal(string.Empty, term.Written);
		Assert.Equal(0, term.Reads);

		// The supplied values are what the library now believes.
		Assert.False(TerminalCapabilities.SupportsVS16Widening);
		Assert.False(TerminalCapabilities.SupportsZwjLigation);
		Assert.True(TerminalCapabilities.SupportsUnicode16Widths);

		TerminalCapabilities.Reset();
	}

	[Fact]
	public void SupplyingOneCapability_SuppressesOnlyItsOwnProbe()
	{
		TerminalCapabilities.Reset();
		var term = new SilentTerminal();

		// Only the ZWJ family-emoji probe is suppressed; the other two still run.
		TerminalCapabilities.Probe(
			write: term.Write,
			readByte: term.ReadByte,
			overrides: new TerminalCapabilityOverrides(ZwjLigation: true));

		// The family sequence is what the ZWJ probe writes; absent, so that probe never ran.
		Assert.DoesNotContain(FamilySequence, term.Written);
		Assert.Contains("\u270C", term.Written);         // VS16 probe still written
		Assert.Contains("\u2630", term.Written);         // Unicode 16.0 probe still written
		Assert.True(TerminalCapabilities.SupportsZwjLigation);

		TerminalCapabilities.Reset();
	}

	[Fact]
	public void SupplyingNothing_ProbesExactlyAsBefore()
	{
		TerminalCapabilities.Reset();
		var term = new SilentTerminal();

		TerminalCapabilities.Probe(write: term.Write, readByte: term.ReadByte, overrides: null);

		Assert.Contains("\u270C", term.Written);         // VS16
		Assert.Contains(FamilySequence, term.Written);   // ZWJ ligation
		Assert.Contains("\u2630", term.Written);         // Unicode 16.0

		TerminalCapabilities.Reset();
	}

	[Fact]
	public void Reset_clearsZwjLigationToo()
	{
		// Reset missed this field, so a test that set it leaked into the next one.
		TerminalCapabilities.Probe(
			write: _ => { },
			readByte: () => -1,
			overrides: new TerminalCapabilityOverrides(ZwjLigation: false));
		Assert.False(TerminalCapabilities.SupportsZwjLigation);

		TerminalCapabilities.Reset();

		Assert.True(TerminalCapabilities.SupportsZwjLigation);   // back to the default assumption
	}

	[Fact]
	public void DriverOptions_CarryTheOverrides()
	{
		var options = new NetConsoleDriverOptions
		{
			Capabilities = new TerminalCapabilityOverrides(VS16Widening: true)
		};

		Assert.NotNull(options.Capabilities);
		Assert.True(options.Capabilities!.VS16Widening);
		Assert.Null(options.Capabilities.ZwjLigation);
		Assert.Null(options.Capabilities.Unicode16Widths);

		// Default is "probe everything", exactly as before.
		Assert.Null(new NetConsoleDriverOptions().Capabilities);
	}
}
