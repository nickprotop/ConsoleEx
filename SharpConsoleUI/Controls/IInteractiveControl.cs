// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Represents a control that can receive keyboard input and be focused.
	/// </summary>
	public interface IInteractiveControl
	{
		/// <summary>Gets or sets whether this control is enabled and can receive input.</summary>
		bool IsEnabled { get; set; }

		/// <summary>
		/// Processes a keyboard input event.
		/// </summary>
		/// <param name="key">The key information for the pressed key.</param>
		/// <returns>True if the key was handled by this control; otherwise, false.</returns>
		bool ProcessKey(ConsoleKeyInfo key);

		/// <summary>
		/// When <c>true</c>, Tab and Shift+Tab are passed to <see cref="ProcessKey"/> instead
		/// of being intercepted for focus traversal. If <see cref="ProcessKey"/> returns
		/// <c>false</c>, the key bubbles back to focus traversal as normal.
		/// Default: <c>false</c>.
		/// </summary>
		bool WantsTabKey => false;

		/// <summary>Whether this control wants the release of a handled Enter or Space press.</summary>
		/// <remarks>
		/// Opt in when the control can show a pressed state. During <see cref="ProcessKey"/>,
		/// check <see cref="Core.FocusManager.PressedControl"/> before deferring activation.
		/// On a terminal without release reports the press must still work on its own.
		/// </remarks>
		bool WantsKeyRelease => false;

		/// <summary>Ends a keyboard press that started in <see cref="ProcessKey"/>.</summary>
		/// <remarks>Clear the pressed state in both cases. Activate only on a matching, uncancelled release.</remarks>
		/// <param name="key">The original Enter or Space key, including its modifiers at press time.</param>
		/// <param name="cancelled">True if the control lost focus or tracking stopped before release.</param>
		void ProcessKeyRelease(ConsoleKeyInfo key, bool cancelled) { }
	}
}
