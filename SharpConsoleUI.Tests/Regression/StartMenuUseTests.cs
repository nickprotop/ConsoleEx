// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Dialogs;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Panel;
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>The Start menu used with the mouse and the keys: what is lit, and what closes it.</summary>
public class StartMenuUseTests
{
	private readonly HeadlessConsoleDriver _driver = new(110, 40);
	private readonly ConsoleWindowSystem _system;
	private readonly StartMenuElement _start;
	private int _launched;

	public StartMenuUseTests()
	{
		_system = new ConsoleWindowSystem(_driver, new ConsoleWindowSystemOptions(
			PipedInput: new PipedInputOptions(Enabled: false),
			TopPanelConfig: panel => panel.Left(Elements.StatusText("top")),
			BottomPanelConfig: panel => panel.Left(Elements.StartMenu()).Right(Elements.StatusText("bottom"))));
		_start = _system.BottomPanel!.FindElement<StartMenuElement>("startmenu")!;
		_start.RegisterAction("Launcher", () => _launched++, order: 0);
		_system.AddWindow(new WindowBuilder(_system).WithTitle("Work").WithSize(40, 10).AtPosition(60, 2)
			.AddControl(new MarkupControl(["work"])).Build());
		// Two calls right after each other count as one click, also when they come from two tests.
		Assert.True(SpinWait.SpinUntil(() =>
		{
			if (_start.MenuWindow == null) StartMenuDialog.Show(_system, _start);
			return _start.MenuWindow != null;
		}, 5000));
		Render();
	}

	private void Render()
	{
		_system.ProcessOnce();
		_system.Render.UpdateDisplay();
	}

	private void Mouse(Point at, params MouseFlags[] flags)
	{
		_system.Input.InjectMouseEvent(flags.ToList(), at);
		Render();
	}

	private void Key(ConsoleKey key)
	{
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, false));
		_system.Input.ProcessInput();
		Render();
	}

	private Point At(string text)
	{
		var lines = _driver.CaptureComposed()!.ToLines().ToList();
		int y = lines.FindIndex(line => line.Contains(text));
		return new Point(lines[y].IndexOf(text, StringComparison.Ordinal), y);
	}

	private Color Fill(string text)
	{
		var at = At(text);
		return _system.ComposedSurface()[at.X, at.Y].Background;
	}

	[Theory]
	[InlineData(MouseFlags.Button1Pressed, MouseFlags.Button1Released)]
	[InlineData(MouseFlags.Button2Pressed, MouseFlags.Button2Released)]
	[InlineData(MouseFlags.Button3Pressed, MouseFlags.Button3Released)]
	public void AClickOutside_ClosesIt(MouseFlags press, MouseFlags release)
	{
		Mouse(new Point(100, 30), press);
		Mouse(new Point(100, 30), release);
		Assert.Null(_start.MenuWindow);
	}

	[Theory]
	[InlineData(MouseFlags.Button2Pressed)]
	[InlineData(MouseFlags.Button3Pressed)]
	public void APressInside_KeepsIt(MouseFlags button)
	{
		Mouse(At("Settings..."), button);
		Assert.NotNull(_start.MenuWindow);
	}

	[Fact]
	public void Escape_ClosesIt()
	{
		Key(ConsoleKey.Escape);
		Assert.Null(_start.MenuWindow);
	}

	[Fact]
	public void Escape_ClosesIt_AlsoFromAList()
	{
		Key(ConsoleKey.Tab);
		Key(ConsoleKey.DownArrow);
		Key(ConsoleKey.Escape);
		Assert.Null(_start.MenuWindow);
	}

	[Fact]
	public void OnlyTheItemUnderTheMouseIsLit()
	{
		var plain = Fill("Settings...");
		Mouse(At("Change Theme..."), MouseFlags.ReportMousePosition);
		Assert.NotEqual(plain, Fill("Change Theme..."));
		Mouse(At("Launcher"), MouseFlags.ReportMousePosition);
		Assert.Equal(plain, Fill("Change Theme..."));
		Assert.NotEqual(plain, Fill("Launcher"));
	}

	[Fact]
	public void TheKeysGoOnWhereTheMouseWas()
	{
		Mouse(At("Launcher"), MouseFlags.ReportMousePosition);
		Key(ConsoleKey.Enter);
		Assert.Equal(1, _launched);
		Assert.Null(_start.MenuWindow);
	}
}
