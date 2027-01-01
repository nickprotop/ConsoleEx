// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------


using SharpConsoleUI.Rendering;

namespace SharpConsoleUI.Themes;

/// <summary>
/// Defines the interface for SharpConsoleUI themes that control the visual appearance of all UI elements.
/// Implement this interface to create custom themes for the console window system.
/// </summary>
public interface ITheme
{
	/// <summary>
	/// Gets the unique name of the theme used for identification and selection.
	/// </summary>
	string Name { get; }

	/// <summary>
	/// Gets the human-readable description of the theme explaining its visual style.
	/// </summary>
	string Description { get; }

	/// <summary>
	/// Gets the theme's declared light/dark mode. This is a label of the theme's identity (set by its
	/// author), not a computed value. Defaults to <see cref="ThemeMode.Dark"/> (the library's built-in
	/// default themes are dark). Third-party themes that do not override this report Dark.
	/// </summary>
	ThemeMode Mode => ThemeMode.Dark;

	/// <summary>
	/// Gets the foreground color for the border of active (focused) windows.
	/// </summary>
	Color? ActiveBorderForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the title text of active (focused) windows.
	/// </summary>
	Color? ActiveTitleForegroundColor { get; }

	/// <summary>Primary accent seed (borders, primary buttons). Null = derived. Drives the Primary role.</summary>
	Color? PrimaryColor => null;
	/// <summary>Secondary accent seed. Null = derived from Primary.</summary>
	Color? SecondaryColor => null;
	/// <summary>Tertiary accent seed. Null = derived from Secondary.</summary>
	Color? TertiaryColor => null;

	/// <summary>
	/// Gets the per-role colours used to render syntax-highlighted code. Returns <c>null</c> when
	/// the theme specifies none, in which case <see cref="SyntaxPalette.DeriveFrom(ITheme)"/>
	/// supplies defaults derived from the theme's base colours.
	/// </summary>
	SyntaxPalette? SyntaxColors => null;
	/// <summary>Info status seed. Null = a mode-tuned cyan/blue.</summary>
	Color? InfoColor => null;
	/// <summary>Success status seed. Null = a mode-tuned green.</summary>
	Color? SuccessColor => null;
	/// <summary>Warning status seed. Null = a mode-tuned amber.</summary>
	Color? WarningColor => null;
	/// <summary>Danger/error status seed. Null = a mode-tuned red.</summary>
	Color? DangerColor => null;

	/// <summary>
	/// Gets the background color for the bottom status bar of the console window system.
	/// </summary>
	Color? BottomBarBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for text displayed in the bottom status bar.
	/// </summary>
	Color? BottomBarForegroundColor { get; }

	/// <summary>
	/// Gets the background color for buttons in their default (unfocused, unselected) state.
	/// </summary>
	Color? ButtonBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for buttons when they are disabled and cannot be interacted with.
	/// </summary>
	Color? ButtonDisabledBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for button text when the button is disabled.
	/// </summary>
	Color? ButtonDisabledForegroundColor { get; }

	/// <summary>
	/// Gets the background color for buttons when they have keyboard focus.
	/// </summary>
	Color? ButtonFocusedBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for button text when the button has keyboard focus.
	/// </summary>
	Color? ButtonFocusedForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for button text in the default (unfocused, unselected) state.
	/// </summary>
	Color? ButtonForegroundColor { get; }

	/// <summary>Gets the hover fill for buttons without a color role. Null blends the button face toward its text.</summary>
	Color? ButtonHoverBackgroundColor => null;

	/// <summary>Gets the hover text color for buttons without a color role. Null preserves contrast against the hover fill.</summary>
	Color? ButtonHoverForegroundColor => null;

	/// <summary>
	/// Gets the background color for buttons when they are selected or pressed.
	/// </summary>
	Color? ButtonSelectedBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for button text when the button is selected or pressed.
	/// </summary>
	Color? ButtonSelectedForegroundColor { get; }

	/// <summary>
	/// Gets the background color for list items when highlighted but the control is unfocused.
	/// </summary>
	Color? ListUnfocusedHighlightBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for list items when highlighted but the control is unfocused.
	/// </summary>
	Color? ListUnfocusedHighlightForegroundColor { get; }

	/// <summary>
	/// Gets the background color for list items when hovered by the mouse.
	/// If null, falls back to highlight color.
	/// </summary>
	Color? ListHoverBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for list items when hovered by the mouse.
	/// If null, falls back to highlight color.
	/// </summary>
	Color? ListHoverForegroundColor { get; }

	/// <summary>Gets the background of a tree node under the mouse. Null, the default, takes that of a list.</summary>
	Color? TreeHoverBackgroundColor => null;

	/// <summary>Gets the text color of a tree node under the mouse. Null, the default, takes that of a list.</summary>
	Color? TreeHoverForegroundColor => null;

	/// <summary>Gets the background of a checkbox or radio button under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? CheckboxHoverBackgroundColor => null;

	/// <summary>Gets the text color of a checkbox or radio button under the mouse. Null, the default, keeps the text readable.</summary>
	Color? CheckboxHoverForegroundColor => null;

	/// <summary>Gets the background of a dropdown, and of an item in its list, under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? DropdownHoverBackgroundColor => null;

	/// <summary>Gets the text color of a dropdown, and of an item in its list, under the mouse. Null, the default, keeps the text readable.</summary>
	Color? DropdownHoverForegroundColor => null;

	/// <summary>Gets the background of the part of a date picker, and the day in its calendar, under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? DatePickerHoverBackgroundColor => null;

	/// <summary>Gets the text color of the part of a date picker, and the day in its calendar, under the mouse. Null, the default, keeps the text readable.</summary>
	Color? DatePickerHoverForegroundColor => null;

	/// <summary>Gets the background of the part of a time picker under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? TimePickerHoverBackgroundColor => null;

	/// <summary>Gets the text color of the part of a time picker under the mouse. Null, the default, keeps the text readable.</summary>
	Color? TimePickerHoverForegroundColor => null;

	/// <summary>Gets the color of the thumb of a slider that a click would move. Null, the default, takes white or black, whichever stands out.</summary>
	Color? SliderHoverThumbColor => null;

	/// <summary>Gets the background of a tab, or its close button, under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? TabHeaderHoverBackgroundColor => null;

	/// <summary>Gets the text color of a tab, or its close button, under the mouse. Null, the default, keeps it readable.</summary>
	Color? TabHeaderHoverForegroundColor => null;

	/// <summary>Gets the background of an item of a status bar that can be clicked, under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? StatusBarHoverBackgroundColor => null;

	/// <summary>Gets the text color of an item of a status bar that can be clicked, under the mouse. Null, the default, keeps it readable.</summary>
	Color? StatusBarHoverForegroundColor => null;

	/// <summary>Gets the background of the header of a collapsible panel under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? CollapsibleHeaderHoverBackgroundColor => null;

	/// <summary>Gets the text color of the header of a collapsible panel under the mouse. Null, the default, keeps it readable.</summary>
	Color? CollapsibleHeaderHoverForegroundColor => null;

	/// <summary>Gets the background of an entry of a navigation view under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? NavigationHoverBackgroundColor => null;

	/// <summary>Gets the text color of an entry of a navigation view under the mouse. Null, the default, keeps it readable.</summary>
	Color? NavigationHoverForegroundColor => null;

	/// <summary>Gets the background of a splitter under the mouse. Null, the default, is a tint just strong enough to be seen.</summary>
	Color? SplitterHoverBackgroundColor => null;

	/// <summary>Gets the text color of a splitter under the mouse. Null, the default, keeps it readable. In a grid null is the color of a splitter that has the focus.</summary>
	Color? SplitterHoverForegroundColor => null;

	/// <summary>Gets the color of the thumb of a scrollbar control under the mouse. Null, the default, is a step away from its own color.</summary>
	Color? ScrollbarHoverThumbColor => null;

	/// <summary>Gets the background of tooltips. Null, the default, is one that stands out from the window.</summary>
	Color? TooltipBackgroundColor => null;

	/// <summary>Gets the text color of tooltips. Null, the default, is one that can be read on their background.</summary>
	Color? TooltipForegroundColor => null;

	/// <summary>Gets the color of the bar at the left of tooltips without a color role. Null, the default, is the primary color.</summary>
	Color? TooltipAccentColor => null;

	/// <summary>
	/// Gets the background color for the desktop area behind all windows.
	/// </summary>
	Color? DesktopBackgroundColor { get; }

	/// <summary>
	/// Gets the character used to fill the desktop background area.
	/// </summary>
	char DesktopBackgroundChar { get; }

	/// <summary>
	/// Gets the foreground color for the desktop background character pattern.
	/// </summary>
	Color? DesktopForegroundColor { get; }

	/// <summary>
	/// Gets the optional gradient background for the desktop area.
	/// When set, the desktop renders with this gradient instead of a solid color.
	/// Returns null by default (solid color from DesktopBackgroundColor).
	/// </summary>
	GradientBackground? DesktopBackgroundGradient => null;

	/// <summary>
	/// Gets the foreground color for the border of inactive (unfocused) windows.
	/// </summary>
	Color? InactiveBorderForegroundColor { get; }

	/// <summary>
	/// General scrollbar thumb color when the scrollable control is focused.
	/// Default follows the active border so the scrollbar matches the control's border.
	/// Controls fall back to this unless they expose a per-control theme color or an instance override.
	/// </summary>
	Color? ScrollbarThumbColor => ActiveBorderForegroundColor;

	/// <summary>
	/// General scrollbar thumb color when the control is NOT focused. Defaults to the inactive border.
	/// </summary>
	Color? ScrollbarThumbUnfocusedColor => InactiveBorderForegroundColor;

	/// <summary>
	/// General scrollbar track color when focused. Defaults to <c>null</c> (unset): concrete themes such as
	/// ModernGray pin a value, and consumers fall back to a surface-appropriate color when this is unset.
	/// </summary>
	Color? ScrollbarTrackColor => null;

	/// <summary>
	/// General scrollbar track color when not focused. Defaults to <c>null</c> (unset): concrete themes such as
	/// ModernGray pin a value, and consumers fall back to a surface-appropriate color when this is unset.
	/// </summary>
	Color? ScrollbarTrackUnfocusedColor => null;

	/// <summary>
	/// Gets the foreground color for the title text of inactive (unfocused) windows.
	/// </summary>
	Color? InactiveTitleForegroundColor { get; }

	/// <summary>
	/// Gets the background color for modal dialog windows.
	/// </summary>
	Color? ModalBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the border of modal dialog windows.
	/// </summary>
	Color? ModalBorderForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the title text of modal dialog windows.
	/// </summary>
	Color? ModalTitleForegroundColor { get; }

	/// <summary>
	/// Gets the background color for danger/error notification windows.
	/// </summary>
	Color? NotificationDangerWindowBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for informational notification windows.
	/// </summary>
	Color? NotificationInfoWindowBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for success notification windows.
	/// </summary>
	Color? NotificationSuccessWindowBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for warning notification windows.
	/// </summary>
	Color? NotificationWarningWindowBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for generic notification windows without a specific type.
	/// </summary>
	Color? NotificationWindowBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for prompt input fields in their default state.
	/// </summary>
	Color? PromptInputBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for prompt input fields when they have keyboard focus.
	/// </summary>
	Color? PromptInputFocusedBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for text in prompt input fields when focused.
	/// </summary>
	Color? PromptInputFocusedForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for text in prompt input fields in their default state.
	/// </summary>
	Color? PromptInputForegroundColor { get; }

	/// <summary>
	/// Gets a value indicating whether modal windows should display a drop shadow effect.
	/// </summary>
	bool ShowModalShadow { get; }

	/// <summary>
	/// Gets the background color for text edit controls when focused but not in editing mode.
	/// </summary>
	Color? TextEditFocusedNotEditing { get; }

	/// <summary>
	/// Gets the background color for the top application bar of the console window system.
	/// </summary>
	Color? TopBarBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for text displayed in the top application bar.
	/// </summary>
	Color? TopBarForegroundColor { get; }

	/// <summary>
	/// Gets a value indicating whether modal windows should use double-line border characters.
	/// </summary>
	bool UseDoubleLineBorderForModal { get; }

	/// <summary>
	/// Gets the default background color for standard window content areas.
	/// </summary>
	Color WindowBackgroundColor { get; }

	/// <summary>
	/// Gets the default foreground color for text in standard window content areas.
	/// </summary>
	Color WindowForegroundColor { get; }

	/// <summary>
	/// Gets the background color for toolbar controls. Null means transparent (inherit from container).
	/// </summary>
	Color? ToolbarBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for toolbar controls. Null means transparent (inherit from container).
	/// </summary>
	Color? ToolbarForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for separator controls. Null means transparent (inherit from container).
	/// </summary>
	Color? SeparatorForegroundColor { get; }

	/// <summary>
	/// Gets the background color for the menu bar (top-level items). Null means inherit from container.
	/// </summary>
	Color? MenuBarBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the menu bar (top-level items). Null means inherit from container.
	/// </summary>
	Color? MenuBarForegroundColor { get; }

	/// <summary>
	/// Gets the background color for highlighted menu bar items.
	/// </summary>
	Color? MenuBarHighlightBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for highlighted menu bar items.
	/// </summary>
	Color? MenuBarHighlightForegroundColor { get; }

	/// <summary>
	/// Gets the background color for menu dropdowns.
	/// </summary>
	Color? MenuDropdownBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for menu dropdown items.
	/// </summary>
	Color? MenuDropdownForegroundColor { get; }

	/// <summary>
	/// Gets the background color for highlighted menu dropdown items.
	/// </summary>
	Color? MenuDropdownHighlightBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for highlighted menu dropdown items.
	/// </summary>
	Color? MenuDropdownHighlightForegroundColor { get; }

	/// <summary>
	/// Gets the background color for dropdown control lists.
	/// </summary>
	Color? DropdownBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for dropdown control list items.
	/// </summary>
	Color? DropdownForegroundColor { get; }

	/// <summary>
	/// Gets the background color for highlighted/selected dropdown items.
	/// </summary>
	Color? DropdownHighlightBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for highlighted/selected dropdown items.
	/// </summary>
	Color? DropdownHighlightForegroundColor { get; }

	/// <summary>Gets the foreground color for a dropdown when it has keyboard focus.</summary>
	Color? DropdownFocusedForegroundColor { get; }

	/// <summary>Gets the background color for a dropdown when it has keyboard focus (null = inherit/transparent).</summary>
	Color? DropdownFocusedBackgroundColor { get; }

	/// <summary>Gets the foreground color for a dropdown when it is disabled.</summary>
	Color? DropdownDisabledForegroundColor { get; }

	/// <summary>Gets the background color for a dropdown when it is disabled (null = inherit/transparent).</summary>
	Color? DropdownDisabledBackgroundColor { get; }

	/// <summary>
	/// Gets the background color used when flashing modal windows to draw user attention.
	/// </summary>
	Color? ModalFlashColor { get; }

	/// <summary>
	/// Gets the color for the filled portion of progress bars.
	/// </summary>
	Color? ProgressBarFilledColor { get; }

	/// <summary>
	/// Gets the color for the unfilled portion of progress bars.
	/// </summary>
	Color? ProgressBarUnfilledColor { get; }

	/// <summary>
	/// Gets the color for the percentage text display on progress bars.
	/// </summary>
	Color? ProgressBarPercentageColor { get; }

	/// <summary>
	/// Gets the background color for table controls.
	/// </summary>
	Color? TableBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for table controls.
	/// </summary>
	Color? TableForegroundColor { get; }

	/// <summary>
	/// Gets the border color for table controls.
	/// Null means falls back to active window border color.
	/// </summary>
	Color? TableBorderColor { get; }

	/// <summary>
	/// Gets the background color for table headers.
	/// </summary>
	Color? TableHeaderBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for table headers.
	/// </summary>
	Color? TableHeaderForegroundColor { get; }

	/// <summary>
	/// Gets the background color for selected rows in the table when focused.
	/// </summary>
	Color? TableSelectionBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for selected rows in the table when focused.
	/// </summary>
	Color? TableSelectionForegroundColor { get; }

	/// <summary>
	/// Gets the background color for hovered rows in the table.
	/// </summary>
	Color? TableHoverBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for hovered rows in the table.
	/// </summary>
	Color? TableHoverForegroundColor { get; }

	/// <summary>
	/// Gets the background color for selected rows in the table when unfocused.
	/// </summary>
	Color? TableUnfocusedSelectionBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for selected rows in the table when unfocused.
	/// </summary>
	Color? TableUnfocusedSelectionForegroundColor { get; }

	/// <summary>
	/// Gets the color for the table scrollbar thumb.
	/// </summary>
	Color? TableScrollbarThumbColor { get; }

	/// <summary>
	/// Gets the color for the table scrollbar track.
	/// </summary>
	Color? TableScrollbarTrackColor { get; }

	/// <summary>
	/// Gets the background color for the active (selected) tab header.
	/// </summary>
	Color? TabHeaderActiveBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the active (selected) tab header.
	/// </summary>
	Color? TabHeaderActiveForegroundColor { get; }

	/// <summary>
	/// Gets the background color for inactive tab headers.
	/// </summary>
	Color? TabHeaderBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for inactive tab headers.
	/// </summary>
	Color? TabHeaderForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for disabled tab headers. Null fades what the header draws.
	/// </summary>
	Color? TabHeaderDisabledForegroundColor { get; }

	/// <summary>
	/// Gets the background color for disabled tab headers. Null fades what the header draws.
	/// </summary>
	Color? TabHeaderDisabledBackgroundColor { get; }

	/// <summary>Gets the text color of a disabled table. Null, the default, fades what the control draws.</summary>
	Color? TableDisabledForegroundColor => null;

	/// <summary>Gets the background color of a disabled table. Null, the default, fades what the control draws.</summary>
	Color? TableDisabledBackgroundColor => null;

	/// <summary>Gets the text color of a disabled tree. Null, the default, fades what the control draws.</summary>
	Color? TreeDisabledForegroundColor => null;

	/// <summary>Gets the background color of a disabled tree. Null, the default, fades what the control draws.</summary>
	Color? TreeDisabledBackgroundColor => null;

	/// <summary>Gets the text color of a disabled menu bar. Also the text of a disabled entry. Null, the default, fades what the control draws.</summary>
	Color? MenuDisabledForegroundColor => null;

	/// <summary>Gets the background color of a disabled menu bar. Null, the default, fades what the control draws.</summary>
	Color? MenuDisabledBackgroundColor => null;

	/// <summary>Gets the text color of a disabled prompt. Null, the default, fades what the control draws.</summary>
	Color? PromptDisabledForegroundColor => null;

	/// <summary>Gets the background color of a disabled prompt. Null, the default, fades what the control draws.</summary>
	Color? PromptDisabledBackgroundColor => null;

	/// <summary>Gets the text color of a disabled editor. Null, the default, fades what the control draws.</summary>
	Color? MultilineEditDisabledForegroundColor => null;

	/// <summary>Gets the background color of a disabled editor. Null, the default, fades what the control draws.</summary>
	Color? MultilineEditDisabledBackgroundColor => null;

	/// <summary>Gets the text color of a disabled HTML page. Null, the default, fades what the control draws.</summary>
	Color? HtmlDisabledForegroundColor => null;

	/// <summary>Gets the background color of a disabled HTML page. Null, the default, fades what the control draws.</summary>
	Color? HtmlDisabledBackgroundColor => null;

	/// <summary>Gets the text color of a disabled toolbar. Null, the default, fades what the control draws.</summary>
	Color? ToolbarDisabledForegroundColor => null;

	/// <summary>Gets the background color of a disabled toolbar. Null, the default, fades what the control draws.</summary>
	Color? ToolbarDisabledBackgroundColor => null;

	/// <summary>Gets the text color of the header of a disabled panel. Null, the default, fades what the control draws.</summary>
	Color? CollapsibleHeaderDisabledForegroundColor => null;

	/// <summary>Gets the background color of the header of a disabled panel. Null, the default, fades what the control draws.</summary>
	Color? CollapsibleHeaderDisabledBackgroundColor => null;

	/// <summary>
	/// Background for the active tab header when the tab strip has keyboard focus.
	/// Default implementation returns <see cref="TabHeaderActiveBackgroundColor"/>
	/// (so existing themes keep working without code changes).
	/// </summary>
	Color? TabHeaderActiveFocusedBackgroundColor => TabHeaderActiveBackgroundColor;

	/// <summary>
	/// Foreground for the active tab header when the tab strip has keyboard focus.
	/// Default implementation returns <see cref="TabHeaderActiveForegroundColor"/>.
	/// </summary>
	Color? TabHeaderActiveFocusedForegroundColor => TabHeaderActiveForegroundColor;

	/// <summary>
	/// Background for inactive tab headers when the tab strip has keyboard focus.
	/// Default implementation returns <see cref="TabHeaderBackgroundColor"/>.
	/// </summary>
	Color? TabHeaderFocusedBackgroundColor => TabHeaderBackgroundColor;

	/// <summary>
	/// Foreground for inactive tab headers when the tab strip has keyboard focus.
	/// Default implementation returns <see cref="TabHeaderForegroundColor"/>.
	/// </summary>
	Color? TabHeaderFocusedForegroundColor => TabHeaderForegroundColor;
	/// <summary>
	/// Foreground color for a CollapsiblePanel header when the panel has keyboard focus.
	/// Default implementation returns <see cref="ActiveTitleForegroundColor"/> (the active-title
	/// accent) so existing themes keep working without code changes.
	/// </summary>
	Color? CollapsibleHeaderFocusedForegroundColor => ActiveTitleForegroundColor;

	/// <summary>
	/// Background color for a CollapsiblePanel header when the panel has keyboard focus.
	/// Default implementation returns <see cref="WindowBackgroundColor"/> (the normal window
	/// background) so existing themes keep working without code changes.
	/// </summary>
	Color? CollapsibleHeaderFocusedBackgroundColor => WindowBackgroundColor;

	/// <summary>
	/// Gets the border color for the TabControl content area. Null means use active window border color.
	/// </summary>
	Color? TabContentBorderColor { get; }

	/// <summary>
	/// Gets the background color for the TabControl content area. Null means inherit from container.
	/// </summary>
	Color? TabContentBackgroundColor { get; }

	// DatePicker theme colors

	/// <summary>
	/// Gets the background color for the date picker control.
	/// </summary>
	Color? DatePickerBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground (text) color for the date picker control.
	/// </summary>
	Color? DatePickerForegroundColor { get; }

	/// <summary>
	/// Gets the background color for the date picker when focused.
	/// </summary>
	Color? DatePickerFocusedBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the date picker when focused.
	/// </summary>
	Color? DatePickerFocusedForegroundColor { get; }

	/// <summary>
	/// Gets the background color for the active date segment.
	/// </summary>
	Color? DatePickerSegmentBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the active date segment.
	/// </summary>
	Color? DatePickerSegmentForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for disabled date segments.
	/// </summary>
	Color? DatePickerDisabledForegroundColor { get; }

	/// <summary>Gets the background color for a disabled date picker (null = inherit/transparent).</summary>
	Color? DatePickerDisabledBackgroundColor { get; }

	/// <summary>
	/// Gets the highlight color for today's date in the calendar popup.
	/// </summary>
	Color? DatePickerCalendarTodayColor { get; }

	/// <summary>
	/// Gets the highlight color for the selected date in the calendar popup.
	/// </summary>
	Color? DatePickerCalendarSelectedColor { get; }

	/// <summary>
	/// Gets the color for the calendar popup header text.
	/// </summary>
	Color? DatePickerCalendarHeaderColor { get; }

	// TimePicker theme colors

	/// <summary>
	/// Gets the background color for the time picker control.
	/// </summary>
	Color? TimePickerBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground (text) color for the time picker control.
	/// </summary>
	Color? TimePickerForegroundColor { get; }

	/// <summary>
	/// Gets the background color for the time picker when focused.
	/// </summary>
	Color? TimePickerFocusedBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the time picker when focused.
	/// </summary>
	Color? TimePickerFocusedForegroundColor { get; }

	/// <summary>
	/// Gets the background color for the active time segment.
	/// </summary>
	Color? TimePickerSegmentBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for the active time segment.
	/// </summary>
	Color? TimePickerSegmentForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for disabled time segments.
	/// </summary>
	Color? TimePickerDisabledForegroundColor { get; }

	// StatusBar theme colors

	/// <summary>
	/// Gets the background color for status bar controls. Null means inherit from container.
	/// </summary>
	Color? StatusBarBackgroundColor { get; }

	/// <summary>
	/// Gets the foreground color for status bar controls. Null means inherit from container.
	/// </summary>
	Color? StatusBarForegroundColor { get; }

	/// <summary>
	/// Gets the foreground color for shortcut key hints in status bar controls. Null means use Cyan1.
	/// </summary>
	Color? StatusBarShortcutForegroundColor { get; }

	// Slider theme colors

	/// <summary>
	/// Gets the color for the unfilled track portion of slider controls.
	/// Null means use default (Grey35 classic, Grey23 modern).
	/// </summary>
	Color? SliderTrackColor { get; }

	/// <summary>
	/// Gets the color for the filled track portion of slider controls.
	/// Null means use default (Cyan1).
	/// </summary>
	Color? SliderFilledTrackColor { get; }

	/// <summary>
	/// Gets the color for the slider thumb indicator.
	/// Null means use default (White classic, Grey93 modern).
	/// </summary>
	Color? SliderThumbColor { get; }

	/// <summary>
	/// Gets the color for the slider thumb indicator when focused.
	/// Null means use default (Yellow).
	/// </summary>
	Color? SliderFocusedThumbColor { get; }

	// Checkbox background colors

	/// <summary>
	/// Gets the background color for checkboxes in their default state. Null means transparent.
	/// </summary>
	Color? CheckboxBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for checkboxes when they have keyboard focus. Null means transparent.
	/// </summary>
	Color? CheckboxFocusedBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for checkboxes when they are disabled. Null means transparent.
	/// </summary>
	Color? CheckboxDisabledBackgroundColor { get; }

	/// <summary>Gets the foreground color for checkbox text/glyph in the default (unfocused) state.</summary>
	Color? CheckboxForegroundColor { get; }

	/// <summary>Gets the foreground color for checkbox text/glyph when the checkbox has keyboard focus.</summary>
	Color? CheckboxFocusedForegroundColor { get; }

	/// <summary>Gets the foreground color for checkbox text/glyph when the checkbox is disabled.</summary>
	Color? CheckboxDisabledForegroundColor { get; }

	/// <summary>Gets the color used for the checkbox checkmark glyph.</summary>
	Color? CheckboxCheckmarkColor { get; }

	// List background color

	/// <summary>
	/// Gets the background color for list controls. Null means transparent.
	/// </summary>
	Color? ListBackgroundColor { get; }

	/// <summary>Gets the foreground color for list items in their default (unfocused, unselected) state.</summary>
	Color? ListForegroundColor { get; }

	/// <summary>Gets the foreground color for list items when the control has keyboard focus.</summary>
	Color? ListFocusedForegroundColor { get; }

	/// <summary>Gets the foreground color for the selected list item.</summary>
	Color? ListSelectedForegroundColor { get; }

	/// <summary>Gets the background color for the selected list item (null = inherit/transparent).</summary>
	Color? ListSelectedBackgroundColor { get; }

	/// <summary>Gets the foreground color for list items when the control is disabled.</summary>
	Color? ListDisabledForegroundColor { get; }

	/// <summary>Gets the background color for list items when the control is disabled (null = inherit/transparent).</summary>
	Color? ListDisabledBackgroundColor { get; }

	// Tree background colors

	/// <summary>
	/// Gets the background color for tree controls. Null means transparent.
	/// </summary>
	Color? TreeBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for selected tree nodes when focused. Null means transparent.
	/// </summary>
	Color? TreeSelectionBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for selected tree nodes when unfocused. Null means transparent.
	/// </summary>
	Color? TreeUnfocusedSelectionBackgroundColor { get; }

	// Graph background colors

	/// <summary>
	/// Gets the background color for line graph controls. Null means transparent.
	/// </summary>
	Color? LineGraphBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for bar graph controls. Null means transparent.
	/// </summary>
	Color? BarGraphBackgroundColor { get; }

	/// <summary>
	/// Gets the background color for sparkline controls. Null means transparent.
	/// </summary>
	Color? SparklineBackgroundColor { get; }

	/// <summary>Gets the default foreground color for HTML control text.</summary>
	Color? HtmlForegroundColor { get; }

	// Start menu theming

	/// <summary>
	/// Gets the background color for the Start menu header area. Null means derive from dropdown colors.
	/// </summary>
	Color? StartMenuHeaderBackgroundColor => null;

	/// <summary>
	/// Gets the foreground color for the Start menu header area. Null means derive from dropdown colors.
	/// </summary>
	Color? StartMenuHeaderForegroundColor => null;

	/// <summary>
	/// Gets the background color for Start menu section headers. Null means derive from dropdown colors.
	/// </summary>
	Color? StartMenuSectionHeaderBackgroundColor => null;

	/// <summary>
	/// Gets the foreground color for the Start menu info strip. Null means derive from dropdown colors.
	/// </summary>
	Color? StartMenuInfoStripForegroundColor => null;

}
