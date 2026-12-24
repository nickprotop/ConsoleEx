#!/usr/bin/env dotnet
#:package SharpConsoleUI@2.15.0

// progress.cs — Run a subprocess while showing an indeterminate progress bar.
//
// Usage:      dotnet run progress.cs -- <command> [args...]
// stdin:      ignored (not forwarded to the subprocess)
// stdout:     the subprocess's stdout (captured and written after it exits)
// stderr:     the subprocess's stderr
// exit:       the subprocess's exit code; 1 if cancelled, which stops the subprocess;
//             3 if it could not be started, or there is no terminal
//
// The progress bar is indeterminate — it pulses while the command runs.
// When the command exits, the bar closes automatically and the captured
// stdout is written to this script's stdout so it composes in pipelines.
//
// Example:
//   dotnet run progress.cs -- npm install
//   dotnet run progress.cs -- git clone https://github.com/foo/bar.git

using System.Diagnostics;
using System.Text;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Parsing;

if (args.Length == 0)
{
    Console.Error.WriteLine("progress: usage: progress.cs -- <command> [args...]");
    return 2;
}

var cmdStart = Array.IndexOf(args, "--");
var cmdArgs = cmdStart >= 0 ? args.Skip(cmdStart + 1).ToArray() : args;
if (cmdArgs.Length == 0)
{
    Console.Error.WriteLine("progress: no command specified.");
    return 2;
}

if (!HasTerminal())
{
    Console.Error.WriteLine("progress: no terminal to show the UI on.");
    return 3;
}

var psi = new ProcessStartInfo
{
    FileName = cmdArgs[0],
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    UseShellExecute = false,
};
for (int i = 1; i < cmdArgs.Length; i++)
    psi.ArgumentList.Add(cmdArgs[i]);

Process? proc;
try
{
    proc = Process.Start(psi);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"progress: failed to start '{cmdArgs[0]}': {ex.Message}");
    return 3;
}
if (proc is null)
{
    Console.Error.WriteLine($"progress: failed to start '{cmdArgs[0]}'.");
    return 3;
}

var stdoutBuffer = new StringBuilder();
var stderrBuffer = new StringBuilder();
proc.OutputDataReceived += (_, e) => { if (e.Data is not null) stdoutBuffer.AppendLine(e.Data); };
proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderrBuffer.AppendLine(e.Data); };
proc.BeginOutputReadLine();
proc.BeginErrorReadLine();

var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));

var progressBar = Controls.ProgressBar()
    .WithHeader(MarkupParser.Escape($"Running: {string.Join(' ', cmdArgs)}"))
    .Indeterminate(true)
    .Stretch()
    .Build();

var window = new WindowBuilder(system)
    .WithTitle("progress")
    .WithSize(70, 7)
    .Centered()
    .AddControl(progressBar)
    .Build();

system.AddWindow(window);

_ = Task.Run(() =>
{
    proc.WaitForExit();
    system.Shutdown();
});

system.Run();

// Still running: the user closed the UI, which stops the command too.
bool cancelled = !proc.HasExited;
if (cancelled)
    proc.Kill(entireProcessTree: true);
proc.WaitForExit(); // also waits for the last of its output

if (stdoutBuffer.Length > 0)
    Console.Out.Write(stdoutBuffer.ToString());
if (stderrBuffer.Length > 0)
    Console.Error.Write(stderrBuffer.ToString());

return cancelled ? 1 : proc.ExitCode;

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
