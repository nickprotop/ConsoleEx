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
    InstallSynchronizationContext = true
});

var servers = new List<Server>
{
    new("Alpha", "Online", 23, "14 days"),
    new("Beta", "Degraded", 87, "2 days"),
    new("Gamma", "Online", 45, "30 days"),
    new("Delta", "Offline", 0, "-")
};
var selected = servers[0];

// The details window follows the selection in the list window.
var details = Controls.Markup().WithMargin(1, 1, 1, 0).Build();
var restart = Controls.Button("Restart").WithMargin(1, 1, 1, 0).Build();
restart.ClickAsync += async (_, _) => await RestartAsync(selected);

var list = Controls.List()
    .AddItems(servers.Select(server => server.Name).ToArray())
    .WithAlignment(HorizontalAlignment.Stretch)
    .WithVerticalAlignment(VerticalAlignment.Fill)
    .OnSelectionChanged((_, index) =>
    {
        if (index < 0) return;
        selected = servers[index];
        ShowDetails();
    })
    .Build();

new WindowBuilder(system)
    .WithTitle("Details")
    .WithBounds(40, 1, 38, 12)
    .AddControls(details, restart)
    .BuildAndShow();

// Shown last, so it is the active window and the arrow keys work at once.
new WindowBuilder(system)
    .WithTitle("Servers")
    .WithBounds(2, 1, 36, 12)
    .AddControls(list, Controls.StatusBar().AddLeft("Ctrl+T", "Next window").AddRight("Ctrl+Q", "Quit").StickyBottom().Build())
    .BuildAndShow();

list.SelectedIndex = 0;
ShowDetails();
system.Run();

void ShowDetails() => details.SetContent(
[
    $"[bold]{selected.Name}[/]",
    "",
    $"Status   {selected.StatusMarkup}",
    $"CPU      {selected.Cpu}%",
    $"Uptime   {selected.Uptime}"
]);

async Task RestartAsync(Server server)
{
    Update(server, server with { Status = "Restarting", Cpu = 0, Uptime = "-" });
    await Task.Delay(2000); // stands in for the real thing; both windows stay usable meanwhile
    Update(servers.First(s => s.Name == server.Name), server with { Status = "Online", Cpu = 5, Uptime = "just now" });
    system.ToastService.Show($"{server.Name} is back online", NotificationSeverity.Success);
}

void Update(Server old, Server changed)
{
    servers[servers.IndexOf(old)] = changed;
    if (selected.Name != changed.Name) return;
    selected = changed;
    ShowDetails();
}

record Server(string Name, string Status, int Cpu, string Uptime)
{
    public string StatusMarkup => Status switch
    {
        "Online" => $"[green]{Status}[/]",
        "Offline" => $"[red]{Status}[/]",
        _ => $"[yellow]{Status}[/]"
    };
}
