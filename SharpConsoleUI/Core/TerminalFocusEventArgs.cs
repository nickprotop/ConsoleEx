// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Core;

/// <summary>
/// Says whether the terminal window gained or lost the desktop's focus.
/// </summary>
/// <remarks>
/// Reported by the terminal itself (DEC private mode 1004), so it is the emulator's own
/// window that is meant, not a window of this framework. Only raised when the driver was
/// asked to report focus; see <see cref="Drivers.NetConsoleDriverOptions.ReportFocus"/>.
/// </remarks>
public sealed class TerminalFocusEventArgs : EventArgs
{
	/// <summary>True when the terminal gained focus, false when it lost it.</summary>
	public bool Focused { get; }

	/// <summary>Initializes a new instance of the <see cref="TerminalFocusEventArgs"/> class.</summary>
	public TerminalFocusEventArgs(bool focused) => Focused = focused;
}
