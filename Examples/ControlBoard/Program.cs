// -----------------------------------------------------------------------
// ControlBoard: the common controls in one window, each with its name.
//
// Run:  dotnet run --project Examples/ControlBoard
//       add --headless to run it without a terminal
// -----------------------------------------------------------------------

using ControlBoard;
using SharpConsoleUI;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;

IConsoleDriver driver = args.Contains("--headless")
	? new HeadlessConsoleDriver(132, 48)
	: new NetConsoleDriver(RenderMode.Buffer);

var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
{
	ShowTopPanel = false,
	ShowBottomPanel = false
});
system.ThemeStateService.SwitchTheme("Slate");

new Board(system).Show();
system.Run();
