using ControlBoard;
using DemoApp.Helpers;
using SharpConsoleUI;
using SharpConsoleUI.Builders;

namespace DemoApp.DemoWindows;

/// <summary>The ControlBoard example in a window of the demo, in the colors of the theme.</summary>
internal static class ControlBoardWindow
{
	private const int WindowWidth = 132;
	private const int WindowHeight = 46;

	public static Window Create(ConsoleWindowSystem ws)
	{
		Color BoxColor() => ws.Theme.InactiveBorderForegroundColor ?? ws.Theme.WindowForegroundColor;
		Color TitleColor() => ws.Theme.PrimaryColor ?? ws.Theme.WindowForegroundColor;
		var board = new Board(ws, BoxColor(), TitleColor());
		Window? window = null;
		window = new WindowBuilder(ws)
			.WithTitle("Control Board")
			.WithSize(Math.Min(WindowWidth, ws.DesktopDimensions.Width), Math.Min(WindowHeight, ws.DesktopDimensions.Height))
			.Centered()
			.AddControls(board.Contents("Close", () => window?.Close()))
			.WithWindowThreadOnUI(async (_, token) => await board.UpdateChartAsync(token))
			.BuildAndShow();
		DemoTheme.ApplyThemeGradient(window, ws);

		void OnThemeChanged(object? sender, SharpConsoleUI.Core.ThemeChangedEventArgs e) => board.Recolor(BoxColor(), TitleColor());
		ws.ThemeStateService.ThemeChanged += OnThemeChanged;
		window.OnClosed += (_, _) => ws.ThemeStateService.ThemeChanged -= OnThemeChanged;
		return window;
	}
}
