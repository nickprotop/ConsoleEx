// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Charlie
// Email: linux-charlie@ogmaintelligence.ai
// License: MIT
// -----------------------------------------------------------------------

// TerminalHandover: closes the UI, gives the terminal to another program, and
// comes back to show what that program was able to read.
//
// It exists to answer one question by eye: does a stopped UI leave the keyboard
// alone? An editor, a pager or a password prompt started after the UI needs
// every line that is typed from then on.
//
// WHAT TO DO
//   Press Enter, then type "one" and "two" at the two prompts.
//
// WHAT TO LOOK FOR
//   Working : the program received "one" and "two".
//   Not     : "one" is missing, because the stopped UI was still reading.
//
// The first table compares the size the terminal reports with the size in use.
// They differ on a terminal that does not know its size, which can be tried in
// a terminal window that is about to be closed anyway:
//
//   stty cols 0 rows 0; dotnet run --project Examples/TerminalHandover

using System.Diagnostics;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;

string[] typed = ["one", "two"];
string[]? received = null;

while (ShowWindow(typed, received))
	received = ReadInAnotherProgram();

// Shows the window until a key closes it. True when the terminal is to be handed over.
static bool ShowWindow(string[] typed, string[]? received)
{
	bool handOver = false;

	// Read before the UI starts: from then on only the driver should ask the console.
	string reported = $"{Console.WindowWidth} x {Console.WindowHeight}";

	var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));
	var inUse = system.ConsoleDriver.ScreenSize;

	new WindowBuilder(system)
		.WithTitle("Terminal handover")
		.WithSize(64, 21)
		.Centered()
		.AddControl(SizeTable(reported, $"{inUse.Width} x {inUse.Height}"))
		.AddControl(LinesTable(typed, received))
		.AddControl(Controls.Markup()
			.AddLine(Verdict(typed, received))
			.AddLine("")
			.AddLine("[bold]Enter[/] hand the terminal to another program   [bold]Esc[/] quit")
			.WithMargin(2, 1, 2, 0)
			.Build())
		.OnKeyPressed((_, e) =>
		{
			if (e.KeyInfo.Key is not (ConsoleKey.Enter or ConsoleKey.Escape)) return;
			handOver = e.KeyInfo.Key == ConsoleKey.Enter;
			system.Shutdown(0);
		})
		.BuildAndShow();

	system.Run();
	return handOver;
}

static TableControl SizeTable(string reported, string inUse) => TableControl.Create()
	.WithTitle("Terminal size")
	.AddColumn("Reported by the terminal", TextJustification.Left, 27)
	.AddColumn("Used by the UI", TextJustification.Left, 27)
	.AddRow(reported, reported == inUse ? inUse : $"[yellow]{inUse}[/]")
	.Rounded()
	.WithMargin(1, 1, 1, 0)
	.Build();

static TableControl LinesTable(string[] typed, string[]? received)
{
	var table = TableControl.Create()
		.WithTitle("Lines typed after the UI closed")
		.AddColumn("Typed", TextJustification.Left, 27)
		.AddColumn("Received by the program", TextJustification.Left, 27)
		.Rounded()
		.WithMargin(1, 1, 1, 0);

	for (int i = 0; i < typed.Length; i++)
	{
		string cell = "[grey]-[/]";
		if (received != null)
		{
			string colour = received[i] == typed[i] ? "lime" : "red";
			cell = $"[{colour}]{received[i].Replace("[", "[[").Replace("]", "]]")}[/]";
		}
		table.AddRow(typed[i], cell);
	}

	return table.Build();
}

static string Verdict(string[] typed, string[]? received)
{
	if (received == null)
		return $"Press Enter, then type [bold]{typed[0]}[/] and [bold]{typed[1]}[/] at the two prompts.";

	return received.SequenceEqual(typed)
		? "[lime]The program received every line.[/]"
		: "[red]A line went missing: the stopped UI was still reading.[/]";
}

// Stands in for the editor, pager or password prompt that a real application would start.
static string[] ReadInAnotherProgram()
{
	Console.WriteLine("The UI is closed. Another program is reading now.");
	Console.WriteLine();

	if (OperatingSystem.IsWindows())
		return [Prompt("line 1> "), Prompt("line 2> ")];

	// The prompts go to stderr, which is the terminal; what was read comes back on stdout.
	const string script = "for n in 1 2; do printf 'line %s> ' $n >&2; read -r line; printf '%s\\n' \"$line\"; done";
	using var shell = Process.Start(new ProcessStartInfo("/bin/sh", ["-c", script]) { RedirectStandardOutput = true })!;
	string[] lines = [shell.StandardOutput.ReadLine() ?? "", shell.StandardOutput.ReadLine() ?? ""];
	shell.WaitForExit();
	return lines;
}

static string Prompt(string text)
{
	Console.Write(text);
	return Console.ReadLine() ?? "";
}
