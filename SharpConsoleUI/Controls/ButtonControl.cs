// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Drawing;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
#pragma warning disable CS1591

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Defines the border style for a button control.
	/// </summary>
	public enum ButtonBorderStyle
	{
		/// <summary>No border — text with space padding on each side.</summary>
		None,
		/// <summary>Pipe border — │ text │ on a single line.</summary>
		Pipe,
		/// <summary>Full box border — ┌──┐ / │text│ / └──┘ across 3 lines.</summary>
		Full,
		/// <summary>Rounded box border — ╭──╮ / │text│ / ╰──╯ across 3 lines.</summary>
		Rounded
	}

	/// <summary>
	/// A clickable button control that supports keyboard and mouse interaction.
	/// </summary>
	public class ButtonControl : BaseControl, IInteractiveControl, IFocusableControl, IMouseAwareControl, IColorRoleableControl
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

		private enum PointerState { Outside, Hovered, Pressed }

		private PointerState _pointerState;
		private bool _hoverEnabled = true;
		private LayoutRect? _paintedFace;
		private bool _mousePressDrawn;
		private Animation.IAnimation? _clickFeedback;
		private bool _enabled = true;
		private bool _keyboardPressed;
		private string _text = "Button";
		private ButtonBorderStyle _borderStyle = ButtonBorderStyle.None;
		private Color? _backgroundColor;
		private Color? _foregroundColor;
		private Color? _focusedBackgroundColor;
		private Color? _focusedForegroundColor;
		private Color? _disabledBackgroundColor;
		private Color? _disabledForegroundColor;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;
		private Color? _borderColor;
		private Color? _borderBackgroundColor;

		/// <summary>
		/// Initializes a new instance of the ButtonControl class with default settings.
		/// </summary>
		public ButtonControl()
		{
		}

		/// <summary>
		/// Gets the actual rendered width of the button in characters.
		/// </summary>
		public override int? ContentWidth => GetButtonWidth() + Margin.Left + Margin.Right;

		private int GetButtonWidth()
		{
			int chrome = _borderStyle == ButtonBorderStyle.None ? 2 : 4; // None: 1 space each side; Pipe/Full: │ + space each side
			return Width ?? (Parsing.MarkupParser.StripLength(Helpers.TextSanitizer.FlattenNewlines(_text)) + chrome);
		}

		private int GetButtonHeight()
		{
			return _borderStyle is ButtonBorderStyle.Full or ButtonBorderStyle.Rounded ? 3 : 1;
		}

		/// <inheritdoc/>
		public bool HasFocus
		{
			get => ComputeHasFocus();
		}

		/// <inheritdoc/>
		public override IContainer? Container
		{
			get => base.Container;
			set
			{
				// A detached button may never receive MouseLeave.
				if (!ReferenceEquals(base.Container, value))
					UpdatePointerState(PointerState.Outside);
				base.Container = value;
			}
		}

		/// <inheritdoc/>
		public override bool Visible
		{
			get => base.Visible;
			set
			{
				if (!value) UpdatePointerState(PointerState.Outside);
				base.Visible = value;
			}
		}

		/// <summary>
		/// Gets or sets whether the button is enabled and can be interacted with.
		/// </summary>
		public bool IsEnabled
		{
			get => _enabled;
			set
			{
				if (!value)
				{
					UpdatePointerState(PointerState.Outside);
					if (_keyboardPressed)
						this.GetParentWindow()?.FocusManager.CancelKeyPress();
				}
				SetAppearance(ref _enabled, value);
			}
		}

		/// <summary>
		/// Gets or sets the text displayed on the button.
		/// </summary>
		public string Text
		{
			get => _text;
			set => SetProperty(ref _text, value);
		}

		/// <summary>
		/// Gets or sets the background color of the button in its normal state.
		/// </summary>
		public Color? BackgroundColor
		{
			get => _backgroundColor;
			set => SetAppearance(ref _backgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the foreground color of the button in its normal state.
		/// </summary>
		/// <remarks>
		/// The getter returns the foreground painted for the current hover, press or focus state.
		/// The configured colours remain unchanged.
		/// </remarks>
		public Color ForegroundColor
		{
			get => ResolveFaceColors(CurrentRoleState).Foreground;
			set => SetAppearance(ref _foregroundColor, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the background color when the button has focus.
		/// </summary>
		public Color? FocusedBackgroundColor
		{
			get => _focusedBackgroundColor;
			set => SetAppearance(ref _focusedBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the foreground color when the button has focus.
		/// </summary>
		/// <remarks>
		/// The getter returns the foreground painted in the focused state: explicit override, then the
		/// active <see cref="ColorRole"/>, then the legacy focused-theme default. For
		/// <see cref="ColorRole.Default"/> (no role) this is exactly the legacy resolved value.
		/// </remarks>
		public Color FocusedForegroundColor
		{
			get => ResolveForeground(ColorRoleState.Focused);
			set => SetAppearance(ref _focusedForegroundColor, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the background color when the button is disabled.
		/// </summary>
		public Color? DisabledBackgroundColor
		{
			get => _disabledBackgroundColor;
			set => SetAppearance(ref _disabledBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the foreground color when the button is disabled.
		/// </summary>
		/// <remarks>
		/// The getter returns the foreground painted in the disabled state: explicit override, then the
		/// active <see cref="ColorRole"/>, then the legacy disabled-theme default. For
		/// <see cref="ColorRole.Default"/> (no role) this is exactly the legacy resolved value.
		/// </remarks>
		public Color DisabledForegroundColor
		{
			get => ResolveForeground(ColorRoleState.Disabled);
			set => SetAppearance(ref _disabledForegroundColor, (Color?)value);
		}

		/// <summary>
		/// Gets or sets the background color while the mouse is over the button. Null, the default, uses the
		/// theme's hover color, or the button's own background moved toward its text color.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the foreground color while the mouse is over the button. Null, the default, uses the
		/// theme's hover color, or the button's own, adjusted to be readable on the hover background.
		/// </summary>
		public Color? HoverForegroundColor
		{
			get => _hoverForegroundColor;
			set => SetAppearance(ref _hoverForegroundColor, value);
		}

		public ButtonBorderStyle ButtonBorder
		{
			get => _borderStyle;
			set => SetProperty(ref _borderStyle, value);
		}

		public Color? BorderColor
		{
			get => _borderColor;
			set => SetAppearance(ref _borderColor, value);
		}

		/// <summary>
		/// Gets or sets the background color for border cells.
		/// When null, uses the button's resolved background color.
		/// </summary>
		public Color? BorderBackgroundColor
		{
			get => _borderBackgroundColor;
			set => SetAppearance(ref _borderBackgroundColor, value);
		}

		/// <inheritdoc/>
		bool IInteractiveControl.WantsKeyRelease => true;

		private bool CanActivateFromKeyboard(ConsoleKey key) =>
			(key is ConsoleKey.Enter or ConsoleKey.Spacebar) && IsEnabled && HasFocus;

		/// <inheritdoc/>
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			if (!CanActivateFromKeyboard(key.Key))
				return false;

			// A window can request releases even when the terminal only sends presses.
			if (ReferenceEquals(this.GetParentWindow()?.FocusManager.PressedControl, this))
			{
				_keyboardPressed = true;
				Invalidate(Invalidation.Repaint);
			}
			else
				TriggerKeyboardClick();

			return true;
		}

		/// <inheritdoc/>
		void IInteractiveControl.ProcessKeyRelease(ConsoleKeyInfo key, bool cancelled)
		{
			if (!_keyboardPressed) return;
			_keyboardPressed = false;
			Invalidate(Invalidation.Repaint);
			if (!cancelled && CanActivateFromKeyboard(key.Key))
				TriggerKeyboardClick();
		}

		private void TriggerKeyboardClick() =>
			TriggerClick(new MouseEventArgs(
				new List<MouseFlags> { MouseFlags.Button1Clicked },
				Point.Empty, Point.Empty, Point.Empty));

		// IMouseAwareControl implementation
		/// <inheritdoc/>
		public bool WantsMouseEvents => IsEnabled && Visible;

		/// <inheritdoc/>
		public bool CanFocusWithMouse => IsEnabled;

		/// <summary>Gets or sets whether the button highlights on mouse hover. Defaults to true.</summary>
		/// <remarks>Disable the highlight to keep the normal face until a press. Clicks and press feedback stay active.</remarks>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set
			{
				if (_hoverEnabled == value) return;
				_hoverEnabled = value;
				OnPropertyChanged();
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>
		/// Event fired when the button is clicked (by mouse or keyboard).
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseClick;

		/// <summary>
		/// Event fired when the button is clicked (convenience event that provides the button as parameter).
		/// </summary>
		public event EventHandler<ButtonControl>? Click;

		/// <summary>Async counterpart of <see cref="Click"/>.</summary>
		public event Core.AsyncEventHandler<ButtonControl>? ClickAsync;

		/// <inheritdoc/>
#pragma warning disable CS0067  // Event never raised (interface requirement)
		public event EventHandler<MouseEventArgs>? MouseDoubleClick;
#pragma warning restore CS0067

		/// <summary>
		/// Occurs when the button is right-clicked with the mouse.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseRightClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseEnter;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseLeave;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseMove;

		// Before the first paint, synthetic clicks use the natural button size.
		private LayoutRect MouseBounds =>
			_paintedFace ?? new LayoutRect(Margin.Left, Margin.Top, GetButtonWidth(), GetButtonHeight());

		/// <inheritdoc/>
		public override PointerShape? GetPointerShape(Point position) =>
			MouseBounds.Contains(position) ? PointerShape : null;

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!WantsMouseEvents) return false;

			// Use the painted face so margins and alignment padding stay inactive.
			bool inside = MouseBounds.Contains(args.Position);
			UpdatePointerState(GetPointerState(args, inside));

			if (args.HasFlag(MouseFlags.Button1Clicked))
				return HandleMouseClick(args, inside);
			if (args.HasFlag(MouseFlags.Button3Clicked))
				return NotifyPointer(MouseRightClick, args, handled: true);

			return NotifyPointerMovement(args);
		}

		private static PointerState GetPointerState(MouseEventArgs args, bool inside)
		{
			// Captured drags and releases can arrive outside without a MouseLeave.
			if (!inside || args.HasFlag(MouseFlags.MouseLeave)) return PointerState.Outside;
			return args.HasAnyFlag(MouseFlags.Button1Pressed, MouseFlags.Button1Dragged)
				? PointerState.Pressed : PointerState.Hovered;
		}

		private void UpdatePointerState(PointerState next)
		{
			if (_pointerState == next) return;
			CancelQuickClickFeedback();
			_pointerState = next;
			Invalidate(Invalidation.Repaint);
		}

		private void CancelQuickClickFeedback()
		{
			_clickFeedback?.Cancel();
			_clickFeedback = null;
		}

		private bool HandleMouseClick(MouseEventArgs args, bool inside)
		{
			if (!inside) return false;
			this.GetParentWindow()?.FocusManager.SetFocus(this, FocusReason.Mouse);
			if (!_mousePressDrawn) ShowQuickClick();
			TriggerClick(args);
			args.Handled = true;
			return true;
		}

		private void ShowQuickClick()
		{
			// A press and a release can share one input batch. Keep the feedback
			// visible briefly without delaying the click or moving focus again.
			var animations = Container?.GetConsoleWindowSystem?.Animations;
			if (animations == null) return;
			CancelQuickClickFeedback();
			_clickFeedback = animations.Animate(0f, 1f, TimeSpan.FromMilliseconds(Configuration.ControlDefaults.ButtonClickFeedbackMs),
				onComplete: () => Invalidate(Invalidation.Repaint));
			Invalidate(Invalidation.Repaint);
		}

		private bool NotifyPointerMovement(MouseEventArgs args)
		{
			if (args.HasFlag(MouseFlags.MouseEnter))
				return NotifyPointer(MouseEnter, args, handled: true);
			if (args.HasFlag(MouseFlags.MouseLeave))
				return NotifyPointer(MouseLeave, args, handled: true);
			if (args.HasFlag(MouseFlags.ReportMousePosition))
				return NotifyPointer(MouseMove, args, handled: false);
			return false;
		}

		private bool NotifyPointer(EventHandler<MouseEventArgs>? handler, MouseEventArgs args, bool handled)
		{
			handler?.Invoke(this, args);
			return handled;
		}

		/// <summary>
		/// Triggers the click event from either mouse or keyboard input
		/// </summary>
		private void TriggerClick(MouseEventArgs args)
		{
			// Fire the mouse click event
			MouseClick?.Invoke(this, args);

			// Fire the convenience click event
			Core.AsyncEvent.Raise(Click, ClickAsync, this, this, Container?.GetConsoleWindowSystem?.LogService);
		}

		/// <summary>Triggers a click for unit testing without requiring a parent window or mouse input.</summary>
		internal void PerformClickForTest()
		{
			Core.AsyncEvent.Raise(Click, ClickAsync, this, this, Container?.GetConsoleWindowSystem?.LogService);
		}

		// IFocusableControl implementation
		/// <inheritdoc/>
		public bool CanReceiveFocus => IsEnabled;

		#region Color Resolution

		/// <summary>
		/// Computes the current role state from the button's enabled/focus state so role colours
		/// reflect the same visual state the renderer paints.
		/// </summary>
		private ColorRoleState CurrentRoleState =>
			!_enabled ? ColorRoleState.Disabled : (HasFocus ? ColorRoleState.Focused : ColorRoleState.Normal);

		private bool IsPressed =>
			_keyboardPressed || _pointerState == PointerState.Pressed || _clickFeedback is { IsComplete: false };

		private bool IsHovered => HoverEnabled && _pointerState == PointerState.Hovered && HoverSwitch.IsOn(this);

		private (Color Foreground, Color Background) ResolveFaceColors(ColorRoleState state)
		{
			var foreground = ResolveForeground(state);
			var background = ResolveBackground(state);
			if (state == ColorRoleState.Disabled) return (foreground, background);
			if (IsPressed)
				return PressedColors(foreground, background);
			if (IsHovered)
				return HoverColors(foreground, background);
			return (foreground, background);
		}

		private static (Color Foreground, Color Background) PressedColors(Color foreground, Color background)
		{
			// Reverse the theme colours without making the label transparent.
			var pressedText = background.A == 0 ? PaletteColors.ContrastOn(foreground) : background;
			return (pressedText, foreground);
		}

		private ITheme? HoverTheme =>
			ColorRole == ColorRole.Default ? Container?.GetConsoleWindowSystem?.Theme : null;

		private (Color Foreground, Color Background) HoverColors(Color foreground, Color background)
		{
			var theme = HoverTheme;
			var tint = ResolveHoverBackground(_hoverBackgroundColor ?? theme?.ButtonHoverBackgroundColor, foreground, background);
			// The theme's text color is meant for the theme's background, not for the button's own.
			var themeText = _hoverBackgroundColor == null ? theme?.ButtonHoverForegroundColor : null;
			var text = _hoverForegroundColor ?? themeText
				?? PaletteColors.EnsureContrastRatio(foreground, tint, PaletteColors.TextContrast);
			return (text, tint);
		}

		private Color ResolveHoverBackground(Color? hoverBackground, Color foreground, Color background)
		{
			if (hoverBackground is { } fill) return fill;
			// A transparent face shows its parent. Mixing the transparent RGB channels would tint black.
			if (background.A == 0)
				background = Container is { BackgroundColor.A: > 0 } parent
					? parent.BackgroundColor : PaletteColors.ContrastOn(foreground);
			return background.Mix(foreground, Configuration.ControlDefaults.ButtonHoverMix);
		}

		/// <summary>
		/// Resolves the painted background colour, honouring (in priority order) an explicit override,
		/// the semantic <see cref="ColorRole"/>, then the existing per-state default resolution.
		/// Pure in <paramref name="state"/> so callers evaluate the (focus-querying) state once.
		/// </summary>
		private Color ResolveBackground(ColorRoleState state)
		{
			if (state == ColorRoleState.Disabled)
			{
				return _disabledBackgroundColor
					?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, state, mode: ColorRoleMode)
					?? ColorResolver.ResolveButtonDisabledBackground(null, Container);
			}
			if (state == ColorRoleState.Focused)
			{
				return _focusedBackgroundColor
					?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, state, mode: ColorRoleMode)
					?? ColorResolver.ResolveButtonFocusedBackground(null, Container);
			}
			return _backgroundColor
				?? ColorResolver.ColorRoleBackground(ColorRole, Container, Outline, state, mode: ColorRoleMode)
				?? ColorResolver.ResolveButtonBackground(null, Container);
		}

		/// <summary>
		/// Resolves the painted label foreground. A filled button paints its text on the role fill, so
		/// the role contributes <see cref="ColorResolver.ColorRoleTextOnBackground"/>; outline mode is handled
		/// inside that helper. Pure in <paramref name="state"/>.
		/// </summary>
		private Color ResolveForeground(ColorRoleState state)
		{
			if (state == ColorRoleState.Disabled)
			{
				return _disabledForegroundColor
					?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, state, mode: ColorRoleMode)
					?? ColorResolver.ResolveButtonDisabledForeground(null, Container);
			}
			if (state == ColorRoleState.Focused)
			{
				return _focusedForegroundColor
					?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, state, mode: ColorRoleMode)
					?? ColorResolver.ResolveButtonFocusedForeground(null, Container);
			}
			return _foregroundColor
				?? ColorResolver.ColorRoleTextOnBackground(ColorRole, Container, Outline, state, mode: ColorRoleMode)
				?? ColorResolver.ResolveButtonForeground(null, Container);
		}

		/// <summary>
		/// Resolves the border foreground: explicit override, then the role border colour, then the
		/// already-resolved label foreground as the legacy default. Pure in <paramref name="state"/>.
		/// </summary>
		private Color ResolveBorder(ColorRoleState state, Color foregroundFallback)
		{
			return _borderColor
				?? ColorResolver.ColorRoleBorder(ColorRole, Container, Outline, state, mode: ColorRoleMode)
				?? foregroundFallback;
		}

		#endregion

		#region IDOMPaintable Implementation

		/// <inheritdoc/>
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			int chrome = _borderStyle == ButtonBorderStyle.None ? 2 : 4;
			int minWidth = _borderStyle == ButtonBorderStyle.None ? 2 : 4;
			int buttonWidth = Width ?? (HorizontalAlignment == HorizontalAlignment.Stretch ? constraints.MaxWidth - Margin.Left - Margin.Right : Parsing.MarkupParser.StripLength(Helpers.TextSanitizer.FlattenNewlines(_text)) + chrome);
			buttonWidth = Math.Max(minWidth, buttonWidth);

			int width = buttonWidth + Margin.Left + Margin.Right;
			int height = GetButtonHeight() + Margin.Top + Margin.Bottom;

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight)
			);
		}

		/// <inheritdoc/>
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			SetActualBounds(bounds);
			_mousePressDrawn = _pointerState == PointerState.Pressed;

			var effectiveBg = Color.Transparent;

			ColorRoleState state = CurrentRoleState;
			var (foregroundColor, backgroundColor) = ResolveFaceColors(state);

			Color borderFg = ResolveBorder(state, foregroundColor);
			Color borderBg = _borderBackgroundColor ?? backgroundColor;
			int targetWidth = bounds.Width - Margin.Left - Margin.Right;
			if (targetWidth <= 0)
			{
				_paintedFace = LayoutRect.Empty;
				return;
			}

			int chrome = _borderStyle == ButtonBorderStyle.None ? 2 : 4;
			int minWidth = _borderStyle == ButtonBorderStyle.None ? 2 : 4;
			// A button is one row: flatten embedded newlines to spaces up front so measure, truncation,
			// and paint all agree on the same single-line text. Without this an embedded \n reaches
			// MarkupParser as U+000A and paints U+FFFD (◆), and the truncation helper mis-measures it.
			string flatText = Helpers.TextSanitizer.FlattenNewlines(_text);
			// The layout counts the margins in a fixed width, so the button gets what is left between them.
			int buttonWidth = HorizontalAlignment == HorizontalAlignment.Stretch && !Width.HasValue
				? targetWidth
				: Math.Min(Width ?? Parsing.MarkupParser.StripLength(flatText) + chrome, targetWidth);
			buttonWidth = Math.Max(minWidth, buttonWidth);

			int innerWidth = buttonWidth - chrome;
			string text = innerWidth > 0 ? TextTruncationHelper.Truncate(flatText, innerWidth) : string.Empty;
			int textLen = Parsing.MarkupParser.StripLength(text);
			int totalInnerPad = Math.Max(0, innerWidth - textLen);
			int leftInnerPad = totalInnerPad / 2;
			int rightInnerPad = totalInnerPad - leftInnerPad;

			int startY = bounds.Y + Margin.Top;
			int startX = bounds.X + Margin.Left;
			int buttonHeight = GetButtonHeight();

			// Calculate alignment offset
			int alignOffset = 0;
			if (buttonWidth < targetWidth)
			{
				switch (HorizontalAlignment)
				{
					case HorizontalAlignment.Center:
						alignOffset = (targetWidth - buttonWidth) / 2;
						break;
					case HorizontalAlignment.Right:
						alignOffset = targetWidth - buttonWidth;
						break;
				}
			}

			int bx = startX + alignOffset;
			_paintedFace = new LayoutRect(bx - bounds.X, Margin.Top, buttonWidth, buttonHeight);

			// Fill top margin
			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, foregroundColor, effectiveBg);

			for (int row = 0; row < buttonHeight; row++)
			{
				int y = startY + row;
				if (y < clipRect.Y || y >= clipRect.Bottom || y >= bounds.Bottom)
					continue;

				// Fill left margin + alignment padding
				int leftFillWidth = Margin.Left + alignOffset;
				if (leftFillWidth > 0)
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, y, leftFillWidth, 1), foregroundColor, effectiveBg);

				if (_borderStyle is ButtonBorderStyle.Full or ButtonBorderStyle.Rounded)
				{
					var box = _borderStyle == ButtonBorderStyle.Rounded ? BoxChars.Rounded : BoxChars.Single;
					if (row == 0)
					{
						buffer.SetNarrowCell(bx, y, box.TopLeft, borderFg, borderBg);
						for (int x = 1; x < buttonWidth - 1; x++)
							buffer.SetNarrowCell(bx + x, y, box.Horizontal, borderFg, borderBg);
						buffer.SetNarrowCell(bx + buttonWidth - 1, y, box.TopRight, borderFg, borderBg);
					}
					else if (row == 2)
					{
						buffer.SetNarrowCell(bx, y, box.BottomLeft, borderFg, borderBg);
						for (int x = 1; x < buttonWidth - 1; x++)
							buffer.SetNarrowCell(bx + x, y, box.Horizontal, borderFg, borderBg);
						buffer.SetNarrowCell(bx + buttonWidth - 1, y, box.BottomRight, borderFg, borderBg);
					}
					else
					{
						buffer.SetNarrowCell(bx, y, box.Vertical, borderFg, borderBg);
						string padded = $" {new string(' ', leftInnerPad)}{text}{new string(' ', rightInnerPad)} ";
						var cells = Parsing.MarkupParser.Parse(padded, foregroundColor, backgroundColor);
						buffer.WriteCellsClipped(bx + 1, y, cells, clipRect);
						buffer.SetNarrowCell(bx + buttonWidth - 1, y, box.Vertical, borderFg, borderBg);
					}
				}
				else if (_borderStyle == ButtonBorderStyle.Pipe)
				{
					// │ text │
					buffer.SetNarrowCell(bx, y, BoxChars.Single.Vertical, borderFg, borderBg);
					string padded = $" {new string(' ', leftInnerPad)}{text}{new string(' ', rightInnerPad)} ";
					var cells = Parsing.MarkupParser.Parse(padded, foregroundColor, backgroundColor);
					buffer.WriteCellsClipped(bx + 1, y, cells, clipRect);
					buffer.SetNarrowCell(bx + buttonWidth - 1, y, BoxChars.Single.Vertical, borderFg, borderBg);
				}
				else
				{
					// None: space + text + space
					string padded = $"{new string(' ', leftInnerPad + 1)}{text}{new string(' ', rightInnerPad + 1)}";
					var cells = Parsing.MarkupParser.Parse(padded, foregroundColor, backgroundColor);
					buffer.WriteCellsClipped(bx, y, cells, clipRect);
				}

				// Fill right alignment padding + right margin
				int rightPadStart = bx + buttonWidth;
				int rightFillWidth = bounds.Right - rightPadStart;
				if (rightFillWidth > 0)
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(rightPadStart, y, rightFillWidth, 1), foregroundColor, effectiveBg);
			}

			// Fill bottom margin
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, startY + buttonHeight, foregroundColor, effectiveBg);
		}

		#endregion

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			base.DescribeState(w);
			w.Text(StateVocabulary.Shorten(Text));
		}

	}
}
