using SharpConsoleUI;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Logging;
using TuiWorkbench;

// --headless runs without a terminal, for a test, a script or an AI assistant. See AGENTS.md.
IConsoleDriver driver = args.Contains("--headless")
    ? new HeadlessConsoleDriver(120, 40)
    : new NetConsoleDriver(RenderMode.Buffer);

// InstallSynchronizationContext: code after an await in a handler runs on the UI thread, so it can change
// controls directly. In return, never block on async work with .Result or .Wait(): use await.
var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
{
    InstallSynchronizationContext = true,
    ShowTopPanel = false,
    ShowBottomPanel = false
});

// Never write to the console while the application runs. Log here, and it shows in the Log panel.
system.LogService.MinimumLevel = LogLevel.Information;

new Workbench(system).Show();
system.Run();
