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
public class TerminalFocusTests
{
	private static InputEvent[] Parse(string sequence, bool reportsFocus)
	{
		var parser = new AnsiInputParser { ReportsFocus = reportsFocus };
		var bytes = Encoding.ASCII.GetBytes(sequence);
		return parser.Parse(bytes, bytes.Length).ToArray();
	}

	[Fact]
	public void AFocusReport_IsFocusWhenAskedFor()
	{
		Assert.Equal(new InputEvent[] { new FocusInputEvent(true) }, Parse("\x1b[I", reportsFocus: true));
		Assert.Equal(new InputEvent[] { new FocusInputEvent(false) }, Parse("\x1b[O", reportsFocus: true));
	}

	[Fact]
	public void ABareCsiI_IsStillTab_WhenFocusWasNotAskedFor()
	{
		var key = Assert.IsType<KeyInputEvent>(Assert.Single(Parse("\x1b[I", reportsFocus: false)));
		Assert.Equal(ConsoleKey.Tab, key.KeyInfo.Key);
	}

	[Fact]
	public void CtrlTab_IsStillAKey_WhileFocusIsReported()
	{
		var key = Assert.IsType<KeyInputEvent>(Assert.Single(Parse("\x1b[1;5I", reportsFocus: true)));
		Assert.Equal(ConsoleKey.Tab, key.KeyInfo.Key);
		Assert.True(key.KeyInfo.Modifiers.HasFlag(ConsoleModifiers.Control));
	}

	[Fact]
	public void AFocusReportBetweenKeys_KeepsTheKeysEitherSide()
	{
		var events = Parse("a\x1b[Ob", reportsFocus: true);
		Assert.Equal(3, events.Length);
		Assert.Equal('a', Assert.IsType<KeyInputEvent>(events[0]).KeyInfo.KeyChar);
		Assert.Equal(new FocusInputEvent(false), events[1]);
		Assert.Equal('b', Assert.IsType<KeyInputEvent>(events[2]).KeyInfo.KeyChar);
	}

	[Fact]
	public void TheWindowSystem_RaisesFocusOnTheUiThread()
	{
		using var driver = new HeadlessConsoleDriver(40, 10);
		var system = new ConsoleWindowSystem(driver);
		system.WireTerminalFocusForTest();

		bool? seen = null;
		system.TerminalFocusChanged += (_, e) => seen = e.Focused;

		driver.SimulateFocusChange(false);
		Assert.Null(seen); // queued, not run on the input thread

		system.DrainPendingUIActionsForTest();
		Assert.False(seen);
	}
}
