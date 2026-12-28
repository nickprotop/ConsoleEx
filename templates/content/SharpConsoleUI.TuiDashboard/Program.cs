using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

const int HistoryLength = 120;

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

var random = new Random();
var cpu = Enumerable.Range(0, HistoryLength).Select(i => 40 + 15 * Math.Sin(i / 9.0)).ToList();
var memory = Enumerable.Range(0, HistoryLength).Select(i => 60 + 8 * Math.Cos(i / 14.0)).ToList();

var chart = Controls.Chart()
    .WithRenderMode(ChartRenderMode.Braille)
    .WithYRange(0, 100)
    .WithGridlines()
    .WithLegend()
    .WithReferenceLine(80, Color.Red, "limit")
    .Interactive()   // hover for values, wheel or drag to zoom
    .Build();
chart.VerticalAlignment = VerticalAlignment.Fill;
var cpuSeries = chart.AddSeries("CPU %", Color.Cyan1);
var memorySeries = chart.AddSeries("Memory %", Color.Orange1);

// A gauge shows the last value of each series, colored by where it is on the scale.
var gauges = Controls.Chart().AsGauge().WithYRange(0, 100).Build();
gauges.YAxis.LabelFormatter = value => $"{value:0}%";
var cpuGauge = Gauge("CPU");
var memoryGauge = Gauge("Memory");
Gauge("Disk").SetValues([42]);

var services = Controls.Table()
    .AddColumn("Service")
    .AddColumn("Status")
    .AddColumn("Uptime", TextJustification.Right)
    .AddRow("API gateway", "[green]Online[/]", "14d 3h")
    .AddRow("Database", "[green]Online[/]", "14d 3h")
    .AddRow("Cache", "[yellow]Degraded[/]", "2d 11h")
    .AddRow("Worker", "[green]Online[/]", "7d 1h")
    .Interactive()
    .WithSorting()        // click a header
    .WithFiltering()      // press / and type
    .WithColumnResize()   // drag a column's edge
    .NoBorder()
    .StretchHorizontal()
    .WithVerticalAlignment(VerticalAlignment.Fill)
    .Build();

var refreshed = Controls.Markup("[dim]Press F5 to check the services[/]").Build();

// Two columns of panels. Star shares the space, and the splitters can be dragged.
var layout = Controls.Grid()
    .Columns(GridLength.Star(2), GridLength.Star(1))
    .Rows(GridLength.Star(3), GridLength.Star(2))
    .ColumnSplitterAfter(0)
    .RowSplitterAfter(0)
    .Place(Card("Load", chart), 0, 0)
    .Place(Card("Now", gauges), 0, 1)
    .Place(Card("Services", services), 1, 0)
    .Place(Card("Last check", refreshed), 1, 1)
    .WithAlignment(HorizontalAlignment.Stretch)
    .WithVerticalAlignment(VerticalAlignment.Fill)
    .Build();

var statusBar = Controls.StatusBar()
    .AddLeft("F5", "Check services", () => _ = CheckServicesAsync())
    .AddLeft("Tab", "Next panel")
    .AddRight("Ctrl+Q", "Quit", () => system.Shutdown())
    .StickyBottom()
    .Build();

new WindowBuilder(system)
    .WithTitle("TuiDashboard")
    .Maximized()
    .Frameless()
    .AddControls(layout, statusBar)
    .OnKeyPressed((_, e) =>
    {
        if (e.KeyInfo.Key != ConsoleKey.F5) return;
        e.Handled = true;
        _ = CheckServicesAsync();
    })
    // Runs for as long as the window is open, on the UI thread, so it changes controls directly.
    // For heavy work use WithAsyncWindowThread, and hand the results over with system.InvokeAsync.
    .WithWindowThreadOnUI(async (_, token) =>
    {
        while (!token.IsCancellationRequested)
        {
            Push(cpu, 9);
            Push(memory, 3);
            cpuSeries.SetValues(cpu);
            memorySeries.SetValues(memory);
            cpuGauge.SetValues([cpu[^1]]);
            memoryGauge.SetValues([memory[^1]]);
            await Task.Delay(1000, token);
        }
    })
    .BuildAndShow();

system.Run();

async Task CheckServicesAsync()
{
    refreshed.SetContent(["[yellow]Checking...[/]"]);
    await Task.Delay(1500); // stands in for real requests; the dashboard keeps updating meanwhile
    refreshed.SetContent([$"[green]All answered[/] at {DateTime.Now:HH:mm:ss}"]);
    system.ToastService.Show("Services checked", NotificationSeverity.Success);
}

// Adds a new sample that wanders away from the last one, and drops the oldest.
void Push(List<double> history, int step)
{
    history.Add(Math.Clamp(history[^1] + random.Next(-step, step + 1), 0, 100));
    history.RemoveAt(0);
}

ChartSeries Gauge(string name)
{
    var series = gauges.AddSeries(name);
    series.Gradient = ColorGradient.Predefined["warm"];
    return series;
}

static PanelControl Card(string title, params IWindowControl[] content)
{
    var panel = Controls.Panel().WithHeader($" {title} ").Rounded().WithPadding(1, 0).StretchHorizontal().FillVertical();
    foreach (var control in content) panel.AddControl(control);
    return panel.Build();
}
