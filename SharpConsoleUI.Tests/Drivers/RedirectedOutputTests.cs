// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Drivers;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// Redirected, stdout belongs to the application: a script that stops before showing its UI must not find
/// terminal codes in what it hands to the next command. The whole pipeline is tested by
/// docs/scripting/check.sh.
/// </summary>
[Collection("TimingSensitive")]
public class RedirectedOutputTests
{
	[Fact]
	public void ADriverThatNeverStartedWritesNothingToRedirectedOutput()
	{
		// The test runner redirects stdout. Windows refuses to construct the driver then.
		if (OperatingSystem.IsWindows() || !Console.IsOutputRedirected) return;

		var output = Console.Out;
		var captured = new StringWriter();
		Console.SetOut(captured);
		try
		{
			new NetConsoleDriver(RenderMode.Buffer).ResetCursorShape();
		}
		finally
		{
			Console.SetOut(output);
		}
		Assert.Empty(captured.ToString());
	}
}
