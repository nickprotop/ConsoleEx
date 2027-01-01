// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
namespace SharpConsoleUI.Controls;

public partial class TableControl
{
	private PointerShape? _columnResizePointerShape;

	/// <summary>Gets or sets the pointer over draggable column edges. Null keeps the table pointer.</summary>
	public PointerShape? ColumnResizePointerShape
	{
		get => _columnResizePointerShape;
		set => SetPointerProperty(ref _columnResizePointerShape, value);
	}

	/// <inheritdoc/>
	public override PointerShape? GetPointerShape(System.Drawing.Point position)
	{
		if (ColumnResizePointerShape == null || !CanResizeColumns) return PointerShape;
		return IsColumnHandle(position) ? ColumnResizePointerShape : PointerShape;
	}

	private bool CanResizeColumns => !_readOnly && _columnResizeEnabled;

	private bool IsColumnHandle(System.Drawing.Point position) =>
		!IsOnVerticalScrollbar(position.X, position.Y) && !IsOnHorizontalScrollbar(position.Y) && IsColumnBorder(position);

	/// <summary>
	/// Maps a fresh Button1 press position to the sub-region that should own the resulting gesture, in the
	/// same priority order the handler used before capture: vertical scrollbar, then horizontal scrollbar,
	/// then a column border (only when column-resize is enabled and not read-only), else the cells area.
	/// Called ONLY on a fresh press by <see cref="MouseGestureCapture{TRegion}"/>; never re-invoked mid-
	/// gesture, which is what stops a resent-press-on-motion from leaking a resize/cell drag into the wrong
	/// handler when the pointer crosses a different border/scrollbar.
	/// </summary>
	private TableGestureRegion HitTestRegion(MouseEventArgs args)
	{
		if (IsClickOnVerticalScrollbar(args))
			return TableGestureRegion.VScrollbar;

		if (IsClickOnHorizontalScrollbar(args))
			return TableGestureRegion.HScrollbar;

		if (CanResizeColumns && IsColumnBorder(args.Position))
			return TableGestureRegion.ColumnResize;

		return TableGestureRegion.Cells;
	}

	private ScrollbarHover? _barHoverPart;
	private ScrollbarHover _barHover => _barHoverPart ??= new ScrollbarHover(this);

	/// <summary>A cell, the header of a column, or a row between its cells.</summary>
	internal override TooltipPart? TooltipPartAt(System.Drawing.Point position, IWindowControl innermost)
	{
		if (_geometry is not { } geometry) return null;
		var hit = HitTest(position.X, position.Y);
		if (hit.Zone is not (TableHitZone.Cell or TableHitZone.Header or TableHitZone.Row or TableHitZone.Checkbox)) return null;

		int left = geometry.ContentLeft, right = geometry.ContentRight;
		if (hit.ColumnIndex >= 0)
		{
			left = Math.Max(left, geometry.ToScreen(geometry.GetColumnStart(hit.ColumnIndex)));
			right = Math.Min(right, geometry.ToScreen(geometry.GetColumnStart(hit.ColumnIndex) + geometry.GetColumnWidth(hit.ColumnIndex)));
		}
		var (line, height) = hit.DisplayRowIndex >= 0 && geometry.HasRowBands ? geometry.GetBandForRow(hit.DisplayRowIndex) : (position.Y, 1);

		// The same part for every cell of it that the mouse is on.
		var part = new TableHitTestResult(hit.Zone, hit.DisplayRowIndex, hit.DataRowIndex, hit.ColumnIndex, hit.ColumnIndex >= 0 ? 0 : -1);
		return new TooltipPart(part, new Layout.LayoutRect(left, line, Math.Max(1, right - left), Math.Max(1, height)));
	}

	/// <inheritdoc/>
	public bool ProcessMouseEvent(MouseEventArgs args)
	{
		if (!_isEnabled) return false;

		ScrollbarAxis? bar = IsClickOnVerticalScrollbar(args) ? ScrollbarAxis.Vertical
			: IsClickOnHorizontalScrollbar(args) ? ScrollbarAxis.Horizontal : null;
		_barHover.Update(args, _hoverEnabled ? bar : null);

		// Mouse enter/leave/move events
		if (args.HasFlag(MouseFlags.MouseEnter))
		{
			MouseEnter?.Invoke(this, args);
			return true;
		}

		if (args.HasFlag(MouseFlags.MouseLeave))
		{
			if (_hoveredRowIndex != -1)
			{
				_hoveredRowIndex = -1;
				Invalidate(Invalidation.Repaint);
			}
			MouseLeave?.Invoke(this, args);
			return true;
		}

		// Hover tracking
		if (args.HasFlag(MouseFlags.ReportMousePosition))
		{
			if (_hoverEnabled)
			{
				int rowIdx = bar == null ? GetRowIndexAtY(args.Position.Y) : -1;
				if (rowIdx != _hoveredRowIndex)
				{
					_hoveredRowIndex = rowIdx;
					Invalidate(Invalidation.Repaint);
				}
			}

			MouseMove?.Invoke(this, args);

			// A drag reports motion beside the held button; that frame still belongs to the gesture below.
			if (!args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Dragged))
				return true;
		}

		if (_gesture.IsMultiClickTail(args))
			return true;

		// Right-click: select row/cell first, then fire event. When multi-select is enabled, this also
		// extends the range from the anchor to the clicked row (a Shift+click stand-in, since this
		// terminal does not deliver Shift/Ctrl mouse-click modifiers - see ExtendOrMoveSelection).
		if (args.HasFlag(MouseFlags.Button3Clicked))
		{
			if (_isEditing)
				CancelEdit();
			if (!HasFocus && CanFocusWithMouse)
				this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
			int rowIdx = GetRowIndexAtY(args.Position.Y);
			if (rowIdx >= 0)
			{
				if (_multiSelectEnabled && _rightClickExtendsSelection)
				{
					int anchor = RangeAnchor(rowIdx);
					_selectionAnchorRowIndex = anchor;
					ResetSelectedRows();
					SelectRange(anchor, rowIdx);
				}
				SetSelectedRow(rowIdx);
				if (_cellNavigationEnabled)
				{
					int colIdx = GetColumnIndexAtX(args.Position.X);
					if (colIdx >= 0)
					{
						_selectedColumnIndex = colIdx;
						Invalidate(Invalidation.Repaint);
					}
				}
			}
			MouseRightClick?.Invoke(this, args);
			if (IsClickOnHeader(args))
			{
				int headerCol = GetColumnIndexAtX(args.Position.X);
				if (headerCol >= 0)
				{
					var log = Container?.GetConsoleWindowSystem?.LogService;
					Core.AsyncEvent.Raise(HeaderRightClicked, HeaderRightClickedAsync, this, headerCol, log);
				}
			}
			return true;
		}

		// Mouse wheel
		if (args.HasFlag(MouseFlags.WheeledUp))
		{
			if (args.HasFlag(MouseFlags.ButtonShift))
			{
				int oldH = _horizontalScrollOffset;
				_horizontalScrollOffset = Math.Max(0, _horizontalScrollOffset - _mouseWheelScrollSpeed);
				if (_horizontalScrollOffset != oldH)
				{
					Invalidate(Invalidation.Relayout);
					return true;
				}
				return false; // bubble to parent
			}

			int oldOffset = _scrollOffset;
			ScrollOffset = Math.Max(0, _scrollOffset - _mouseWheelScrollSpeed);
			return _scrollOffset != oldOffset; // bubble if didn't scroll
		}

		if (args.HasFlag(MouseFlags.WheeledDown))
		{
			if (args.HasFlag(MouseFlags.ButtonShift))
			{
				int oldH = _horizontalScrollOffset;
				int maxH = ScrollbarGeometry.MaxOffset(
					HorizontalScrollbarMetrics(GetHorizontalScrollbarRect().width, GetTotalColumnsWidth()));
				_horizontalScrollOffset = Math.Max(oldH, Math.Min(maxH, oldH + _mouseWheelScrollSpeed));
				if (_horizontalScrollOffset != oldH)
				{
					Invalidate(Invalidation.Relayout);
					return true;
				}
				return false; // bubble to parent
			}

			int oldOffset = _scrollOffset;
			int maxOffset = MaxScrollOffset();
			ScrollOffset = Math.Min(maxOffset, _scrollOffset + _mouseWheelScrollSpeed);
			return _scrollOffset != oldOffset; // bubble if didn't scroll
		}

		// Double-click (from driver): arrives as its own flag (not Button1Pressed), so it is handled before
		// the gesture router (which only recognises press/drag/release/click). Acts on the cells area; on a
		// scrollbar or a column border the second press is one more press, routed below.
		if (args.HasFlag(MouseFlags.Button1DoubleClicked) && HitTestRegion(args) == TableGestureRegion.Cells)
		{
			_gesture.HoldMultiClick(args);

			// Cancel any active edit before starting a new one
			if (_isEditing)
				CancelEdit();

			if (TryHandleClick(HitTest(args.Position.X, args.Position.Y), 2, args))
			{
				ResetClickPairing();
				MouseDoubleClick?.Invoke(this, args);
				return true;
			}

			// The header checkbox has nothing to activate, so a second quick click is one more click.
			if (IsClickOnHeader(args) && TryToggleFromHeader(args.Position.X))
			{
				MouseDoubleClick?.Invoke(this, args);
				return true;
			}

			int rowIdx = GetRowIndexAtY(args.Position.Y);
			if (rowIdx >= 0)
			{
				SetSelectedRow(rowIdx);

				// Cell navigation: select the clicked cell
				if (_cellNavigationEnabled)
				{
					int colIdx = GetColumnIndexAtX(args.Position.X);
					if (colIdx >= 0)
					{
						_selectedColumnIndex = colIdx;

						// Enter edit mode on double-click if editing is enabled
						if (!_readOnly && _inlineEditingEnabled)
						{
							BeginCellEdit();
							Invalidate(Invalidation.Relayout);
							MouseDoubleClick?.Invoke(this, args);
							return true;
						}
					}
				}

				Core.AsyncEvent.Raise(RowActivated, RowActivatedAsync, this, rowIdx, Container?.GetConsoleWindowSystem?.LogService);
			}
			MouseDoubleClick?.Invoke(this, args);
			return true;
		}

		// Button1 gesture routing (press / drag / release / click).
		// A fresh press hit-tests one of { VScrollbar, HScrollbar, ColumnResize, Cells } and captures it;
		// every subsequent resent press/drag routes to the captured region WITHOUT re-hit-testing. This is
		// what stops a column-resize drag whose pointer wanders off the border (or a cell drag crossing a
		// column border/scrollbar) from being re-hit-tested into the wrong handler.
		if (args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Dragged,
			MouseFlags.Button1Released, MouseFlags.Button1Clicked))
		{
			var route = _gesture.Route(args, HitTestRegion);
			if (route.Phase != GesturePhase.None)
			{
				return DispatchGesture(route.Phase, route.Region, args);
			}

			// A bare Button1Clicked with no prior captured press (some drivers/tests deliver a click without a
			// separate Button1Pressed). Synthesize a full click: hit-test the region fresh and dispatch Down
			// then Up, so discrete click actions (header sort, row selection, scrollbar arrow/track) still fire.
			if (args.HasFlag(MouseFlags.Button1Clicked))
			{
				var region = HitTestRegion(args);
				DispatchGesture(GesturePhase.Down, region, args);
				return DispatchGesture(GesturePhase.Up, region, args);
			}
		}

		// Let scroll events bubble
		return false;
	}

	#region Per-region gesture handlers

	/// <summary>Routes a gesture phase to the handler for the given region.</summary>
	private bool DispatchGesture(GesturePhase phase, TableGestureRegion region, MouseEventArgs args) => region switch
	{
		TableGestureRegion.VScrollbar => HandleVScrollbarGesture(phase, args),
		TableGestureRegion.HScrollbar => HandleHScrollbarGesture(phase, args),
		TableGestureRegion.ColumnResize => HandleColumnResizeGesture(phase, args),
		_ => HandleCellsGesture(phase, args),
	};

	/// <summary>
	/// Vertical scrollbar gesture: Down = arrow / thumb-start / track-page; Move = apply the thumb-drag
	/// delta if a thumb drag was started on Down; Up = end.
	/// </summary>
	private bool HandleVScrollbarGesture(GesturePhase phase, MouseEventArgs args)
	{
		switch (phase)
		{
			case GesturePhase.Down:
				if (_isEditing)
					CancelEdit();
				if (!HasFocus && CanFocusWithMouse)
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
				_vThumbDragging = false;
				HandleVerticalScrollbarThumbPress(args);
				if (!_vThumbDragging)
					HandleVerticalScrollbarClick(args);
				return true;

			case GesturePhase.Move:
				// Only a thumb-drag (not an arrow/track-page Down) tracks subsequent motion. The captured
				// region keeps the drag glued to the scrollbar even when the pointer leaves the track column.
				if (_vThumbDragging)
					HandleVerticalScrollbarDrag(args);
				return true;

			default: // Up
				_vThumbDragging = false;
				return true;
		}
	}

	/// <summary>
	/// Horizontal scrollbar gesture: Down = arrow / thumb-start / track-page; Move = apply the thumb-drag
	/// delta if a thumb drag was started on Down; Up = end.
	/// </summary>
	private bool HandleHScrollbarGesture(GesturePhase phase, MouseEventArgs args)
	{
		switch (phase)
		{
			case GesturePhase.Down:
				if (_isEditing)
					CancelEdit();
				if (!HasFocus && CanFocusWithMouse)
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
				_hThumbDragging = false;
				HandleHorizontalScrollbarThumbPress(args);
				if (!_hThumbDragging)
					HandleHorizontalScrollbarClick(args);
				return true;

			case GesturePhase.Move:
				if (_hThumbDragging)
					HandleHorizontalScrollbarDrag(args);
				return true;

			default: // Up
				_hThumbDragging = false;
				return true;
		}
	}

	/// <summary>
	/// Column-resize gesture: Down begins the resize on the pressed border; Move applies the resize delta
	/// (the captured region keeps resizing the ORIGINAL column even if the pointer wanders off the border or
	/// past the next column); Up ends it.
	/// </summary>
	private bool HandleColumnResizeGesture(GesturePhase phase, MouseEventArgs args)
	{
		switch (phase)
		{
			case GesturePhase.Down:
				if (_isEditing)
					CancelEdit();
				if (!HasFocus && CanFocusWithMouse)
					this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
				BeginColumnResize(args);
				return true;

			case GesturePhase.Move:
				HandleColumnResizeDrag(args);
				return true;

			default: // Up
				return true;
		}
	}

	/// <summary>
	/// Cells gesture: Down cancels any edit, sets focus and moves the cursor to the pressed row; Up (the
	/// Button1Clicked) performs the discrete click actions (header sort, selection / multi-select toggling,
	/// cell navigation, double-click detection); Move is consumed so a cell drag stays owned by the cells
	/// area even when it crosses a column border or scrollbar.
	/// </summary>
	private bool HandleCellsGesture(GesturePhase phase, MouseEventArgs args)
	{
		if (phase == GesturePhase.Down)
		{
			// Cancel any active cell edit before changing selection
			if (_isEditing)
				CancelEdit();

			// Set focus on click
			if (!HasFocus && CanFocusWithMouse)
				this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);

			// Fresh press over a data row: just move the cursor, don't touch multi-select state
			// (multi-select toggling happens on the Button1Clicked / Up phase to avoid double-toggle).
			// EXCEPTION: a Shift-click's range (Up phase below) is anchored on whatever _selectedRowIndex
			// was BEFORE this click - moving it here first would make every range collapse to just the
			// pressed row (anchor == target).
			int pressRow = GetRowIndexAtY(args.Position.Y);

			// A plain (no Ctrl/Shift) press on a data row seeds a click-and-drag range select - the mouse-only
			// stand-in for Shift+Click, since terminals routinely swallow Shift+Click for native text selection.
			_isRowDragSelecting = _multiSelectEnabled && pressRow >= 0 && !IsClickOnHeader(args)
				&& !args.HasFlag(MouseFlags.ButtonShift) && !args.HasFlag(MouseFlags.ButtonCtrl)
				&& !(_checkboxMode && IsClickOnCheckbox(args.Position.X));

			// A Ctrl-held press on a data row seeds a Ctrl+drag: additional ranges added on top of whatever
			// was already selected, instead of the plain drag's "replace the whole selection" behavior.
			bool isCtrlDragSelecting = _multiSelectEnabled && pressRow >= 0 && !IsClickOnHeader(args)
				&& args.HasFlag(MouseFlags.ButtonCtrl) && !args.HasFlag(MouseFlags.ButtonShift)
				&& !(_checkboxMode && IsClickOnCheckbox(args.Position.X));
			_ctrlDragBaseSelection = isCtrlDragSelecting ? new HashSet<int>(_selectedRowIndices) : null;

			if (_isRowDragSelecting || isCtrlDragSelecting)
				_selectionAnchorRowIndex = pressRow;

			if (pressRow >= 0 && !(_multiSelectEnabled && args.HasFlag(MouseFlags.ButtonShift)))
				SetSelectedRow(pressRow);
			return true;
		}

		if (phase == GesturePhase.Move)
		{
			// A cell drag stays owned by the cells area. A plain-press drag seeded above extends the
			// multi-select range live to the row under the pointer.
			if (_isRowDragSelecting)
			{
				int dragRowIdx = GetRowIndexAtY(args.Position.Y);
				if (dragRowIdx >= 0)
				{
					ResetSelectedRows();
					SelectRange(_selectionAnchorRowIndex, dragRowIdx);
					SetSelectedRow(dragRowIdx);
				}
			}
			else if (_ctrlDragBaseSelection != null)
			{
				// Recompute from the pre-drag snapshot each time (rather than accumulating) so backtracking
				// the pointer past the anchor correctly drops rows the live preview had added.
				int dragRowIdx = GetRowIndexAtY(args.Position.Y);
				if (dragRowIdx >= 0)
				{
					ResetSelectedRows();
					RestoreSelectedRows(_ctrlDragBaseSelection);
					SelectRange(_selectionAnchorRowIndex, dragRowIdx);
					SetSelectedRow(dragRowIdx);
				}
			}
			return true;
		}

		// Up phase: the Button1Clicked discrete actions. If the release did not carry Button1Clicked
		// (e.g. a bare Button1Released ending a press) there is nothing further to do.
		// Captured once here (rather than read from the field below) so every exit path from this phase -
		// header sort, empty-area click, or a normal row click - consistently ends the drag-select gesture.
		bool wasDragSelecting = _isRowDragSelecting;
		HashSet<int>? ctrlDragBase = _ctrlDragBaseSelection;
		_isRowDragSelecting = false;
		_ctrlDragBaseSelection = null;
		if (!args.HasFlag(MouseFlags.Button1Clicked))
			return true;

		// A derived table's own click handling comes first; a click it takes is not paired, sorted or
		// selected on, but is still reported as a click.
		var hit = HitTest(args.Position.X, args.Position.Y);
		if (TryHandleClick(hit, CountClicks(hit.DisplayRowIndex), args))
		{
			ResetClickPairing();
			MouseClick?.Invoke(this, args);
			return true;
		}

		// Header checkbox, then header sort
		if (IsClickOnHeader(args))
		{
			if (TryToggleFromHeader(args.Position.X))
			{
				MouseClick?.Invoke(this, args);
				return true;
			}

			int headerColIdx = GetColumnIndexAtX(args.Position.X);
			if (headerColIdx >= 0 && _sortingEnabled)
				SortByColumn(headerColIdx);
			MouseClick?.Invoke(this, args);
			if (headerColIdx >= 0)
			{
				var log = Container?.GetConsoleWindowSystem?.LogService;
				Core.AsyncEvent.Raise(HeaderClicked, HeaderClickedAsync, this, headerColIdx, log);
			}
			return true;
		}

		// Click on data row
		int rowIdx = GetRowIndexAtY(args.Position.Y);
		if (rowIdx < 0 && _clearSelectionOnEmptyClick)
		{
			// Empty data area click: clear selection entirely.
			if (_multiSelectEnabled)
				ResetSelectedRows();
			SetSelectedRow(-1);
			MouseClick?.Invoke(this, args);
			return true;
		}
		if (rowIdx >= 0)
		{
			if (_multiSelectEnabled && args.HasFlag(MouseFlags.ButtonCtrl))
			{
				// A completed Ctrl+drag (anchor differs from the release row) adds the whole dragged range
				// on top of whatever was selected before the drag; a plain Ctrl+click (no movement) keeps the
				// original single-row toggle behavior.
				if (ctrlDragBase != null && _selectionAnchorRowIndex != rowIdx)
				{
					ResetSelectedRows();
					RestoreSelectedRows(ctrlDragBase);
					SelectRange(_selectionAnchorRowIndex, rowIdx);
				}
				else
				{
					ToggleRowSelection(rowIdx);
				}
				SetSelectedRow(rowIdx);
			}
			else if (_multiSelectEnabled && args.HasFlag(MouseFlags.ButtonShift))
			{
				int anchor = _selectedRowIndex >= 0 ? _selectedRowIndex : 0;
				ResetSelectedRows();
				SelectRange(anchor, rowIdx);
				SetSelectedRow(rowIdx);
			}
			else if (_checkboxMode && IsClickOnCheckbox(args.Position.X))
			{
				// Click on checkbox column — toggle without clearing other selections
				ToggleRowSelection(rowIdx);
				SetSelectedRow(rowIdx);
			}
			else
			{
				if (_multiSelectEnabled)
				{
					// Clear checkboxes when clicking outside checkbox column
					if (_checkboxMode && _dataSource == null && ChecksFollowSelection)
					{
						lock (_tableLock)
						{
							foreach (var row in _rows)
								row.IsChecked = false;
						}
					}
					// A click-and-drag range select (seeded on Down, extended on Move) finalizes here using its
					// original press-row anchor, so a completed drag isn't collapsed back down to the single
					// release row. A plain click (no drag) has anchor == rowIdx, so this degrades to the same
					// single-row selection as before.
					int anchor = wasDragSelecting && _selectionAnchorRowIndex >= 0 ? _selectionAnchorRowIndex : rowIdx;
					ResetSelectedRows();
					SelectRange(anchor, rowIdx);
					// Re-anchor keyboard Shift+Up/Down range-select (see TableControl.Keyboard.cs) here too,
					// so it starts fresh from wherever was just plain-clicked/dragged.
					_selectionAnchorRowIndex = rowIdx;
				}
				SetSelectedRow(rowIdx);
			}

			// Cell navigation: select column
			if (_cellNavigationEnabled)
			{
				int colIdx = GetColumnIndexAtX(args.Position.X);
				if (colIdx >= 0)
				{
					_selectedColumnIndex = colIdx;
					Invalidate(Invalidation.Repaint);
				}
			}

			// A click selects, and only that. Activation belongs to the
			// Button1DoubleClicked branch above, because the recognizer is the one
			// place that decides what a double click is - a second opinion here
			// would agree with it only by accident.
		}

		MouseClick?.Invoke(this, args);
		return true;
	}

	#endregion

	#region Gestures Across Row Changes

	/// <summary>
	/// Ends what the pointer was in the middle of when the displayed rows change underneath it: a
	/// first click waiting for its second, and a drag selecting a range.
	/// </summary>
	/// <remarks>
	/// Both are held as display positions, which after a sort, a filter or a row change name other
	/// rows. A click on Bob followed, after a sort, by a click at the same position on Dave paired
	/// into a double-click and activated Dave; a drag carried on extending from a position its first
	/// row had left. Hover is left alone on purpose: it follows the pointer, not a row, so the row now
	/// under the pointer is the right one to highlight.
	/// </remarks>
	private void EndRowGestures()
	{
		ResetClickPairing();
		_isRowDragSelecting = false;
		_ctrlDragBaseSelection = null;
	}

	/// <summary>Kept for the drag state that <see cref="EndRowGestures"/> clears.</summary>
	/// <remarks>
	/// The click pairing it once reset is gone: the recognizer decides what a
	/// double click is, so there is no per-control pairing left to forget.
	/// </remarks>
	private void ResetClickPairing()
	{
	}

	/// <summary>
	/// How many clicks the press path reports to <see cref="TryHandleClick"/>: always one.
	/// </summary>
	/// <remarks>
	/// This read the table's own click pairing and could answer 2, which meant a
	/// derived table saw a double click from here AND from the
	/// <see cref="MouseFlags.Button1DoubleClicked"/> branch, which passes 2
	/// directly. The recognizer is the only thing that decides a double click
	/// now, so a press is one click by definition.
	/// </remarks>
	private static int CountClicks(int displayRowIndex) => 1;

	#endregion

	#region Clicks For Derived Tables

	/// <summary>
	/// Offers a click to a derived table before the table acts on it.
	/// </summary>
	/// <param name="hit">What the click landed on, as <see cref="HitTest"/> reports it.</param>
	/// <param name="clickCount">
	/// 2 when the click completes a double-click on the same row, by the table's own pairing or as a
	/// double-click the terminal reported; 1 otherwise.
	/// </param>
	/// <param name="args">The mouse event.</param>
	/// <returns>True when the click was handled and the table must do nothing more with it.</returns>
	/// <remarks>
	/// <para>
	/// Called when a left click completes, before the table sorts by a header, changes the selection
	/// or pairs the click into a double-click, and for a double-click the terminal reports itself.
	/// By then any edit has been cancelled, the table has the focus, and the press has already moved
	/// the cursor to the row under it, as TreeControl's clicks do.
	/// </para>
	/// <para>
	/// Returning true suppresses the table's own handling and forgets the click, so two quick clicks
	/// on, say, a tree's expander toggle it twice rather than activating the row. The table still
	/// raises <see cref="MouseClick"/> or <see cref="MouseDoubleClick"/>, which report what the mouse
	/// did, not what the table did with it.
	/// </para>
	/// <para>
	/// Called on the UI thread, never while <see cref="SyncRoot"/> is held. A hook rather than an
	/// overridable mouse handler, so a derived table takes the clicks it understands and leaves the
	/// rest — scrollbars, resizing, drag selection — to the table.
	/// </para>
	/// </remarks>
	protected virtual bool TryHandleClick(TableHitTestResult hit, int clickCount, MouseEventArgs args) => false;

	#endregion

	#region Hit Testing

	private int GetRowIndexAtY(int relativeY)
	{
		// ONLY THE DATA AREA HOLDS ROWS. The arithmetic below walks down from the top through the
		// title, border and header, but it knows nothing of what is painted BELOW the rows — the
		// filter bar and its separator. A click there produced a row offset past the last row, which
		// only the RowCount check rejected, and that check passes whenever the list is scrolled far
		// enough that _scrollOffset plus the offset still lands on a real row: clicking "Row 1/25 /
		// filter" jumped the selection to row 12. The painted bands say where the data actually ends,
		// so ask them first and let the arithmetic resolve the row only within that band.
		var bands = _geometry?.Lines;
		if (bands.HasValue && bands.Value.DataBottom >= 0 && !bands.Value.IsData(relativeY))
			return -1;

		// Once rows can differ in height the arithmetic below cannot answer this: it divides the
		// distance from the top by a constant, which is exact only while every row is that many
		// lines tall. The paint records where each row actually landed, so ask it. A paint that
		// recorded no bands - an older geometry, or one that drew no rows - falls through to the
		// arithmetic, which is still correct for the uniform case it was written for.
		var geometry = _geometry;
		if (geometry != null && geometry.HasRowBands)
		{
			// The bands describe the last paint. Rows can be removed, or a filter applied, between
			// that paint and this click, so the row they name may no longer exist: the arithmetic
			// path has always rejected an index past the end and this has to as well, or a click
			// in a shrinking table returns a row the caller cannot look up.
			int banded = geometry.GetRowAtLine(relativeY);
			return banded >= 0 && banded < RowCount ? banded : -1;
		}

		int dataStartY = 0;
		bool hasBorder = _borderStyle != BorderStyle.None;

		dataStartY += Margin.Top;
		if (!string.IsNullOrEmpty(_title)) dataStartY++;
		if (hasBorder) dataStartY++;
		if (_showHeader) dataStartY++;
		if (_showHeader && hasBorder) dataStartY++;

		int rowOffset = relativeY - dataStartY;
		if (rowOffset < 0) return -1;

		int effectiveRowIndex;
		if (_showRowSeparators && hasBorder)
		{
			effectiveRowIndex = rowOffset / 2;
			if (rowOffset % 2 != 0) return -1;
		}
		else
		{
			effectiveRowIndex = rowOffset;
		}

		int displayIndex = _scrollOffset + effectiveRowIndex;
		if (displayIndex >= RowCount) return -1;

		return displayIndex;
	}

	// The geometry of the last paint (works for both DataSource and in-memory), scrolled as painted.
	private int GetColumnIndexAtX(int relativeX) => _geometry?.GetColumnAt(relativeX, out _) ?? -1;

	// Checkbox is a silent column rendered before the first data column
	private bool IsClickOnCheckbox(int relativeX) => _checkboxMode && _geometry?.IsOnCheckbox(relativeX) == true;

	private bool IsClickOnHeader(MouseEventArgs args) => IsOnHeaderRow(args.Position.Y);

	private bool IsOnHeaderRow(int y)
	{
		if (!_showHeader) return false;
		int headerY = Margin.Top;
		if (!string.IsNullOrEmpty(_title)) headerY++;
		if (_borderStyle != BorderStyle.None) headerY++;
		return y == headerY;
	}

	/// <summary>The column index at display X (accounting for horizontal scroll), or -1 if X is past the
	/// last column. Lets a consumer resolve the column for a click handled via MouseClick/MouseRightClick.</summary>
	public int GetColumnIndexAt(int x) => GetColumnIndexAtX(x);

	/// <summary>True if (x, y) is on the header row.</summary>
	public bool IsOnHeader(int x, int y) => IsOnHeaderRow(y);

	/// <summary>
	/// Says what part of the table a position falls on: which zone, and which row, column and offset
	/// within the cell where there is one.
	/// </summary>
	/// <param name="x">The x position, control-relative, as <see cref="MouseEventArgs.Position"/> reports it.</param>
	/// <param name="y">The y position, control-relative.</param>
	/// <returns>
	/// The hit, or <see cref="TableHitTestResult.None"/> for a position on no part of the table and
	/// for a table that has not been painted yet.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Answered from where the last paint put everything, the same record the table's own mouse
	/// handling reads, so it agrees with what is on screen: horizontal scrolling, borders, padded
	/// separators and the checkbox column are accounted for, and the header need not be shown.
	/// </para>
	/// <para>
	/// The scrollbars are tested first, as the table's own pointer handling tests them, so a
	/// position on a scrollbar is reported as the scrollbar even where it overlaps a row.
	/// </para>
	/// </remarks>
	public TableHitTestResult HitTest(int x, int y)
	{
		var geometry = _geometry;
		if (geometry == null) return TableHitTestResult.None;

		if (IsOnVerticalScrollbar(x, y))
			return new TableHitTestResult(TableHitZone.VerticalScrollbar, -1, -1, -1, -1);
		if (IsOnHorizontalScrollbar(y))
			return new TableHitTestResult(TableHitZone.HorizontalScrollbar, -1, -1, -1, -1);

		var lines = geometry.Lines;
		if (y == lines.Title)
			return new TableHitTestResult(TableHitZone.Title, -1, -1, -1, -1);

		if (y == lines.Header)
		{
			int headerColumn = geometry.GetColumnAt(x, out int headerOffset);
			return new TableHitTestResult(TableHitZone.Header, -1, -1, headerColumn, headerOffset);
		}

		if (lines.IsFilterBar(y))
			return new TableHitTestResult(TableHitZone.FilterBar, -1, -1, -1, -1);

		if (!lines.IsData(y))
			return TableHitTestResult.None;

		int displayRow = GetRowIndexAtY(y);
		if (displayRow < 0)
			return new TableHitTestResult(TableHitZone.EmptyDataArea, -1, -1, -1, -1);

		int dataRow = MapDisplayToData(displayRow);
		if (_checkboxMode && geometry.IsOnCheckbox(x))
			return new TableHitTestResult(TableHitZone.Checkbox, displayRow, dataRow, -1, geometry.ToLogical(x));

		int column = geometry.GetColumnAt(x, out int cellOffset);
		return column >= 0
			? new TableHitTestResult(TableHitZone.Cell, displayRow, dataRow, column, cellOffset)
			: new TableHitTestResult(TableHitZone.Row, displayRow, dataRow, -1, -1);
	}

	/// <summary>Returns the Y coordinate of the header row, for unit-testing header hit detection.</summary>
	internal int HeaderRowYForTest()
	{
		int hy = Margin.Top;
		if (!string.IsNullOrEmpty(_title)) hy++;
		if (_borderStyle != BorderStyle.None) hy++;
		return hy;
	}

	/// <summary>Returns the Y coordinate of the given display row index, for unit-testing row hit detection.</summary>
	/// <remarks>
	/// Answers from the last paint's recorded bands when it has them, so a test driving a table
	/// with a wrapping column clicks the line the row was really drawn on. Without this the helper
	/// would keep computing a uniform row height and every hit test built on it would aim at the
	/// wrong line as soon as one row grew.
	/// </remarks>
	internal int RowYForTest(int displayIndex)
	{
		var geometry = _geometry;
		if (geometry != null && geometry.HasRowBands)
		{
			var band = geometry.GetBandForRow(displayIndex);
			if (band.Height > 0) return band.FirstLine;
		}

		int dataStartY = Margin.Top;
		if (!string.IsNullOrEmpty(_title)) dataStartY++;
		if (_borderStyle != BorderStyle.None) dataStartY++;
		if (_showHeader) dataStartY++;
		if (_showHeader && _borderStyle != BorderStyle.None) dataStartY++;

		int effectiveRowIndex = displayIndex - _scrollOffset;
		int rowOffset = (_showRowSeparators && _borderStyle != BorderStyle.None) ? effectiveRowIndex * 2 : effectiveRowIndex;
		return dataStartY + rowOffset;
	}

	private bool IsClickOnVerticalScrollbar(MouseEventArgs args) => IsOnVerticalScrollbar(args.Position.X, args.Position.Y);

	private bool IsClickOnHorizontalScrollbar(MouseEventArgs args) => IsOnHorizontalScrollbar(args.Position.Y);

	private bool IsOnVerticalScrollbar(int x, int y)
	{
		if (!ShouldShowVerticalScrollbar()) return false;
		var (barX, barY, barHeight) = GetVerticalScrollbarRect();
		return x == barX && y >= barY && y < barY + barHeight;
	}

	private bool IsOnHorizontalScrollbar(int y)
	{
		if (!ShouldShowHorizontalScrollbar()) return false;
		var (_, barY, _) = GetHorizontalScrollbarRect();
		return y == barY;
	}

	/// <summary>
	/// Whether a press lands on a column border of the HEADER row, where a resize starts.
	/// </summary>
	/// <remarks>
	/// The header row only. Every row used to count, so with resizing on, a press within a cell of any
	/// column border on any data row started a resize instead of selecting the row, and a click near a
	/// border could not reach the row at all. Resizing already required the header to be shown.
	/// </remarks>
	private bool IsColumnBorder(System.Drawing.Point position)
	{
		if (!IsOnHeaderRow(position.Y)) return false;
		return _geometry?.GetColumnBorderAt(position.X, ControlDefaults.TableColumnResizeHitTolerance) >= 0;
	}

	#endregion

	#region Scrollbar Interaction

	private void HandleVerticalScrollbarThumbPress(MouseEventArgs args)
	{
		var (_, rectY, rectHeight) = GetVerticalScrollbarRect();
		var metrics = VerticalScrollbarMetrics(rectHeight);
		int relY = args.Position.Y - rectY;

		if (ScrollbarInput.HitTest(metrics, relY) == ScrollbarHitZone.Thumb)
		{
			_vThumbDragging = true;
			_scrollbarDragStartY = args.Position.Y;
			_scrollbarDragStartThumbPos = ScrollbarGeometry.ThumbPosForOffset(metrics);
		}
	}

	private void HandleVerticalScrollbarClick(MouseEventArgs args)
	{
		var (_, rectY, rectHeight) = GetVerticalScrollbarRect();
		var metrics = VerticalScrollbarMetrics(rectHeight);
		int relY = args.Position.Y - rectY;

		var zone = ScrollbarInput.HitTest(metrics, relY);

		// Arrow/track clicks are gated on scrollability, exactly as before: an arrow at an
		// already-exhausted end, or track on the side with nothing left to page, does nothing.
		bool canApply = zone switch
		{
			ScrollbarHitZone.UpArrow => _scrollOffset > 0,
			ScrollbarHitZone.DownArrow => _scrollOffset < ScrollbarGeometry.MaxOffset(metrics),
			ScrollbarHitZone.TrackAbove => true,
			ScrollbarHitZone.TrackBelow => true,
			_ => false,
		};

		if (canApply)
		{
			// Table's arrow step has always been a literal 1 row (not DefaultScrollWheelLines, which
			// only governs the wheel handlers) — preserved here.
			int newOffset = ScrollbarInput.OffsetForZone(metrics, zone, smallChange: 1, largeChange: GetVisibleRowCount());

			// Route through the property (not the field) so a click participates in the AutoScroll
			// detach/re-attach rule like every other user scroll. The setter clamps and invalidates.
			ScrollOffset = newOffset;
		}
	}

	private void HandleVerticalScrollbarDrag(MouseEventArgs args)
	{
		var (_, _, rectHeight) = GetVerticalScrollbarRect();
		var metrics = VerticalScrollbarMetrics(rectHeight);

		if (ScrollbarGeometry.MaxOffset(metrics) <= 0) return;

		int delta = args.Position.Y - _scrollbarDragStartY;
		int newOffset = ScrollbarInput.OffsetForDrag(metrics, _scrollbarDragStartThumbPos, delta);

		// Route through the property (not the field) so the drag participates in the AutoScroll
		// detach/re-attach rule like every other user scroll. The setter clamps and invalidates.
		ScrollOffset = newOffset;
	}

	private void HandleHorizontalScrollbarThumbPress(MouseEventArgs args)
	{
		var (rectX, _, rectWidth) = GetHorizontalScrollbarRect();
		int totalColumnsWidth = GetTotalColumnsWidth();
		var metrics = HorizontalScrollbarMetrics(rectWidth, totalColumnsWidth);
		int relX = args.Position.X - rectX;

		if (ScrollbarInput.HitTest(metrics, relX) == ScrollbarHitZone.Thumb)
		{
			_hThumbDragging = true;
			_scrollbarDragStartX = args.Position.X;
			_hScrollbarDragStartThumbPos = ScrollbarGeometry.ThumbPosForOffset(metrics);
		}
	}

	private void HandleHorizontalScrollbarClick(MouseEventArgs args)
	{
		var (rectX, _, rectWidth) = GetHorizontalScrollbarRect();
		int totalColumnsWidth = GetTotalColumnsWidth();
		var metrics = HorizontalScrollbarMetrics(rectWidth, totalColumnsWidth);
		int relX = args.Position.X - rectX;
		int maxHScroll = ScrollbarGeometry.MaxOffset(metrics);

		var zone = ScrollbarInput.HitTest(metrics, relX);

		bool canApply = zone switch
		{
			ScrollbarHitZone.UpArrow => _horizontalScrollOffset > 0,
			ScrollbarHitZone.DownArrow => _horizontalScrollOffset < maxHScroll,
			ScrollbarHitZone.TrackAbove => true,
			ScrollbarHitZone.TrackBelow => true,
			_ => false,
		};

		if (canApply)
		{
			// Table's arrow step has always been a literal 1 column - preserved here.
			_horizontalScrollOffset = ScrollbarInput.OffsetForZone(metrics, zone, smallChange: 1, largeChange: rectWidth);
		}

		Invalidate(Invalidation.Relayout);
	}

	private void HandleHorizontalScrollbarDrag(MouseEventArgs args)
	{
		var (_, _, rectWidth) = GetHorizontalScrollbarRect();
		int totalColumnsWidth = GetTotalColumnsWidth();
		var metrics = HorizontalScrollbarMetrics(rectWidth, totalColumnsWidth);

		int maxHScroll = ScrollbarGeometry.MaxOffset(metrics);
		if (maxHScroll <= 0) return;

		int delta = args.Position.X - _scrollbarDragStartX;
		int newOffset = ScrollbarInput.OffsetForDrag(metrics, _hScrollbarDragStartThumbPos, delta);
		_horizontalScrollOffset = Math.Clamp(newOffset, 0, maxHScroll);
		Invalidate(Invalidation.Relayout);
	}

	#endregion

	#region Column Resizing

	private void BeginColumnResize(MouseEventArgs args)
	{
		var geometry = _geometry;
		int c = geometry?.GetColumnBorderAt(args.Position.X, ControlDefaults.TableColumnResizeHitTolerance) ?? -1;
		if (c < 0) return;

		_resizingColumnIndex = c;
		_resizeDragStartX = args.Position.X;
		_resizeDragStartWidth = geometry!.GetColumnWidth(c);
	}

	private void HandleColumnResizeDrag(MouseEventArgs args)
	{
		int deltaX = args.Position.X - _resizeDragStartX;
		int newWidth = Math.Max(ControlDefaults.TableMinResizeColumnWidth, _resizeDragStartWidth + deltaX);

		if (_dataSource != null)
		{
			// For DataSource mode, store resize overrides
			SetColumnWidthOverride(_resizingColumnIndex, newWidth);
		}
		else
		{
			lock (_tableLock)
			{
				if (_resizingColumnIndex >= 0 && _resizingColumnIndex < _columns.Count)
				{
					_columns[_resizingColumnIndex].Width = newWidth;
				}
			}
		}

		InvalidateColumnWidths();
		Invalidate(Invalidation.Relayout);
	}

	#endregion
}
