// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;

namespace SharpConsoleUI.Helpers;

/// <summary>
/// Remembers what the mouse is over, for a control that hands the mouse to its children itself.
/// </summary>
/// <remarks>
/// The window sees such a control as one, so its enter and leave stop there. Without this a child is
/// never told that the mouse has gone, and stays lit.
/// </remarks>
internal sealed class HoverPath
{
	/// <summary>A control under the mouse, and its top left corner as its host counts.</summary>
	internal readonly record struct Step(IWindowControl Control, Point Origin);

	private IReadOnlyList<Step> _path = [];

	/// <summary>Tells the controls when the mouse moves from one to another, or off all of them.</summary>
	/// <param name="path">The controls under the mouse, the innermost first. Empty when there is none.</param>
	/// <param name="args">The event that moved the mouse, with a position as the host counts.</param>
	public void MoveTo(IReadOnlyList<Step> path, MouseEventArgs args)
	{
		var previous = _path;
		_path = path;
		Notify(previous, path, args, MouseFlags.MouseLeave);
		Notify(path, previous, args, MouseFlags.MouseEnter);
	}

	/// <summary>The mouse is over none of the controls any more.</summary>
	/// <param name="args">The event that moved the mouse.</param>
	public void Leave(MouseEventArgs args) => MoveTo([], args);

	/// <summary>Drops the path when a control on it was removed, without telling anyone.</summary>
	/// <param name="control">The removed control.</param>
	public void Forget(IWindowControl control)
	{
		if (Contains(_path, control)) Forget();
	}

	/// <summary>Drops the path without telling anyone.</summary>
	public void Forget() => _path = [];

	/// <summary>Sends an event to one control, at the position it counts itself.</summary>
	/// <param name="step">The control and where it is.</param>
	/// <param name="args">The event, with a position as the host counts.</param>
	/// <returns>True when the control used the event.</returns>
	public static bool Send(Step step, MouseEventArgs args)
	{
		if (step.Control is not IMouseAwareControl { WantsMouseEvents: true } target) return false;
		return target.ProcessMouseEvent(args.WithPosition(
			new Point(args.Position.X - step.Origin.X, args.Position.Y - step.Origin.Y)));
	}

	private static void Notify(IReadOnlyList<Step> path, IReadOnlyList<Step> other, MouseEventArgs args, MouseFlags change)
	{
		foreach (var step in path)
			if (!Contains(other, step.Control))
				Send(step, args.WithReplacedFlags(change));
	}

	private static bool Contains(IReadOnlyList<Step> path, IWindowControl control)
	{
		foreach (var step in path)
			if (ReferenceEquals(step.Control, control)) return true;
		return false;
	}
}
