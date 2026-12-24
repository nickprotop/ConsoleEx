#!/usr/bin/env dotnet
#:package SharpConsoleUI@2.15.0

// table-select.cs — Pick a row from a JSON array using its property names as columns.
//
// stdin:    JSON array of objects (all objects should share the same property names)
// stdout:   the selected object as a single-line JSON blob
// exit 0:   user activated a row
// exit 1:   user cancelled
// exit 2:   stdin was not a JSON array or was empty
// exit 3:   there is no terminal, as in cron or CI
//
// Example:
//   Get-Service | ConvertTo-Json | dotnet run table-select.cs | ConvertFrom-Json

using System.Text.Json;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Parsing;

if (!HasTerminal())
{
    Console.Error.WriteLine("table-select: no terminal to show the UI on.");
    return 3;
}

var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));

if (string.IsNullOrWhiteSpace(system.PipedInput))
{
    Console.Error.WriteLine("table-select: no stdin. Pipe a JSON array of objects.");
    return 2;
}

JsonDocument doc;
try
{
    doc = JsonDocument.Parse(system.PipedInput);
}
catch (JsonException ex)
{
    Console.Error.WriteLine($"table-select: invalid JSON: {ex.Message}");
    return 2;
}

if (doc.RootElement.ValueKind != JsonValueKind.Array)
{
    Console.Error.WriteLine("table-select: expected a JSON array at the root.");
    return 2;
}

var rows = doc.RootElement.EnumerateArray().ToList();
if (rows.Count == 0)
{
    Console.Error.WriteLine("table-select: JSON array was empty.");
    return 1;
}

if (rows[0].ValueKind != JsonValueKind.Object)
{
    Console.Error.WriteLine("table-select: array elements must be objects.");
    return 2;
}

var columnNames = rows[0].EnumerateObject().Select(p => p.Name).ToArray();

var tableBuilder = Controls.Table();
foreach (var col in columnNames)
    tableBuilder = tableBuilder.AddColumn(MarkupParser.Escape(col));

foreach (var row in rows)
{
    var cells = columnNames
        .Select(name => row.TryGetProperty(name, out var v) ? MarkupParser.Escape(ValueToString(v)) : "")
        .ToArray();
    tableBuilder = tableBuilder.AddRow(cells);
}

int activatedIndex = -1;
tableBuilder = tableBuilder
    .Interactive()
    .OnRowActivated((sender, rowIdx) =>
    {
        activatedIndex = rowIdx;
        system.Shutdown();
    });

var table = tableBuilder.Build();
var window = new WindowBuilder(system)
    .WithTitle("Enter selects, Ctrl+Q cancels")
    .WithSize(Math.Clamp(columnNames.Length * 20 + 4, 60, 120), Math.Min(25, rows.Count + 5))
    .Centered()
    .AddControl(table)
    .Build();

system.AddWindow(window);
table.SelectedRowIndex = 0; // Enter works at once
system.Run();

if (activatedIndex < 0 || activatedIndex >= rows.Count)
    return 1;

Console.Out.WriteLine(rows[activatedIndex].GetRawText().Replace("\n", " ").Replace("\r", ""));
return 0;

static string ValueToString(JsonElement e) => e.ValueKind switch
{
    JsonValueKind.String => e.GetString() ?? "",
    JsonValueKind.Number => e.GetRawText(),
    JsonValueKind.True => "true",
    JsonValueKind.False => "false",
    JsonValueKind.Null => "",
    _ => e.GetRawText()
};

// True when there is a terminal to draw on. Cron, CI and services have none, and the UI would wait forever.
static bool HasTerminal()
{
    if (OperatingSystem.IsWindows()) return Environment.UserInteractive;
    try
    {
        using var terminal = File.OpenHandle("/dev/tty", FileMode.Open, FileAccess.ReadWrite);
        return true;
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        return false;
    }
}
