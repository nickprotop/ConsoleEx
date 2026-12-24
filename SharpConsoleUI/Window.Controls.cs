// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI
{
	public partial class Window
	{
		/// <inheritdoc/>
		private Layout.IDockSurface? _dockLeft, _dockTop, _dockRight, _dockBottom, _dockBody;

		/// <summary>Controls docked to the left edge, in declaration order.</summary>
		public Layout.IDockSurface DockLeft => _dockLeft ??= new Layout.DockSurface(this, Layout.Dock.Left);

		/// <summary>Controls docked to the top edge, in declaration order.</summary>
		public Layout.IDockSurface DockTop => _dockTop ??= new Layout.DockSurface(this, Layout.Dock.Top);

		/// <summary>Controls docked to the right edge, in declaration order.</summary>
		public Layout.IDockSurface DockRight => _dockRight ??= new Layout.DockSurface(this, Layout.Dock.Right);

		/// <summary>Controls docked to the bottom edge, in declaration order.</summary>
		public Layout.IDockSurface DockBottom => _dockBottom ??= new Layout.DockSurface(this, Layout.Dock.Bottom);

		/// <summary>
		/// Undocked controls, which share whatever space the docked edges leave and scroll together.
		/// </summary>
		public Layout.IDockSurface DockBody => _dockBody ??= new Layout.DockSurface(this, Layout.Dock.None);

		/// <summary>
		/// The surface for a given edge, with <see cref="Layout.Dock.None"/> giving <see cref="DockBody"/>.
		/// </summary>
		/// <remarks>
		/// These are views over <see cref="Controls"/>, not separate collections: a control added
		/// through a surface is an ordinary child with its <see cref="IWindowControl.Dock"/> set,
		/// and one added with <see cref="AddControl"/> after setting <c>Dock</c> appears in the
		/// matching surface. Nothing can drift out of step because there is only one list.
		/// </remarks>
		public Layout.IDockSurface Surface(Layout.Dock edge) => edge switch
		{
			Layout.Dock.Left => DockLeft,
			Layout.Dock.Top => DockTop,
			Layout.Dock.Right => DockRight,
			Layout.Dock.Bottom => DockBottom,
			_ => DockBody,
		};

		// IDockSurfaceProvider names the edges plainly; on a Window those names are already taken
		// by its screen position, so the public properties above carry the Dock prefix and the
		// interface is satisfied explicitly. A caller holding an IDockSurfaceProvider still writes
		// provider.Top; a caller holding a Window writes window.DockTop and never has to wonder
		// whether Top means "the top edge" or "the row this window starts at".
		Layout.IDockSurface Layout.IDockSurfaceProvider.Left => DockLeft;

		Layout.IDockSurface Layout.IDockSurfaceProvider.Top => DockTop;

		Layout.IDockSurface Layout.IDockSurfaceProvider.Right => DockRight;

		Layout.IDockSurface Layout.IDockSurfaceProvider.Bottom => DockBottom;

		Layout.IDockSurface Layout.IDockSurfaceProvider.Body => DockBody;

		/// <inheritdoc/>
		public void AddControl(IWindowControl content)
		{
			lock (_lock)
			{
				// Delegate to content manager for core collection management
				_contentManager.AddControl(_controls, _interactiveContents, content, this);

				// Trigger DOM rebuild so layout is ready for focus/scroll calculations
				EnsureContentReady();

				// Auto-focus the first interactive control added to the window.
				// Only triggers when no control is currently focused (prevents stealing focus).
				if (content is IInteractiveControl && FocusManager.FocusedControl == null)
					FocusManager.MoveFocus(false);

				Invalidate(Invalidation.Relayout);
			}
		}
		/// <summary>
		/// Inserts a control at the specified index.
		/// </summary>
		public void InsertControl(int index, IWindowControl content)
		{
			lock (_lock)
			{
				_contentManager.InsertControl(_controls, _interactiveContents, index, content, this);
				EnsureContentReady();
			}
		}

		/// <summary>
		/// Puts a control immediately before another in the child list, or last when
		/// <paramref name="before"/> is null, adding it if the window does not hold it yet.
		/// </summary>
		/// <remarks>Every other control keeps its place, its focus and its state.</remarks>
		internal void PlaceControlBefore(IWindowControl control, IWindowControl? before)
		{
			if (ReferenceEquals(control, before)) return;

			lock (_lock)
			{
				if (_controls.Contains(control))
				{
					_contentManager.MoveControl(_controls, control, before);
					EnsureContentReady();
					return;
				}

				InsertControl(before == null ? _controls.Count : _controls.IndexOf(before), control);

				if (control is IInteractiveControl && FocusManager.FocusedControl == null)
					FocusManager.MoveFocus(false);
			}
		}

		/// <summary>
		/// Removes all controls from the window and disposes them. A container keeps its children, as in
		/// <see cref="RemoveContent"/>.
		/// </summary>
		public void ClearControls()
		{
			lock (_lock)
			{
				// Let go of them while they are still alive: a control losing focus may repaint itself.
				_savedFocusOnDeactivate = null;
				SelectionManager.ClearSelection();
				FocusManager.SetFocus(null, Controls.FocusReason.Programmatic);

				foreach (var content in _controls.ToList())
				{
					ControlRemoval.Remove(content);
				}

				// Delegate to content manager for core clearing
				_contentManager.ClearControls(_controls, _interactiveContents);
			}
		}

		/// <summary>
		/// Removes a control from this window and disposes it. A container keeps its children, which are
		/// not disposed: it can be added again, or they can be moved to another container.
		/// </summary>
		/// <param name="content">The control to remove.</param>
		public void RemoveContent(IWindowControl content)
		{
			lock (_lock)
			{
				// Whatever this window remembers about the control, or about anything INSIDE it, has to
				// go while the container chain that proves the relationship still exists.
				if (IsWithin(_savedFocusOnDeactivate as IWindowControl, content))
					_savedFocusOnDeactivate = null;
				if (IsWithin(SelectionManager.ActiveSelection as IWindowControl, content))
					SelectionManager.ClearSelection();

				bool wasFocused = IsWithin(FocusManager.FocusedControl as IWindowControl, content);
				if (wasFocused)
					FocusManager.SetFocus(null, Controls.FocusReason.Programmatic);

				// Handle focus logic before removing
				if (content is IInteractiveControl interactiveControl)
				{

					// After clearing, auto-focus next control if one exists
					if (wasFocused && _interactiveContents.Count > 1)
					{
						var nextControl = _interactiveContents.FirstOrDefault(ic => ic != interactiveControl);
						if (nextControl != null)
						{
							FocusManager.SetFocus(nextControl as Controls.IFocusableControl, Controls.FocusReason.Programmatic);
						}
					}
				}

				// Delegate to content manager for core removal
				if (_contentManager.RemoveControl(_controls, _interactiveContents, content))
				{
					// Dispose the control
					ControlRemoval.Remove(content);

					// Trigger DOM rebuild
					EnsureContentReady();

					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>Whether a control is <paramref name="ancestor"/> or sits anywhere inside it.</summary>
		private static bool IsWithin(IWindowControl? control, IWindowControl ancestor)
		{
			for (var current = control; current != null; current = Core.FocusManager.ResolveParentWindowControl(current))
			{
				if (ReferenceEquals(current, ancestor)) return true;
			}
			return false;
		}

		/// <summary>
		/// Determines whether this window contains the specified control.
		/// </summary>
		/// <param name="content">The control to check for.</param>
		/// <returns>True if the control is in this window; otherwise false.</returns>
		public bool ContainsControl(IWindowControl content)
		{
			lock (_lock)
			{
				return _controls.Contains(content);
			}
		}

		/// <summary>
		/// Gets the control at the specified desktop coordinates.
		/// </summary>
		/// <param name="point">The desktop coordinates to check.</param>
		/// <returns>The control at the specified position, or null if none found.</returns>
		public IWindowControl? GetContentFromDesktopCoordinates(Point? point)
		{
			lock (_lock)
			{
				if (point == null) return null;
				if (_windowSystem == null) return null;

				// Translate the coordinates to the relative position within the window
				var relativePosition = GeometryHelpers.TranslateToRelative(this, point, _windowSystem.DesktopUpperLeft.Y);

				return _eventDispatcher?.GetControlAtPosition(relativePosition);
			}
		}

		/// <summary>
		/// Gets a control by its index in the controls collection.
		/// </summary>
		/// <param name="index">The zero-based index of the control.</param>
		/// <returns>The control at the specified index, or null if out of range.</returns>
		public IWindowControl? GetControlByIndex(int index)
		{
			lock (_lock)
			{
				if (index >= 0 && index < _controls.Count)
				{
					return _controls[index];
				}
				return null;
			}
		}

		/// <summary>
		/// Gets a control of type T by its tag value.
		/// </summary>
		/// <typeparam name="T">The type of control to search for.</typeparam>
		/// <param name="tag">The tag value to match.</param>
		/// <returns>The first matching control, or null if not found.</returns>
		public IWindowControl? GetControlByTag<T>(string tag) where T : IWindowControl
		{
			lock (_lock)
			{
				return _controls.FirstOrDefault(c => c is T && c.Tag?.ToString() == tag);
			}
		}

		/// <summary>
		/// Finds a control by name, searching recursively through all containers.
		/// </summary>
		/// <typeparam name="T">The type of control to find.</typeparam>
		/// <param name="name">The name of the control to find.</param>
		/// <returns>The control if found, otherwise null.</returns>
		public T? FindControl<T>(string name) where T : class, IWindowControl
		{
			lock (_lock)
			{
				return FindControlRecursive(_controls, name) as T;
			}
		}

		/// <summary>
		/// Finds a control by name, searching recursively through all containers.
		/// </summary>
		/// <param name="name">The name of the control to find.</param>
		/// <returns>The control if found, otherwise null.</returns>
		public IWindowControl? FindControl(string name)
		{
			lock (_lock)
			{
				return FindControlRecursive(_controls, name);
			}
		}

		/// <summary>
		/// Gets all named controls as a dictionary for batch access.
		/// </summary>
		/// <returns>A dictionary mapping control names to controls.</returns>
		public IReadOnlyDictionary<string, IWindowControl> GetNamedControls()
		{
			var result = new Dictionary<string, IWindowControl>();
			lock (_lock)
			{
				CollectNamedControls(_controls, result);
			}
			return result;
		}

		private static IWindowControl? FindControlRecursive(IEnumerable<IWindowControl> controls, string name)
		{
			foreach (var control in controls)
			{
				if (control.Name == name)
					return control;

				// Search nested containers
				var nested = GetNestedControls(control);
				if (nested != null)
				{
					var found = FindControlRecursive(nested, name);
					if (found != null)
						return found;
				}
			}
			return null;
		}

		private static void CollectNamedControls(IEnumerable<IWindowControl> controls, Dictionary<string, IWindowControl> result)
		{
			foreach (var control in controls)
			{
				if (!string.IsNullOrEmpty(control.Name) && !result.ContainsKey(control.Name))
				{
					result[control.Name] = control;
				}

				// Collect from nested containers
				var nested = GetNestedControls(control);
				if (nested != null)
				{
					CollectNamedControls(nested, result);
				}
			}
		}

		private static IEnumerable<IWindowControl>? GetNestedControls(IWindowControl control)
		{
			return control switch
			{
				ToolbarControl toolbar => toolbar.Items,
				IColumnGridOwner grid => grid.Columns.SelectMany(c => c.Contents),
				ColumnContainer column => column.Contents,
				ScrollablePanelControl panel => panel.Children,
				TabControl tabControl => tabControl.TabPages.Select(tp => tp.Content),
				// Generic container fallback (e.g. GridControl, FlowControl): recurse into the direct
				// children any IContainerControl exposes so named controls nested in grids are found.
				IContainerControl container => container.GetChildren(),
				_ => null
			};
		}

		/// <summary>
		/// Gets a copy of all controls in this window.
		/// </summary>
		/// <returns>A list containing all controls.</returns>
		public List<IWindowControl> GetControls()
		{
			lock (_lock)
			{
				return _controls.ToList(); // Return a copy to avoid external modification
			}
		}

		/// <inheritdoc />
		IReadOnlyList<Controls.IWindowControl> Controls.IControlHost.Children => GetControls();

		/// <inheritdoc />
		void Controls.IControlHost.RemoveControl(Controls.IWindowControl control) => RemoveContent(control);

		/// <summary>
		/// Gets all controls of the specified type.
		/// </summary>
		/// <typeparam name="T">The type of controls to retrieve.</typeparam>
		/// <returns>A list of controls of type T.</returns>
		public List<T> GetControlsByType<T>() where T : IWindowControl
		{
			lock (_lock)
			{
				return _controls.OfType<T>().ToList();
			}
		}

		/// <summary>
		/// Gets the number of controls in this window.
		/// </summary>
		/// <returns>The control count.</returns>
		public int GetControlsCount()
		{
			lock (_lock)
			{
				return _controls.Count;
			}
		}

		/// <summary>
		/// Changes the order of a control in the rendering sequence.
		/// </summary>
		/// <param name="content">The control to reorder.</param>
		/// <param name="newIndex">The new index position for the control.</param>
		public void UpdateContentOrder(IWindowControl content, int newIndex)
		{
			lock (_lock)
			{
				if (_controls.Contains(content) && newIndex >= 0 && newIndex < _controls.Count)
				{
					_controls.Remove(content);
					_controls.Insert(newIndex, content);
					Invalidate(Invalidation.Relayout);
				}
			}
		}
	}
}
