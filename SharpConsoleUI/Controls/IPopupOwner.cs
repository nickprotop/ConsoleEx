// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Extensions;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A control that shows a popup of its own: a list, a calendar, a menu. While the popup is open the control is
	/// in <see cref="Window.PopupOwners"/>, and the window closes the popup when the control can no longer be used.
	/// </summary>
	internal interface IPopupOwner : IWindowControl
	{
		/// <summary>Closes the popup. Must work when the control is no longer in the window.</summary>
		void ClosePopup();
	}

	internal static class PopupOwnerExtensions
	{
		/// <summary>Whether the control is enabled and shown in the window: itself and everything it is in.</summary>
		internal static bool IsUsableIn(this IPopupOwner owner, Window window)
		{
			if (owner is IInteractiveControl { IsEnabled: false }) return false;

			IWindowControl? control = owner;
			while (control != null)
			{
				if (!control.Visible) return false;
				var container = control.Container;
				if (container is Window host) return ReferenceEquals(host, window);
				if (container is TabControl tabs && !tabs.GetChildren().Contains(control)) return false;
				if (container is CollapsiblePanel { IsExpanded: false }) return false;
				control = container as IWindowControl;
			}
			return false;
		}
	}
}
