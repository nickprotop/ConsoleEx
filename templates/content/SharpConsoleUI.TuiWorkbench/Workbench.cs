using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Highlighting;
using SharpConsoleUI.Layout;

namespace TuiWorkbench;

/// <summary>The main window: a menu, files on the left, tabs on the right, and the log below them.</summary>
internal sealed class Workbench
{
    private const string LogCategory = "Workbench";
    private const int HistoryLength = 120;

    private readonly ConsoleWindowSystem _system;
    private readonly Dictionary<string, string> _files = SampleData.Files();
    private readonly MultilineEditControl _editor;
    private readonly TreeControl _tree;
    private readonly TabControl _tabs;
    private readonly TableControl _orders;
    private readonly ChartControl _traffic;
    private readonly StatusBarItem _fileStatus = new() { Label = "No file" };
    private readonly StatusBarItem _position = new() { Label = "Ln 1, Col 1" };
    private readonly StatusBarItem _activity = new() { Label = "Ready" };
    private string? _openFile;
    private bool _running;

    public Workbench(ConsoleWindowSystem system)
    {
        _system = system;

        _editor = Controls.MultilineEdit()
            .WithLineNumbers()
            .WithHighlightCurrentLine()
            .WithAutoIndent()
            .WrapWords()
            .WithAlignment(HorizontalAlignment.Stretch)
            .WithVerticalAlignment(VerticalAlignment.Fill)
            .OnCursorPositionChanged((_, at) => _position.Label = $"Ln {at.Line}, Col {at.Column}")
            .Build();
        _editor.ContentChanged += (_, _) => ShowFileStatus();

        _tree = BuildTree();
        _orders = BuildTable();
        _traffic = Controls.Chart()
            .WithTitle("Live traffic")
            .WithRenderMode(ChartRenderMode.Braille)
            .WithYRange(0, 100)
            .WithGridlines()
            .WithLegend()
            .WithReferenceLine(80, Color.Red, "limit")
            .Interactive()   // hover for values, wheel or drag to zoom
            .Build();
        _traffic.VerticalAlignment = VerticalAlignment.Fill;

        _tabs = Controls.TabControl()
            .AddTab("Editor", _editor)
            .AddTab("Data", _orders)
            .AddTab("Charts", BuildCharts())
            .Fill()
            .Build();
    }

    public void Show()
    {
        // The work area above, the log below, both beside the files. All the edges can be dragged.
        var layout = Controls.Grid()
            .Columns(GridLength.Cells(26, min: 14), GridLength.Star(1, min: 30))
            .Rows(GridLength.Star(2), GridLength.Star(1, min: 6))
            .ColumnSplitterAfter(0)
            .RowSplitterAfter(0)
            .Place(_tree, 0, 0, rowSpan: 2)
            .Place(_tabs, 0, 1)
            .Place(Controls.LogViewer(_system.LogService).WithRowSeparators(false).Build(), 1, 1)
            .WithAlignment(HorizontalAlignment.Stretch)
            .WithVerticalAlignment(VerticalAlignment.Fill)
            .Build();

        var statusBar = Controls.StatusBar()
            .AddLeft(_fileStatus)
            .AddLeftSeparator()
            .AddLeft(_position)
            .AddCenter(_activity)
            .AddRight("F2-F4", "Tabs")
            .AddRight("Ctrl+S", "Save", Save)
            .AddRight("F5", "Run", () => _ = RunAsync())
            .AddRight("Ctrl+Q", "Quit", () => _system.Shutdown())
            .StickyBottom()
            .Build();

        new WindowBuilder(_system)
            .WithTitle("TuiWorkbench")
            .Maximized()
            .Frameless()
            .AddControls(BuildMenu(), layout, statusBar)
            .OnKeyPressed(OnKeyPressed)
            .WithWindowThreadOnUI(async (_, token) => await UpdateTrafficAsync(token))
            .BuildAndShow();

        Open(_files.Keys.First());
        _system.LogService.LogInfo("Workbench started", LogCategory);
    }

    private void OnKeyPressed(object? sender, KeyPressedEventArgs e)
    {
        switch (e.KeyInfo)
        {
            case { Key: ConsoleKey.F2 or ConsoleKey.F3 or ConsoleKey.F4 }:
                ShowTab(e.KeyInfo.Key - ConsoleKey.F2);
                break;
            case { Key: ConsoleKey.F5 }:
                _ = RunAsync();
                break;
            case { Key: ConsoleKey.S, Modifiers: ConsoleModifiers.Control }:
                Save();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    #region Building the window

    private MenuControl BuildMenu() => Controls.Menu()
        .Horizontal()
        .Sticky()
        .AddItem("File", file => file
            .AddItem("Save", "Ctrl+S", Save)
            .AddSeparator()
            .AddItem("Quit", "Ctrl+Q", () => _system.Shutdown()))
        .AddItem("View", view => view
            .AddItem("Editor", "F2", () => ShowTab(0))
            .AddItem("Data", "F3", () => ShowTab(1))
            .AddItem("Charts", "F4", () => ShowTab(2)))
        .AddItem("Run", run => run
            .AddItem("Start", "F5", () => _ = RunAsync()))
        .Build();

    private TreeControl BuildTree()
    {
        var tree = Controls.Tree()
            .WithGuide(TreeGuide.Line)
            .WithAlignment(HorizontalAlignment.Stretch)
            .WithVerticalAlignment(VerticalAlignment.Fill)
            .Build();

        // Folders come from the paths; the path itself goes in the Tag of the file's node.
        var root = tree.AddRootNode("TuiWorkbench");
        var folders = new Dictionary<string, TreeNode> { [string.Empty] = root };
        foreach (string path in _files.Keys)
        {
            int slash = path.LastIndexOf('/');
            string folder = slash < 0 ? string.Empty : path[..slash];
            if (!folders.TryGetValue(folder, out var parent))
                folders[folder] = parent = root.AddChild(folder);
            parent.AddChild(path[(slash + 1)..]).Tag = path;
        }

        tree.NodeActivated += (_, e) =>
        {
            if (e.Node?.Tag is string path) Open(path);
        };
        return tree;
    }

    /// <summary>A table over 100,000 orders. It asks <see cref="OrderTable"/> only for the rows on screen.</summary>
    private static TableControl BuildTable() => Controls.Table()
        .WithDataSource(new OrderTable(SampleData.Orders))
        .Interactive()
        .WithSorting()        // click a header
        .WithFiltering()      // press / and type, for example: customer:ada total>800
        .WithColumnResize()   // drag a column's edge
        .WithMultiSelect()    // Ctrl+Click and Shift+Click
        .Rounded()
        .StretchHorizontal()
        .WithVerticalAlignment(VerticalAlignment.Fill)
        .Build();

    /// <summary>Three views: live traffic, and the orders of the Data tab by customer and by time.</summary>
    private GridControl BuildCharts()
    {
        var byCustomer = SampleData.Orders
            .GroupBy(order => order.Customer)
            .Select(group => (group.Key, (double)group.Sum(order => order.Total) / 1_000_000))
            .ToArray();
        var sales = Controls.Chart()
            .WithTitle("Sales by customer (millions)")
            .WithPlotType(ChartPlotType.Bar)
            .WithRenderMode(ChartRenderMode.Braille)
            .WithCategories(byCustomer.Select(entry => entry.Key).ToArray())
            .WithYRange(0, 25)
            .Build();
        sales.VerticalAlignment = VerticalAlignment.Fill;
        sales.AddSeries("Sales", Color.Green).SetCategories(byCustomer);

        var perHour = new double[7, 24];
        foreach (var order in SampleData.Orders) perHour[(int)order.Placed.DayOfWeek, order.Placed.Hour]++;
        var busy = Controls.Chart()
            .WithTitle("Orders by day and hour")
            .WithColorBarLegend()
            .WithYRange(0, perHour.Cast<double>().Max())
            .AddHeatmap("Orders", perHour, ColorGradient.Predefined["spectrum"])
            .Build();
        busy.VerticalAlignment = VerticalAlignment.Fill;

        return Controls.Grid()
            .Columns(GridLength.Star(1), GridLength.Star(1))
            .Rows(GridLength.Star(1), GridLength.Star(1))
            .ColumnGap(2)
            .Place(_traffic, 0, 0, colSpan: 2)
            .Place(sales, 1, 0)
            .Place(busy, 1, 1)
            .WithAlignment(HorizontalAlignment.Stretch)
            .WithVerticalAlignment(VerticalAlignment.Fill)
            .Build();
    }

    #endregion

    #region What it does

    /// <summary>Shows a tab and gives it the keyboard.</summary>
    private void ShowTab(int index)
    {
        _tabs.ActiveTabIndex = index;
        IFocusableControl[] content = [_editor, _orders, _traffic];
        content[index].RequestFocus();
    }

    private void Open(string path)
    {
        _openFile = path;
        _editor.SyntaxHighlighter = SyntaxHighlighters.For(Path.GetExtension(path).TrimStart('.'));
        _editor.Content = _files[path];
        ShowTab(0);
        ShowFileStatus();
        _system.LogService.LogInfo($"Opened {path}", LogCategory);
    }

    private void Save()
    {
        if (_openFile == null) return;
        _files[_openFile] = _editor.Content; // kept in memory: write it to disk here
        ShowFileStatus();
        _system.LogService.LogInfo($"Saved {_openFile}", LogCategory);
        _system.ToastService.Show($"Saved {_openFile}", NotificationSeverity.Success);
    }

    private void ShowFileStatus()
    {
        if (_openFile == null) return;
        bool changed = _editor.Content != _files[_openFile];
        _fileStatus.Label = changed ? $"{_openFile} *" : _openFile;
    }

    /// <summary>Slow work, step by step. The window stays usable, because every step is awaited.</summary>
    private async Task RunAsync()
    {
        if (_running) return;
        _running = true;
        try
        {
            foreach (string step in new[] { "Restoring", "Compiling", "Testing" })
            {
                _activity.Label = $"{step}...";
                _system.LogService.LogInfo(step, LogCategory);
                await Task.Delay(1000);
            }
            _system.LogService.LogWarning("Nothing was really built: replace RunAsync with your own work", LogCategory);
            _system.ToastService.Show("Finished", NotificationSeverity.Success);
        }
        finally
        {
            _activity.Label = "Ready";
            _running = false;
        }
    }

    /// <summary>Two series with a scale each: requests on the left, latency on the right.</summary>
    private async Task UpdateTrafficAsync(CancellationToken token)
    {
        var random = new Random();
        var requests = Enumerable.Range(0, HistoryLength).Select(i => 55 + 20 * Math.Sin(i / 10.0)).ToList();
        var latency = Enumerable.Range(0, HistoryLength).Select(i => 180 + 60 * Math.Cos(i / 16.0)).ToList();
        var requestSeries = _traffic.AddSeries("Requests/s", Color.Cyan1);
        var latencySeries = _traffic.AddSeries("Latency (ms)", Color.Yellow);
        latencySeries.UseSecondaryAxis = true;
        _traffic.SecondaryYAxis.Min = 0;
        _traffic.SecondaryYAxis.Max = 400;

        while (!token.IsCancellationRequested)
        {
            Push(requests, random.Next(-8, 9), 100);
            Push(latency, random.Next(-20, 21), 400);
            requestSeries.SetValues(requests);
            latencySeries.SetValues(latency);
            await Task.Delay(1000, token);
        }

        static void Push(List<double> history, int change, double max)
        {
            history.Add(Math.Clamp(history[^1] + change, 0, max));
            history.RemoveAt(0);
        }
    }

    #endregion
}
