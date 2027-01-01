// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A container control that hosts a flat list of child controls beneath a clickable header.
	/// The header shows an indicator and an optional title, and the body can be expanded or
	/// collapsed. This is a DOM-layout container: it stores and exposes its children, and the
	/// layout engine paints them — the panel itself only paints its own header chrome.
	/// </summary>
	/// <remarks>
	/// This is a <see langword="partial"/> class. Header rendering, state toggling, mouse and
	/// keyboard activation, and the optional height animation are implemented in companion
	/// partials added by later tasks.
	/// </remarks>
	public partial class CollapsiblePanel : BaseControl, IContainer, IBackgroundFiller, IContainerControl, IControlHost, IMouseAwareControl, IInteractiveControl, IFocusableControl, IFocusableContainerWithHeader, ILogicalCursorProvider, IColorRoleableControl, Parsing.MarkupSpinnerClock.IInlineSpinnerHost, IDisposesChildrenOnRemove
	{

		#region ColorRole

		private ColorRole _role = ColorRole.Default;
		private ThemeMode? _colorRoleMode;
		private bool _outline;

		/// <inheritdoc/>
		public ColorRole ColorRole
		{
			get => _role;
			set => SetAppearance(ref _role, value);
		}

		/// <inheritdoc/>
		public ThemeMode? ColorRoleMode
		{
			get => _colorRoleMode;
			set => SetAppearance(ref _colorRoleMode, value);
		}

		/// <inheritdoc/>
		public bool Outline
		{
			get => _outline;
			set => SetProperty(ref _outline, value);
		}

		#endregion

		#region Fields

		private readonly List<IWindowControl> _children = new();
		private readonly object _childrenLock = new();

		private bool _isExpanded = true;
		private string? _title;
		private CollapsibleHeaderStyle _headerStyle = CollapsibleHeaderStyle.Borderless;
		private CollapsibleAnimationMode _animationMode = CollapsibleAnimationMode.None;
		private string _expandedIcon = ControlDefaults.CollapsiblePanelExpandedIcon;
		private string _collapsedIcon = ControlDefaults.CollapsiblePanelCollapsedIcon;
		private bool _showHeaderSeparator = false;
		private HorizontalAlignment _headerAlignment = HorizontalAlignment.Left;
		private bool _collapsible = true;
		private bool _showHeader = true;

		private Color? _backgroundColorValue;
		private Color? _foregroundColorValue;
		private Color? _focusedForegroundValue;
		private Color? _focusedBackgroundValue;

		private int? _maxContentHeight;
		private Padding _padding = new(0, 0, 0, 0);
		private bool _useSafeBorder = false;
		private Color? _borderColorValue;

		private bool _isEnabled = true;

		// Resolved on-screen height of the body region, published by CollapsibleLayout during
		// arrange. Used by GetVisibleHeightForControl so body children report the real viewport.
		private int? _arrangedBodyRegionHeight;

		#endregion

		#region Properties

		/// <inheritdoc/>
		public override int? ContentWidth => Width;

		/// <summary>
		/// Gets or sets the header title text shown next to the expand/collapse indicator.
		/// </summary>
		/// <remarks>
		/// Upgraded with richer behavior in a later task; backed by <c>SetProperty</c>
		/// so changes invalidate the container.
		/// </remarks>
		public string? Title
		{
			get => _title;
			set => SetProperty(ref _title, value);
		}

		#endregion

		#region Header geometry

		/// <summary>
		/// Gets or sets how the panel header (and, when expanded, the body frame) is drawn.
		/// Defaults to <see cref="CollapsibleHeaderStyle.Borderless"/>.
		/// </summary>
		public CollapsibleHeaderStyle HeaderStyle
		{
			get => _headerStyle;
			set => SetProperty(ref _headerStyle, value);
		}

		/// <summary>True when the header style draws a box frame (Bordered, Rounded or DoubleLine).</summary>
		internal bool IsBordered => _headerStyle is CollapsibleHeaderStyle.Bordered or CollapsibleHeaderStyle.Rounded or CollapsibleHeaderStyle.DoubleLine;

		/// <summary>
		/// The box-drawing set for the current header style (rounded corners for Rounded, double-line
		/// for DoubleLine). When <see cref="UseSafeBorder"/> is set, ASCII characters (<c>+ - |</c>) are
		/// used regardless of style, for terminals/fonts that mis-render Unicode box-drawing.
		/// </summary>
		internal Drawing.BoxChars HeaderBox =>
			_useSafeBorder
				? Drawing.BoxChars.Ascii
				: _headerStyle switch
				{
					CollapsibleHeaderStyle.Rounded => Drawing.BoxChars.Rounded,
					CollapsibleHeaderStyle.DoubleLine => Drawing.BoxChars.Double,
					_ => Drawing.BoxChars.Single
				};

		/// <summary>
		/// Gets or sets the indicator glyph shown in the header when the panel is expanded.
		/// When <see langword="null"/> or empty, no indicator is drawn.
		/// </summary>
		public string? ExpandedIcon
		{
			get => _expandedIcon;
			set => SetProperty(ref _expandedIcon, value ?? string.Empty);
		}

		/// <summary>
		/// Gets or sets the indicator glyph shown in the header when the panel is collapsed.
		/// When <see langword="null"/> or empty, no indicator is drawn.
		/// </summary>
		public string? CollapsedIcon
		{
			get => _collapsedIcon;
			set => SetProperty(ref _collapsedIcon, value ?? string.Empty);
		}

		/// <summary>
		/// Gets or sets whether a horizontal separator line is drawn beneath a borderless header.
		/// Has no effect on the bordered header style. Defaults to <see langword="false"/>.
		/// </summary>
		public virtual bool ShowHeaderSeparator
		{
			get => _showHeaderSeparator;
			set => SetProperty(ref _showHeaderSeparator, value);
		}

		/// <summary>
		/// Gets or sets the horizontal alignment of the indicator + title within the header row.
		/// Defaults to <see cref="HorizontalAlignment.Left"/>.
		/// </summary>
		public HorizontalAlignment HeaderAlignment
		{
			get => _headerAlignment;
			set => SetProperty(ref _headerAlignment, value);
		}

		/// <summary>
		/// Gets or sets whether the panel can be collapsed/expanded by the user. Defaults to
		/// <see langword="true"/> (current behavior). When <see langword="false"/> the panel is
		/// locked expanded, draws no expand/collapse indicator, ignores header clicks and
		/// Enter/Space, and is not itself a Tab stop — focus passes through to its body children
		/// (the panel behaves as a plain container).
		/// </summary>
		public virtual bool Collapsible
		{
			get => _collapsible;
			set
			{
				if (_collapsible == value)
					return; // guard: no redundant notification / invalidation (CLAUDE.md rule #5)

				_collapsible = value;
				OnPropertyChanged();

				// A non-collapsible panel is always expanded. When we force-expand here, SetExpanded
				// performs the single invalidation (and layout rebuild); otherwise invalidate once.
				if (!value && !_isExpanded)
					SetExpanded(true);
				else
					Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Gets or sets whether the header row is drawn. Defaults to <see langword="true"/>.
		/// When <see langword="false"/> and the panel is non-collapsible, the header is fully
		/// suppressed: a borderless panel shows only its body, and a bordered panel draws a clean
		/// box (titleless top border) around the body. A collapsible panel always shows its header
		/// regardless of this flag (see <see cref="Collapsible"/>), since the header is the only
		/// affordance for toggling it.
		/// </summary>
		public virtual bool ShowHeader
		{
			get => _showHeader;
			set => SetProperty(ref _showHeader, value);
		}

		/// <summary>
		/// Effective header visibility. A collapsible panel must show its header (it is the only
		/// toggle affordance), so the header is shown whenever <see cref="ShowHeader"/> is true OR
		/// the panel is collapsible. This resolves the invalid (Collapsible=true, ShowHeader=false)
		/// combination gracefully with no exception.
		/// </summary>
		private bool EffectiveShowHeader => _showHeader || _collapsible;

		/// <summary>
		/// Gets or sets the maximum height in rows allotted to the expanded body before it scrolls.
		/// When <see langword="null"/>, the body is sized to its content. Consumed by the layout
		/// engine in a later task.
		/// </summary>
		public int? MaxContentHeight
		{
			get => _maxContentHeight;
			set => SetProperty(ref _maxContentHeight, value);
		}

		/// <summary>
		/// Gets or sets the padding applied to the body region, inside the border. Default
		/// <c>(0, 0, 0, 0)</c> (no inset), so existing panels are unaffected. Body children are
		/// arranged within the border- and padding-inset region; the measured body overhead accounts
		/// for it too.
		/// </summary>
		public Padding Padding
		{
			get => _padding;
			set => SetProperty(ref _padding, value);
		}

		/// <summary>
		/// Gets or sets whether the border is drawn with ASCII characters (<c>+ - |</c>) instead of
		/// Unicode box-drawing characters. Default <see langword="false"/>. When <see langword="true"/>,
		/// the chosen <see cref="HeaderStyle"/> (Bordered/Rounded/DoubleLine) renders with safe ASCII
		/// chars — useful for terminals or fonts that mis-render box-drawing glyphs. Orthogonal to the
		/// style: the style is remembered and restored when this is set back to <see langword="false"/>.
		/// </summary>
		public bool UseSafeBorder
		{
			get => _useSafeBorder;
			set => SetProperty(ref _useSafeBorder, value);
		}

		/// <summary>
		/// Gets or sets the color used for the header separator and the body border.
		/// When <see langword="null"/>, the resolved foreground color is used.
		/// </summary>
		public Color? BorderColor
		{
			get => _borderColorValue;
			set => SetAppearance(ref _borderColorValue, value);
		}

		/// <summary>
		/// Gets or sets the header foreground color used when the panel has keyboard focus.
		/// When <see langword="null"/>, the color is resolved from the theme
		/// (<see cref="Themes.ITheme.CollapsibleHeaderFocusedForegroundColor"/>).
		/// </summary>
		public Color? FocusedForegroundColor
		{
			get => _focusedForegroundValue;
			set => SetAppearance(ref _focusedForegroundValue, value);
		}

		/// <summary>
		/// Gets or sets the header background color used when the panel has keyboard focus.
		/// When <see langword="null"/>, the color is resolved from the theme
		/// (<see cref="Themes.ITheme.CollapsibleHeaderFocusedBackgroundColor"/>).
		/// </summary>
		public Color? FocusedBackgroundColor
		{
			get => _focusedBackgroundValue;
			set => SetAppearance(ref _focusedBackgroundValue, value);
		}

		#endregion

		#region Public state

		/// <summary>Fired once each time the expanded state actually changes. Arg is the new expanded value.</summary>
		public event EventHandler<bool>? ExpandedChanged;

		/// <summary>Gets or sets whether the body is expanded (visible). Default true.</summary>
		public virtual bool IsExpanded
		{
			get => _isExpanded;
			set => SetExpanded(value);
		}

		/// <summary>Expands the body.</summary>
		public virtual void Expand() => SetExpanded(true);

		/// <summary>Collapses the body, leaving only the header visible.</summary>
		public virtual void Collapse() => SetExpanded(false);

		/// <summary>Toggles between expanded and collapsed.</summary>
		public virtual void Toggle() => SetExpanded(!_isExpanded);

		private void SetExpanded(bool value)
		{
			// A non-collapsible panel is permanently expanded; ignore any attempt to collapse it.
			if (!_collapsible)
				value = true;

			if (_isExpanded == value)
				return; // guard: no redundant event / invalidation (CLAUDE.md rule #5)

			if (!value)
				foreach (var child in ContentsSnapshot())
					this.ReleaseFocusFrom(child);

			_isExpanded = value;
			// Body show/hide is handled by the layout (CollapsibleLayout gates on IsExpanded), so we no
			// longer mutate each child's Visible — that clobbered a caller's explicit visibility (#53).

			if (_animationMode == CollapsibleAnimationMode.Height)
				StartHeightAnimation();
			else
				StopHeightAnimation();

			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
			if (!value && _animationMode == CollapsibleAnimationMode.None)
				ReleaseHiddenLayouts(this);

			// INPC for IsExpanded so data binding sees toggles (property setter + Toggle/Expand/Collapse all route here).
			OnPropertyChanged(nameof(IsExpanded));
			ExpandedChanged?.Invoke(this, _isExpanded);
		}

		private static void ReleaseHiddenLayouts(IContainerControl container)
		{
			foreach (var child in container.GetChildren())
			{
				if (child is MarkupControl markup)
					markup.ReleaseHiddenLayout();
				if (child is IContainerControl nested)
					ReleaseHiddenLayouts(nested);
			}
		}

		// Animation hook. Implemented in Task 7 (Animations partial). No-op until then.
		partial void StartHeightAnimationCore();
		private void StartHeightAnimation() => StartHeightAnimationCore();

		#endregion

		#region IContainer Implementation

		/// <inheritdoc/>
		public Color BackgroundColor
		{
			get => ColorResolver.ResolveBackground(_backgroundColorValue, Container);
			set => SetAppearance(ref _backgroundColorValue, (Color?)value);
		}

		/// <inheritdoc/>
		public Color ForegroundColor
		{
			get => ColorResolver.ResolveForeground(_foregroundColorValue, Container);
			set => SetAppearance(ref _foregroundColorValue, (Color?)value);
		}

		/// <summary>
		/// Sets the explicit background color as a nullable value. <see langword="null"/> clears the
		/// explicit color so it resolves from the container/theme. The public non-nullable
		/// <see cref="BackgroundColor"/> setter cannot express "no explicit color"; this hook lets a
		/// subclass exposing a <c>Color?</c> surface (e.g. <see cref="PanelControl"/>) round-trip null
		/// correctly. Internal — not part of the public color contract.
		/// </summary>
		internal void SetBackgroundColorNullable(Color? value)
		{
			if (_backgroundColorValue == value) return;
			_backgroundColorValue = value;
			Invalidate(Invalidation.Repaint);
		}

		/// <summary>
		/// Sets the explicit foreground color as a nullable value. <see langword="null"/> clears the
		/// explicit color so it resolves from the container/theme. Counterpart to
		/// <see cref="SetBackgroundColorNullable"/>; see its remarks.
		/// </summary>
		internal void SetForegroundColorNullable(Color? value)
		{
			if (_foregroundColorValue == value) return;
			_foregroundColorValue = value;
			Invalidate(Invalidation.Repaint);
		}

		/// <inheritdoc/>
		public ConsoleWindowSystem? GetConsoleWindowSystem => Container?.GetConsoleWindowSystem;

		/// <inheritdoc/>
		public void Invalidate(Invalidation work, IWindowControl? callerControl = null)
		{
			Container?.Invalidate(work, callerControl ?? this);
		}

		/// <inheritdoc/>
		/// <remarks>
		/// For a direct body child, reports the arranged body region height (the real on-screen
		/// space the layout allotted the body) so scroll-aware children derive a correct viewport.
		/// Falls back to delegating to the parent container when the region is not yet known or the
		/// control is not a direct child.
		/// </remarks>
		public int? GetVisibleHeightForControl(IWindowControl control)
		{
			if (_arrangedBodyRegionHeight is int regionH && IsDirectChild(control))
				return regionH;
			return Container?.GetVisibleHeightForControl(control);
		}

		private bool IsDirectChild(IWindowControl control)
		{
			lock (_childrenLock) { return _children.Contains(control); }
		}

		/// <summary>
		/// Records the body region height resolved by <see cref="Layout.CollapsibleLayout"/> during
		/// arrange. Called by the layout engine; not part of the public control surface.
		/// </summary>
		/// <param name="height">The on-screen height in rows available to the body.</param>
		internal void SetArrangedBodyRegionHeight(int height) => _arrangedBodyRegionHeight = height;

		#endregion

		#region IControlHost / IContainerControl Implementation

		/// <inheritdoc/>
		public IReadOnlyList<IWindowControl> Children
		{
			get { lock (_childrenLock) { return new List<IWindowControl>(_children); } }
		}

		/// <inheritdoc/>
		public IReadOnlyList<IWindowControl> GetChildren()
		{
			// Collapsed → no body is shown, so expose no children to focus traversal / enumeration
			// (the body children are still retained; the layout uses ContentsSnapshot()). This keeps
			// Tab focus from landing on a hidden-by-collapse child now that we no longer flip their
			// Visible flag (#53).
			if (!_isExpanded) return System.Array.Empty<IWindowControl>();
			lock (_childrenLock) { return new List<IWindowControl>(_children); }
		}

		/// <summary>
		/// Gets a locked snapshot of ALL retained child controls (regardless of expand state). Used by
		/// the layout factory to build child layout nodes; the layout itself collapses the body to zero
		/// height when the panel is collapsed.
		/// </summary>
		/// <returns>A snapshot of the children in insertion order.</returns>
		internal IReadOnlyList<IWindowControl> ContentsSnapshot()
		{
			lock (_childrenLock) { return new List<IWindowControl>(_children); }
		}

		/// <inheritdoc/>
		public void AddControl(IWindowControl control)
		{
			control.Container = this;
			// Do NOT force control.Visible here: the panel hides its body via the layout (collapsed →
			// children arranged to zero), so a caller's explicit Visible is preserved (issue #53).
			lock (_childrenLock)
			{
				_children.Add(control);
			}

			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <inheritdoc/>
		public void RemoveControl(IWindowControl control)
		{
			bool removed;
			lock (_childrenLock)
			{
				removed = _children.Remove(control);
			}
			if (removed) this.ReleaseFocusFrom(control);

			if (removed)
			{
				control.Container = null;
				ControlRemoval.Remove(control);

				(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc/>
		public void ClearControls()
		{
			List<IWindowControl> snapshot;
			lock (_childrenLock)
			{
				snapshot = new List<IWindowControl>(_children);
				_children.Clear();
			}

			foreach (var child in snapshot)
			{
				this.ReleaseFocusFrom(child);
				child.Container = null;
				ControlRemoval.Remove(child);
			}

			(this as IWindowControl).GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		#endregion

		/// <summary>
		/// Gets or sets whether removing this container from its window or parent also disposes everything
		/// inside it, nested containers included. By default its children stay in it, alive.
		/// </summary>
		public bool DisposeChildrenOnRemove
		{
			get => _disposeChildrenOnRemove;
			set => SetOption(ref _disposeChildrenOnRemove, value);
		}

		private bool _disposeChildrenOnRemove;

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			StopHeightAnimation();
			base.OnDisposing();
			if (ControlRemoval.KeepsChildren) return;

			foreach (var child in ContentsSnapshot())
				child.Dispose();
		}

		#region IInteractiveControl Implementation

		/// <inheritdoc/>
		public bool IsEnabled
		{
			get => _isEnabled;
			set => SetAppearance(ref _isEnabled, value);
		}

		// ProcessKey is implemented in CollapsiblePanel.Keyboard.cs (Task 6).

		#endregion

		#region Layout (IDOMPaintable)

		/// <summary>
		/// Gets the height in rows occupied by the panel header (excluding margins).
		/// For the borderless style this is the header row plus the optional separator row.
		/// For the bordered style it is the single top-border row; the box frames the body
		/// below it when expanded (completed in a later task).
		/// </summary>
		internal int HeaderHeight
		{
			get
			{
				if (IsBordered)
					return 1; // top border row; box frames the body below. When the header is
							  // hidden this row becomes a plain (titleless) top border.
							  // Borderless: a hidden header occupies no rows at all.
				if (!EffectiveShowHeader)
					return 0;
				int h = ControlDefaults.CollapsiblePanelBorderlessHeaderHeight;
				if (_showHeaderSeparator) h += ControlDefaults.CollapsiblePanelHeaderSeparatorHeight;
				return h;
			}
		}

		/// <summary>Test-only accessor for <see cref="HeaderHeight"/>.</summary>
		internal int HeaderHeightForTest => HeaderHeight;

		private string? CurrentIcon => !_collapsible ? null : (_isExpanded ? _expandedIcon : _collapsedIcon);

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int width = Width ?? constraints.MaxWidth;
			int height = HeaderHeight + Margin.Top + Margin.Bottom;
			// Body height is added by CollapsibleLayout (Task 5). Direct measure = header-only.
			return new LayoutSize(width, height);
		}

		private Color? _disabledForegroundColor;
		private Color? _disabledBackgroundColor;

		/// <summary>
		/// Gets or sets the color of everything written in the header while the control is disabled. Null, the default,
		/// takes the color of the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledForegroundColor
		{
			get => _disabledForegroundColor;
			set => SetAppearance(ref _disabledForegroundColor, value);
		}

		/// <summary>
		/// Gets or sets the background of the header while the control is disabled. Null, the default, takes the color of
		/// the theme, and fades what is drawn when the theme has none.
		/// </summary>
		public Color? DisabledBackgroundColor
		{
			get => _disabledBackgroundColor;
			set => SetAppearance(ref _disabledBackgroundColor, value);
		}

		/// <inheritdoc/>
		/// <remarks>The header. What is in the body is enabled or not by itself. A color role has its own disabled colors.</remarks>
		internal override LayoutRect? DisabledArea(LayoutRect bounds) => ColorRole == ColorRole.Default || DisabledColors != default ? Inside(bounds, HeaderHeight) : null;

		/// <inheritdoc/>
		internal override (Color? Foreground, Color? Background) DisabledColors
		{
			get
			{
				var theme = Container?.GetConsoleWindowSystem?.Theme;
				return ColorResolver.ResolveChosen((_disabledForegroundColor, _disabledBackgroundColor), ColorRole,
					(theme?.CollapsibleHeaderDisabledForegroundColor, theme?.CollapsibleHeaderDisabledBackgroundColor));
			}
		}

		/// <inheritdoc/>
		/// <remarks>
		/// Paints the borderless header (indicator + title + optional separator). The bordered
		/// style and the body children are painted by the layout partial added in a later task.
		/// </remarks>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds,
			LayoutRect clipRect, Color defaultForeground, Color defaultBackground)
		{
			SetActualBounds(bounds);

			Color bg = ColorResolver.ResolveBackground(_backgroundColorValue, Container);
			Color fg = ColorResolver.ResolveForeground(_foregroundColorValue, Container);

			// When the header is the active Tab stop, recolor it with the themed focus colors
			// so the user can see which panel header is focused. Body children are unaffected.
			if (HasFocus && _isEnabled)
			{
				fg = ColorResolver.ResolveCollapsibleHeaderFocusedForeground(_focusedForegroundValue, Container);
				bg = ColorResolver.ResolveCollapsibleHeaderFocusedBackground(_focusedBackgroundValue, Container);
			}

			// AN INLINE [spinner] IN THE HEADER needs this panel on the clock's registry, or it never
			// animates. MarkupSpinnerClock.Tick invalidates its registered hosts; the render loop
			// skips a clean window; and this panel parses its OWN header markup rather than hosting a
			// MarkupControl — which is the only type that registers. So the clock ran on time and had
			// nobody to tell.
			//
			// The symptom is subtle rather than absent: the glyph still advances whenever anything
			// else dirties the window, so a header spinner keeps whatever cadence the app's busiest
			// timer happens to have. Measured in a chat transcript: ~960ms per frame, which was the
			// application's one-second panel clock, not the 60ms the tag asked for.
			//
			// Registered BEFORE the bordered/borderless branch because both paths draw the header
			// (PaintBorderedHeader composes the same text). Registration is idempotent and held
			// weakly, so doing it per paint costs nothing and needs no teardown.
			if (EffectiveShowHeader && HeaderHasInlineSpinner())
				Parsing.MarkupSpinnerClock.RegisterHost(this);

			if (IsBordered)
			{
				PaintBorderedHeader(buffer, bounds, clipRect, fg, bg); // Task 5 implements
				return;
			}

			FillBorderlessBody(buffer, bounds, clipRect, fg);

			if (!EffectiveShowHeader)
				return; // borderless headerless panel: body is painted by the layout engine

			int headerY = bounds.Y + Margin.Top;
			int left = bounds.X + Margin.Left;
			int right = bounds.X + bounds.Width - Margin.Right;

			// EVERY WRITE BELOW IS CLIPPED. This header used to paint at its arranged position with no
			// regard for clipRect, unlike the bordered path (which routes through PanelBorderRenderer)
			// and unlike the body (painted by the layout engine). A panel scrolled above its host's
			// viewport still drew its header row — landing on whatever chrome owned that row, e.g. the
			// tab header strip of an enclosing TabControl.
			bool headerVisible = headerY >= clipRect.Y && headerY < clipRect.Bottom;
			int clippedLeft = Math.Max(left, clipRect.X);
			int clippedRight = Math.Min(right, clipRect.Right);

			// The title follows BorderColor when one is set (so WithBorderColor colors the title even in
			// borderless mode, issue #49); otherwise the resolved foreground. Markup in the title still
			// overrides per-span. Falls back to fg.
			var (titleFg, headerBg) = HeaderFace(ResolveChromeColor(fg), bg);

			if (headerVisible)
			{
				for (int x = clippedLeft; x < clippedRight; x++)
					buffer.SetNarrowCell(x, headerY, ' ', fg, headerBg);
			}

			var cells = MarkupParser.Parse(ComposeHeaderText(), titleFg, headerBg);

			int avail = Math.Max(0, right - left);
			int textWidth = Math.Min(cells.Count, avail);
			int startX = left + HorizontalOffset(textWidth, avail, _headerAlignment);

			// Intersected with the INHERITED clip, not just the header row: on its own this rect would
			// happily place the title outside the host viewport.
			var headerClip = new LayoutRect(left, headerY, avail, 1).Intersect(clipRect);
			buffer.WriteCellsClipped(startX, headerY, cells, headerClip);

			if (_showHeaderSeparator)
			{
				int sepY = headerY + 1;
				if (sepY >= clipRect.Y && sepY < clipRect.Bottom)
				{
					Color sep = ResolveChromeColor(fg);
					for (int x = clippedLeft; x < clippedRight; x++)
						buffer.SetNarrowCell(x, sepY, '─', sep, bg);
				}
			}
		}

		/// <summary>
		/// Resolves the colour painted on the panel chrome (border, bordered/borderless title, separator):
		/// explicit <see cref="BorderColor"/> → semantic <see cref="ColorRole"/> border → the
		/// supplied foreground fallback. For <see cref="ColorRole.Default"/> the role helper returns null,
		/// keeping the no-role path byte-identical to the legacy behaviour.
		/// </summary>
		private Color ResolveChromeColor(Color foregroundFallback)
		{
			ColorRoleState state = !_isEnabled ? ColorRoleState.Disabled : (HasFocus ? ColorRoleState.Focused : ColorRoleState.Normal);
			return _borderColorValue
				?? ColorResolver.ColorRoleBorder(ColorRole, Container, Outline, state, mode: ColorRoleMode)
				?? foregroundFallback;
		}

		/// <summary>
		/// Fills the area under the header with the panel's own color. The header row is painted on its own,
		/// and the bordered style fills its body together with the border.
		/// </summary>
		private void FillBorderlessBody(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color fg)
		{
			if (!ShowsBody) return;
			int top = bounds.Y + Margin.Top + HeaderHeight;
			var body = new LayoutRect(
				bounds.X + Margin.Left,
				top,
				Math.Max(0, bounds.Width - Margin.Left - Margin.Right),
				Math.Max(0, bounds.Bottom - Margin.Bottom - top)).Intersect(clipRect);
			if (body.Width > 0 && body.Height > 0)
				ControlRenderingHelpers.FillRect(buffer, body, fg, BackgroundColor);
		}

		private static int HorizontalOffset(int contentWidth, int available, HorizontalAlignment align)
		{
			if (contentWidth >= available) return 0;
			return align switch
			{
				HorizontalAlignment.Center => (available - contentWidth) / 2,
				HorizontalAlignment.Right => available - contentWidth,
				_ => 0
			};
		}

		/// <summary>
		/// Composes the header text shown next to nothing (bordered) or after the indicator
		/// (borderless): the current indicator glyph followed by the title. Shared by both
		/// header styles to avoid duplication.
		/// </summary>
		/// <summary>Repaints when the inline spinner advances a frame.</summary>
		/// <remarks>
		/// Repaint, not Relayout: a spinner's reserved width is constant per style, so the glyph can
		/// never reflow the header.
		/// </remarks>
		void Parsing.MarkupSpinnerClock.IInlineSpinnerHost.InvalidateForInlineSpinner()
			=> Invalidate(Invalidation.Repaint);

		/// <summary>Whether the composed header text contains an inline spinner tag.</summary>
		private bool HeaderHasInlineSpinner()
			=> ComposeHeaderText().Contains("[spinner", StringComparison.Ordinal);

		private string ComposeHeaderText()
		{
			string icon = CurrentIcon ?? string.Empty;
			return string.IsNullOrEmpty(icon)
				? (_title ?? string.Empty)
				: icon + " " + (_title ?? string.Empty);
		}

		/// <summary>
		/// Maps the panel's <see cref="HorizontalAlignment"/> header alignment to the
		/// <see cref="TextJustification"/> understood by the shared border renderer.
		/// </summary>
		private static TextJustification MapAlignment(HorizontalAlignment a) => a switch
		{
			HorizontalAlignment.Center => TextJustification.Center,
			HorizontalAlignment.Right => TextJustification.Right,
			_ => TextJustification.Left
		};

		/// <summary>
		/// Paints the bordered header. When expanded, the top border (with the indicator + title
		/// embedded), the side rows and the bottom border are drawn to frame the body region; the
		/// body content itself is painted by the layout engine. When collapsed, the single header
		/// row is rendered as a flat titled horizontal rule (no corner glyphs) so the panel does
		/// not show dangling corners with no box beneath them.
		/// </summary>
		private void PaintBorderedHeader(CharacterBuffer buffer, LayoutRect bounds,
			LayoutRect clipRect, Color fg, Color bg)
		{
			Color border = ResolveChromeColor(fg);
			var (headerFg, headerBg) = HeaderFace(border, bg);
			var box = HeaderBox;

			int x = bounds.X + Margin.Left;
			int top = bounds.Y + Margin.Top;
			int width = Math.Max(2, bounds.Width - Margin.Left - Margin.Right);

			if (!ShowsBody)
			{
				// Collapsed footprint: a flat titled rule (horizontal ends, no corners).
				PanelBorderRenderer.DrawTitledRule(buffer, x, top, width, clipRect, box, headerFg, headerBg,
					ComposeHeaderText(), MapAlignment(_headerAlignment));
				return;
			}

			// Expanded: full box. Top border carries the title + indicator, unless the header is
			// hidden (non-collapsible panel mode) in which case the top border is drawn titleless.
			string? topHeader = EffectiveShowHeader ? ComposeHeaderText() : null;
			PanelBorderRenderer.DrawTopBorder(buffer, x, top, width, clipRect, box, headerFg, headerBg,
				topHeader, MapAlignment(_headerAlignment));

			// Frame the body: side rows from top+1 down to the row above the bottom border.
			int bottom = bounds.Y + bounds.Height - Margin.Bottom - 1;
			for (int rowY = top + 1; rowY < bottom; rowY++)
				PanelBorderRenderer.DrawBorderedRow(buffer, x, rowY, width, clipRect, box, border, bg);

			if (bottom > top)
				PanelBorderRenderer.DrawBottomBorder(buffer, x, bottom, width, clipRect, box, border, bg);
		}

		#endregion

		#region IFocusableControl Implementation

		/// <inheritdoc/>
		/// <remarks>
		/// A collapsible panel's header is a Tab focus stop so it can be toggled with Enter/Space.
		/// A non-collapsible panel is a transparent focus container (like a ColumnContainer): it is
		/// not itself a stop, so focus passes straight through to its focusable body children.
		/// </remarks>
		public bool CanReceiveFocus => _isEnabled && _collapsible;

		/// <inheritdoc/>
		public bool HasFocus => ComputeHasFocus();

		#endregion

		#region ILogicalCursorProvider Implementation

		/// <summary>
		/// Finds the focused interactive child in the panel body, mirroring how
		/// <see cref="ColumnContainer"/> locates its focused content.
		/// </summary>
		private IInteractiveControl? FindFocusedChild()
		{
			var focusManager = (this as IWindowControl).GetParentWindow()?.FocusManager;
			if (focusManager == null) return null;

			// The focus path, so a child that CONTAINS the focus is found as well as one that
			// IS the focus. A field in a settings form is a control in a grid cell, and a grid
			// is a transparent focus scope that never holds focus itself, so asking each child
			// "are you focused?" finds nothing and the panel reports no cursor while the field
			// still takes keys. GridControl and ScrollablePanelControl resolve their own focused
			// child the same way.
			var focused = focusManager.FocusedControl;
			if (focused == null) return null;
			var focusPath = focusManager.FocusPath;

			List<IWindowControl> snapshot;
			lock (_childrenLock) { snapshot = new List<IWindowControl>(_children); }
			foreach (var content in snapshot)
			{
				if (ReferenceEquals(content, focused))
					return content as IInteractiveControl;

				// content is an ancestor of the focused control.
				if (focusPath.Contains(content, ReferenceEqualityComparer.Instance))
					return content as IInteractiveControl;
			}
			return null;
		}

		/// <summary>
		/// Computes the focused body child's top-left offset within the panel's own coordinate
		/// space — i.e. the header rows, margins, side inset and the heights of the siblings stacked
		/// above it. The cursor a child reports is relative to that child's own origin, so the panel
		/// must add this offset before handing the position up to its container (a ColumnContainer or
		/// a self-painting ScrollablePanelControl), which composes it further. Without this, the
		/// cursor lands on the panel's header row and the terminal hides it.
		/// </summary>
		/// <remarks>
		/// The offset is derived by measuring and arranging a transient copy of the panel's own
		/// layout subtree at the panel's actual on-screen size, then reading the focused child node's
		/// bounds relative to the subtree root (Arrange computes descendant bounds relative to the
		/// arranged root when it sits at the origin). This reuses the real <see cref="CollapsibleLayout"/>
		/// so the offset can never desync from where the body is actually painted, and it works in
		/// both the direct-DOM case and the self-painted (inside ScrollablePanelControl) case where
		/// the body children have no persistent window-level layout nodes.
		/// </remarks>
		private Point? FocusedChildOffsetInPanel(IWindowControl focusedChild)
		{
			int width = ActualWidth > 0 ? ActualWidth : (Width ?? 0);
			if (width <= 0) return null;
			int height = ActualHeight > 0 ? ActualHeight : HeaderHeight + Margin.Top + Margin.Bottom;

			var subtree = LayoutNodeFactory.CreateSubtree(this);
			subtree.Measure(new LayoutConstraints(1, width, 1, height));
			subtree.Arrange(new LayoutRect(0, 0, width, height));

			var childNode = subtree.FindByControl(focusedChild);
			if (childNode == null) return null;

			// Subtree root is arranged at the origin, so the child's AbsoluteBounds is already its
			// offset within the panel.
			var ab = childNode.AbsoluteBounds;
			return new Point(ab.X, ab.Y);
		}

		/// <inheritdoc/>
		public Point? GetLogicalCursorPosition()
		{
			// When collapsed the body is hidden, so there is no cursor to show.
			if (!_isExpanded) return null;

			var focused = FindFocusedChild();
			if (focused is not ILogicalCursorProvider cursorProvider || focused is not IWindowControl wc)
				return null;

			var childCursor = cursorProvider.GetLogicalCursorPosition();
			if (childCursor == null) return null;

			var offset = FocusedChildOffsetInPanel(wc);
			if (offset == null) return null;

			// Translate the child-relative cursor into the panel's own content space so the parent
			// container receives a coordinate it can compose correctly.
			return new Point(childCursor.Value.X + offset.Value.X, childCursor.Value.Y + offset.Value.Y);
		}

		/// <inheritdoc/>
		public void SetLogicalCursorPosition(Point position)
		{
			if (!_isExpanded) return;

			var focused = FindFocusedChild();
			if (focused is not ILogicalCursorProvider cursorProvider || focused is not IWindowControl wc)
				return;

			var offset = FocusedChildOffsetInPanel(wc);
			if (offset == null) return;

			// Inverse of GetLogicalCursorPosition: strip the panel-relative offset back off.
			cursorProvider.SetLogicalCursorPosition(
				new Point(position.X - offset.Value.X, position.Y - offset.Value.Y));
		}

		#endregion

		// Mouse activation (IMouseAwareControl) is implemented in CollapsiblePanel.Mouse.cs (Task 6).

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);
			base.DescribeState(w);

			w.Expansion(IsExpanded);
			w.Text(StateVocabulary.Shorten(Title));
		}

	}
}
