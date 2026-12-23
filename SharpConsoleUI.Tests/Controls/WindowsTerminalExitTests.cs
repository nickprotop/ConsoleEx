// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls.Terminal;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// A shell that ends by itself. ConPTY keeps its output open after the last process has gone, so
/// the reader used to wait forever and the terminal never said that its shell had ended.
/// </summary>
public class WindowsTerminalExitTests
{
	private const int PatienceMs = 15000;

	private sealed class WindowsFactAttribute : FactAttribute
	{
		public WindowsFactAttribute()
		{
			if (!OperatingSystem.IsWindows()) Skip = "requires Windows (ConPTY)";
		}
	}

	[WindowsFact]
	public void AShellThatEnds_IsReportedWithItsExitCodeAndLastOutput()
	{
		if (!OperatingSystem.IsWindows()) return;

		for (int run = 0; run < 10; run++)
		{
			using var terminal = new TerminalControl("cmd.exe", ["/c", "echo last words& exit 7"]);
			using var exited = new ManualResetEventSlim();
			terminal.ProcessExited += (_, _) => exited.Set();

			Assert.True(SpinWait.SpinUntil(() => exited.IsSet || terminal.IsDisposed, PatienceMs), "the end of the shell went unnoticed");
			Assert.True(SpinWait.SpinUntil(() => terminal.ExitCode != null, PatienceMs), "no exit code");
			Assert.Equal(7, terminal.ExitCode);
			Assert.Contains(terminal.GetTranscript(), line => line.Contains("last words"));
		}
	}

	[WindowsFact]
	public void AShellThatEndsWhileResizing_IsReported()
	{
		if (!OperatingSystem.IsWindows()) return;

		for (int run = 0; run < 20; run++)
		{
			using var backend = new WindowsPtyBackend("cmd.exe", ["/c", "echo resizing& exit 3"], 24, 80);
			using var ended = new ManualResetEventSlim();
			var reader = new Thread(() =>
			{
				var buffer = new byte[4096];
				while (backend.Read(buffer, buffer.Length) > 0) { }
				ended.Set();
			})
			{ IsBackground = true };
			reader.Start();

			var clock = System.Diagnostics.Stopwatch.StartNew();
			for (int i = 0; !ended.IsSet && clock.ElapsedMilliseconds < PatienceMs; i++)
				backend.Resize(20 + i % 10, 70 + i % 20);

			Assert.True(ended.IsSet, "the end of the shell went unnoticed");
			backend.Dispose();
			Assert.Equal(3, backend.ExitCode);
		}
	}
}
