// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Runtime.InteropServices;

namespace SharpConsoleUI.Drivers;

/// <summary>
/// Says when a Ctrl+C or Ctrl+Break signal is about to end the process on Windows, where neither raises
/// <see cref="AppDomain.ProcessExit"/>.
/// </summary>
/// <remarks>
/// Windows asks the handlers of a process newest first, until one takes the signal. All of .NET's
/// (<see cref="Console.CancelKeyPress"/>, <see cref="PosixSignalRegistration"/>) share one of those
/// places, taken by the first registration. A handler added before that one is asked after it, and only
/// when none of them cancelled. If the application registered first, this one is asked before the
/// application is, and cannot know the answer. It then does nothing: an application that goes on must
/// keep its terminal.
/// </remarks>
internal static unsafe class WindowsSignalExit
{
	/// <summary>
	/// Raised on the thread Windows made for the signal. The process ends when it returns, unless a native
	/// handler that is older than this one takes the signal. That answer cannot be known here.
	/// </summary>
	internal static event Action? Ending;

	/// <summary>Set once .NET's handlers ran. Windows makes a new thread for each signal.</summary>
	[ThreadStatic]
	private static bool _applicationWasAsked;

	/// <summary>Held: a registration that is garbage collected is withdrawn.</summary>
	private static readonly PosixSignalRegistration[] _registrations;

	static WindowsSignalExit()
	{
		// The order matters, see above.
		SetConsoleCtrlHandler(&OnSignal, true);
		_registrations =
		[
			PosixSignalRegistration.Create(PosixSignal.SIGINT, _ => _applicationWasAsked = true),  // Ctrl+C
			PosixSignalRegistration.Create(PosixSignal.SIGQUIT, _ => _applicationWasAsked = true), // Ctrl+Break
		];
	}

	[UnmanagedCallersOnly]
	private static int OnSignal(uint type)
	{
		if (_applicationWasAsked) Ending?.Invoke();
		return 0; // not taken: Windows goes on and ends the process
	}

	[DllImport("kernel32.dll")]
	private static extern bool SetConsoleCtrlHandler(delegate* unmanaged<uint, int> handler, bool add);
}
