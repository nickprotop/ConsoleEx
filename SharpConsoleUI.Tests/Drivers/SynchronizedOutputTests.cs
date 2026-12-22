// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.IO;
using System.Linq;
using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using Xunit;
using Color = SharpConsoleUI.Color;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// Focus reports (DEC mode 1004), and the sequences behind the driver's typed terminal calls:
/// the window title, the pointer shape and synchronized frames.
/// </summary>
/// <remarks>Not run beside other tests: it captures Console.Out, which the whole process shares.</remarks>
[Collection("TimingSensitive")]
public class SynchronizedOutputTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AFrame_IsWrappedInASynchronizedUpdate_OnlyWhenAsked(bool synchronized)
	{
		var buffer = new ConsoleBuffer(10, 2, new ConsoleWindowSystemOptions()) { SynchronizedOutput = synchronized };
		buffer.SetNarrowCell(0, 0, 'X', Color.White, Color.Black);

		var original = Console.Out;
		var capture = new StringWriter();
		try
		{
			Console.SetOut(capture);
			buffer.Render();
		}
		finally
		{
			Console.SetOut(original);
		}

		string frame = capture.ToString();
		Assert.Contains("X", frame, StringComparison.Ordinal);
		if (synchronized)
		{
			int begin = frame.IndexOf("\x1b[?2026h", StringComparison.Ordinal);
			int end = frame.IndexOf("\x1b[?2026l", StringComparison.Ordinal);
			Assert.True(begin >= 0 && begin < frame.IndexOf('X') && end > frame.IndexOf('X'));
		}
		else
		{
			Assert.DoesNotContain("2026", frame, StringComparison.Ordinal);
		}
	}
}
