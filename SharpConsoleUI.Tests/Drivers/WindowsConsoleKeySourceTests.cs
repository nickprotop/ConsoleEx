// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Runtime.InteropServices;
using SharpConsoleUI.Drivers.Input;
using Xunit;
using Record = SharpConsoleUI.Drivers.Input.WindowsConsoleKeySource.InputRecord;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>Which console records are taken many at a time, and which are left to Console.ReadKey.</summary>
public class WindowsConsoleKeySourceTests
{
	private static Record Character(char c) => new()
	{
		EventType = WindowsConsoleKeySource.KeyEventType,
		KeyDown = 1,
		RepeatCount = 1,
		Character = c,
	};

	private static int Count(params Record[] records) => WindowsConsoleKeySource.CountCharacters(records);

	[Fact]
	public void TheRecordHasTheSizeWindowsGivesIt() => Assert.Equal(20, Marshal.SizeOf<Record>());

	[Fact]
	public void ARunOfCharacters_EndsAtTheFirstRecordThatIsMore()
	{
		var plain = Character('a');
		Assert.Equal(0, Count());
		Assert.Equal(3, Count(plain, plain, plain));

		Assert.Equal(1, Count(plain, plain with { VirtualKey = 0x41 }, plain));
		Assert.Equal(1, Count(plain, plain with { ScanCode = 0x1E }, plain));
		Assert.Equal(1, Count(plain, plain with { ControlKeys = 0x08 }, plain));
		Assert.Equal(1, Count(plain, plain with { RepeatCount = 2 }, plain));
		Assert.Equal(1, Count(plain, plain with { KeyDown = 0 }, plain));
		Assert.Equal(1, Count(plain, plain with { Character = 0 }, plain));
		Assert.Equal(1, Count(plain, plain with { EventType = 2 }, plain));
	}
}
