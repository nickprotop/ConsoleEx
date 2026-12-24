#!/usr/bin/env dotnet
#:package SharpConsoleUI@2.15.0

// picker.cs — Single-select list picker for shell pipelines.
//
// stdin:    plain lines (one option per line)
// stdout:   the selected line (exactly as provided, no transformation)
// exit 0:   user selected an item
// exit 1:   user cancelled (Ctrl+Q) or stdin was empty
// exit 2:   no stdin was provided
// exit 3:   there is no terminal, as in cron or CI
//
// Example:
//   ls /etc | dotnet run picker.cs
//   git branch --format='%(refname:short)' | dotnet run picker.cs | xargs git checkout

using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Parsing;

if (!HasTerminal())
{
    Console.Error.WriteLine("picker: no terminal to show the UI on.");
    return 3;
}

var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));

if (system.PipedLines is null)
{
    Console.Error.WriteLine("picker: no stdin. Pipe a list of lines into this command.");
    return 2;
}

var items = system.PipedLines.Where(l => l.Length > 0).ToArray();
if (items.Length == 0)
{
    Console.Error.WriteLine("picker: stdin was empty after filtering blank lines.");
    return 1;
}

string? selection = null;

// Shown escaped, so that brackets in a line are not read as markup. The line itself is kept in the tag.
var list = Controls.List()
    .AddItems(items.Select(line => new ListItem(MarkupParser.Escape(line)) { Tag = line }))
    .OnItemActivated((sender, item, win) =>
    {
        selection = (string)item.Tag!;
        system.Shutdown();
    })
    .Build();

var window = new WindowBuilder(system)
    .WithTitle("Pick an item")
    .WithSize(60, Math.Min(20, items.Length + 4))
    .Centered()
    .AddControl(list)
    .Build();

system.AddWindow(window);
list.SelectedIndex = 0; // Enter works at once
system.Run();

if (selection is null)
    return 1;

Console.Out.WriteLine(selection);
return 0;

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
