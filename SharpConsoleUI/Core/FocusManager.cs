// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Core;

/// <summary>
/// Manages focus within a single <see cref="Window"/>. This is the single source of truth
/// for which control has focus. Use <see cref="SetFocus"/> to move focus programmatically,
/// <see cref="MoveFocus"/> to advance via Tab, and <see cref="HandleClick"/> to focus via mouse.
/// </summary>
public class FocusManager
{
	private readonly Window _window;

	/// <summary>Gets the currently focused control, or <c>null</c> if nothing has focus.</summary>
	public IFocusableControl? FocusedControl { get; private set; }

	/// <summary>Gets the ancestor chain from the window root to <see cref="FocusedControl"/>.</summary>
	public IReadOnlyList<IWindowControl> FocusPath { get; private set; } = Array.Empty<IWindowControl>();

	/// <summary>Fired whenever <see cref="FocusedControl"/> changes.</summary>
	public event EventHandler<FocusChangedEventArgs>? FocusChanged;

	private long _focusChangeSequence;
	private bool _trackKeyRelease;
	private ConsoleKeyInfo _pressedKey;

	/// <summary>Requests release events for this window. Off by default.</summary>
	/// <remarks>
	/// Enable this for controls that opt in through <see cref="IInteractiveControl.WantsKeyRelease"/>.
	/// The request alone does not guarantee terminal support. Check <see cref="PressedControl"/>
	/// when handling the press to decide whether to wait for a release.
	/// </remarks>
	public bool TrackKeyRelease
	{
		get => _trackKeyRelease;
		set
		{
			_trackKeyRelease = value;
			if (!value) CancelKeyPress();
		}
	}

	/// <summary>The control holding Enter or Space, or <c>null</c> outside a tracked press.</summary>
	public IInteractiveControl? PressedControl { get; private set; }

	internal bool WantsKeyRelease => TrackKeyRelease &&
		FocusedControl is IInteractiveControl { IsEnabled: true, WantsKeyRelease: true };

	/// <summary>Offers a press to the focused control after shortcut and preview processing.</summary>
	/// <remarks>Only a physical press with a corresponding release can arm a control.</remarks>
	/// <param name="control">The enabled control selected by the window dispatcher.</param>
	/// <param name="key">The key delivered to the control.</param>
	/// <param name="reportsRelease">True for a driver-reported press that has a release phase.</param>
	internal bool ProcessKey(IInteractiveControl control, ConsoleKeyInfo key, bool reportsRelease)
	{
		if (!reportsRelease || key.Key is not (ConsoleKey.Enter or ConsoleKey.Spacebar)
			|| !WantsKeyRelease || !ReferenceEquals(control, FocusedControl))
			return control.ProcessKey(key);

		// Hold only one activation gesture at a time, even if both keys are down.
		if (PressedControl != null) return true;
		_pressedKey = key;
		PressedControl = control;
		bool handled = false;
		try
		{
			handled = control.ProcessKey(key);
			return handled;
		}
		finally
		{
			// A declined press may bubble to an ancestor. It owns no release.
			if (!handled && ReferenceEquals(PressedControl, control)) PressedControl = null;
		}
	}

	/// <summary>Completes a tracked press once, regardless of changes to modifier keys.</summary>
	/// <remarks>Call only for physical releases. Unmatched releases have no effect.</remarks>
	/// <param name="key">The released physical key.</param>
	internal void ReleaseKey(ConsoleKey key)
	{
		if (PressedControl != null && _pressedKey.Key == key)
			EndKeyPress(cancelled: !WantsKeyRelease);
	}

	/// <summary>Clears the held state without activating the control.</summary>
	/// <remarks>Cancel when keyboard ownership changes, even if focus may return before key-up.</remarks>
	internal void CancelKeyPress() => EndKeyPress(cancelled: true);

	private void EndKeyPress(bool cancelled)
	{
		if (PressedControl is not { } control) return;
		PressedControl = null;
		control.ProcessKeyRelease(_pressedKey, cancelled);
	}

	/// <summary>Initializes a new <see cref="FocusManager"/> for the given window.</summary>
	public FocusManager(Window window)
	{
		_window = window;
	}

	/// <summary>
	/// Sets focus to <paramref name="control"/>. If the control is an <see cref="IFocusScope"/>
	/// and <paramref name="reason"/> is not <see cref="FocusReason.Mouse"/>,
	/// focus is delegated to its first focusable child. Pass <c>null</c> to clear focus.
	/// </summary>
	public void SetFocus(IFocusableControl? control, FocusReason reason)
	{
		// If the target is a focusable scope (CanReceiveFocus=true), enter it instead of
		// focusing it directly. This ensures SetFocus(panel, ...) focuses panel's first child
		// (if any), and falls back to focusing the panel itself when GetInitialFocus returns null
		// (scroll-only SPC) or returns a self-sentinel (NavigationView scroll-mode pattern).
		//
		// Transparent scopes (CanReceiveFocus=false, e.g. HGrid) are NOT entered here —
		// they are handled by the CanReceiveFocus guard below, which rejects them.
		// HGrid children are reached via MoveFocus/BuildFlatList traversal instead.
		if (reason != FocusReason.Mouse
			&& control is IFocusScope scope && control.CanReceiveFocus)
		{
			var backward = false;
			var child = scope.GetInitialFocus(backward);
			if (child != null && !ReferenceEquals(child, control))
			{
				EnterOrFocus(child, backward, reason);
				return;
			}
			// child == null, or child == control (self-sentinel) → fall through to focus scope itself
		}

		// Guard: controls must be focusable to receive direct focus
		if (control != null && !control.CanReceiveFocus) return;

		var previous = FocusedControl;
		if (ReferenceEquals(previous, control)) return;

		// Invalidate previous control's container to trigger repaint
		(previous as IWindowControl)?.Container?.Invalidate(Invalidation.Relayout);

		FocusedControl = control;
		FocusPath = BuildFocusPath(control);
		CancelKeyPress();

		// Scroll any IScrollableContainer ancestor to show the newly focused control.
		// Skipped for Mouse reason — the user clicked a visible location, so scrolling
		// would cause an unwanted jump. Walk the focus path from the focused control
		// upward; for each scrollable container, scroll its direct child in the path into view.
		if (reason != FocusReason.Mouse && control is IWindowControl focusedWc)
		{
			var path = FocusPath;
			for (int i = path.Count - 1; i >= 1; i--)
			{
				if (path[i - 1] is IScrollableContainer scrollable)
				{
					// Reveal the focused control's own row rather than the whole (possibly tall)
					// intermediate container. The overload handles both shapes: the focused control
					// BEING the direct child degrades to revealing that child, and a topology the row
					// probe cannot read falls back to the same thing - which keeps the tall-child guard
					// active so an already-visible container is not jumped to its top (#67).
					Helpers.FocusScrollHelper.RevealNestedTarget(scrollable, path[i], focusedWc);
				}
			}
		}

		// Invalidate new control's container to trigger repaint
		(control as IWindowControl)?.Container?.Invalidate(Invalidation.Relayout);

		// Raise GotFocus / LostFocus on the controls themselves as well as through FocusChanged.
		// A control only receives FocusChanged if it managed to subscribe, which requires its window
		// to be reachable when its Container was set — not the case when a container is populated
		// before it joins a window, as the fluent builders do (#81). Both paths are idempotent per
		// sequence, so a control reached twice still sees one event.
		long sequence = ++_focusChangeSequence;
		(previous as BaseControl)?.RaiseLostFocus(sequence);
		(control as BaseControl)?.RaiseGotFocus(sequence);

		FocusChanged?.Invoke(this, new FocusChangedEventArgs(previous, control, reason) { Sequence = sequence });
	}

	/// <summary>Returns <c>true</c> if <paramref name="control"/> is the currently focused control.</summary>
	public bool IsFocused(IFocusableControl control) =>
		ReferenceEquals(FocusedControl, control);

	/// <summary>Returns <c>true</c> if <paramref name="control"/> appears anywhere in <see cref="FocusPath"/>.</summary>
	public bool IsInFocusPath(IWindowControl control) =>
		FocusPath.Contains(control, ReferenceEqualityComparer.Instance);

	/// <summary>Moves focus to the next (or previous when <paramref name="backward"/> is <c>true</c>) focusable control.</summary>
	public void MoveFocus(bool backward)
	{
		if (FocusedControl == null)
		{
			SetFocus(_window.RootScope.GetInitialFocus(backward), FocusReason.Keyboard);
			return;
		}

		// When the focused control is itself a scope focused as a scroll/container target
		// (e.g. ScrollablePanelControl in scroll mode), a forward move must first DESCEND
		// into its own unvisited focusable children before exiting to the parent scope.
		// Otherwise FindInnermostScope resolves the PARENT scope and asks it for the next
		// stop — which, for a NavigationView content panel, wraps straight to the nav pane
		// and skips the panel's children entirely.
		// Forward only: backward entry into a scope is handled by the parent's GetNextFocus
		// (Shift+Tab from a scroll-mode panel exits it, by design).
		if (!backward && FocusedControl is IFocusScope focusedScope)
		{
			var firstChild = focusedScope.GetInitialFocus(backward);
			if (firstChild != null && !ReferenceEquals(firstChild, FocusedControl))
			{
				EnterOrFocus(firstChild, backward);
				return;
			}
		}

		var scope = FindInnermostScope(FocusedControl);
		MoveWithinScope(scope, FocusedControl, backward);
	}

	/// <summary>
	/// Every control Tab can reach in this window, in the order Tab reaches them.
	/// </summary>
	/// <returns>The focus stops, forward order, empty when the window has none.</returns>
	/// <remarks>
	/// <para>
	/// A control can be present in the layout tree, enabled and marked focusable
	/// and still be unreachable, because the scope it sits in never offers it.
	/// A snapshot cannot show that and the layout tree cannot either, so it is
	/// usually found by a user reporting that Tab skips a field.
	/// </para>
	/// <para>
	/// Answered by WALKING focus rather than by reimplementing the rules - the
	/// scope traversal has real subtlety in it, and a second copy would drift
	/// from the behaviour it claims to describe. The walk drives the real
	/// machinery and puts the focus back where it found it.
	/// </para>
	/// </remarks>
	public IReadOnlyList<IFocusableControl> ReachableControls()
	{
		var restore = FocusedControl;
		var seen = new List<IFocusableControl>();

		try
		{
			SetFocus(null, FocusReason.Programmatic);
			MoveFocus(backward: false);

			var first = FocusedControl;
			if (first == null) return Array.Empty<IFocusableControl>();

			// Bounded by the stops already seen rather than by a guessed limit:
			// focus wraps, so returning to the first stop is the end of the ring,
			// and a scope that offered the same control twice would otherwise
			// spin here forever.
			while (FocusedControl != null && !seen.Contains(FocusedControl))
			{
				seen.Add(FocusedControl);
				MoveFocus(backward: false);
			}

			return seen;
		}
		finally
		{
			SetFocus(restore, FocusReason.Programmatic);
		}
	}

	/// <summary>
	/// Routes a mouse click to the nearest focusable ancestor of <paramref name="hit"/>,
	/// skipping controls that have <see cref="IMouseAwareControl.CanFocusWithMouse"/> set to <c>false</c>.
	/// </summary>
	public void HandleClick(IWindowControl? hit)
	{
		if (hit == null) return;

		IWindowControl? current = hit;
		while (current != null)
		{
			if (current is IFocusableControl focusable && focusable.CanReceiveFocus)
			{
				if (current is IMouseAwareControl { CanFocusWithMouse: false })
				{
					current = current.Container as IWindowControl;
					continue;
				}
				SetFocus(focusable, FocusReason.Mouse);
				return;
			}
			current = current.Container as IWindowControl;
		}
	}

	private void MoveWithinScope(IFocusScope scope, IFocusableControl current, bool backward)
	{
		var next = scope.GetNextFocus(current, backward);

		if (next != null)
		{
			EnterOrFocus(next, backward);
			return;
		}

		// Scope exhausted — save position on forward exit only (backward entry always goes to last child)
		if (!backward) scope.SavedFocus = current;
		else scope.SavedFocus = null;

		// Exit to parent scope
		if (scope is IFocusableControl scopeControl)
		{
			var parentScope = FindInnermostScope(scopeControl);
			if (!ReferenceEquals(parentScope, scope))
			{
				MoveWithinScope(parentScope, scopeControl, backward);
				return;
			}
		}

		// No parent scope — wrap at root
		var wrapped = _window.RootScope.GetInitialFocus(backward);
		if (wrapped != null)
		{
			// A new lap starts fresh everywhere. Following only the chain hanging off the root left
			// every EARLIER sibling scope pointing at its last child, so the next lap entered it there
			// and could never reach the others again.
			_window.RootScope.SavedFocus = null;
			ClearSavedFocus(_window.GetControls());
			EnterOrFocus(wrapped, backward);
		}
	}

	private static void ClearSavedFocus(IEnumerable<IWindowControl> controls)
	{
		foreach (var control in controls)
		{
			if (control is IFocusScope scope) scope.SavedFocus = null;
			if (control is IContainerControl container) ClearSavedFocus(container.GetChildren());
		}
	}

	private void EnterOrFocus(IFocusableControl target, bool backward, FocusReason reason = FocusReason.Keyboard)
	{
		if (target is IFocusScope scope)
		{
			var child = scope.GetInitialFocus(backward);
			if (child != null && !ReferenceEquals(child, target))
			{
				EnterOrFocus(child, backward, reason);
				return;
			}
		}
		SetFocus(target, reason);
	}

	// NOTE: FindInnermostScope starts at control.Container (not the control itself).
	// This is intentional: for a leaf control, we want its containing scope.
	// For a scope control that has itself been focused (e.g. panel in scroll mode),
	// we want its PARENT scope so MoveFocus exits it correctly.
	// Uses ResolveParentWindowControl to correctly handle transparent containers like
	// ColumnContainer (which skips HGrid in its Container property).
	internal IFocusScope FindInnermostScope(IWindowControl control)
	{
		IWindowControl? current = ResolveParentWindowControl(control);
		while (current != null)
		{
			if (current is IFocusScope scope) return scope;
			current = ResolveParentWindowControl(current);
		}
		return _window.RootScope;
	}

	private static IReadOnlyList<IWindowControl> BuildFocusPath(IFocusableControl? control)
	{
		if (control == null) return Array.Empty<IWindowControl>();
		var path = new List<IWindowControl>();
		IWindowControl? current = control;
		while (current != null)
		{
			path.Insert(0, current);
			current = ResolveParentWindowControl(current);
		}
		return path;
	}

	/// <summary>
	/// Resolves the next IWindowControl ancestor of a control, correctly traversing
	/// transparent containers like ColumnContainer that skip their HGrid parent.
	/// Mirrors FocusCoordinator.ResolveParentWindowControl for consistent path building.
	/// </summary>
	internal static IWindowControl? ResolveParentWindowControl(IWindowControl control)
	{
		// SplitterControl's Container is set to the HGrid's Container (skipping the HGrid).
		if (control is Controls.SplitterControl splitter && splitter.ParentGrid != null)
			return splitter.ParentGrid;

		var container = control.Container;
		if (container == null) return null;

		// ColumnContainer.Container returns the HGrid's parent (skipping the HGrid).
		// Use HorizontalGridContent to include HGrid in the path.
		if (container is Controls.ColumnContainer cc)
		{
			var owner = cc.OwnerControl;
			if (owner != null)
				return owner;
		}

		return container as IWindowControl;
	}

	internal void RouteKey(ConsoleKeyInfo key)
	{
		(FocusedControl as IInteractiveControl)?.ProcessKey(key);
	}
}

/// <summary>Event args for <see cref="FocusManager.FocusChanged"/>.</summary>
/// <param name="Previous">The control that lost focus, or <c>null</c>.</param>
/// <param name="Current">The control that gained focus, or <c>null</c>.</param>
/// <param name="Reason">Why the focus changed.</param>
public record FocusChangedEventArgs(
	IFocusableControl? Previous,
	IFocusableControl? Current,
	FocusReason Reason
)
{
	/// <summary>
	/// Monotonic id of this focus change, used to deliver GotFocus / LostFocus exactly once when a
	/// control is reached both through <see cref="FocusManager.FocusChanged"/> and directly by the
	/// manager. Defaults to -1 for args constructed outside the manager.
	/// </summary>
	public long Sequence { get; init; } = -1;
}
