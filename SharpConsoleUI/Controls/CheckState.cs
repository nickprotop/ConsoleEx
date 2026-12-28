// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------


namespace SharpConsoleUI.Controls;

/// <summary>
/// The state of a <see cref="CheckboxControl"/>.
/// </summary>
public enum CheckState
{
	/// <summary>Not checked.</summary>
	Unchecked,

	/// <summary>Checked.</summary>
	Checked,

	/// <summary>
	/// Neither: the things this checkbox stands for disagree or, with
	/// <see cref="CheckboxControl.IsThreeState"/>, the user chose neither.
	/// </summary>
	Mixed,
}
