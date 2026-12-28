// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Helpers
{
	/// <summary>
	/// Tells a control that is taken out of its parent from one that is destroyed. Both are disposed, so
	/// that they stop what they are running, but a container that is only taken out keeps its children: it
	/// can be shown again, or they can be moved to another container. One that sets
	/// <see cref="IDisposesChildrenOnRemove.DisposeChildrenOnRemove"/> is destroyed in both cases.
	/// </summary>
	internal static class ControlRemoval
	{
		[ThreadStatic]
		private static bool _isRemoving;

		/// <summary>True while a control is being taken out, when a container leaves its children alone.</summary>
		public static bool KeepsChildren => _isRemoving;

		/// <summary>
		/// Disposes a control that was taken out of its parent, and nothing inside it unless it asks for that.
		/// </summary>
		public static void Remove(IWindowControl control) => Dispose(control, removing: !DisposesChildren(control));

		/// <summary>
		/// For a parent that does not dispose what is taken out of it: destroys a container that asks for that,
		/// and leaves anything else alone.
		/// </summary>
		public static void Release(IWindowControl control)
		{
			if (DisposesChildren(control)) Destroy(control);
		}

		/// <summary>Disposes a control together with what is inside it, also during a removal.</summary>
		public static void Destroy(IWindowControl control) => Dispose(control, removing: false);

		private static bool DisposesChildren(IWindowControl control) =>
			control is IDisposesChildrenOnRemove { DisposeChildrenOnRemove: true };

		private static void Dispose(IWindowControl control, bool removing)
		{
			bool outer = _isRemoving;
			_isRemoving = removing;
			try
			{
				control.Dispose();
			}
			finally
			{
				_isRemoving = outer;
			}
		}
	}
}
