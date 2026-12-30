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
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Windows;

public partial class WindowEventDispatcher
{
	private readonly List<IWindowControl> _pointerPath = new();
	private Point _pointerPosition;
	private Point? _portalPosition;
	private Point? _framePosition;
	private PointerShape? _appliedPointer;
	private bool RetainCapturedPointer => HasMouseCapture && _window.GetIsActive();

	private PointerShape? FramePointer(Point absolute) =>
		_window.GetConsoleWindowSystem?.Input.FramePointer(_window, absolute);

	/// <summary>Holds the pointer of the pressed window edge or title for the duration of a drag.</summary>
	/// <remarks>Call when starting a window move or resize. Control drags retain their press through mouse capture.</remarks>
	/// <param name="absolute">The pressed cell in terminal coordinates, including desktop panels.</param>
	internal void BeginFrameDrag(Point absolute)
	{
		StopWatchingPointer();
		_framePosition = null;
		ApplyPointer(FramePointer(absolute));
	}

	/// <summary>Restores the pointer at the release cell without waiting for another movement.</summary>
	/// <remarks>Use after capture or a window drag ends. During the gesture keep the pointer chosen on press.</remarks>
	/// <param name="absolute">Release position in terminal cells, possibly outside this window.</param>
	internal void RestorePointerAfterDrag(Point absolute)
	{
		var system = _window.GetConsoleWindowSystem;
		if (!_window.GetIsActive() || system?.GetWindowAtPoint(absolute) != _window)
		{
			ResetPointer();
			return;
		}

		var position = GeometryHelpers.TranslateToRelative(_window, absolute, system.DesktopUpperLeft.Y);
		UpdatePointer(GetControlAtPosition(position), position, absolute);
	}

	private void UpdatePointer(IWindowControl? target, Point position, Point absolute)
	{
		if (HasMouseCapture) return;
		_pointerPosition = position;
		_portalPosition = null;
		_framePosition = target == null ? absolute : null;
		WatchPointerPath(target);
		ApplyPointer(target == null ? FramePointer(absolute) : ResolvePointer());
	}

	/// <summary>Updates the pointer over a popup rendered outside the window's layout tree.</summary>
	/// <remarks>Use for desktop portals. In-window portals go through the normal hit test.</remarks>
	/// <param name="content">The popup under the mouse, or null when leaving a capturing popup.</param>
	/// <param name="local">The cell relative to the popup's top-left corner.</param>
	internal void UpdatePortalPointer(IWindowControl? content, Point local)
	{
		if (HasMouseCapture) return;
		_framePosition = null;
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

	private void FramePointerChanged(object? sender, PropertyChangedEventArgs args)
	{
		if (_framePosition is Point absolute)
			ApplyPointer(FramePointer(absolute));
	}

	private void PointerPropertyChanged(object? sender, PropertyChangedEventArgs args)
	{
		if (args.PropertyName == nameof(IWindowControl.Container))
			ResetPointer();
		else if (ShouldRefreshPointer(args.PropertyName))
			ApplyPointer(ResolvePointer());
	}

	private bool ShouldRefreshPointer(string? property)
	{
		if (property is nameof(IWindowControl.Visible) or nameof(IInteractiveControl.IsEnabled)) return true;
		return !HasMouseCapture && PointerProperties.Contains(property);
	}

	private static readonly HashSet<string?> PointerProperties = new(StringComparer.Ordinal)
	{
		nameof(IWindowControl.PointerShape), nameof(MarkupControl.LinkPointerShape),
		nameof(MenuControl.ItemPointerShape), nameof(TabControl.HeaderPointerShape),
		nameof(TableControl.ColumnResizePointerShape), nameof(GridControl.ColumnSplitterPointerShape),
		nameof(GridControl.RowSplitterPointerShape)
	};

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
		_framePosition = null;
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
