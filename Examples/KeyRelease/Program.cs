// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;

const int WindowWidth = 42;
const int WindowHeight = 12;

var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));
var background = new Color(15, 23, 36);
var text = new Color(219, 228, 242);
var activated = new Color(95, 235, 184);
var window = new WindowBuilder(system)
	.WithTitle("Key release")
	.WithSize(WindowWidth, WindowHeight)
	.Centered()
	.WithColors(text, background)
	.WithBorderStyle(BorderStyle.Rounded)
	.Resizable(false)
	.Maximizable(false)
	.Minimizable(false)
	.Build();
window.FocusManager.TrackKeyRelease = true;

var button = new ReleaseButton(window);
var counter = Line("[bold]Clicks: 0[/]");
var count = 0;
button.Click += (_, _) =>
{
	counter.Text = $"[bold]Clicks: {++count}[/]";
	counter.ForegroundColor = activated;
};
window.AddControl(Line(" "));
window.AddControl(button);
window.AddControl(Line(" "));
window.AddControl(counter);
window.AddControl(Line(" "));
window.AddControl(Line("Hold Enter or Space, then release."));
window.AddControl(Line("[dim]Esc to exit[/]"));

window.PreviewKeyPressed += (_, e) =>
{
	if (e.KeyInfo.Key != ConsoleKey.Escape)
		return;

	e.Handled = true;
	system.RequestExit(0);
};
window.OnClosed += (_, _) => system.RequestExit(0);
system.AddWindow(window);
window.FocusManager.SetFocus(button, FocusReason.Keyboard);
system.Run();

MarkupControl Line(string label) => new(new List<string> { label })
{
	HorizontalAlignment = HorizontalAlignment.Center,
	ForegroundColor = text,
	BackgroundColor = background
};

sealed class ReleaseButton : ButtonControl, IInteractiveControl
{
	private const int ReadyWidth = 17;
	private const int PressedWidth = 15;
	private static readonly Color ReadyFace = new(36, 82, 166);
	private static readonly Color ReadyText = new(248, 251, 255);
	private static readonly Color ReadyBorder = new(150, 195, 255);
	private static readonly Color PressedFace = new(255, 195, 88);
	private static readonly Color PressedText = new(35, 29, 21);

	private readonly Window _window;

	/// <summary>Creates a button that waits for key release when the terminal reports it.</summary>
	/// <remarks>Use this custom button for the amber face and narrower border. Native buttons reverse their colours.</remarks>
	/// <param name="window">The owning window whose focus manager tracks the key press.</param>
	internal ReleaseButton(Window window)
	{
		_window = window;
		Text = "[bold]Confirm[/]";
		HorizontalAlignment = HorizontalAlignment.Center;
		ButtonBorder = ButtonBorderStyle.Rounded;
		BorderBackgroundColor = window.BackgroundColor;
		ShowReady();
	}

	/// <inheritdoc/>
	bool IInteractiveControl.WantsKeyRelease => true;

	/// <inheritdoc/>
	bool IInteractiveControl.ProcessKey(ConsoleKeyInfo key)
	{
		if (key.Key is not (ConsoleKey.Enter or ConsoleKey.Spacebar))
			return base.ProcessKey(key);

		// Terminals without release events keep the normal button behavior.
		if (!ReferenceEquals(_window.FocusManager.PressedControl, this))
			return base.ProcessKey(key);

		ShowPressed();
		return true;
	}

	/// <inheritdoc/>
	void IInteractiveControl.ProcessKeyRelease(ConsoleKeyInfo key, bool cancelled)
	{
		ShowReady();
		if (!cancelled)
			base.ProcessKey(key);
	}

	private void ShowPressed()
	{
		FocusedBackgroundColor = PressedFace;
		FocusedForegroundColor = PressedText;
		BorderColor = PressedFace;
		Width = PressedWidth;
	}

	private void ShowReady()
	{
		FocusedBackgroundColor = ReadyFace;
		FocusedForegroundColor = ReadyText;
		BorderColor = ReadyBorder;
		Width = ReadyWidth;
	}
}
