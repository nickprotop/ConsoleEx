// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel.Design;
using System.Data.Common;
using System.Drawing;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A grid control that arranges child columns horizontally with optional splitters between them.
	/// Supports keyboard and mouse navigation, focus management, and dynamic column resizing.
	///
	/// <para><b>SIMPLE USAGE (Factory Methods):</b></para>
	/// <code>
	/// // Button row (common pattern)
	/// var buttons = HorizontalGridControl.ButtonRow(
	///     new ButtonControl { Text = "OK" },
	///     new ButtonControl { Text = "Cancel" }
	/// );
	///
	/// // Any controls
	/// var grid = HorizontalGridControl.FromControls(control1, control2, control3);
	/// </code>
	///
	/// <para><b>FLUENT USAGE (For Complex Layouts):</b></para>
	/// <code>
	/// var grid = HorizontalGridControl.Create()
	///     .Column(col => col.Width(48).Add(control1))
	///     .Column(col => col.Flex(2.0).Add(control2))
	///     .WithSplitterAfter(0)
	///     .WithAlignment(HorizontalAlignment.Stretch)
	///     .Build();
	/// </code>
	///
	/// <para><b>SPLITTER API:</b></para>
	/// <code>
	/// // Add splitters using column references (more intuitive than indices)
	/// grid.AddSplitterAfter(column1);  // Adds splitter between column1 and column2
	/// grid.AddSplitterBefore(column2); // Same result as above
	///
	/// // Or add columns with automatic splitters
	/// grid.AddColumn(column1);
	/// grid.AddColumnWithSplitter(column2); // Creates splitter automatically
	/// </code>
	///
	/// <para><b>TRADITIONAL USAGE (Still Supported):</b></para>
	/// <code>
	/// var grid = new HorizontalGridControl();
	/// var column = new ColumnContainer(grid);
	/// column.AddContent(control);
	/// grid.AddColumn(column);
	/// grid.AddSplitter(0, new SplitterControl()); // Add splitter by index
	/// </code>
	///
	/// <para><b>ARCHITECTURE NOTE:</b></para>
	/// <para>
	/// This control is a single-row <see cref="GridControl"/>. Each <see cref="ColumnContainer"/>
	/// is translated into a grid column track via <c>Sync()</c>: an explicit <see cref="ColumnContainer.Width"/>
	/// becomes a Fixed track, a positive <see cref="ColumnContainer.FlexFactor"/> becomes a Star track,
	/// and otherwise the column is Auto-sized. Splitters are interleaved as fixed-width tracks.
	/// Alignment normalization: <c>Sync()</c> force-sets each column's
	/// <see cref="ColumnContainer.HorizontalAlignment"/> to <c>Stretch</c> and
	/// <see cref="ColumnContainer.VerticalAlignment"/> to <c>Fill</c> so that the column fills its
	/// grid cell exactly; reading these properties back after <see cref="AddColumn"/> may therefore
	/// return <c>Stretch</c>/<c>Fill</c> regardless of the value originally set.
	/// </para>
	/// <para>
	/// As a <see cref="GridControl"/> subclass, this control inherits <see cref="IColorRoleableControl"/>:
	/// it has a semantic <c>ColorRole</c>/<c>Outline</c> surface exactly like the grid it now is.
	/// </para>
	/// </summary>
	public partial class HorizontalGridControl : GridControl, IColumnGridOwner, IInteractiveControl, IFocusableControl, ILogicalCursorProvider, IMouseAwareControl, ICursorShapeProvider, IContainerControl, IFocusScope, IContentWidthColumns
	{
		private List<ColumnContainer> _columns = new List<ColumnContainer>();
		private readonly object _gridLock = new();
		/// <summary>
		/// Gets the currently focused child control within the grid.
		/// </summary>
		public IInteractiveControl? FocusedContent => GetFocusedChildFromCoordinator();
		private Dictionary<IInteractiveControl, ColumnContainer> _interactiveContents = new Dictionary<IInteractiveControl, ColumnContainer>();
		private Dictionary<IInteractiveControl, int> _splitterControls = new Dictionary<IInteractiveControl, int>();
		private List<SplitterControl> _splitters = new List<SplitterControl>();
		private Dictionary<ColumnContainer, int?> _savedColumnWidths = new Dictionary<ColumnContainer, int?>();

		/// <summary>
		/// Initializes a new instance of the <see cref="HorizontalGridControl"/> class.
		/// </summary>
		public HorizontalGridControl()
		{
			// HGC columns are flush — the inner grid never gaps. Splitters are real fixed-width
			// columns (see Sync), not gaps.
			ColumnGap = 0;
			RowGap = 0;
		}

		#region Factory Methods

		/// <summary>
		/// Creates a horizontal grid with buttons, commonly used for dialog button rows.
		/// Each button is automatically wrapped in a column.
		/// </summary>
		/// <param name="buttons">The buttons to add to the grid.</param>
		/// <returns>A new HorizontalGridControl containing the buttons, centered horizontally.</returns>
		public static HorizontalGridControl ButtonRow(params ButtonControl[] buttons)
		{
			return ButtonRow(buttons, HorizontalAlignment.Center);
		}

		/// <summary>
		/// Creates a horizontal grid with buttons.
		/// Each button is automatically wrapped in a column.
		/// </summary>
		/// <param name="buttons">The buttons to add to the grid.</param>
		/// <param name="alignment">The horizontal alignment of the grid.</param>
		/// <returns>A new HorizontalGridControl containing the buttons.</returns>
		public static HorizontalGridControl ButtonRow(
			IEnumerable<ButtonControl> buttons,
			HorizontalAlignment alignment = HorizontalAlignment.Center)
		{
			var grid = new HorizontalGridControl { HorizontalAlignment = alignment };

			foreach (var button in buttons)
			{
				var column = new ColumnContainer(grid);
				column.AddContent(button);
				grid.AddColumn(column);
			}

			return grid;
		}

		/// <summary>
		/// Creates a horizontal grid with arbitrary controls.
		/// Each control is automatically wrapped in a column.
		/// </summary>
		/// <param name="controls">The controls to add to the grid.</param>
		/// <param name="alignment">The horizontal alignment of the grid.</param>
		/// <returns>A new HorizontalGridControl containing the controls.</returns>
		public static HorizontalGridControl FromControls(
			IEnumerable<IWindowControl> controls,
			HorizontalAlignment alignment = HorizontalAlignment.Left)
		{
			var grid = new HorizontalGridControl { HorizontalAlignment = alignment };

			foreach (var control in controls)
			{
				var column = new ColumnContainer(grid);
				column.AddContent(control);
				grid.AddColumn(column);
			}

			return grid;
		}

		/// <summary>
		/// Creates a horizontal grid from controls using params syntax.
		/// Each control is automatically wrapped in a column.
		/// </summary>
		/// <param name="controls">The controls to add to the grid.</param>
		/// <returns>A new HorizontalGridControl containing the controls.</returns>
		public static HorizontalGridControl FromControls(params IWindowControl[] controls)
		{
			return FromControls(controls, HorizontalAlignment.Left);
		}

		/// <summary>
		/// Creates a fluent builder for constructing a HorizontalGridControl.
		/// Provides a concise, chainable API for complex grid layouts.
		/// </summary>
		/// <returns>A new HorizontalGridBuilder instance.</returns>
		/// <example>
		/// <code>
		/// var grid = HorizontalGridControl.Create()
		///     .Column(col => col.Width(48).Add(control1))
		///     .Column(col => col.Flex(2.0).Add(control2))
		///     .WithSplitterAfter(0)
		///     .WithAlignment(HorizontalAlignment.Stretch)
		///     .Build();
		/// </code>
		/// </example>
		public static Builders.HorizontalGridBuilder Create()
		{
			return new Builders.HorizontalGridBuilder();
		}

		#endregion

		#region Properties

		/// <inheritdoc/>
		public override HorizontalAlignment HorizontalAlignment
		{ get => base.HorizontalAlignment; set { base.HorizontalAlignment = value; Sync(); } }

		/// <inheritdoc/>
		public override VerticalAlignment VerticalAlignment
		{ get => base.VerticalAlignment; set { base.VerticalAlignment = value; Sync(); } }

		// Nullable-color shadow: HGC's public BackgroundColor has a Color? contract (callers do
		// `hgc.BackgroundColor ?? fallback`). GridControl's is non-nullable Color backed by a Color?.
		// We keep our own nullable copy for an exact round-trip getter, but FORWARD the setter into the
		// base so the value actually reaches GridControl's paint (which fills from the base backing) —
		// otherwise setting HGC.BackgroundColor would be a silent no-op (the bespoke PaintDOM that used
		// to read it was removed when HGC moved to rendering through GridLayout).
		private Color? _bgColorShadow;

		/// <inheritdoc/>
		public new Color? BackgroundColor
		{
			get => _bgColorShadow;
			// Forward into the base so the value reaches GridControl's paint. A null shadow becomes
			// Color.Default — the framework's "unset" sentinel that ColorResolver.Coalesce treats as
			// no-explicit-value (it resolves to no background fill), rather than a literal color.
			set { _bgColorShadow = value; base.BackgroundColor = value ?? Color.Default; }
		}

		/// <summary>
		/// Gets the list of columns contained in this grid.
		/// </summary>
		public List<ColumnContainer> Columns
		{
			get { lock (_gridLock) { return new List<ColumnContainer>(_columns); } }
		}

		/// <summary>
		/// Gets the list of splitters in this grid.
		/// </summary>
		public IReadOnlyList<SplitterControl> Splitters
		{
			get { lock (_gridLock) { return new List<SplitterControl>(_splitters); } }
		}

		/// <summary>
		/// Gets the index of the column to the left of the specified splitter.
		/// </summary>
		/// <param name="splitter">The splitter to look up.</param>
		/// <returns>The index of the left column, or -1 if not found.</returns>
		public int GetSplitterLeftColumnIndex(SplitterControl splitter)
		{
			lock (_gridLock)
			{
				return _splitterControls.TryGetValue(splitter, out int index) ? index : -1;
			}
		}

		/// <inheritdoc/>
		public override IContainer? Container
		{
			get { return base.Container; }
			set
			{
				base.Container = value;
				OnPropertyChanged();
				List<ColumnContainer> columns;
				List<SplitterControl> splitters;
				lock (_gridLock)
				{
					columns = new List<ColumnContainer>(_columns);
					splitters = new List<SplitterControl>(_splitters);
				}
				foreach (var column in columns)
				{
					column.GetConsoleWindowSystem = value?.GetConsoleWindowSystem;
					column.Invalidate(Invalidation.Relayout);
				}

				// Update container for all splitters as well
				foreach (var splitter in splitters)
				{
					splitter.Container = value;
				}
			}
		}

		// Nullable-color shadow with setter forwarded into the base (see BackgroundColor above).
		private Color? _fgColorShadow;

		/// <inheritdoc/>
		public new Color? ForegroundColor
		{
			get => _fgColorShadow;
			// Forward into the base so the value reaches paint. A null shadow becomes Color.Default — the
			// "unset" sentinel ColorResolver.ResolveForeground treats as no-explicit-value, so it resolves
			// to the container/theme foreground (NOT Color.Transparent, which is meaningless for text).
			set { _fgColorShadow = value; base.ForegroundColor = value ?? Color.Default; }
		}

		// HasFocus / IsEnabled retired — HGC inherits GridControl's identical implementations (Task 6).

		/// <inheritdoc/>
		public override bool Visible
		{ get => base.Visible; set { base.Visible = value; } }

		/// <inheritdoc/>
		public override int? Width
		{
			get => base.Width;
			set
			{
				var validatedValue = value.HasValue ? Math.Max(0, value.Value) : value;
				base.Width = validatedValue;
			}
		}

		// WantsMouseEvents / CanFocusWithMouse / CanReceiveFocus / PreferredCursorShape retired — HGC
		// inherits GridControl's implementations. PreferredCursorShape calls the (virtual) coordinator,
		// which HGC overrides below, so the focused-column child's cursor shape still surfaces (Task 6).

		/// <summary>
		/// Gets the currently focused child using FocusManager.
		/// Returns null if no child is focused.
		/// Uses FocusPath for ancestry detection to correctly handle nested scopes.
		/// </summary>
		/// <remarks>
		/// OVERRIDE (kept in Task 6): HGC's columns are transparent <see cref="ColumnContainer"/> cell
		/// children, and <see cref="Core.FocusManager"/> collapses a column out of the focus path (a column
		/// never appears in it). GridControl's base coordinator only matches a cell child that is itself
		/// focused or present in the path, so it cannot attribute a focused column-content to its column.
		/// This override walks HGC's column model directly to find the focused leaf, which the inherited
		/// ProcessKey / cursor / Tab logic then route through correctly.
		/// </remarks>
		protected override IInteractiveControl? GetFocusedChildFromCoordinator()
		{
			var window = (this as IWindowControl).GetParentWindow();
			if (window == null) return null;
			var focused = window.FocusManager.FocusedControl;
			if (focused == null) return null;

			var focusPath = window.FocusManager.FocusPath;

			// Check splitters first (they are direct interactive children)
			foreach (var splitter in _splitterControls.Keys)
			{
				if (ReferenceEquals(splitter, focused))
					return splitter as IInteractiveControl;
			}

			// Search all column contents for the focused control or an ancestor in the focus path.
			// _interactiveContents is not populated, so we walk columns directly.
			List<ColumnContainer> columns;
			lock (_gridLock) { columns = new List<ColumnContainer>(_columns); }
			foreach (var col in columns)
			{
				foreach (var content in col.Contents)
				{
					if (content is IInteractiveControl ic)
					{
						if (ReferenceEquals(content, focused))
							return ic;
						// Check if content is an ancestor of focused via FocusPath
						if (content is IWindowControl wc && focusPath.Contains(wc, ReferenceEqualityComparer.Instance))
							return ic;
					}
				}
			}
			return null;
		}

		#endregion

		// Mouse events (MouseClick/DoubleClick/RightClick/Enter/Leave/Move) retired — HGC inherits
		// GridControl's events (Task 6).

		#region Column/Splitter Management

		/// <summary>
		/// Adds a column to the grid.
		/// </summary>
		/// <param name="column">The column container to add.</param>
		public void AddColumn(ColumnContainer column)
		{
			column.GetConsoleWindowSystem = Container?.GetConsoleWindowSystem;
			lock (_gridLock)
			{
				_columns.Add(column);
			}

			Sync();

			// Force DOM rebuild for runtime addition
			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();

			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Adds a column to the grid and automatically creates a splitter before it.
		/// Convenience method - equivalent to calling AddSplitter() then AddColumn().
		/// If this is the first column, no splitter is added.
		/// </summary>
		/// <param name="column">The column container to add.</param>
		/// <returns>The created splitter control, or null if this is the first column.</returns>
		/// <example>
		/// <code>
		/// var grid = new HorizontalGridControl();
		/// grid.AddColumn(column1);  // First column - no splitter
		/// grid.AddColumnWithSplitter(column2); // Adds splitter between column1 and column2
		/// grid.AddColumnWithSplitter(column3); // Adds splitter between column2 and column3
		/// </code>
		/// </example>
		public SplitterControl? AddColumnWithSplitter(ColumnContainer column)
		{
			// Only add a splitter if there's at least one column already
			bool hasColumns;
			lock (_gridLock) { hasColumns = _columns.Count > 0; }

			if (hasColumns)
			{
				var splitter = new SplitterControl();
				column.GetConsoleWindowSystem = Container?.GetConsoleWindowSystem;
				lock (_gridLock)
				{
					_columns.Add(column);

					// Set up the splitter
					splitter.Container = Container;
					splitter.SetColumns(_columns[_columns.Count - 2], column, this);
					_splitters.Add(splitter);
					_splitterControls[splitter] = _columns.Count - 2;

				}

				// Subscribe to splitter's move event
				splitter.SplitterMoved += OnSplitterMoved;

				Sync();

				// Force DOM rebuild for runtime addition
				(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();

				Invalidate(Invalidation.Relayout);
				return splitter;
			}
			else
			{
				// Just add the column without a splitter
				AddColumn(column);
				return null;
			}
		}

		/// <summary>
		/// Adds a splitter control between two adjacent columns.
		/// </summary>
		/// <param name="leftColumnIndex">The index of the column to the left of the splitter.</param>
		/// <param name="splitterControl">The splitter control to add.</param>
		/// <returns>True if the splitter was added successfully; false if the column index is invalid.</returns>
		public bool AddSplitter(int leftColumnIndex, SplitterControl splitterControl)
		{
			lock (_gridLock)
			{
				// Verify the column indices are valid
				if (leftColumnIndex < 0 || leftColumnIndex >= _columns.Count - 1)
					return false;

				// Set the columns that this splitter will control
				splitterControl.Container = Container;
				splitterControl.SetColumns(_columns[leftColumnIndex], _columns[leftColumnIndex + 1], this);

				// Add the splitter and register it for key handling
				_splitters.Add(splitterControl);
				_splitterControls[splitterControl] = leftColumnIndex;

			}

			// Subscribe to splitter's move event
			splitterControl.SplitterMoved += OnSplitterMoved;

			Sync();

			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
			return true;
		}

		#region Splitter API Convenience Methods

		/// <summary>
		/// Adds a splitter after the specified column.
		/// More intuitive than AddSplitter(index) - you specify the column, not an index.
		/// </summary>
		/// <param name="column">The column after which to add the splitter.</param>
		/// <param name="splitter">The splitter control to add. If null, a new SplitterControl is created.</param>
		/// <returns>True if the splitter was added successfully; false if the column is not found or is the last column.</returns>
		/// <example>
		/// <code>
		/// var col1 = new ColumnContainer(grid);
		/// grid.AddColumn(col1);
		/// var col2 = new ColumnContainer(grid);
		/// grid.AddColumn(col2);
		/// grid.AddSplitterAfter(col1); // Adds splitter between col1 and col2
		/// </code>
		/// </example>
		public bool AddSplitterAfter(ColumnContainer column, SplitterControl? splitter = null)
		{
			int columnIndex;
			lock (_gridLock) { columnIndex = _columns.IndexOf(column); }
			if (columnIndex < 0)
				return false;

			return AddSplitter(columnIndex, splitter ?? new SplitterControl());
		}

		/// <summary>
		/// Adds a splitter before the specified column.
		/// More intuitive than AddSplitter(index) - you specify the column, not an index.
		/// </summary>
		/// <param name="column">The column before which to add the splitter.</param>
		/// <param name="splitter">The splitter control to add. If null, a new SplitterControl is created.</param>
		/// <returns>True if the splitter was added successfully; false if the column is not found or is the first column.</returns>
		/// <example>
		/// <code>
		/// var col1 = new ColumnContainer(grid);
		/// grid.AddColumn(col1);
		/// var col2 = new ColumnContainer(grid);
		/// grid.AddColumn(col2);
		/// grid.AddSplitterBefore(col2); // Adds splitter between col1 and col2
		/// </code>
		/// </example>
		public bool AddSplitterBefore(ColumnContainer column, SplitterControl? splitter = null)
		{
			int columnIndex;
			lock (_gridLock) { columnIndex = _columns.IndexOf(column); }
			if (columnIndex <= 0)
				return false;

			return AddSplitter(columnIndex - 1, splitter ?? new SplitterControl());
		}

		#endregion

		/// <summary>
		/// Removes a column from the grid along with any associated splitters.
		/// </summary>
		/// <param name="column">The column container to remove.</param>
		public void RemoveColumn(ColumnContainer column)
		{
			List<SplitterControl> splittersToRemove;

			lock (_gridLock)
			{
				int index = _columns.IndexOf(column);
				if (index < 0)
					return;

				// Remove any splitters connected to this column
				splittersToRemove = new List<SplitterControl>();

				foreach (var entry in _splitterControls)
				{
					// If splitter is connected to this column (either left or right)
					if (entry.Value == index || entry.Value == index - 1)
					{
						splittersToRemove.Add((SplitterControl)entry.Key);
					}
				}

				// Remove the identified splitters
				foreach (var s in splittersToRemove)
				{
					_splitters.Remove(s);
					_splitterControls.Remove(s);
				}

				// Now remove the column
				_columns.Remove(column);

				// Update remaining splitter indices
				var updatedSplitters = new Dictionary<IInteractiveControl, int>();
				foreach (var entry in _splitterControls)
				{
					int leftColIndex = entry.Value;
					if (leftColIndex > index)
					{
						// Decrement index for splitters that were after the removed column
						updatedSplitters[entry.Key] = leftColIndex - 1;
					}
					else
					{
						updatedSplitters[entry.Key] = leftColIndex;
					}
				}

				_splitterControls = updatedSplitters;

			}

			// Unsubscribe events outside lock
			foreach (var s in splittersToRemove)
			{
				s.SplitterMoved -= OnSplitterMoved;
			}

			Sync();
			ControlRemoval.Release(column);

			// Force DOM rebuild for runtime removal
			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();

			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Removes all columns and splitters from the grid.
		/// </summary>
		public void ClearColumns()
		{
			List<SplitterControl> splittersSnapshot;
			List<ColumnContainer> columnsSnapshot;
			lock (_gridLock)
			{
				splittersSnapshot = new List<SplitterControl>(_splitters);
				columnsSnapshot = new List<ColumnContainer>(_columns);
				_columns.Clear();
				_splitters.Clear();
				_splitterControls.Clear();
				_savedColumnWidths.Clear();
			}

			foreach (var s in splittersSnapshot)
			{
				s.SplitterMoved -= OnSplitterMoved;
			}

			Sync();
			foreach (var column in columnsSnapshot)
				ControlRemoval.Release(column);

			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		#endregion

		#region IFocusScope Implementation

		/// <inheritdoc/>
		/// <remarks>
		/// HorizontalGridControl does not restore a saved focus position when re-entered:
		/// <see cref="GetInitialFocus"/> always returns the first or last focusable child, ignoring the
		/// inherited <see cref="GridControl.SavedFocus"/>.
		/// </remarks>
		public override IFocusableControl? GetInitialFocus(bool backward)
		{
			// HGrid does not restore saved focus — always enter at first or last child.
			SavedFocus = null;
			var children = GetFocusableChildren();
			return backward ? children.LastOrDefault() : children.FirstOrDefault();
		}

		/// <inheritdoc/>
		public override IFocusableControl? GetNextFocus(IFocusableControl current, bool backward)
		{
			var children = GetFocusableChildren();
			var index = children.FindIndex(c => ReferenceEquals(c, current));
			if (index < 0)
			{
				// current is not a direct Tab stop — it is a nested transparent flattenable scope (an
				// inner HGrid/GridControl in a column) whose descendants were spliced into this grid's
				// leaf list by CollectFocusableContent. Step out of it: forward → the stop after its last
				// descendant; backward → the stop before its first. Returns null at the list edges.
				return AdvancePastNestedScope(current, children, backward);
			}
			var nextIndex = backward ? index - 1 : index + 1;
			return (nextIndex >= 0 && nextIndex < children.Count) ? children[nextIndex] : null;
		}

		/// <summary>
		/// When <paramref name="current"/> is a nested flattenable scope whose descendants were spliced
		/// into <paramref name="children"/>, returns the Tab stop immediately AFTER its last descendant
		/// (forward) or BEFORE its first descendant (backward), or <c>null</c> at the list edges. Falls
		/// back to <see cref="GetInitialFocus"/> when <paramref name="current"/> has no descendants in the
		/// list (a genuinely stale reference).
		/// </summary>
		private IFocusableControl? AdvancePastNestedScope(IFocusableControl current, List<IFocusableControl> children, bool backward)
		{
			if (current is not IWindowControl currentWc)
				return GetInitialFocus(backward);

			int first = -1, last = -1;
			for (int i = 0; i < children.Count; i++)
			{
				if (IsFocusDescendantOf(children[i], currentWc))
				{
					if (first < 0) first = i;
					last = i;
				}
			}

			if (first < 0)
				return GetInitialFocus(backward); // no descendants in list — stale reference

			int nextIndex = backward ? first - 1 : last + 1;
			return (nextIndex >= 0 && nextIndex < children.Count) ? children[nextIndex] : null;
		}

		/// <summary>
		/// Returns true if <paramref name="control"/> is <paramref name="ancestor"/> or a descendant of it,
		/// walking parents via the same resolution the FocusManager uses (so transparent
		/// ColumnContainer / HGrid hops are honoured).
		/// </summary>
		private static bool IsFocusDescendantOf(IFocusableControl control, IWindowControl ancestor)
		{
			IWindowControl? cursor = control as IWindowControl;
			while (cursor != null)
			{
				if (ReferenceEquals(cursor, ancestor)) return true;
				cursor = Core.FocusManager.ResolveParentWindowControl(cursor);
			}
			return false;
		}

		/// <summary>
		/// Builds the flat, ordered list of focusable controls for Tab navigation.
		/// ColumnContainers are transparent (CanReceiveFocus=false) — their focusable children
		/// are promoted into the list. SplitterControls are leaf focusable Tab stops.
		/// Ordering: [col0 focusables..., splitter0, col1 focusables..., splitter1, col2 focusables..., ...]
		/// </summary>
		protected override List<IFocusableControl> GetFocusableChildren()
		{
			var result = new List<IFocusableControl>();
			foreach (var child in GetChildren())
			{
				if (child is SplitterControl splitter)
				{
					// SplitterControl is a direct leaf Tab stop
					if (splitter is IFocusableControl fs && fs.CanReceiveFocus && splitter.Visible)
						result.Add(fs);
				}
				else if (child is ColumnContainer column && column.Visible)
				{
					// ColumnContainer is transparent — promote its focusable children
					foreach (var content in column.GetChildren())
					{
						if (!content.Visible) continue;
						CollectFocusableContent(content, result);
					}
				}
			}
			return result;
		}

		/// <summary>
		/// Recursively collects focusable Tab stops from a content control, handling
		/// <see cref="IFocusableContainerWithHeader"/> (header + active-tab children),
		/// <see cref="IFocusScope"/> (opaque single stop), and transparent containers.
		/// </summary>
		private static void CollectFocusableContent(IWindowControl control, List<IFocusableControl> result)
		{
			if (!control.Visible) return;

			// IFocusableContainerWithHeader (e.g. TabControl): header is a Tab stop,
			// then active-tab children are recursively included immediately after.
			if (control is IFocusableContainerWithHeader)
			{
				if (control is IFocusableControl headerFc && headerFc.CanReceiveFocus)
					result.Add(headerFc);
				if (control is IContainerControl headerContainer)
					foreach (var child in headerContainer.GetChildren())
						CollectFocusableContent(child, result);
				return;
			}

			// IFocusScope cell content. Two kinds:
			//   - Opaque scope (CanReceiveFocus=true, e.g. ScrollablePanelControl): one Tab stop; the
			//     scope owns its internal traversal (FocusManager.EnterOrFocus delegates to
			//     scope.GetInitialFocus() when focus reaches it).
			//   - Transparent flattenable scope (CanReceiveFocus=false, e.g. a nested HGrid): splice its
			//     full ordered Tab-stop list in verbatim so its leaf controls participate in this grid's
			//     flat order. Adding it opaque would hand back a non-focusable container (CanReceiveFocus
			//     =false) as a Tab stop, which the FocusManager cannot focus — that broke nested-HGrid
			//     auto-focus and cross-grid Tab cycling.
			if (control is IFocusScope && control is IFocusableControl scopeFc
				&& control is IContainerControl scopeContainer)
			{
				if (scopeFc.CanReceiveFocus)
				{
					result.Add(scopeFc);
					return;
				}
				if (control is IFlattenableFocusScope flattenable)
				{
					result.AddRange(flattenable.GetOrderedTabStops());
					return;
				}
				if (HasAnyFocusableDescendant(scopeContainer))
				{
					result.Add(scopeFc);
					return;
				}
			}

			// Leaf focusable control
			if (control is IFocusableControl f && f.CanReceiveFocus)
			{
				result.Add(f);
				return;
			}

			// Transparent container: recurse into children
			if (control is IContainerControl container)
				foreach (var child in container.GetChildren())
					CollectFocusableContent(child, result);
		}

		private static bool HasAnyFocusableDescendant(IContainerControl container)
		{
			foreach (var child in container.GetChildren())
			{
				if (!child.Visible) continue;
				if (child is IFocusableControl f && f.CanReceiveFocus)
					return true;
				if (child is IContainerControl nested && HasAnyFocusableDescendant(nested))
					return true;
			}
			return false;
		}

		#endregion

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			base.OnDisposing(); // the columns and splitters are the grid's children
			if (ControlRemoval.KeepsChildren) return;

			List<SplitterControl> splitters;
			lock (_gridLock) { splitters = new List<SplitterControl>(_splitters); }
			// Clean up event handlers from splitters
			foreach (var splitter in splitters)
			{
				splitter.SplitterMoved -= OnSplitterMoved;
			}
		}

		private void OnSplitterMoved(object? sender, SplitterMovedEventArgs e)
		{
			if (sender is SplitterControl splitter)
			{
				// Find the index of the left column for this splitter
				// Note: Column widths are already set by SplitterControl.MoveSplitter()
				// This block is kept for potential future use
			}

			// Invalidate the entire grid when a splitter moves
			List<ColumnContainer> columns;
			lock (_gridLock) { columns = new List<ColumnContainer>(_columns); }
			foreach (var column in columns)
			{
				column.Invalidate(Invalidation.Relayout);
			}

			Invalidate(Invalidation.Relayout);
		}
	}
}
