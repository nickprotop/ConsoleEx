// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Input;
using SharpConsoleUI.Plugins;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// The parts of the 2026-12 audit's Windows findings that can be decided without a Windows console,
/// and what a plugin that fails to load leaves behind.
/// </summary>
public class AuditPlatformInputTests
{
	[Theory]
	[InlineData(MouseFlags.ButtonShift)]
	[InlineData(MouseFlags.ButtonCtrl)]
	[InlineData(MouseFlags.ButtonShift | MouseFlags.ButtonAlt)]
	public void AModifierPackedIntoTheButton_IsTakenApart(MouseFlags modifiers)
	{
		var flags = MouseGestureRecognizer.SeparateModifiers(new[] { MouseFlags.Button1Pressed | modifiers });

		Assert.Contains(MouseFlags.Button1Pressed, flags);
		Assert.Equal(modifiers, flags.Where(f => f != MouseFlags.Button1Pressed).Aggregate((a, b) => a | b));
	}

	[Fact]
	public void CtrlPressOnAWindowBehind_ActivatesIt()
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(60, 20), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
		var behind = new SharpConsoleUI.Builders.WindowBuilder(system).AtPosition(0, 0).WithSize(20, 5).BuildAndShow();
		new SharpConsoleUI.Builders.WindowBuilder(system).AtPosition(30, 0).WithSize(20, 5).BuildAndShow();

		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.Button1Pressed | MouseFlags.ButtonCtrl }, new Point(5, 2));

		Assert.Same(behind, system.WindowStateService.ActiveWindow);
	}

	[Fact]
	public void ASidewaysWheel_StaysOneFlag()
	{
		var flags = MouseGestureRecognizer.SeparateModifiers(new[] { MouseFlags.WheeledLeft });

		Assert.Equal(new[] { MouseFlags.WheeledLeft }, flags);
	}

	[Theory]
	[InlineData("187;13;43;1;16;1", ConsoleKey.OemPlus)]   // Shift and =, a plus
	[InlineData("189;12;45;1;0;1", ConsoleKey.OemMinus)]
	[InlineData("191;53;0;1;8;1", ConsoleKey.Oem2)]        // Ctrl+/ has no character
	[InlineData("219;26;0;1;8;1", ConsoleKey.Oem4)]        // Ctrl+[
	public void Win32Punctuation_KeepsItsKey(string report, ConsoleKey expected)
	{
		Assert.True(AnsiInputParser.TryDecodeWin32Input(report, out var key));

		Assert.Equal(expected, key?.Key);
	}

	[Fact]
	public void Win32DeadKey_IsNotAKeystrokeYet()
	{
		Assert.True(AnsiInputParser.TryDecodeWin32Input("222;40;0;1;0;1", out var key));

		Assert.Null(key);
	}

	[Theory]
	[InlineData('\b', false)] // Backspace, not Ctrl+H
	[InlineData('\t', false)]
	[InlineData('\r', false)]
	[InlineData('\u0001', true)]
	[InlineData('\u001A', true)]
	[InlineData('a', false)]
	public void OnlyControlLetters_AreReadAsCtrl(char c, bool expected) =>
		Assert.Equal(expected, NetConsoleDriver.IsControlLetter(c));

	[Fact]
	public void APluginThatFailsToLoad_LeavesNothingBehind()
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(40, 10), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false)
		});

		Assert.Throws<InvalidOperationException>(() => system.PluginStateService.LoadPlugin(new BrokenPlugin()));

		Assert.Empty(system.PluginStateService.LoadedPlugins);
		Assert.DoesNotContain("half", system.PluginStateService.RegisteredControlNames);
	}

	private sealed class BrokenPlugin : PluginBase
	{
		public override PluginInfo Info => new("Broken", "1.0", "Test", "Fails half way");
		public override IReadOnlyList<PluginControl> GetControls() =>
			new[] { new PluginControl("half", () => new SharpConsoleUI.Controls.MarkupControl(new List<string>())) };
		public override IReadOnlyList<PluginWindow> GetWindows() => throw new InvalidOperationException("no windows");
	}
}
