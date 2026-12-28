# Project Templates

A template gives you a working application to change, instead of an empty project.

```bash
dotnet new install SharpConsoleUI.Templates
dotnet new tui-workbench -n MyTool
cd MyTool && dotnet run
```

Press **Ctrl+Q** to quit any of them.

## Which one

| Template | Screen | Start here for |
|----------|--------|----------------|
| `tui-app` | Full | A small tool: an input, a list and a button that loads in the background |
| `tui-dashboard` | Full | Watching things: a live chart, gauges, a table and panels you can resize |
| `tui-multiwindow` | Windows | Windows that work together: a list, and the details of what is selected |
| `tui-workbench` | Full | A real application: menu, file tree, code editor, large table, charts and a log |

`tui-workbench` is the one to read for the bigger controls:

- **Table** over 100,000 rows. It implements `ITableDataSource`, so the table asks only for the rows on
  screen. Click a header to sort, press `/` to filter. See [TableControl](controls/TableControl.md).
- **Charts**: a live one with two scales that you can zoom, bars, and a heatmap. See
  [ChartControl](controls/ChartControl.md).
- **Editor** with syntax highlighting. See [MultilineEditControl](controls/MultilineEditControl.md).
- **Log** panel, fed by the library's log service. See [Logging](LOGGING.md).
- **Grid** with splitters between the panes. See [GridControl](controls/GridControl.md).

Its data is made up. Replace `SampleData.cs` with your own files, database or service.

## Framework

The projects target .NET 10. Choose another one with `--Framework`:

```bash
dotnet new tui-app -n MyApp --Framework net8.0
```

The choices are `net10.0`, `net9.0` and `net8.0`.

## Async code in the templates

Every template turns on `InstallSynchronizationContext`:

```csharp
var system = new ConsoleWindowSystem(RenderMode.Buffer, ConsoleWindowSystemOptions.Create() with
{
    InstallSynchronizationContext = true
});
```

Code after an `await` in a handler then runs on the UI thread, so it can change controls directly:

```csharp
load.ClickAsync += async (_, _) =>
{
    var names = await LoadTasksAsync();   // the screen stays alive
    foreach (var name in names) tasks.AddItem(name);
};
```

In return, never block on async work with `.Result` or `.Wait()`: with this option it freezes the
application for good. The option is off by default in the library, for applications written before it existed.
See [Threading & async](THREADING_AND_ASYNC.md).

Work that repeats while a window is open goes in `WithWindowThreadOnUI`, as in the dashboard. Heavy work goes
in `WithAsyncWindowThread`, which runs in the background and hands its results over with `system.InvokeAsync`.

## Working with an AI assistant

Each project has an `AGENTS.md` that tells a coding assistant the rules of a terminal application, and how to see
the screen. Every template also starts without a terminal:

```bash
dotnet run -- --headless
```

The program then draws on a screen in memory, and [cxdbg](CXDBG.md) reads it, presses keys and clicks. That is how
an assistant, a script or a build server checks what the application shows. See
[Drivers](DRIVERS.md#headlessconsoledriver) for doing the same in a test.

There is also a [skill for this library](https://github.com/nickprotop/ConsoleEx/tree/master/skills/sharpconsoleui),
for assistants that read skills, and an [index of this documentation](https://nickprotop.github.io/ConsoleEx/llms.txt)
for the others.

## Updating and removing

```bash
dotnet new update                                 # get the latest templates
dotnet new uninstall SharpConsoleUI.Templates
```

To package an application for people who never open a terminal, see [schost](SCHOST.md), which has a template
of its own.
