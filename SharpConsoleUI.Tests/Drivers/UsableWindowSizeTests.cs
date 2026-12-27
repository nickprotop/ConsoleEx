// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Charlie
// Email: linux-charlie@ogmaintelligence.ai
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers.Input;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// A terminal that does not know its size must not decide the size of the screen buffer.
/// </summary>
public class UsableWindowSizeTests
{
	[Theory]
	[InlineData(80, -1)] // TERM=dumb: the terminfo entry has columns and no lines
	[InlineData(-1, -1)] // TERM=linux: it has neither
	[InlineData(0, 0)]   // no TERM at all
	public void AnUnknownDimension_IsReplacedByTheFallback(int width, int height)
	{
		var size = TerminalRawMode.UsableWindowSize(width, height);

		Assert.Equal((SystemDefaults.FallbackTerminalWidth, SystemDefaults.FallbackTerminalHeight, true), size);
	}

	[Fact]
	public void AKnownDimension_IsKeptWhenTheOtherIsUnknown()
	{
		var size = TerminalRawMode.UsableWindowSize(132, 0);

		Assert.Equal((132, SystemDefaults.FallbackTerminalHeight, true), size);
	}

	[Theory]
	[InlineData(120, 40)]
	[InlineData(1, 1)]
	public void AKnownSize_PassesThrough(int width, int height)
	{
		Assert.Equal((width, height, false), TerminalRawMode.UsableWindowSize(width, height));
	}
}
