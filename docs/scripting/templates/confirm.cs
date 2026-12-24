#!/usr/bin/env dotnet
#:package SharpConsoleUI@2.15.0

// confirm.cs — Yes/no confirmation dialog.
//
// args:     --title "TITLE" --message "MESSAGE" (both optional)
// stdin:    ignored
// stdout:   nothing
// exit 0:   user clicked Yes
// exit 1:   user clicked No or cancelled
// exit 3:   there is no terminal, as in cron or CI
//
// Example:
//   dotnet run confirm.cs --title "Deploy" --message "Push to production?" && ./deploy.sh

using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Parsing;

string title = "Confirm";
string message = "Are you sure?";

for (int i = 0; i < args.Length - 1; i++)
{
    if (args[i] == "--title") title = args[i + 1];
    else if (args[i] == "--message") message = args[i + 1];
}

if (!HasTerminal())
{
    Console.Error.WriteLine("confirm: no terminal to show the UI on.");
    return 3;
}

var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));
bool? confirmed = null;

var window = new WindowBuilder(system)
    .WithTitle(title)
    .WithSize(Math.Max(40, message.Length + 8), 9)
    .Centered()
    .AddControl(Controls.Markup()
        .AddLine(MarkupParser.Escape(message))
        .AddEmptyLine()
        .Build())
    .AddControl(Controls.HorizontalGrid()
        .Column(col => col.Flex(1.0).Add(
            Controls.Button()
                .WithText("Yes")
                .OnClick((sender, btn, win) =>
                {
                    confirmed = true;
                    system.Shutdown();
                })
                .Build()))
        .Column(col => col.Flex(1.0).Add(
            Controls.Button()
                .WithText("No")
                .OnClick((sender, btn, win) =>
                {
                    confirmed = false;
                    system.Shutdown();
                })
                .Build()))
        .Build())
    .Build();

system.AddWindow(window);
system.Run();

return confirmed == true ? 0 : 1;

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
