// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// Ctrl+C and Ctrl+Break signals on Windows (issue #128). Each case runs an application in a console of
/// its own, without a window, and compares the console modes the way a shell would find them.
/// </summary>
public class WindowsSignalExitTests
{
	private const uint CtrlC = 0;
	private const uint CtrlBreak = 1;
	private const int PatienceMs = 60000;

	private sealed class WindowsTheoryAttribute : TheoryAttribute
	{
		public WindowsTheoryAttribute()
		{
			if (!OperatingSystem.IsWindows()) Skip = "requires Windows (console modes)";
		}
	}

	[WindowsTheory]
	[InlineData(CtrlC)]
	[InlineData(CtrlBreak)]
	public void ASignalThatEndsTheApplication_LeavesTheModesOfTheShell(uint signal)
	{
		var (before, running, after, ended) = Send(signal, "none");

		Assert.True(ended, "the application is still running");
		Assert.NotEqual(before, running);
		Assert.Equal(before, after);
	}

	/// <summary>Whether it asked for the signal before or after the driver was made.</summary>
	[WindowsTheory]
	[InlineData("key-before")]
	[InlineData("key-after")]
	[InlineData("posix-before")]
	public void AnApplicationThatCancelsTheSignal_KeepsItsTerminal(string handler)
	{
		var (before, running, after, ended) = Send(CtrlC, handler);

		Assert.False(ended, "the signal ended the application");
		Assert.NotEqual(before, running);
		Assert.Equal(running, after);
	}

	private static (string Before, string Running, string After, bool Ended) Send(uint signal, string handler)
	{
		string file = Path.GetTempFileName();
		try
		{
			// The runtime these tests run on, which need not be an installed one.
			string dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet.exe"));
			using var watcher = Process.Start(new ProcessStartInfo(dotnet,
				[typeof(SignalTestApp).Assembly.Location, SignalTestApp.WatchCommand, signal.ToString(), handler, file])
			{ UseShellExecute = false, CreateNoWindow = true })!;
			if (!watcher.WaitForExit(PatienceMs))
			{
				watcher.Kill(entireProcessTree: true);
				Assert.Fail("the console did not answer");
			}
			Assert.Equal(0, watcher.ExitCode);

			string[] lines = File.ReadAllLines(file);
			return (lines[0], lines[1], lines[2], bool.Parse(lines[3]));
		}
		finally
		{
			File.Delete(file);
		}
	}
}
