using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;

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

var tasks = Controls.List()
    .AddItems("Read Program.cs", "Change something", "Run it again")
    .WithVerticalAlignment(VerticalAlignment.Fill)
    .WithAlignment(HorizontalAlignment.Stretch)
    .OnItemActivated((_, item) => system.ToastService.Show($"Opened: {item.Text}", NotificationSeverity.Info))
    .Build();

var input = Controls.Prompt("New task: ")
    .UnfocusOnEnter(false)
    .OnEntered((sender, text) =>
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        tasks.AddItem(text);
        ((PromptControl)sender!).SetInput(string.Empty);
    })
    .Build();

var load = Controls.Button("Load more").Build();
load.ClickAsync += async (_, _) =>
{
    load.IsEnabled = false;
    load.Text = "Loading...";

    foreach (var name in await LoadTasksAsync()) // the screen stays alive while this waits
        tasks.AddItem(name);

    load.Text = "Load more";
    load.IsEnabled = true;
    system.ToastService.Show("Tasks loaded", NotificationSeverity.Success);
};

// The input takes the room the button leaves.
var toolbar = Controls.Grid()
    .Columns(GridLength.Star(1), GridLength.Auto())
    .Rows(GridLength.Auto())
    .WithMargin(2, 0, 2, 1)
    .WithAlignment(HorizontalAlignment.Stretch)
    .Place(input, 0, 0)
    .Place(load, 0, 1)
    .Build();

var statusBar = Controls.StatusBar()
    .AddLeft("Tab", "Next control")
    .AddLeft("Enter", "Open or add")
    .AddRight("Ctrl+Q", "Quit", () => system.Shutdown())
    .WithAboveLine()
    .StickyBottom()
    .Build();

new WindowBuilder(system)
    .WithTitle("TuiApp")
    .Maximized()
    .Frameless()
    .AddControls(
        Controls.Markup("[bold cyan]TuiApp[/]  [dim]A small task list to start from[/]").WithMargin(2, 1, 2, 1).Build(),
        toolbar,
        Controls.Panel().WithHeader(" Tasks ").Rounded().WithPadding(1, 0).WithMargin(1, 0, 1, 0)
            .StretchHorizontal().FillVertical().AddControl(tasks).Build(),
        statusBar)
    .BuildAndShow();

system.Run();

// Stands in for a web request, a database query or a file.
static async Task<string[]> LoadTasksAsync()
{
    await Task.Delay(1500);
    return ["Write a test", "Share it"];
}
