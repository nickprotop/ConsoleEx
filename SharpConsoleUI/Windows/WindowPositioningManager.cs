// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Core;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Rendering;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Windows
{
	/// <summary>
	/// Manages window positioning and resizing operations.
	/// Handles window movement, resizing, bounds validation, and desktop clearing.
	/// Extracted from ConsoleWindowSystem as part of Phase 2.2 refactoring.
	/// </summary>
	public class WindowPositioningManager
	{
		private readonly Renderer _renderer;
		private readonly RenderCoordinator _renderCoordinator;
		private readonly Func<ConsoleWindowSystem> _getWindowSystem;

		/// <summary>
		/// Initializes a new instance of the WindowPositioningManager class.
		/// </summary>
		/// <param name="renderer">Renderer for desktop clearing and region rendering.</param>
		/// <param name="renderCoordinator">Render coordinator for pending desktop clears.</param>
		/// <param name="getWindowSystem">Function to get window system context (lazy to avoid circular dependency).</param>
		public WindowPositioningManager(
			Renderer renderer,
			RenderCoordinator renderCoordinator,
			Func<ConsoleWindowSystem> getWindowSystem)
		{
			_renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
			_renderCoordinator = renderCoordinator ?? throw new ArgumentNullException(nameof(renderCoordinator));
			_getWindowSystem = getWindowSystem ?? throw new ArgumentNullException(nameof(getWindowSystem));
		}

		/// <summary>
		/// Moves a window to a specific position.
		/// </summary>
		/// <param name="window">The window to move.</param>
		/// <param name="newLeft">The new left coordinate.</param>
		/// <param name="newTop">The new top coordinate.</param>
		public void MoveWindowTo(Window window, int newLeft, int newTop)
		{
			if (window == null) return;

			// Only update if position actually changed
			if (newLeft == window.Left && newTop == window.Top)
				return;

			var oldBounds = new Rectangle(window.Left, window.Top, window.Width, window.Height);

			_renderCoordinator.AddPendingDesktopClear(oldBounds);
			window.SetPositionDirect(new Point(newLeft, newTop));  // Use direct setter to avoid recursion
			window.Invalidate(Invalidation.Relayout);

			// Invalidate windows that were underneath (now exposed)
			InvalidateExposedRegions(window, oldBounds);
		}

		/// <summary>
		/// Moves a window by a relative delta.
		/// </summary>
		/// <param name="window">The window to move.</param>
		/// <param name="deltaX">The horizontal movement delta.</param>
		/// <param name="deltaY">The vertical movement delta.</param>
		public void MoveWindowBy(Window window, int deltaX, int deltaY)
		{
			if (window == null) return;

			var context = _getWindowSystem();

			int newLeft = window.Left + deltaX;
			int newTop = window.Top + deltaY;

			var position = WindowReach.Clamp(window, newLeft, newTop, context.DesktopDimensions);
			MoveWindowTo(window, position.X, position.Y);
		}

		/// <summary>
		/// Resizes a window to a new size and position.
		/// </summary>
		/// <param name="window">The window to resize.</param>
		/// <param name="newLeft">The new left coordinate.</param>
		/// <param name="newTop">The new top coordinate.</param>
		/// <param name="newWidth">The new width.</param>
		/// <param name="newHeight">The new height.</param>
		public void ResizeWindowTo(Window window, int newLeft, int newTop, int newWidth, int newHeight)
		{
			if (window == null) return;

			var context = _getWindowSystem();

			// Store the current window bounds before resizing
			var oldBounds = new Rectangle(window.Left, window.Top, window.Width, window.Height);

			newWidth = Math.Max(Configuration.ControlDefaults.DefaultWindowMinimumWidth, newWidth);
			newHeight = Math.Max(Configuration.ControlDefaults.DefaultWindowMinimumHeight, newHeight);

			var bounds = WindowReach.Resize(window, new Rectangle(newLeft, newTop, newWidth, newHeight), context.DesktopDimensions);
			(newLeft, newTop, newWidth, newHeight) = (bounds.Left, bounds.Top, bounds.Width, bounds.Height);

			// Only update if position or size actually changed
			if (newLeft != window.Left || newTop != window.Top ||
				newWidth != window.Width || newHeight != window.Height)
			{
				// Add old bounds to pending clears
				_renderCoordinator.AddPendingDesktopClear(oldBounds);

				// Apply position and size atomically (prevents render thread from
				// seeing partial state between position and size changes)
				window.SetPositionAndSize(new Point(newLeft, newTop), newWidth, newHeight);

				// Invalidate windows that were underneath (now exposed)
				InvalidateExposedRegions(window, oldBounds);
			}
		}

		/// <summary>
		/// Resizes a window by a relative delta.
		/// </summary>
		/// <param name="window">The window to resize.</param>
		/// <param name="deltaWidth">The width change delta.</param>
		/// <param name="deltaHeight">The height change delta.</param>
		public void ResizeWindowBy(Window window, int deltaWidth, int deltaHeight)
		{
			if (window == null) return;

			int newWidth = window.Width + deltaWidth;
			int newHeight = window.Height + deltaHeight;

			ResizeWindowTo(window, window.Left, window.Top, newWidth, newHeight);
		}

		/// <summary>
		/// Performs a move or resize operation with desktop clearing and window invalidation.
		/// Used for keyboard-based window operations.
		/// Uses the same queued rendering approach as mouse drag for consistency.
		/// </summary>
		/// <param name="window">The window to move or resize.</param>
		/// <param name="windowTopologyAction">The type of operation (Move or Resize).</param>
		/// <param name="direction">The direction of the operation.</param>
		public void MoveOrResizeOperation(Window? window, WindowTopologyAction windowTopologyAction, Direction direction)
		{
			if (window == null) return;

			// Store the current window bounds before any operation
			var oldBounds = new Rectangle(window.Left, window.Top, window.Width, window.Height);

			// Use the same queued approach as mouse move for consistent rendering.
			// The pending desktop clear will be processed at the start of UpdateDisplay().
			_renderCoordinator.AddPendingDesktopClear(oldBounds);

			// Invalidate the window which will cause it to redraw at its new position
			// (The actual position/size change happens in the calling HandleMoveInput method)
			window.Invalidate(Invalidation.Relayout);

			// Invalidate windows that were underneath (now exposed) and at new position
			InvalidateExposedRegions(window, oldBounds);
		}

		private Helpers.Size? _arrangedFor;

		/// <summary>Records the desktop size the windows are placed on when the loop starts.</summary>
		internal void NoteDesktopSize() => _arrangedFor = _getWindowSystem().DesktopDimensions;

		/// <summary>
		/// Brings the windows that are neither maximized nor placed back into view after the desktop
		/// changed size. Call once per change, with every such window.
		/// </summary>
		internal void KeepInView(IEnumerable<Window> windows, Helpers.Size desktop)
		{
			var before = _arrangedFor;
			_arrangedFor = desktop;

			foreach (var window in windows)
			{
				var position = WindowReach.AfterDesktopChange(window, before, desktop);
				window.Left = position.X;
				window.Top = position.Y;
			}
		}

		#region Private Helper Methods

		/// <summary>
		/// Invalidates windows that were underneath the moved window and are now exposed,
		/// as well as windows at the new position that need to re-render with updated occlusion.
		/// </summary>
		/// <param name="movedWindow">The window that was moved.</param>
		/// <param name="oldBounds">The old bounds of the moved window.</param>
		private void InvalidateExposedRegions(Window movedWindow, Rectangle oldBounds)
		{
			// Invalidate windows at both OLD position (now exposed) and NEW position (now covered).
			// This ensures proper re-rendering in both areas affected by the move.

			var context = _getWindowSystem();
			var newBounds = new Rectangle(movedWindow.Left, movedWindow.Top,
										   movedWindow.Width, movedWindow.Height);

			foreach (var window in context.Windows.Values)
			{
				if (window == movedWindow)
					continue; // Skip the window that moved

				if (window.ZIndex >= movedWindow.ZIndex)
					continue; // Only invalidate windows that were underneath

				// Check overlap with OLD position (exposed regions that need re-rendering)
				// AND NEW position (newly covered regions that need refresh when uncovered)
				if (GeometryHelpers.DoesRectangleOverlapWindow(oldBounds, window) ||
					GeometryHelpers.DoesRectangleOverlapWindow(newBounds, window))
				{
					window.Invalidate(Invalidation.Relayout);
				}
			}
		}


		#endregion
	}
}
