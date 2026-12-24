// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Helpers;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>When a resized terminal is painted once more in full.</summary>
public class ResizeWatchTests
{
	private const int Settle = SystemDefaults.ResizeSettleMs;
	/// <summary>A new one each time, as the driver gets it.</summary>
	private static Size Usual => new(100, 30);

	[Fact]
	public void AnUndisturbedTerminal_IsNeverRepainted()
	{
		var watch = new ResizeWatch(Usual);
		Assert.False(watch.IsNewSize(Usual, 0));
		Assert.False(watch.HasSettled(Settle * 10));
	}

	[Fact]
	public void ASizeThatCameBackBetweenTwoLooks_IsStillRepainted()
	{
		var watch = new ResizeWatch(Usual);
		watch.Signal();

		Assert.False(watch.IsNewSize(Usual, 0));
		Assert.False(watch.HasSettled(Settle - 1));
		Assert.True(watch.HasSettled(Settle));
		Assert.False(watch.HasSettled(Settle * 2)); // once
	}

	[Fact]
	public void TheRepaintWaitsForTheLastOfSeveralResizes()
	{
		var watch = new ResizeWatch(Usual);
		Assert.True(watch.IsNewSize(new Size(80, 24), 0));
		Assert.True(watch.IsNewSize(new Size(90, 24), Settle - 1));

		Assert.False(watch.HasSettled(Settle));
		Assert.True(watch.HasSettled(Settle * 2));
	}
}
