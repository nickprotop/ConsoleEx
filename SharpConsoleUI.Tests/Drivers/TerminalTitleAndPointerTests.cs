// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.IO;
using System.Linq;
using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using Xunit;
using Color = SharpConsoleUI.Color;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// Focus reports (DEC mode 1004), and the sequences behind the driver's typed terminal calls:
/// the window title, the pointer shape and synchronized frames.
/// </summary>
public class TerminalTitleAndPointerTests
{
	[Fact]
	public void ATitle_LosesItsControlCharacters()
	{
		string sequence = TerminalSequences.Title("a\u001b]0;evil\u0007b\u009cc");
		Assert.Equal("\x1b]2;a]0;evilbc\x1b\\", sequence);
	}

	[Fact]
	public void ATitle_IsCapped()
	{
		string sequence = TerminalSequences.Title(new string('x', TerminalSequences.MaxTitleLength + 50));
		Assert.Equal(TerminalSequences.MaxTitleLength + "\x1b]2;".Length + "\x1b\\".Length, sequence.Length);
	}

	[Theory]
	[InlineData("pointer", "\x1b]22;pointer\x1b\\")]
	[InlineData("ew-resize", "\x1b]22;ew-resize\x1b\\")]
	[InlineData(null, "\x1b]22;\x1b\\")]
	public void APointerName_IsWritten(string? shape, string expected)
	{
		Assert.Equal(expected, TerminalSequences.PointerShape(shape));
	}

	[Theory]
	[InlineData("")]
	[InlineData("Pointer")]
	[InlineData("pointer\x1b\\\x1b[2J")]
	[InlineData("a b")]
	public void APointerNameThatIsNotACssName_IsRefused(string shape)
	{
		Assert.Null(TerminalSequences.PointerShape(shape));
	}
}
