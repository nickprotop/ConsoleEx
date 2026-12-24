#!/usr/bin/env dotnet
#:package SharpConsoleUI@2.15.0

// multi-picker.cs — Multi-select checklist for shell pipelines.
//
// stdin:    plain lines (one option per line)
// stdout:   selected lines, newline-separated (may be empty)
// exit 0:   user confirmed (pressed "Done"); at least one item was selected
// exit 1:   user cancelled or nothing was selected
// exit 2:   no stdin was provided
// exit 3:   there is no terminal, as in cron or CI
//
// Usage:
//   Space toggles an item. Tab moves focus to "Done" button. Enter confirms.
//
// Example:
//   ls /etc/*.conf | dotnet run multi-picker.cs | xargs -I{} sudo cp {} /tmp/backup/

using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Parsing;

if (!HasTerminal())
{
    Console.Error.WriteLine("multi-picker: no terminal to show the UI on.");
    return 3;
}

var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));

if (system.PipedLines is null)
{
    Console.Error.WriteLine("multi-picker: no stdin. Pipe a list of lines into this command.");
    return 2;
}

var items = system.PipedLines.Where(l => l.Length > 0).ToArray();
if (items.Length == 0)
{
    Console.Error.WriteLine("multi-picker: stdin was empty after filtering blank lines.");
    return 1;
}

List<string> selected = new();
bool confirmed = false;

var listControl = Controls.List()
    // Shown escaped, so that brackets in a line are not read as markup. The line itself is kept in the tag.
    .AddItems(items.Select(line => new ListItem(MarkupParser.Escape(line)) { Tag = line }))
    .WithCheckboxMode(true)
    .Build();

var window = new WindowBuilder(system)
    .WithTitle("Space selects, Tab goes to Done")
    .WithSize(70, Math.Min(22, items.Length + 6))
    .Centered()
    .AddControl(listControl)
    .AddControl(Controls.Button()
        .WithText("Done")
        .Centered()
        .OnClick((sender, btn, win) =>
        {
            selected = listControl.Items
                .Where(i => i.IsChecked)
                .Select(i => (string)i.Tag!)
                .ToList();
            confirmed = true;
            system.Shutdown();
        })
        .Build())
    .Build();

system.AddWindow(window);
listControl.SelectedIndex = 0; // Space works at once
system.Run();

if (!confirmed || selected.Count == 0)
    return 1;

foreach (var line in selected)
    Console.Out.WriteLine(line);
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
