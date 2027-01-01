// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Builders;

/// <summary>
/// Fluent builder for checkbox controls
/// </summary>
public sealed class CheckboxBuilder : IControlBuilder<CheckboxControl>
{
	private bool _hoverEnabled = true;
	private Color? _hoverBackgroundColor;
	private Color? _hoverForegroundColor;
	private string _label = "Checkbox";
	private CheckState _checkState = CheckState.Unchecked;
	private bool _isThreeState;
	private string? _checkedCharacter;
	private string? _uncheckedCharacter;
	private string? _mixedCharacter;
	private HorizontalAlignment _alignment = HorizontalAlignment.Left;
	private VerticalAlignment _verticalAlignment = VerticalAlignment.Top;
	private Margin _margin = new(0, 0, 0, 0);
	private bool _visible = true;
	private int? _width;
	private string? _name;
	private object? _tag;
	private StickyPosition _stickyPosition = StickyPosition.None;
	private ColorRole _role = ColorRole.Default;
	private ThemeMode? _colorRoleMode;
	private bool _outline;
	private EventHandler<bool>? _checkedChangedHandler;
	private WindowEventHandler<bool>? _checkedChangedWithWindowHandler;
	private EventHandler<CheckState>? _checkStateChangedHandler;
	private WindowEventHandler<CheckState>? _checkStateChangedWithWindowHandler;
	private EventHandler? _gotFocusHandler;
	private WindowEventHandler<EventArgs>? _gotFocusWithWindowHandler;
	private EventHandler? _lostFocusHandler;
	private WindowEventHandler<EventArgs>? _lostFocusWithWindowHandler;

	/// <summary>
	/// Sets the checkbox label
	/// </summary>
	public CheckboxBuilder WithLabel(string label)
	{
		_label = label;
		return this;
	}

	/// <summary>
	/// Sets the checked state
	/// </summary>
	public CheckboxBuilder Checked(bool isChecked = true)
	{
		_checkState = isChecked ? CheckState.Checked : CheckState.Unchecked;
		return this;
	}

	/// <summary>
	/// Sets the initial state, including <see cref="CheckState.Mixed"/>. The last call of this and
	/// <see cref="Checked"/> wins.
	/// </summary>
	/// <param name="state">The initial state.</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder WithCheckState(CheckState state)
	{
		_checkState = state;
		return this;
	}

	/// <summary>
	/// Lets the user choose <see cref="CheckState.Mixed"/> too, in the order unchecked, checked, mixed.
	/// </summary>
	/// <param name="isThreeState">Whether the user can choose the mixed state.</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder ThreeState(bool isThreeState = true)
	{
		_isThreeState = isThreeState;
		return this;
	}

	/// <summary>
	/// Sets the character displayed inside the checkbox when checked (default "X").
	/// Use any single visible character such as "✓", "✗", or "●".
	/// </summary>
	public CheckboxBuilder WithCheckedCharacter(string character)
	{
		_checkedCharacter = character;
		return this;
	}

	/// <summary>
	/// Sets the character displayed inside the checkbox when unchecked (default " ").
	/// </summary>
	public CheckboxBuilder WithUncheckedCharacter(string character)
	{
		_uncheckedCharacter = character;
		return this;
	}

	/// <summary>
	/// Sets the character displayed inside the checkbox when its state is
	/// <see cref="CheckState.Mixed"/> (default "-").
	/// </summary>
	/// <param name="character">Any single visible character.</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder WithMixedCharacter(string character)
	{
		_mixedCharacter = character;
		return this;
	}

	/// <summary>
	/// Sets both the checked and unchecked characters in a single call.
	/// </summary>
	public CheckboxBuilder WithCheckmark(string checkedCharacter, string uncheckedCharacter = " ")
	{
		_checkedCharacter = checkedCharacter;
		_uncheckedCharacter = uncheckedCharacter;
		return this;
	}

	/// <summary>
	/// Sets the horizontal alignment
	/// </summary>
	public CheckboxBuilder WithAlignment(HorizontalAlignment alignment)
	{
		_alignment = alignment;
		return this;
	}

	/// <summary>
	/// Sets the margin
	/// </summary>
	public CheckboxBuilder WithMargin(int left, int top, int right, int bottom)
	{
		_margin = new Margin(left, top, right, bottom);
		return this;
	}

	/// <summary>
	/// Sets uniform margin
	/// </summary>
	public CheckboxBuilder WithMargin(int margin)
	{
		_margin = new Margin(margin, margin, margin, margin);
		return this;
	}

	/// <summary>
	/// Sets the visibility
	/// </summary>
	public CheckboxBuilder Visible(bool visible = true)
	{
		_visible = visible;
		return this;
	}

	/// <summary>
	/// Sets the width
	/// </summary>
	public CheckboxBuilder WithWidth(int width)
	{
		_width = width;
		return this;
	}

	/// <summary>
	/// Sets the control name for lookup
	/// </summary>
	public CheckboxBuilder WithName(string name)
	{
		_name = name;
		return this;
	}

	/// <summary>
	/// Sets a tag object
	/// </summary>
	public CheckboxBuilder WithTag(object tag)
	{
		_tag = tag;
		return this;
	}

	/// <summary>
	/// Sets the vertical alignment
	/// </summary>
	public CheckboxBuilder WithVerticalAlignment(VerticalAlignment alignment)
	{
		_verticalAlignment = alignment;
		return this;
	}

	/// <summary>
	/// Sets the sticky position
	/// </summary>
	public CheckboxBuilder WithStickyPosition(StickyPosition position)
	{
		_stickyPosition = position;
		return this;
	}

	/// <summary>
	/// Makes the control stick to the top of the window
	/// </summary>
	public CheckboxBuilder StickyTop()
	{
		_stickyPosition = StickyPosition.Top;
		return this;
	}

	/// <summary>
	/// Makes the control stick to the bottom of the window
	/// </summary>
	public CheckboxBuilder StickyBottom()
	{
		_stickyPosition = StickyPosition.Bottom;
		return this;
	}

	/// <summary>
	/// Sets the checked changed event handler
	/// </summary>
	public CheckboxBuilder OnCheckedChanged(EventHandler<bool> handler)
	{
		_checkedChangedHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the checked changed event handler with window access
	/// </summary>
	public CheckboxBuilder OnCheckedChanged(WindowEventHandler<bool> handler)
	{
		_checkedChangedWithWindowHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the handler for every change of state, including to and from <see cref="CheckState.Mixed"/>
	/// </summary>
	/// <param name="handler">Handler that receives the sender and the new state</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder OnCheckStateChanged(EventHandler<CheckState> handler)
	{
		_checkStateChangedHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the handler for every change of state, with window access
	/// </summary>
	/// <param name="handler">Handler that receives the sender, the new state, and the window</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder OnCheckStateChanged(WindowEventHandler<CheckState> handler)
	{
		_checkStateChangedWithWindowHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the GotFocus event handler
	/// </summary>
	/// <param name="handler">The event handler to invoke when the checkbox receives focus</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder OnGotFocus(EventHandler handler)
	{
		_gotFocusHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the GotFocus event handler with window access
	/// </summary>
	/// <param name="handler">Handler that receives sender, event data, and window</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder OnGotFocus(WindowEventHandler<EventArgs> handler)
	{
		_gotFocusWithWindowHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the LostFocus event handler
	/// </summary>
	/// <param name="handler">The event handler to invoke when the checkbox loses focus</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder OnLostFocus(EventHandler handler)
	{
		_lostFocusHandler = handler;
		return this;
	}

	/// <summary>
	/// Sets the LostFocus event handler with window access
	/// </summary>
	/// <param name="handler">Handler that receives sender, event data, and window</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder OnLostFocus(WindowEventHandler<EventArgs> handler)
	{
		_lostFocusWithWindowHandler = handler;
		return this;
	}

	/// <summary>Sets the control's semantic colour role.</summary>
	/// <param name="role">The semantic role determining the checkbox's colours.</param>
	/// <param name="mode">Optional <see cref="Themes.ThemeMode"/> override for dark/light role-colour derivation. When null, the active theme's mode is used.</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder WithColorRole(ColorRole role, ThemeMode? mode = null)
	{
		_role = role;
		_colorRoleMode = mode;
		return this;
	}

	/// <summary>Renders the checkbox in outline style (role colour on text, surface fill).</summary>
	/// <param name="outline">Whether to use outline style.</param>
	/// <returns>The builder for chaining</returns>
	public CheckboxBuilder Outline(bool outline = true)
	{
		_outline = outline;
		return this;
	}

	/// <summary>
	/// Builds the checkbox control
	/// </summary>
	public CheckboxControl Build()
	{
		var checkbox = new CheckboxControl(_label)
		{
			HorizontalAlignment = _alignment,
			VerticalAlignment = _verticalAlignment,
			Margin = _margin,
			Visible = _visible,
			Width = _width,
			Name = _name,
			Tag = _tag,
			StickyPosition = _stickyPosition,
			ColorRole = _role,
			ColorRoleMode = _colorRoleMode,
			Outline = _outline,
			CheckState = _checkState,
			IsThreeState = _isThreeState
		};

		if (_checkedCharacter != null)
			checkbox.CheckedCharacter = _checkedCharacter;
		if (_uncheckedCharacter != null)
			checkbox.UncheckedCharacter = _uncheckedCharacter;
		if (_mixedCharacter != null)
			checkbox.MixedCharacter = _mixedCharacter;

		// Attach standard handler
		if (_checkedChangedHandler != null)
			checkbox.CheckedChanged += _checkedChangedHandler;

		// Attach window-aware handler
		if (_checkedChangedWithWindowHandler != null)
		{
			checkbox.CheckedChanged += (sender, isChecked) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_checkedChangedWithWindowHandler(sender, isChecked, window);
			};
		}

		if (_checkStateChangedHandler != null)
			checkbox.CheckStateChanged += _checkStateChangedHandler;

		if (_checkStateChangedWithWindowHandler != null)
		{
			checkbox.CheckStateChanged += (sender, state) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_checkStateChangedWithWindowHandler(sender, state, window);
			};
		}

		// Attach GotFocus handlers
		if (_gotFocusHandler != null)
		{
			checkbox.GotFocus += _gotFocusHandler;
		}

		if (_gotFocusWithWindowHandler != null)
		{
			checkbox.GotFocus += (sender, e) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_gotFocusWithWindowHandler(sender, e, window);
			};
		}

		// Attach LostFocus handlers
		if (_lostFocusHandler != null)
		{
			checkbox.LostFocus += _lostFocusHandler;
		}

		if (_lostFocusWithWindowHandler != null)
		{
			checkbox.LostFocus += (sender, e) =>
			{
				var window = (sender as IWindowControl)?.GetParentWindow();
				if (window != null)
					_lostFocusWithWindowHandler(sender, e, window);
			};
		}

		BindingHelper.ApplyDeferredBindings(this, checkbox);
		checkbox.HoverEnabled = _hoverEnabled;
		checkbox.HoverBackgroundColor = _hoverBackgroundColor;
		checkbox.HoverForegroundColor = _hoverForegroundColor;

		return checkbox;
	}

	/// <summary>
	/// Implicit conversion to CheckboxControl
	/// </summary>
	public static implicit operator CheckboxControl(CheckboxBuilder builder) => builder.Build();

	/// <summary>Sets whether the checkbox lights up under the mouse. It does by default.</summary>
	public CheckboxBuilder WithHoverHighlighting(bool enabled = true)
	{
		_hoverEnabled = enabled;
		return this;
	}

	/// <summary>Sets the background of the checkbox under the mouse. Without it the theme decides.</summary>
	public CheckboxBuilder WithHoverBackgroundColor(Color color)
	{
		_hoverBackgroundColor = color;
		return this;
	}

	/// <summary>Sets the text color of the checkbox under the mouse. Without it the text stays readable by itself.</summary>
	public CheckboxBuilder WithHoverForegroundColor(Color color)
	{
		_hoverForegroundColor = color;
		return this;
	}

	/// <summary>Sets both colors of the checkbox under the mouse.</summary>
	public CheckboxBuilder WithHoverColors(Color foregroundColor, Color backgroundColor)
	{
		_hoverForegroundColor = foregroundColor;
		_hoverBackgroundColor = backgroundColor;
		return this;
	}
}
