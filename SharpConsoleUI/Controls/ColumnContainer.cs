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
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A container control that holds child controls vertically within a column of a <see cref="HorizontalGridControl"/>.
	/// Supports layout constraints, focus management, and dynamic content sizing.
	/// </summary>
	public class ColumnContainer : IContainer, IBackgroundFiller, IInteractiveControl, IFocusableControl, IMouseAwareControl, ILayoutAware, IDOMPaintable, IContainerControl, IControlHost, ILogicalCursorProvider, IDisposesChildrenOnRemove
	{
		private HorizontalAlignment _horizontalAlignment = HorizontalAlignment.Left;
		private VerticalAlignment _verticalAlignment = VerticalAlignment.Fill;
		private Color? _backgroundColorValue;
		private ConsoleWindowSystem? _consoleWindowSystem;
		private IContainer? _container;
		private List<IWindowControl> _contents = new List<IWindowControl>();
		private readonly object _contentsLock = new();
		private Color? _foregroundColorValue;
		private IColumnGridOwner? _owner;
		private bool _isEnabled = true;
		private Margin _margin = new Margin(0, 0, 0, 0);
		private Layout.Dock _dock = Layout.Dock.None;
		private bool _visible = true;
		private int? _width;
		private int? _height;

		// Double-click detection
		private int _doubleClickThresholdMs = Configuration.ControlDefaults.DefaultDoubleClickThresholdMs;
		private bool _doubleClickEnabled = true;

		private int _actualX;
		private int _actualY;
		private int _actualWidth;
		private int _actualHeight;

		/// <summary>
		/// Initializes a new instance of the <see cref="ColumnContainer"/> class.
		/// </summary>
		/// <param name="horizontalGridContent">The parent horizontal grid that contains this column.</param>
		public ColumnContainer(HorizontalGridControl horizontalGridContent)
		{
			_owner = horizontalGridContent;
			_consoleWindowSystem = horizontalGridContent.Container?.GetConsoleWindowSystem;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ColumnContainer"/> class owned by an
		/// arbitrary <see cref="IColumnGridOwner"/> (e.g. a grid-backed horizontal strip), not
		/// necessarily a concrete <see cref="HorizontalGridControl"/>.
		/// </summary>
		/// <param name="owner">The grid strip that owns this column.</param>
		public ColumnContainer(IColumnGridOwner owner)
		{
			_owner = owner;
			_consoleWindowSystem = owner.Container?.GetConsoleWindowSystem;
		}

		/// <inheritdoc/>
		public Color BackgroundColor
		{
			// Resolution chain: explicit → Transparent (children use alpha blending, no container fallback needed)
			get => _backgroundColorValue ?? Color.Transparent;
			set
			{
				if (_backgroundColorValue == value) return;
				_backgroundColorValue = value;
				Invalidate(Invalidation.Repaint, this);
			}
		}

		/// <inheritdoc/>
		public Color ForegroundColor
		{
			// Resolution chain: explicit → grid's fg → grid's parent (Window) → theme
			get => _foregroundColorValue ?? _owner?.ForegroundColor
				?? _owner?.Container?.ForegroundColor
				?? Container?.GetConsoleWindowSystem?.Theme?.WindowForegroundColor ?? Color.White;
			set
			{
				if (_foregroundColorValue == value) return;
				_foregroundColorValue = value;
				Invalidate(Invalidation.Repaint, this);
			}
		}

		private bool _propagatingWindowSystem = false;

		/// <inheritdoc/>
		/// <remarks>
		/// Falls back to a LIVE lookup through the owning grid when the cache is empty. The cache is
		/// filled by the grid's Container setter, which reads the window system off the new parent at
		/// the moment of attachment. That read returns null whenever the grid is attached to a parent
		/// that is not itself attached yet, which is the normal order for a built tree: a panel is
		/// filled, the grid goes into the panel, and only then does the panel reach the window. The
		/// cache was then never refilled, because nothing re-runs the grid's setter when the
		/// GRANDPARENT is attached, so every control in the column resolved its colors through a null
		/// window system and fell through to its own hardcoded literal: on the Radio Buttons demo
		/// under Slate, cyan markers on an otherwise correctly themed page.
		/// Reading through the owner on demand cannot go stale, since the owner's own Container
		/// pointer is always current by the time anything paints.
		/// </remarks>
		public ConsoleWindowSystem? GetConsoleWindowSystem
		{
			get => _consoleWindowSystem ?? _owner?.Container?.GetConsoleWindowSystem;
			set
			{
				// Avoid redundant work if value unchanged
				if (_consoleWindowSystem == value)
					return;

				_consoleWindowSystem = value;

				// Propagate to nested HorizontalGridControls if not already propagating (prevents re-entrancy)
				if (!_propagatingWindowSystem)
				{
					_propagatingWindowSystem = true;
					try
					{
						List<IWindowControl> snapshot;
						lock (_contentsLock) { snapshot = new List<IWindowControl>(_contents); }
						foreach (IWindowControl control in snapshot)
						{
							if (control is IColumnGridOwner nestedGrid)
							{
								// Update nested grid's columns (any column-grid owner — HGC or HorizontalGridControl)
								foreach (var column in nestedGrid.Columns)
								{
									column.GetConsoleWindowSystem = value;
								}
							}
						}
					}
					finally
					{
						_propagatingWindowSystem = false;
					}
				}

				// Invalidate contents
				List<IWindowControl> invalidateSnapshot;
				lock (_contentsLock) { invalidateSnapshot = new List<IWindowControl>(_contents); }
				foreach (IWindowControl control in invalidateSnapshot)
				{
					control.Invalidate(Invalidation.Relayout);
				}
				Invalidate(Invalidation.Relayout, this);
			}
		}

		/// <summary>
		/// Gets or sets the parent horizontal grid control.
		/// </summary>
		/// <remarks>
		/// The getter is non-null only when the owner is a concrete <see cref="HorizontalGridControl"/>
		/// (the common case). For a column owned by a non-HGC <see cref="IColumnGridOwner"/> this is null;
		/// use <see cref="OwnerControl"/> for owner-agnostic access.
		/// </remarks>
		public HorizontalGridControl HorizontalGridContent
		{
			get => (_owner as HorizontalGridControl)!;
			set
			{
				_owner = value;
				_consoleWindowSystem = value.Container?.GetConsoleWindowSystem;

				Invalidate(Invalidation.Relayout, this);
			}
		}

		/// <summary>
		/// Gets the control that owns this column (the horizontal grid strip), owner-agnostic.
		/// </summary>
		public IWindowControl? OwnerControl => _owner;

		/// <inheritdoc/>
		public int? Width
		{
			get => _width;
			set
			{
				var validatedValue = value.HasValue ? Math.Max(0, value.Value) : value;
				if (_width != validatedValue)
				{
					_width = validatedValue;
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <inheritdoc/>
		public int? Height
		{
			get => _height;
			set
			{
				var validatedValue = value.HasValue ? Math.Max(0, value.Value) : value;
				if (_height != validatedValue)
				{
					_height = validatedValue;
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>
		/// Gets or sets whether double-click events are enabled for white space clicks.
		/// Default: true.
		/// </summary>
		public bool DoubleClickEnabled
		{
			get => _doubleClickEnabled;
			set => _doubleClickEnabled = value;
		}

		/// <summary>
		/// Gets or sets the double-click threshold in milliseconds.
		/// </summary>
		/// <remarks>
		/// No longer consulted. The double click is derived once, by
		/// <c>MouseGestureRecognizer</c>, so that every control agrees on what one
		/// is; this container used to run a second clock beside it and the two
		/// agreed only by accident. Kept because it is public API, and because
		/// setting it was never harmful - only ineffective from here on.
		/// Configure the timing on the recognizer instead.
		/// </remarks>
		public int DoubleClickThresholdMs
		{
			get => _doubleClickThresholdMs;
			set => _doubleClickThresholdMs = Math.Max(100, value);
		}

		private int? _minWidth;    // what the app asked for, or the widest child when that is more
		private int? _ownMinWidth; // what the app asked for
		private int? _maxWidth;
		private double _flexFactor = 1.0;

		/// <summary>
		/// Gets or sets the minimum width constraint for flexible columns. Null means no minimum, defaults to 1 during layout.
		/// </summary>
		public int? MinWidth
		{
			get => _minWidth;
			set
			{
				_ownMinWidth = value;
				if (_minWidth != value)
				{
					_minWidth = value;
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>
		/// Gets or sets the maximum width constraint for flexible columns. Null means unlimited.
		/// </summary>
		public int? MaxWidth
		{
			get => _maxWidth;
			set
			{
				if (_maxWidth != value)
				{
					_maxWidth = value;
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>
		/// Gets or sets the flex factor for proportional sizing when Width is null. A value of 1.0 means equal share.
		/// </summary>
		public double FlexFactor
		{
			get => _flexFactor;
			set
			{
				if (_flexFactor != value)
				{
					_flexFactor = Math.Max(0, value);
					Invalidate(Invalidation.Relayout);
				}
			}
		}

		#region ILayoutAware Implementation

		/// <inheritdoc/>
		public LayoutRequirements GetLayoutRequirements()
		{
			if (_width.HasValue)
			{
				// Fixed width column
				return LayoutRequirements.Fixed(_width.Value, _horizontalAlignment);
			}
			else
			{
				// Calculate minimum width from content if not explicitly set
				int? effectiveMinWidth = _minWidth;
				List<IWindowControl> layoutSnapshot;
				lock (_contentsLock) { layoutSnapshot = new List<IWindowControl>(_contents); }
				if (!effectiveMinWidth.HasValue && layoutSnapshot.Count > 0)
				{
					// Get the maximum required width from all content controls
					int maxContentWidth = 0;
					foreach (var content in layoutSnapshot)
					{
						// Check if content has an explicit Width requirement
						if (content.Width.HasValue)
						{
							maxContentWidth = Math.Max(maxContentWidth, content.Width.Value);
						}
					}
					if (maxContentWidth > 0)
					{
						effectiveMinWidth = maxContentWidth;
					}
				}

				// Flexible column with optional constraints
				return new LayoutRequirements
				{
					MinWidth = effectiveMinWidth,
					MaxWidth = _maxWidth,
					HorizontalAlignment = _horizontalAlignment,
					FlexFactor = _flexFactor
				};
			}
		}

		/// <inheritdoc/>
		public void OnLayoutAllocated(LayoutAllocation allocation)
		{
			// Layout allocation is now handled by the DOM layout system
		}

		#endregion

		/// <inheritdoc/>
		public int? ContentWidth => GetContentWidth();

		/// <inheritdoc/>
		public int ActualX => _actualX;

		/// <inheritdoc/>
		public int ActualY => _actualY;

		/// <inheritdoc/>
		public int ActualWidth => _actualWidth;

		/// <inheritdoc/>
		public int ActualHeight => _actualHeight;

		/// <inheritdoc/>
		public HorizontalAlignment HorizontalAlignment
		{
			get => _horizontalAlignment;
			set
			{
				if (_horizontalAlignment == value) return;
				_horizontalAlignment = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public VerticalAlignment VerticalAlignment
		{
			get => _verticalAlignment;
			set
			{
				if (_verticalAlignment == value) return;
				_verticalAlignment = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public IContainer? Container
		{
			get => _container ?? _owner?.Container;
			set
			{
				_container = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public Margin Margin
		{
			get => _margin;
			set
			{
				if (_margin.Equals(value)) return;
				_margin = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		/// <remarks>Projected onto <see cref="Dock"/>; see <see cref="IWindowControl.Dock"/>.</remarks>
		public StickyPosition StickyPosition
		{
			get => _dock switch
			{
				Layout.Dock.Top => StickyPosition.Top,
				Layout.Dock.Bottom => StickyPosition.Bottom,
				_ => StickyPosition.None,
			};
			set => Dock = value switch
			{
				StickyPosition.Top => Layout.Dock.Top,
				StickyPosition.Bottom => Layout.Dock.Bottom,
				_ => Layout.Dock.None,
			};
		}

		/// <inheritdoc/>
		public Layout.Dock Dock
		{
			get => _dock;
			set
			{
				if (_dock == value)
					return;

				_dock = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public string? Name { get; set; }

		/// <inheritdoc/>
		public object? Tag { get; set; }

		/// <inheritdoc/>
		public bool Visible
		{
			get => _visible;
			set
			{
				if (_visible == value) return;
				_visible = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Gets the list of child controls in this column.
		/// </summary>
		public IReadOnlyList<IWindowControl> Contents
		{
			get { lock (_contentsLock) { return new List<IWindowControl>(_contents); } }
		}

		/// <inheritdoc />
		IReadOnlyList<IWindowControl> IControlHost.Children => Contents;

		/// <inheritdoc />
		void IControlHost.AddControl(IWindowControl control) => AddContent(control);

		/// <inheritdoc />
		void IControlHost.RemoveControl(IWindowControl control) => RemoveContent(control);

		/// <inheritdoc />
		void IControlHost.ClearControls() => ClearContents();

		/// <summary>
		/// Gets the children of this container for Tab navigation traversal.
		/// Required by IContainerControl interface.
		/// </summary>
		public IReadOnlyList<IWindowControl> GetChildren()
		{
			lock (_contentsLock) { return new List<IWindowControl>(_contents); }
		}

		/// <summary>
		/// Adds a child control to this column.
		/// </summary>
		/// <param name="content">The control to add.</param>
		public void AddContent(IWindowControl content)
		{
			content.Container = this;
			lock (_contentsLock)
			{
				_contents.Add(content);
			}

			// Update MinWidth if content has explicit Width and it's larger than current MinWidth
			// This ensures the column gets enough space during layout distribution
			RaiseMinWidth(content);

			// Force DOM rebuild for runtime addition
			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();

			Invalidate(Invalidation.Relayout);
		}

		private void RaiseMinWidth(IWindowControl content)
		{
			if (content.Width.HasValue && (!_minWidth.HasValue || content.Width.Value > _minWidth.Value))
				_minWidth = content.Width.Value;
		}

		/// <summary>Works the minimum out again without the children that left.</summary>
		private void ResetMinWidth()
		{
			if (_minWidth == _ownMinWidth) return; // no child has raised it

			_minWidth = _ownMinWidth;
			foreach (var content in Contents)
				RaiseMinWidth(content);
		}

		/// <summary>
		/// Inserts a child control at the specified index in this column.
		/// </summary>
		/// <param name="index">The zero-based index at which to insert the control.</param>
		/// <param name="content">The control to insert.</param>
		public void InsertContent(int index, IWindowControl content)
		{
			content.Container = this;
			lock (_contentsLock)
			{
				index = Math.Clamp(index, 0, _contents.Count);
				_contents.Insert(index, content);
			}

			RaiseMinWidth(content);

			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Gets the actual rendered width of this column based on content.
		/// </summary>
		/// <returns>The maximum width required by content, or null if no content.</returns>
		public int? GetContentWidth()
		{
			// If explicit width is set, return that (includes margins already accounted for in Width)
			if (_width.HasValue)
				return _width.Value;

			List<IWindowControl> snapshot;
			lock (_contentsLock) { snapshot = new List<IWindowControl>(_contents); }
			if (snapshot.Count == 0) return _margin.Left + _margin.Right;

			// Calculate width from visible content controls
			int maxWidth = 0;
			foreach (var content in snapshot.Where(c => c.Visible))
			{
				int contentWidth = content.ContentWidth ?? content.Width ?? 0;
				maxWidth = Math.Max(maxWidth, contentWidth);
			}
			return maxWidth + _margin.Left + _margin.Right;
		}

		/// <summary>
		/// Gets all interactive controls contained in this column.
		/// </summary>
		/// <returns>A list of interactive controls.</returns>
		public List<IInteractiveControl> GetInteractiveContents()
		{
			List<IWindowControl> snapshot;
			lock (_contentsLock) { snapshot = new List<IWindowControl>(_contents); }
			List<IInteractiveControl> interactiveContents = new List<IInteractiveControl>();
			foreach (var content in snapshot)
			{
				if (content is IInteractiveControl interactiveContent)
				{
					interactiveContents.Add(interactiveContent);
				}
			}
			return interactiveContents;
		}

		private static readonly ThreadLocal<HashSet<ColumnContainer>> _invalidatingContainers = new(() => new HashSet<ColumnContainer>());

		/// <summary>
		/// Runs <paramref name="body"/> guarded by the per-thread re-entrancy set: if this container is already
		/// mid-invalidation on the current thread, the call is skipped (breaks invalidation cycles). This is the
		/// single source of the re-entrancy protection shared by <see cref="Invalidate(Invalidation, IWindowControl?)"/> and
		/// <see cref="InvalidateOnlyColumnContents"/>.
		/// </summary>
		private void RunGuarded(System.Action body)
		{
			if (_invalidatingContainers.Value!.Contains(this))
				return;
			_invalidatingContainers.Value!.Add(this);
			try { body(); }
			finally { _invalidatingContainers.Value!.Remove(this); }
		}

		/// <inheritdoc/>
		public void Invalidate(Invalidation work, IWindowControl? callerControl = null)
		{
			// Notify the parent grid (guarded against invalidation cycles), unless the grid is the caller.
			if (callerControl == _owner || _owner == null)
				return;
			RunGuarded(() => _owner!.Invalidate(work));
		}

		/// <inheritdoc/>
		public int? GetVisibleHeightForControl(IWindowControl control)
		{
			// ColumnContainer doesn't clip its children, so delegate to parent
			// Navigate through HorizontalGridControl to reach the Window
			// Note: _container may not be set, but _owner.Container should point to Window
			var parentContainer = _owner?.Container;
			return parentContainer?.GetVisibleHeightForControl(control);
		}

		/// <summary>
		/// Invalidates only the child controls within this column without triggering parent invalidation.
		/// </summary>
		/// <param name="work">The invalidation work level to push to each child.</param>
		/// <param name="callerControl">Optional caller control to exclude from invalidation.</param>
		public void InvalidateOnlyColumnContents(Invalidation work, IWindowControl? callerControl = null)
		{
			RunGuarded(() =>
			{
				List<IWindowControl> snapshot;
				lock (_contentsLock) { snapshot = new List<IWindowControl>(_contents); }
				foreach (var content in snapshot)
				{
					// Skip the grid content and the caller to avoid echoing the invalidation back.
					if (content != _owner && content != callerControl)
						content.Invalidate(work);
				}
			});
		}

		/// <summary>
		/// Removes a child from this column WITHOUT disposing it, so the caller can add it back or
		/// place it elsewhere later.
		/// </summary>
		/// <remarks>
		/// <see cref="RemoveContent"/> disposes what it removes, which is correct when the column
		/// owns its children and is the right default. A caller that keeps its own reference and
		/// intends to re-add the same instance needs this instead: a control whose root is a
		/// <see cref="ScrollablePanelControl"/> does not merely detach on dispose, it CLEARS its
		/// child list, so re-adding a disposed page yields an empty one.
		/// </remarks>
		/// <param name="content">The control to detach.</param>
		/// <returns><c>true</c> if the control was a child of this column and was detached.</returns>
		public bool DetachContent(IWindowControl content)
		{
			bool removed;
			lock (_contentsLock)
			{
				removed = _contents.Remove(content);
			}

			if (removed)
			{
				content.Container = null;
				ResetMinWidth();

				(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
				Invalidate(Invalidation.Relayout);
			}

			return removed;
		}

		/// <summary>
		/// Removes a child control from this column and disposes it. Use
		/// <see cref="DetachContent"/> instead when the same instance will be added back later.
		/// </summary>
		/// <param name="content">The control to remove.</param>
		public void RemoveContent(IWindowControl content)
		{
			bool removed;
			lock (_contentsLock)
			{
				removed = _contents.Remove(content);
			}

			if (removed)
			{
				this.ReleaseFocusFrom(content);
				content.Container = null;
				ControlRemoval.Remove(content);
				ResetMinWidth();

				// Force DOM rebuild for runtime removal
				(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();

				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Removes all child controls from this column.
		/// </summary>
		public void ClearContents()
		{
			List<IWindowControl> snapshot;
			lock (_contentsLock)
			{
				snapshot = new List<IWindowControl>(_contents);
				_contents.Clear();
			}

			foreach (var content in snapshot)
			{
				this.ReleaseFocusFrom(content);
				content.Container = null;
				ControlRemoval.Remove(content);
			}
			ResetMinWidth();

			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <inheritdoc/>
		public bool HasFocus
		{
			get => ((IFocusableControl)this).ComputeHasFocus();
		}

		/// <inheritdoc/>
		public bool IsEnabled
		{
			get => _isEnabled;
			set
			{
				if (_isEnabled == value) return;
				_isEnabled = value;
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			// ColumnContainer doesn't process keys directly, delegate to focused content
			var focusManager = (this as IWindowControl).GetParentWindow()?.FocusManager;
			var focusedContent = GetInteractiveContents()
				.FirstOrDefault(c => c is IFocusableControl fc && (focusManager?.IsFocused(fc) ?? false));

			return focusedContent?.ProcessKey(key) ?? false;
		}

		/// <inheritdoc/>
		/// <summary>
		/// ColumnContainer is a layout container and should not be directly focusable.
		/// Focus should go to the controls within this column instead.
		/// </summary>
		public bool CanReceiveFocus => false;

		/// <inheritdoc/>
		public System.Drawing.Point? GetLogicalCursorPosition()
		{
			var focusManager = (this as IWindowControl).GetParentWindow()?.FocusManager;
			var focused = GetInteractiveContents()
				.FirstOrDefault(c => c is IFocusableControl fc && (focusManager?.IsFocused(fc) ?? false));
			return (focused as ILogicalCursorProvider)?.GetLogicalCursorPosition();
		}

		/// <inheritdoc/>
		public void SetLogicalCursorPosition(System.Drawing.Point position)
		{
			var focusManager = (this as IWindowControl).GetParentWindow()?.FocusManager;
			var focused = GetInteractiveContents()
				.FirstOrDefault(c => c is IFocusableControl fc && (focusManager?.IsFocused(fc) ?? false));
			(focused as ILogicalCursorProvider)?.SetLogicalCursorPosition(position);
		}

		/// <inheritdoc/>
		public System.Drawing.Size GetLogicalContentSize()
		{
			List<IWindowControl> snapshot;
			lock (_contentsLock) { snapshot = new List<IWindowControl>(_contents); }
			int totalHeight = _margin.Top + _margin.Bottom;
			int maxWidth = 0;
			int fillChildCount = 0;

			// First pass: sum non-fill children
			foreach (var content in snapshot.Where(c => c.Visible))
			{
				if (content.VerticalAlignment == VerticalAlignment.Fill)
				{
					fillChildCount++;
					// For fill children without constraints, use a reasonable default height
					// This prevents them from reporting 0 or full content height
					totalHeight += 10; // Default reasonable height for fill children
				}
				else
				{
					var size = content.GetLogicalContentSize();
					totalHeight += size.Height;
					maxWidth = Math.Max(maxWidth, size.Width);
				}
			}

			// Get width from all children
			foreach (var content in snapshot.Where(c => c.Visible))
			{
				var size = content.GetLogicalContentSize();
				maxWidth = Math.Max(maxWidth, size.Width);
			}

			return new System.Drawing.Size(maxWidth + _margin.Left + _margin.Right, totalHeight);
		}

		/// <inheritdoc/>
		public void Invalidate(Invalidation work)
		{
			Invalidate(work, null);
		}

		/// <summary>
		/// Finds the control at the specified position within the column.
		/// </summary>
		/// <param name="position">Position relative to the column.</param>
		/// <returns>The control at the position, or null if no control found.</returns>
		public IInteractiveControl? GetControlAtPosition(Point position)
		{
			List<IWindowControl> snapshot;
			lock (_contentsLock) { snapshot = new List<IWindowControl>(_contents); }
			int currentY = _margin.Top;
			foreach (var content in snapshot.Where(c => c.Visible))
			{
				// Use ActualHeight (set after first render) for fill-aligned controls
				// whose GetLogicalContentSize() returns 0
				int contentHeight = content.ActualHeight > 0
					? content.ActualHeight
					: content.GetLogicalContentSize().Height;

				// Check if the position is within this control's bounds
				if (position.Y >= currentY && position.Y < currentY + contentHeight)
				{
					if (content is IInteractiveControl interactiveControl)
					{
						return interactiveControl;
					}
				}

				currentY += contentHeight;
			}

			return null;
		}

		/// <summary>
		/// Checks if the column contains the specified control.
		/// </summary>
		/// <param name="control">The control to check for.</param>
		/// <returns>True if the control is in this column; otherwise, false.</returns>
		public bool ContainsControl(IInteractiveControl control)
		{
			lock (_contentsLock)
			{
				return control is IWindowControl windowControl && _contents.Contains(windowControl);
			}
		}

		/// <summary>
		/// Calculates the position relative to a specific control within the column.
		/// </summary>
		/// <param name="control">The target control.</param>
		/// <param name="columnPosition">Position relative to the column.</param>
		/// <returns>Position relative to the control.</returns>
		public Point GetControlRelativePosition(IInteractiveControl control, Point columnPosition)
		{
			List<IWindowControl> snapshot;
			lock (_contentsLock) { snapshot = new List<IWindowControl>(_contents); }
			int currentY = _margin.Top;
			foreach (var content in snapshot.Where(c => c.Visible))
			{
				if (content == control)
				{
					return new Point(columnPosition.X - _margin.Left, columnPosition.Y - currentY);
				}

				var size = content.GetLogicalContentSize();
				currentY += size.Height;
			}

			return columnPosition; // Fallback if control not found
		}

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int maxWidth = 0;

			// FIX: If we have an explicit width (set by splitter), use it to calculate content width
			// This ensures children measure with the correct width constraints
			int contentMaxWidth;
			if (_width.HasValue)
			{
				// Use explicit width minus margins for child constraints
				contentMaxWidth = Math.Max(0, _width.Value - _margin.Left - _margin.Right);
			}
			else
			{
				// Use constraint width minus margins (original behavior)
				contentMaxWidth = constraints.MaxWidth - _margin.Left - _margin.Right;
			}

			// Use two-pass measurement like VerticalStackLayout to properly handle Fill children
			// First pass: measure non-Fill children to determine fixed height
			int fixedHeight = _margin.Top + _margin.Bottom;
			int fillCount = 0;
			var childSizes = new Dictionary<IWindowControl, LayoutSize>();

			List<IWindowControl> measureSnapshot;
			lock (_contentsLock) { measureSnapshot = new List<IWindowControl>(_contents); }

			foreach (var content in measureSnapshot.Where(c => c.Visible))
			{
				if (content.VerticalAlignment == VerticalAlignment.Fill)
				{
					fillCount++;
				}
				else
				{
					// Measure non-fill children with remaining available height
					if (content is IDOMPaintable paintable)
					{
						var childConstraints = new LayoutConstraints(
							constraints.MinWidth > 0 ? Math.Max(0, constraints.MinWidth - _margin.Left - _margin.Right) : 0,
							contentMaxWidth,
							0,
							Math.Max(0, constraints.MaxHeight - fixedHeight)
						);

						var childSize = paintable.MeasureDOM(childConstraints);
						childSizes[content] = childSize;
						fixedHeight += childSize.Height;
						maxWidth = Math.Max(maxWidth, childSize.Width);
					}
					else
					{
						var size = content.GetLogicalContentSize();
						var layoutSize = new LayoutSize(size.Width, size.Height);
						childSizes[content] = layoutSize;
						fixedHeight += layoutSize.Height;
						maxWidth = Math.Max(maxWidth, layoutSize.Width);
					}
				}
			}

			// Second pass: measure Fill children with remaining space divided among them.
			//
			// CRITICAL (unbounded guard): "Fill" means "expand to fill the remaining height of a
			// FINITE slot". When the incoming MaxHeight is UNBOUNDED (int.MaxValue — e.g. a Window
			// content area or a HorizontalGrid measuring a column at loose height), there is no
			// finite slot to fill: dividing int.MaxValue among the Fill children would hand each one
			// a height near 2 billion, which then propagates up as this container's measured
			// DesiredSize and ultimately becomes an arranged bounds.Bottom in the hundreds of
			// millions — an effective hang in any ancestor row-fill loop. In the unbounded case a
			// Fill child cannot "fill", so it measures at its NATURAL content height (loose),
			// identical to how it would size in any auto-sizing parent.
			bool unboundedHeight = constraints.IsHeightEffectivelyUnbounded;
			int remainingHeight = unboundedHeight ? int.MaxValue : Math.Max(0, constraints.MaxHeight - fixedHeight);
			int fillHeight = (!unboundedHeight && fillCount > 0) ? remainingHeight / fillCount : 0;

			foreach (var content in measureSnapshot.Where(c => c.Visible))
			{
				if (content.VerticalAlignment == VerticalAlignment.Fill)
				{
					if (content is IDOMPaintable paintable)
					{
						// Bounded slot: constrain the Fill child to its share (fillHeight).
						// Unbounded slot: measure loose so the child returns its natural height.
						var childConstraints = unboundedHeight
							? LayoutConstraints.Loose(contentMaxWidth, int.MaxValue)
							: new LayoutConstraints(
								constraints.MinWidth > 0 ? Math.Max(0, constraints.MinWidth - _margin.Left - _margin.Right) : 0,
								contentMaxWidth,
								0,
								fillHeight
							);

						var childSize = paintable.MeasureDOM(childConstraints);
						childSizes[content] = childSize;
						maxWidth = Math.Max(maxWidth, childSize.Width);
					}
					else
					{
						var size = content.GetLogicalContentSize();
						var layoutSize = new LayoutSize(size.Width, size.Height);
						childSizes[content] = layoutSize;
						maxWidth = Math.Max(maxWidth, layoutSize.Width);
					}
				}
			}

			// Calculate total height
			int totalHeight = _margin.Top + _margin.Bottom;
			foreach (var size in childSizes.Values)
			{
				totalHeight += size.Height;
			}

			int finalWidth = maxWidth + _margin.Left + _margin.Right;

			// If we have an explicit width, use it
			if (_width.HasValue)
			{
				finalWidth = _width.Value;
			}

			return new LayoutSize(
				Math.Clamp(finalWidth, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(totalHeight, constraints.MinHeight, constraints.MaxHeight)
			);
		}


		/// <inheritdoc/>
		public void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			_actualX = bounds.X;
			_actualY = bounds.Y;
			_actualWidth = bounds.Width;
			_actualHeight = bounds.Height;

			// NOTE: Container controls should NOT paint their children here.
			// Children are painted by the DOM tree's child LayoutNodes.
			// This method only paints the container's own content (background, margins).

			var fgColor = ForegroundColor;
			var effectiveBg = _backgroundColorValue ?? Color.Transparent;

			// Fill the entire bounds with background color
			// This provides the background for the container and any margins.
			// Bound the loop itself by the clip rect (always the on-screen viewport) so a
			// pathological bounds.Bottom (e.g. a leaked unbounded measure) can never cause a
			// multi-million-row loop. The previous in-loop clip check already skipped invisible
			// rows; clamping the iteration range fills the exact same visible rows without
			// iterating the invisible ones — behavior-preserving for all normal bounds.
			int fillTop = Math.Max(bounds.Y, clipRect.Y);
			int fillBottom = Math.Min(bounds.Bottom, clipRect.Bottom);
			for (int y = fillTop; y < fillBottom; y++)
			{
				var lineRect = new LayoutRect(bounds.X, y, bounds.Width, 1);
				ControlRenderingHelpers.FillRect(buffer, lineRect, fgColor, effectiveBg);
			}
		}

		#endregion

		#region IMouseAwareControl Implementation

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseDoubleClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseRightClick;

#pragma warning disable CS0067  // Event never raised (interface requirement)
		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseEnter;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseLeave;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseMove;
#pragma warning restore CS0067

		/// <inheritdoc/>
		public bool WantsMouseEvents => IsEnabled && Visible;

		/// <inheritdoc/>
		public bool CanFocusWithMouse => IsEnabled && Visible;

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!Visible || !IsEnabled)
				return false;
			Helpers.MouseCrossing.Raise(this, args, MouseEnter, MouseLeave, MouseMove);

			bool childHandled = false;

			// Find which child control was clicked
			List<IWindowControl> mouseSnapshot;
			lock (_contentsLock) { mouseSnapshot = new List<IWindowControl>(_contents); }
			int currentY = _margin.Top;
			foreach (var content in mouseSnapshot.Where(c => c.Visible))
			{
				// Use ActualHeight (set after first render) for fill-aligned controls
				// whose GetLogicalContentSize() returns 0
				int contentHeight = content.ActualHeight > 0
					? content.ActualHeight
					: content.GetLogicalContentSize().Height;

				// Check if the mouse position is within this control's bounds
				if (args.Position.Y >= currentY && args.Position.Y < currentY + contentHeight)
				{
					// Forward to IMouseAwareControl if applicable. An event on its way up has
					// already been offered to everything below this column.
					if (args.BubbleOriginControl == null && content is IMouseAwareControl mouseAware)
					{
						// Adjust position relative to the child control
						var childPosition = new Point(args.Position.X - _margin.Left, args.Position.Y - currentY);
						var relativeArgs = args.WithPosition(childPosition);

						if (mouseAware.ProcessMouseEvent(relativeArgs))
						{
							args.Handled = true;
							childHandled = true;
						}
					}
					break;
				}

				currentY += contentHeight;
			}

			// Handle white space clicks (no child handled the event)
			if (!childHandled)
			{
				// Parent already validated click is within column bounds
				// Just exclude margin areas
				if (args.Position.X >= _margin.Left && args.Position.Y >= _margin.Top)
				{
					// Adjust position to be relative to content area (exclude margins)
					var contentPosition = new Point(args.Position.X - _margin.Left, args.Position.Y - _margin.Top);
					var contentArgs = args.WithPosition(contentPosition);

					// Handle right-click
					if (args.HasFlag(MouseFlags.Button3Clicked))
					{
						return MouseRightClick.RaiseIfWanted(this, contentArgs);
					}

					// Handle double-click detection (two methods like ListControl)

					// Method 1: Direct flag detection from driver (preferred method)
					if (args.HasFlag(MouseFlags.Button1DoubleClicked) && _doubleClickEnabled)
					{
						return MouseDoubleClick.RaiseIfWanted(this, contentArgs);
					}

					// A click is a click. MouseDoubleClick belongs to the
					// Button1DoubleClicked branch above: the recognizer is the one
					// place that decides what a double click is, and this "fallback"
					// was a second opinion that agreed only by accident.
					if (args.HasFlag(MouseFlags.Button1Clicked))
					{
						return MouseClick.RaiseIfWanted(this, contentArgs);
					}
				}
			}

			return childHandled;
		}

		#endregion

		/// <summary>
		/// Gets or sets whether removing this container from its window or parent also disposes everything
		/// inside it, nested containers included. By default its children stay in it, alive.
		/// </summary>
		public bool DisposeChildrenOnRemove { get; set; }

		/// <inheritdoc/>
		public void Dispose()
		{
			if (ControlRemoval.KeepsChildren) return;

			List<IWindowControl> snapshot;
			lock (_contentsLock)
			{
				snapshot = new List<IWindowControl>(_contents);
				_contents.Clear();
			}
			foreach (var content in snapshot)
			{
				content.Dispose();
			}
		}
	}
}
