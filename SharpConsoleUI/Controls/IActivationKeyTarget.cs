// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls;

/// <summary>A focusable control that can track Enter and Space through release.</summary>
public interface IActivationKeyTarget
{
	/// <summary>Updates the activation gesture without treating repeats as new presses.</summary>
	/// <remarks>Use for terminals reporting both phases. Ordinary keys still use IInteractiveControl.</remarks>
	/// <param name="key">Enter or Space as reported by the keyboard.</param>
	/// <param name="released">True on release. Ignore a release without a matching press.</param>
	void OnActivationKey(ConsoleKeyInfo key, bool released);
}
