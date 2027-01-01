// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.InteropServices;
using SharpConsoleUI.Drivers;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// The entry point of this assembly, for the tests that need a process with a console of its own. The
/// test runner does not call it.
/// </summary>
internal static class SignalTestApp
{
	internal const string WatchCommand = "watch-signal";
	private const string RunCommand = "run-app";

	private const int PatienceMs = 20000;
	private const int StaysAliveMs = 2000;
	private const int StdInputHandle = -10;
	private const int StdOutputHandle = -11;

	private static PosixSignalRegistration? _registration;

	public static int Main(string[] args) => args switch
	{
		[WatchCommand, var signal, var handler, var file] => Watch(uint.Parse(signal), handler, file),
		[RunCommand, var handler, var file] => Run(handler, file),
		_ => 1,
	};

	/// <summary>
	/// The part of the shell: starts the application on its own console, sends the signal, and writes down
	/// the console modes before, while it ran and after, and whether the signal ended it.
	/// </summary>
	private static int Watch(uint signal, string handler, string file)
	{
		// A process can inherit that Ctrl+C is ignored, and hands it on. This one has to outlive the signal.
		SetConsoleCtrlHandler(0, false);
		Console.CancelKeyPress += (_, e) => e.Cancel = true;

		string before = Modes();
		string ready = file + ".ready";
		using var app = Process.Start(new ProcessStartInfo(Environment.ProcessPath!,
			[typeof(SignalTestApp).Assembly.Location, RunCommand, handler, ready])
		{ UseShellExecute = false })!;
		try
		{
			if (!SpinWait.SpinUntil(() => File.Exists(ready) || app.HasExited, PatienceMs) || app.HasExited) return 2;
			string running = Modes();

			GenerateConsoleCtrlEvent(signal, 0);
			bool ended = app.WaitForExit(handler == "none" ? PatienceMs : StaysAliveMs);
			File.WriteAllLines(file, [before, running, Modes(), ended.ToString()]);
			return 0;
		}
		finally
		{
			if (!app.HasExited) app.Kill();
			File.Delete(ready);
		}
	}

	/// <summary>An application of the library that handles the signal in the given way.</summary>
	private static int Run(string handler, string ready)
	{
		if (handler == "key-before") Console.CancelKeyPress += Cancel;
		if (handler == "posix-before") _registration = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => c.Cancel = true);

		var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));
		if (handler == "key-after") Console.CancelKeyPress += Cancel;

		system.EnqueueOnUIThread(() => File.WriteAllText(ready, ""));
		return system.Run();

		static void Cancel(object? sender, ConsoleCancelEventArgs e) => e.Cancel = true;
	}

	private static string Modes()
	{
		GetConsoleMode(GetStdHandle(StdInputHandle), out uint input);
		GetConsoleMode(GetStdHandle(StdOutputHandle), out uint output);
		return $"in=0x{input:X4} out=0x{output:X4}";
	}

	[DllImport("kernel32.dll")]
	private static extern nint GetStdHandle(int handle);

	[DllImport("kernel32.dll")]
	private static extern bool GetConsoleMode(nint handle, out uint mode);

	[DllImport("kernel32.dll")]
	private static extern bool SetConsoleCtrlHandler(nint handler, bool add);

	[DllImport("kernel32.dll")]
	private static extern bool GenerateConsoleCtrlEvent(uint signal, uint processGroup);
}
