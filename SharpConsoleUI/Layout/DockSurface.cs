// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections;
using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Layout;

/// <summary>
/// A live view of one edge of a control host. Holds no controls of its own: every read filters
/// the host's children by edge, and every write goes through the host's own add and remove.
/// </summary>
/// <remarks>
/// A view rather than a collection, deliberately. A surface that kept its own list would be a
/// second source of truth, and the two would drift the moment someone set
/// <see cref="IWindowControl.Dock"/> on a child directly or removed it through the host. Here
/// there is nothing to drift: the surface is a question asked of the child list.
/// </remarks>
internal sealed class DockSurface : IDockSurface
{
	private readonly Window _window;
	private IControlHost Host => _window;

	internal DockSurface(Window window, Dock edge)
	{
		_window = window;
		Edge = edge;
	}

	public Dock Edge { get; }

	public IReadOnlyList<IWindowControl> Controls
	{
		get
		{
			var list = new List<IWindowControl>();
			foreach (var c in Host.Children)
			{
				if (c.Dock == Edge)
					list.Add(c);
			}
			return list;
		}
	}

	public int Count
	{
		get
		{
			int n = 0;
			foreach (var c in Host.Children)
			{
				if (c.Dock == Edge)
					n++;
			}
			return n;
		}
	}

	public IWindowControl this[int index] => Controls[index];

	public void Add(IWindowControl control)
	{
		ArgumentNullException.ThrowIfNull(control);

		// Set the edge BEFORE adding: the host may lay out on add, and a control that arrives
		// undocked and is re-docked a moment later would be arranged twice, in two places.
		control.Dock = Edge;

		if (!Host.Children.Contains(control))
			Host.AddControl(control);
	}

	public void Insert(int index, IWindowControl control)
	{
		ArgumentNullException.ThrowIfNull(control);

		var onEdge = Controls;
		if (index < 0 || index > onEdge.Count)
			throw new ArgumentOutOfRangeException(nameof(index),
				$"Index {index} is outside this edge, which holds {onEdge.Count} controls.");

		control.Dock = Edge;

		// Order across the whole list is semantic for docking - a top-docked child declared before a
		// left-docked one spans the full width - so only this control moves, and the others keep both
		// their relative order and their state.
		IWindowControl? before;
		if (index < onEdge.Count)
		{
			before = onEdge[index];
		}
		else if (onEdge.Count == 0 || !Host.Children.Contains(control))
		{
			Add(control);
			return;
		}
		else
		{
			before = FollowingSibling(onEdge[^1]);
		}

		_window.PlaceControlBefore(control, before);
	}

	private IWindowControl? FollowingSibling(IWindowControl control)
	{
		bool found = false;
		foreach (var c in Host.Children)
		{
			if (found) return c;
			found = ReferenceEquals(c, control);
		}
		return null;
	}

	public bool Remove(IWindowControl control)
	{
		if (control == null || control.Dock != Edge || !Host.Children.Contains(control))
			return false;

		Host.RemoveControl(control);
		return true;
	}

	public void Clear()
	{
		foreach (var c in Controls)
			Host.RemoveControl(c);
	}

	public bool Contains(IWindowControl control)
		=> control != null && control.Dock == Edge && Host.Children.Contains(control);

	public IEnumerator<IWindowControl> GetEnumerator() => Controls.GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
