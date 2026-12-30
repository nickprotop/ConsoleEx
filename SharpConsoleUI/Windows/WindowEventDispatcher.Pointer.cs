// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Drawing;
using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Windows;

public partial class WindowEventDispatcher
{
	private readonly List<IWindowControl> _pointerPath = new();
	private Point _pointerPosition;
	private Point? _portalPosition;
	private PointerShape? _appliedPointer;

	private void UpdateCapturedPointer(IWindowControl captured, Events.MouseEventArgs args)
	{
		// Drag events bypass the normal hover path. Never advertise another control during capture.
		var hit = GetControlAtPosition(args.WindowPosition);
		if (!ReferenceEquals(hit, captured) || !_window.GetIsActive())
			ResetPointer();
		else
			UpdatePointer(hit, args.WindowPosition, args.AbsolutePosition);
	}

	private void UpdatePointer(IWindowControl? target, Point position, Point absolute)
	{
		_pointerPosition = position;
		_portalPosition = null;
		WatchPointerPath(target);
		var shape = target == null
			? _window.GetConsoleWindowSystem?.Input.FramePointer(_window, absolute)
			: ResolvePointer();
		ApplyPointer(shape);
	}

	/// <summary>Updates the pointer over a popup rendered outside the window's layout tree.</summary>
	/// <remarks>Use for desktop portals. In-window portals go through the normal hit test.</remarks>
	/// <param name="content">The popup under the mouse, or null when leaving a capturing popup.</param>
	/// <param name="local">The cell relative to the popup's top-left corner.</param>
	internal void UpdatePortalPointer(IWindowControl? content, Point local)
	{
		_portalPosition = local;
		WatchPointerPath(content);
		ApplyPointer(ResolvePointer());
	}

	/// <summary>Releases the pointer owned by a disappearing popup.</summary>
	/// <remarks>Call on removal even when the mouse is stationary. Unrelated popups keep their pointer.</remarks>
	/// <param name="content">The control at the root of the removed popup.</param>
	internal void ForgetPortalPointer(IWindowControl? content)
	{
		if (content != null && _pointerPath.Contains(content)) ResetPointer();
	}

	private void WatchPointerPath(IWindowControl? target)
	{
		if (ReferenceEquals(target, _pointerPath.FirstOrDefault())) return;
		StopWatchingPointer();
		for (var current = target; current != null; current = PointerParent(current))
		{
			_pointerPath.Add(current);
			if (current is INotifyPropertyChanged source) source.PropertyChanged += PointerPropertyChanged;
		}
	}

	private static IWindowControl? PointerParent(IWindowControl control) =>
		control is PortalContentBase { PointerOwner: { } owner } ? owner : control.Container as IWindowControl;

	private void StopWatchingPointer()
	{
		foreach (var control in _pointerPath)
			if (control is INotifyPropertyChanged source) source.PropertyChanged -= PointerPropertyChanged;
		_pointerPath.Clear();
	}

	private void PointerPropertyChanged(object? sender, PropertyChangedEventArgs args)
	{
		if (args.PropertyName == nameof(IWindowControl.Container))
			ResetPointer();
		else if (AffectsPointer(args.PropertyName))
			ApplyPointer(ResolvePointer());
	}

	private static bool AffectsPointer(string? property) =>
		property is nameof(IWindowControl.Visible) or nameof(IInteractiveControl.IsEnabled)
			or nameof(IWindowControl.PointerShape);

	private static bool IsUnavailable(IWindowControl control) =>
		!control.Visible || control is IInteractiveControl { IsEnabled: false };

	private PointerShape? ResolvePointer()
	{
		PointerShape? shape = null;
		foreach (var control in _pointerPath)
		{
			if (IsUnavailable(control)) return null;
			shape ??= PointerFor(control);
		}
		return shape;
	}

	private PointerShape? PointerFor(IWindowControl control)
	{
		if (_portalPosition is Point local)
			return ReferenceEquals(control, _pointerPath[0]) ? control.GetPointerShape(local) : control.PointerShape;

		return control.GetPointerShape(GetControlRelativePosition(control, _pointerPosition));
	}

	private void ResetPointer()
	{
		StopWatchingPointer();
		ApplyPointer(null);
	}

	private void ApplyPointer(PointerShape? shape)
	{
		if (_appliedPointer == shape) return;
		_appliedPointer = shape;
		_window.GetConsoleWindowSystem?.ConsoleDriver.SetPointerShape(shape.ToCssName());
	}
}
