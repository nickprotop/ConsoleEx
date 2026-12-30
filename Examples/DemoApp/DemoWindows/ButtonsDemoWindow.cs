// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using DemoApp.Helpers;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace DemoApp.DemoWindows;

/// <summary>
/// Everything a <see cref="ButtonControl"/> can look like and do: borders and alignment, theme, role and own
/// colors, how it answers to the mouse and the keyboard, slow work after a click, and clicking on a key's release.
/// </summary>
internal static class ButtonsDemoWindow
{
	private const int WindowWidth = 100;
	private const int WindowHeight = 30;
	private const int ButtonWidth = 14;
	private const int WorkSteps = 10;
	private const int WorkStepMs = 200;

	public static Window Create(ConsoleWindowSystem ws)
	{
		var header = Controls.Markup("[bold]Buttons[/]  [dim]move the mouse over them, press and hold, drag out before letting go[/]")
			.StickyTop()
			.WithMargin(1, 1, 1, 0)
			.Build();
		var hint = Controls.Markup("[dim]Tab: Next button | Enter or Space: Click | Esc: Close[/]")
			.StickyBottom()
			.WithMargin(1, 0, 1, 0)
			.Build();
		var status = Controls.Markup("[dim]Nothing clicked yet.[/]")
			.StickyBottom()
			.WithMargin(1, 0, 1, 0)
			.Build();

		int clicks = 0;
		void Clicked(object? sender, ButtonControl button) =>
			status.Text = $"[bold]{button.Text}[/] clicked. [dim]Clicks so far: {++clicks}[/]";

		var window = new WindowBuilder(ws)
			.WithTitle("Buttons")
			.WithSize(WindowWidth, WindowHeight)
			.Centered()
			.OnKeyPressed((sender, e) =>
			{
				if (e.KeyInfo.Key != ConsoleKey.Escape) return;
				ws.CloseWindow((Window)sender!);
				e.Handled = true;
			})
			.Build();

		var looks = Looks(Clicked);
		var behaviour = Behaviour(ws, window, Clicked);

		window.AddControl(header);
		window.AddControl(Controls.HorizontalGrid()
			.Column(col => col.Flex().Add(looks))
			.Column(col => col.Flex().Add(behaviour))
			.WithSplitterAfter(0)
			.WithAlignment(HorizontalAlignment.Stretch)
			.WithVerticalAlignment(VerticalAlignment.Fill)
			.Build());
		window.AddControl(status);
		window.AddControl(hint);
		ws.AddWindow(window);
		DemoTheme.ApplyThemeGradient(window, ws);
		return window;
	}

	private static ScrollablePanelControl Looks(EventHandler<ButtonControl> clicked)
	{
		var panel = Page();
		panel.AddControl(Title("Borders"));
		panel.AddControl(Row(
			Button("None", clicked).WithBorder(ButtonBorderStyle.None).Build(),
			Button("Pipe", clicked).WithBorder(ButtonBorderStyle.Pipe).Build()));
		panel.AddControl(Row(
			Button("Full", clicked).WithBorder(ButtonBorderStyle.Full).Build(),
			Button("Rounded", clicked).WithBorder(ButtonBorderStyle.Rounded).Build()));

		panel.AddControl(Title("Alignment"));
		panel.AddControl(Aligned("Left", HorizontalAlignment.Left, clicked));
		panel.AddControl(Aligned("Center", HorizontalAlignment.Center, clicked));
		panel.AddControl(Aligned("Right", HorizontalAlignment.Right, clicked));
		panel.AddControl(Aligned("Stretch", HorizontalAlignment.Stretch, clicked));

		panel.AddControl(Title("Color roles", "solid and outline"));
		foreach (var role in new[] { ColorRole.Primary, ColorRole.Success, ColorRole.Warning, ColorRole.Danger })
			panel.AddControl(Row(
				Button(role.ToString(), clicked).WithColorRole(role).Build(),
				Button(role.ToString(), clicked).WithColorRole(role).Outline().Build()));

		panel.AddControl(Title("Its own colors"));
		panel.AddControl(Row(
			Button("Every state", clicked)
				.WithColors(Color.White, Color.DarkBlue)
				.WithFocusedColors(Color.White, Color.Blue)
				.WithHoverColors(Color.Black, Color.Gold1)
				.Build(),
			Button("Only hover", clicked).WithHoverColors(Color.White, Color.Purple).Build()));
		return panel;
	}

	private static ScrollablePanelControl Behaviour(ConsoleWindowSystem ws, Window window, EventHandler<ButtonControl> clicked)
	{
		var normal = Button("Normal", clicked).Build();
		var disabled = Button("Disabled", clicked).Disabled().Build();
		var hand = Button("With a hand", clicked).Build();
		hand.PointerShape = PointerShape.Hand;

		var panel = Page();
		panel.AddControl(Title("Mouse"));
		panel.AddControl(Row(normal, disabled, hand));
		panel.AddControl(Toggle("Highlight them under the mouse", true, on =>
		{
			normal.HoverEnabled = on;
			hand.HoverEnabled = on;
		}));
		panel.AddControl(Toggle("Enable the middle one", false, on => disabled.IsEnabled = on));

		panel.AddControl(Title("Work after a click", "the window stays alive"));
		panel.AddControl(Work(ws));

		panel.AddControl(Title("Click when the key is released"));
		panel.AddControl(Text("Hold Enter or Space on a button: it looks pressed, and clicks once when you let go. "
			+ "Press Tab before that, and nothing is clicked."));
		panel.AddControl(Toggle("Wait for the release", false, on => window.FocusManager.TrackKeyRelease = on));
		panel.AddControl(Text("[dim]Only where the terminal reports it, such as kitty, foot, Ghostty and Konsole. "
			+ "Elsewhere the press clicks, as always.[/]"));

		panel.AddControl(Title("In a toolbar"));
		panel.AddControl(Controls.Toolbar()
			.AddButton(Controls.Button("New").OnClick(clicked))
			.AddButton(Controls.Button("Open").OnClick(clicked))
			.AddButton(Controls.Button("Save").WithColorRole(ColorRole.Primary).OnClick(clicked))
			.AddButton(Controls.Button("Delete").WithColorRole(ColorRole.Danger).OnClick(clicked))
			.WithSpacing(1)
			.WithMargin(2, 0, 2, 0)
			.Build());
		return panel;
	}

	/// <summary>A button whose click takes two seconds, and the bar that follows it.</summary>
	private static IWindowControl Work(ConsoleWindowSystem ws)
	{
		var bar = Controls.ProgressBar().WithPercentage(0).ShowPercentage().Stretch().Build();
		var start = Button("Start", null).Build();
		start.ClickAsync += async (_, button) =>
		{
			button.IsEnabled = false;
			for (int step = 1; step <= WorkSteps; step++)
			{
				await Task.Delay(WorkStepMs).ConfigureAwait(false);
				double done = 100.0 * step / WorkSteps;
				ws.EnqueueOnUIThread(() => bar.Value = done);
			}
			ws.EnqueueOnUIThread(() => button.IsEnabled = true);
		};
		return Controls.HorizontalGrid()
			.Column(col => col.Width(ButtonWidth + 1).Add(start))
			.Column(col => col.Flex().Add(bar))
			.WithAlignment(HorizontalAlignment.Stretch)
			.WithMargin(2, 0, 2, 0)
			.Build();
	}

	private static ScrollablePanelControl Page() =>
		Controls.ScrollablePanel().WithVerticalAlignment(VerticalAlignment.Fill).Build();

	private static MarkupControl Title(string text, string? note = null) =>
		Controls.Markup($"[bold underline]{text}[/]" + (note == null ? "" : $"  [dim]{note}[/]")).WithMargin(1, 1, 1, 0).Build();

	private static MarkupControl Text(string text) =>
		Controls.Markup(text).WithMargin(2, 0, 2, 0).Build();

	private static ButtonBuilder Button(string text, EventHandler<ButtonControl>? clicked)
	{
		var button = Controls.Button(text).WithWidth(ButtonWidth);
		return clicked == null ? button : button.OnClick(clicked);
	}

	private static ButtonControl Aligned(string text, HorizontalAlignment alignment, EventHandler<ButtonControl> clicked) =>
		Controls.Button(text).WithAlignment(alignment).WithMargin(2, 0, 2, 0).OnClick(clicked).Build();

	private static CheckboxControl Toggle(string label, bool on, Action<bool> changed) =>
		Controls.Checkbox(label).Checked(on).OnCheckedChanged((_, value) => changed(value)).WithMargin(2, 0, 2, 0).Build();

	private static IWindowControl Row(params ButtonControl[] buttons)
	{
		var row = Controls.HorizontalGrid().WithAlignment(HorizontalAlignment.Left).WithMargin(2, 0, 0, 0);
		foreach (var button in buttons)
			row.Column(col => col.Width(ButtonWidth + 1).Add(button));
		return row.Build();
	}
}
