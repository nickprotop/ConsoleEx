// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using SharpConsoleUI.Core;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Abstract base class for all UI controls, providing shared layout fields, properties,
	/// and default implementations of <see cref="IWindowControl"/> and <see cref="IDOMPaintable"/>.
	/// Implements <see cref="INotifyPropertyChanged"/> for MVVM data binding support.
	/// </summary>
	public abstract partial class BaseControl : IWindowControl, IDOMPaintable, INotifyPropertyChanged
	{
		// Laid-out bounds. Written on the UI thread (SetActualBounds) but read from background threads
		// by controls that drive work off-thread (e.g. VideoControl's decode loop reads ActualWidth/
		// ActualHeight). volatile establishes the publication (happens-before) edge so an off-thread
		// read sees a recent value after a resize rather than a hoisted/stale one. Cheap: written once
		// per layout, and volatile int reads are near-free on the hot path.
		private volatile int _actualX;
		private volatile int _actualY;
		private volatile int _actualWidth;
		private volatile int _actualHeight;
		private HorizontalAlignment _horizontalAlignment = HorizontalAlignment.Left;
		private VerticalAlignment _verticalAlignment = VerticalAlignment.Top;
		private Margin _margin = new Margin(0, 0, 0, 0);
		private Layout.Dock _dock = Layout.Dock.None;
		private bool _visible = true;
		private PointerShape? _pointerShape;
		private int? _width;
		private int? _height;
		private bool _disposed;
		private BindingCollection? _bindings;
		private IContainer? _container;
		private Window? _focusSubscribedWindow;
		private long _lastGotFocusSequence = -1;
		private long _lastLostFocusSequence = -1;

		/// <inheritdoc/>
		public event PropertyChangedEventHandler? PropertyChanged;

		/// <summary>
		/// Occurs when this control gains focus. Fired via the window's FocusManager.
		/// </summary>
		public event EventHandler? GotFocus;

		/// <summary>
		/// Occurs when this control loses focus. Fired via the window's FocusManager.
		/// </summary>
		public event EventHandler? LostFocus;

		/// <summary>
		/// Gets the binding collection for this control. Lazily allocated on first access.
		/// </summary>
		public BindingCollection Bindings => _bindings ??= new BindingCollection();

		/// <summary>
		/// Raises the <see cref="PropertyChanged"/> event.
		/// </summary>
		/// <param name="propertyName">The name of the property that changed.</param>
		protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
			=> PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

		/// <summary>
		/// Subscribes or re-subscribes to the parent window's FocusManager.FocusChanged event.
		/// Called whenever Container changes. Subclasses that override Container should call
		/// base.Container = value to ensure this subscription is maintained.
		/// </summary>
		protected void SubscribeToFocusManager()
		{
			var newWindow = (this as IWindowControl).GetParentWindow();
			if (ReferenceEquals(newWindow, _focusSubscribedWindow)) return;
			if (_focusSubscribedWindow != null)
				_focusSubscribedWindow.FocusManager.FocusChanged -= OnFocusManagerChanged;
			_focusSubscribedWindow = newWindow;
			if (_focusSubscribedWindow != null)
				_focusSubscribedWindow.FocusManager.FocusChanged += OnFocusManagerChanged;
		}

		private void OnFocusManagerChanged(object? sender, FocusChangedEventArgs e)
		{
			if (e.Current is IFocusableControl current && ReferenceEquals(current, this))
				RaiseGotFocus(e.Sequence);
			if (e.Previous is IFocusableControl previous && ReferenceEquals(previous, this))
				RaiseLostFocus(e.Sequence);
		}

		// Focus events are raised through these two entry points from BOTH directions: the
		// FocusManager.FocusChanged subscription above (when this control managed to subscribe), and
		// FocusManager itself calling the control directly (#81 — a control built before its container
		// joined a window never got the chance to subscribe). The sequence number makes that
		// belt-and-braces delivery idempotent: whichever path arrives first wins, the second is a
		// no-op, so no handler ever sees a focus change twice.
		internal void RaiseGotFocus(long sequence)
		{
			if (_lastGotFocusSequence == sequence) return;
			_lastGotFocusSequence = sequence;
			GotFocus?.Invoke(this, EventArgs.Empty);
		}

		internal void RaiseLostFocus(long sequence)
		{
			if (_lastLostFocusSequence == sequence) return;
			_lastLostFocusSequence = sequence;
			OnFocusLeft();
			LostFocus?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Called once each time the keyboard leaves this control, before <see cref="LostFocus"/>. It arrives
		/// however the control got into its window, which a subscription made in <see cref="Container"/> does not.
		/// </summary>
		private protected virtual void OnFocusLeft() { }

		/// <summary>
		/// Called when the mouse goes from what this control draws itself to a control inside it, which is no leave.
		/// </summary>
		internal virtual void OnPointerOverChild() { }

		/// <summary>
		/// The child at a place in this control, and where it is, when the control lays out and draws its children by
		/// itself. Null for every other control: the window knows their children.
		/// </summary>
		internal virtual (IWindowControl Child, LayoutRect Bounds)? OwnChildAt(Point position) => null;

		/// <summary>
		/// Sets a property value with change detection, notification, and automatic invalidation.
		/// </summary>
		/// <typeparam name="T">The property type.</typeparam>
		/// <param name="field">Reference to the backing field.</param>
		/// <param name="value">The new value.</param>
		/// <param name="propertyName">The property name (auto-filled by compiler).</param>
		/// <returns>True if the value changed.</returns>
		protected bool SetProperty<T>(ref T field, T value,
			[CallerMemberName] string? propertyName = null)
		{
			if (EqualityComparer<T>.Default.Equals(field, value)) return false;
			field = value;
			OnPropertyChanged(propertyName);
			Invalidate(Invalidation.Relayout);
			return true;
		}

		/// <summary>
		/// Sets a property value with validation, change detection, notification, and automatic invalidation.
		/// </summary>
		/// <typeparam name="T">The property type.</typeparam>
		/// <param name="field">Reference to the backing field.</param>
		/// <param name="value">The new value.</param>
		/// <param name="validate">Validation/transformation function applied before setting.</param>
		/// <param name="propertyName">The property name (auto-filled by compiler).</param>
		/// <returns>True if the value changed.</returns>
		protected bool SetProperty<T>(ref T field, T value, Func<T, T> validate,
			[CallerMemberName] string? propertyName = null)
		{
			var validated = validate(value);
			if (EqualityComparer<T>.Default.Equals(field, validated)) return false;
			field = validated;
			OnPropertyChanged(propertyName);
			Invalidate(Invalidation.Relayout);
			return true;
		}

		/// <summary>
		/// Sets a property that changes how the control looks and never how large it is: a color, a color role,
		/// whether it is enabled. Like <see cref="SetProperty{T}(ref T, T, string?)"/>, but the window paints
		/// again without measuring.
		/// </summary>
		/// <param name="field">Reference to the backing field.</param>
		/// <param name="value">The new value.</param>
		/// <param name="propertyName">The property name (auto-filled by compiler).</param>
		/// <returns>True if the value changed.</returns>
		private protected bool SetAppearance<T>(ref T field, T value,
			[CallerMemberName] string? propertyName = null)
		{
			if (EqualityComparer<T>.Default.Equals(field, value)) return false;
			field = value;
			OnPropertyChanged(propertyName);
			Invalidate(Invalidation.Repaint);
			return true;
		}

		/// <summary>
		/// Sets a property that changes how the control behaves and nothing of what it shows. Like
		/// <see cref="SetProperty{T}(ref T, T, string?)"/>, but the window has nothing to do.
		/// </summary>
		/// <param name="field">Reference to the backing field.</param>
		/// <param name="value">The new value.</param>
		/// <param name="propertyName">The property name (auto-filled by compiler).</param>
		/// <returns>True if the value changed.</returns>
		private protected bool SetOption<T>(ref T field, T value,
			[CallerMemberName] string? propertyName = null)
		{
			if (EqualityComparer<T>.Default.Equals(field, value)) return false;
			field = value;
			OnPropertyChanged(propertyName);
			return true;
		}

		/// <inheritdoc/>
		public abstract int? ContentWidth { get; }

		/// <inheritdoc/>
		public int ActualX => _actualX;

		/// <inheritdoc/>
		public int ActualY => _actualY;

		/// <inheritdoc/>
		public int ActualWidth => _actualWidth;

		/// <inheritdoc/>
		public int ActualHeight => _actualHeight;

		/// <inheritdoc/>
		public virtual HorizontalAlignment HorizontalAlignment
		{
			get => _horizontalAlignment;
			set => SetProperty(ref _horizontalAlignment, value);
		}

		/// <inheritdoc/>
		public virtual VerticalAlignment VerticalAlignment
		{
			get => _verticalAlignment;
			set => SetProperty(ref _verticalAlignment, value);
		}

		/// <inheritdoc/>
		public virtual IContainer? Container
		{
			get => _container;
			set
			{
				bool changed = !ReferenceEquals(_container, value);
				_container = value;
				if (value != null) _disposed = false; // back in use, so it can be disposed again
				SubscribeToFocusManager();
				if (changed) OnPropertyChanged();
			}
		}

		/// <summary>Gets or sets the mouse pointer. Null inherits the container's shape.</summary>
		public PointerShape? PointerShape
		{
			get => _pointerShape;
			set => SetPointerProperty(ref _pointerShape, value);
		}

		/// <summary>Notifies the window of a pointer change without invalidating the layout.</summary>
		/// <remarks>Use for cursor-only properties. Use SetProperty when a change also affects the rendered cells.</remarks>
		/// <param name="field">Backing field of the pointer property being assigned.</param>
		/// <param name="value">The requested shape, or null to fall back to the surrounding pointer.</param>
		/// <param name="propertyName">Leave unset in a setter to report its public property name.</param>
		private protected void SetPointerProperty(ref PointerShape? field, PointerShape? value,
			[CallerMemberName] string? propertyName = null)
		{
			if (field == value) return;
			field = value;
			OnPropertyChanged(propertyName);
		}

		/// <inheritdoc/>
		public virtual PointerShape? GetPointerShape(Point position) => PointerShape;

		/// <inheritdoc/>
		public virtual Margin Margin
		{
			get => _margin;
			set => SetProperty(ref _margin, value);
		}

		/// <inheritdoc/>
		/// <remarks>
		/// Projected onto <see cref="Dock"/> rather than stored separately, so the two can never
		/// disagree. A control docked Left or Right reports <see cref="StickyPosition.None"/>,
		/// which is accurate - sticky only ever named the vertical edges.
		/// </remarks>
		public virtual StickyPosition StickyPosition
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
		public virtual Layout.Dock Dock
		{
			get => _dock;
			set
			{
				if (_dock == value)
					return;

				_dock = value;
				OnPropertyChanged();

				// Both names change together, because they are one value seen two ways. A binding
				// on either must see the other move.
				OnPropertyChanged(nameof(StickyPosition));
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public string? Name { get; set; }

		/// <inheritdoc/>
		public object? Tag { get; set; }

		/// <summary>
		/// Reports what this control currently IS, for diagnostics.
		/// </summary>
		/// <param name="w">Collects the values.</param>
		/// <remarks>
		/// <para>
		/// State, not layout: whether a checkbox is checked, which item is selected,
		/// what text an editor holds, whether a dropdown is open. Position, size and
		/// alignment are already reported by the layout tree and should not be
		/// repeated here.
		/// </para>
		/// <para>
		/// Every control answers. The base writes what every control has; an override
		/// calls <c>base.DescribeState(w)</c> first and then adds its own. Keep it to
		/// the handful of values that define the control — a reader wants to know
		/// what it is looking at, not to reconstruct it.
		/// </para>
		/// <para>
		/// Written explicitly rather than reflected, because the library is
		/// <c>IsAotCompatible</c> and walking properties would break that.
		/// </para>
		/// </remarks>
		/// <example>
		/// <code>
		/// public override void DescribeState(IStateWriter w)
		/// {
		///     base.DescribeState(w);
		///     w.Write("checked", IsChecked);
		///     w.Write("text", Text);
		/// }
		/// </code>
		/// </example>
		public virtual void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);

			// Only what is both universal and not already in the layout tree.
			// Interactivity is the first thing to check when input appears to go
			// nowhere, and it does not live on BaseControl: a passive control has
			// no enabled or focus state at all, which is itself worth reporting.
			if (this is IInteractiveControl interactive)
			{
				w.Write("enabled", interactive.IsEnabled);
			}
			else
			{
				w.Write("interactive", false);
			}

			if (this is IFocusableControl focusable)
			{
				w.Write("focusable", focusable.CanReceiveFocus);
			}
		}

		/// <inheritdoc/>
		public virtual bool Visible
		{
			get => _visible;
			set => SetProperty(ref _visible, value);
		}

		/// <inheritdoc/>
		public virtual int? Width
		{
			get => _width;
			set => SetProperty(ref _width, value, v => v.HasValue ? Math.Max(0, v.Value) : v);
		}

		/// <inheritdoc/>
		public virtual int? Height
		{
			get => _height;
			set => SetProperty(ref _height, value, v => v.HasValue ? Math.Max(0, v.Value) : v);
		}

		/// <inheritdoc/>
		public virtual System.Drawing.Size GetLogicalContentSize()
		{
			int width = ContentWidth ?? 0;
			int height = 1 + _margin.Top + _margin.Bottom;
			return new System.Drawing.Size(width, height);
		}

		/// <inheritdoc/>
		public void Invalidate(Invalidation work)
		{
			OnSelfInvalidated();
			Container?.Invalidate(work, this);
		}

		/// <summary>Called before this control reports its own change, to drop anything it worked out from the old state.</summary>
		private protected virtual void OnSelfInvalidated() { }

		/// <summary>
		/// Compatibility overload preserving the previous parameterless signature; equivalent to
		/// <c>Invalidate(Invalidation.Relayout)</c>.
		/// </summary>
		public void Invalidate() => Invalidate(Invalidation.Relayout);

		/// <summary>
		/// Compatibility overload preserving the previous boolean signature: <c>true</c> maps to
		/// <see cref="Invalidation.Relayout"/>, <c>false</c> to <see cref="Invalidation.Repaint"/>.
		/// </summary>
		/// <param name="redrawAll"><c>true</c> for a full re-layout, <c>false</c> for an appearance-only repaint.</param>
		public void Invalidate(bool redrawAll) => Invalidate(redrawAll ? Invalidation.Relayout : Invalidation.Repaint);

		/// <summary>
		/// Sets the actual rendered bounds from the layout system.
		/// Call this at the start of <see cref="PaintDOM"/> to record the control's position.
		/// </summary>
		/// <param name="bounds">The layout bounds assigned by the layout engine.</param>
		protected void SetActualBounds(LayoutRect bounds)
		{
			_actualX = bounds.X;
			_actualY = bounds.Y;
			_actualWidth = bounds.Width;
			_actualHeight = bounds.Height;
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			if (_disposed) return;
			_disposed = true;
			OnDisposing();
			_bindings?.Dispose();
			Container = null;
		}

		/// <summary>
		/// Called during <see cref="Dispose"/> before <c>Container</c> is set to null.
		/// Override to perform control-specific cleanup (null events, close portals, clear data, etc.).
		/// </summary>
		protected virtual void OnDisposing() { }

		/// <summary>
		/// The part of the control to fade while it is disabled, or null when it has nothing to fade: it draws its
		/// own disabled colors, or it only holds other controls.
		/// </summary>
		/// <param name="bounds">The place the control was given.</param>
		internal virtual LayoutRect? DisabledArea(LayoutRect bounds) => null;

		/// <summary>The colors chosen for the disabled control, on it or in the theme. Null is derived by fading.</summary>
		internal virtual (Color? Foreground, Color? Background) DisabledColors => default;

		/// <summary>The place of the control without its margin, of at most the given height.</summary>
		private protected LayoutRect Inside(LayoutRect bounds, int maxHeight = int.MaxValue) => new(
			bounds.X + Margin.Left, bounds.Y + Margin.Top,
			Math.Max(0, bounds.Width - Margin.Left - Margin.Right),
			Math.Clamp(bounds.Height - Margin.Top - Margin.Bottom, 0, maxHeight));

		/// <summary>Checks portal focus first, then window FocusManager.IsFocused.</summary>
		protected bool ComputeHasFocus()
		{
			if (this is IFocusableControl fc)
				return fc.ComputeHasFocus();
			return false;
		}

		/// <summary>Checks portal focus first, then window FocusManager.IsInFocusPath.</summary>
		protected bool ComputeIsInFocusPath()
		{
			if (this is IFocusableControl fc)
				return fc.ComputeIsInFocusPath();
			return false;
		}

		/// <inheritdoc/>
		public abstract LayoutSize MeasureDOM(LayoutConstraints constraints);

		/// <inheritdoc/>
		public abstract void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultForeground, Color defaultBackground);
	}
}
