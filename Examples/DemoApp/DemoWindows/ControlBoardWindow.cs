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
		var board = new Board(ws,
			boxColor: ws.Theme.InactiveBorderForegroundColor ?? ws.Theme.WindowForegroundColor,
			titleColor: ws.Theme.PrimaryColor ?? ws.Theme.WindowForegroundColor);
		Window? window = null;
		window = new WindowBuilder(ws)
			.WithTitle("Control Board")
			.WithSize(Math.Min(WindowWidth, ws.DesktopDimensions.Width), Math.Min(WindowHeight, ws.DesktopDimensions.Height))
			.Centered()
			.AddControls(board.Contents("Close", () => window?.Close()))
			.WithWindowThreadOnUI(async (_, token) => await board.UpdateChartAsync(token))
			.BuildAndShow();
		DemoTheme.ApplyThemeGradient(window, ws);
		return window;
	}
}
