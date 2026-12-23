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
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Shows one control in a real window on a headless driver, and drives it with the reports a terminal
/// sends: a drag frame restates the held button beside the motion flag.
/// </summary>
public abstract class ControlAuditBase
{
	protected ConsoleWindowSystem System { get; private set; } = null!;
	protected HeadlessConsoleDriver Driver { get; private set; } = null!;
	protected Window Window { get; private set; } = null!;

	protected void Show(IWindowControl control, int width = 40, int height = 12)
	{
		Driver = new HeadlessConsoleDriver(width, height);
		System = new ConsoleWindowSystem(Driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
		Window = new WindowBuilder(System).Frameless().WithSize(width, height).AtPosition(0, 0).AddControl(control).Build();
		System.AddWindow(Window);
		Render();
		Window.FocusManager.SetFocus(control as SharpConsoleUI.Controls.IFocusableControl, FocusReason.Programmatic);
		Render();
	}

	protected void Render() => System.Render.UpdateDisplay();

	protected string[] Screen()
	{
		Window.Invalidate(Invalidation.Relayout);
		Render();
		return Driver.CaptureComposed()!.ToLines().Select(line => line.TrimEnd()).ToArray();
	}

	protected void Mouse(int x, int y, params MouseFlags[] flags) => System.Input.InjectMouseEvent(flags.ToList(), new Point(x, y));
	protected void Press(int x, int y) => Mouse(x, y, MouseFlags.Button1Pressed);
	protected void Release(int x, int y) => Mouse(x, y, MouseFlags.Button1Released);
	protected void Drag(int x, int y) => Mouse(x, y, MouseFlags.ReportMousePosition, MouseFlags.Button1Pressed);
	protected void Click(int x, int y) { Press(x, y); Release(x, y); }

	protected void Key(ConsoleKey key, char character = '\0', bool shift = false, bool control = false)
	{
		System.InputStateService.EnqueueKey(new ConsoleKeyInfo(character, key, shift, false, control));
		System.Input.ProcessInput();
	}

	protected void Type(string text)
	{
		foreach (char c in text) Key(char.IsAsciiLetter(c) ? (ConsoleKey)char.ToUpperInvariant(c) : 0, c);
	}
}
