// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Configuration
{
	/// <summary>
	/// Centralized default values and constants for control behavior.
	/// Extracted from magic numbers scattered throughout the codebase.
	/// </summary>
	public static class ControlDefaults
	{
		/// <summary>Time to wait for a Konsole auto-repeat paired with a synthetic release.</summary>
		internal const int KeyRepeatPairTimeoutMs = 20;

		// Layout defaults
		/// <summary>
		/// Minimum number of visible items in lists/trees before scrolling (default: 3)
		/// </summary>
		public const int DefaultMinimumVisibleItems = 3;

		/// <summary>
		/// Default number of visible items in lists/trees (default: 10)
		/// </summary>
		public const int DefaultVisibleItems = 10;

		/// <summary>
		/// Default padding around controls (default: 1)
		/// </summary>
		public const int DefaultPadding = 1;

		/// <summary>
		/// Default border width for controls (default: 1)
		/// </summary>
		public const int DefaultBorderWidth = 1;

		/// <summary>Alpha (opacity) applied to disabled-state colours so they blend with the surface (~45%).</summary>
		public const byte DisabledStateAlpha = 115;

		// Text defaults
		/// <summary>
		/// Default padding around text content: "  text  " (default: 4 total, 2 each side)
		/// </summary>
		public const int DefaultTextPadding = 4;

		/// <summary>
		/// Default padding for window titles: "[ title ]" (default: 5 for brackets and spaces)
		/// </summary>
		public const int DefaultTitlePadding = 5;

		/// <summary>
		/// Length of ellipsis when truncating text: "..." (default: 3)
		/// </summary>
		public const int DefaultEllipsisLength = 3;

		/// <summary>
		/// Single-character ellipsis marking a truncated bordered title (U+2026). Reliably 1 cell
		/// wide, unlike three dots, which would cost two more columns of the title.
		/// </summary>
		public const char TitleEllipsis = '\u2026';

		/// <summary>Display columns <see cref="TitleEllipsis"/> occupies.</summary>
		public const int TitleEllipsisWidth = 1;

		/// <summary>
		/// Single-character ellipsis marking a prompt token whose label is wider than the row it
		/// has to fit in (U+2026). Reliably 1 cell wide, so the truncation costs one column rather
		/// than the three that spelling it with dots would.
		/// </summary>
		public const char PromptTokenEllipsis = '…';

		/// <summary>
		/// Halves a channel when deriving the fallback token colour, so the red component drops and
		/// the result reads as an accent rather than as ordinary text.
		/// </summary>
		public const int PromptTokenColorDampen = 2;

		/// <summary>The maximum value of a colour channel, for the same derivation.</summary>
		public const int PromptTokenColorChannelMax = 255;

		/// <summary>Display columns <see cref="PromptTokenEllipsis"/> occupies.</summary>
		public const int PromptTokenEllipsisWidth = 1;

		/// <summary>
		/// Minimum width for text fields (default: 3)
		/// </summary>
		public const int DefaultMinTextWidth = 3;

		// Scrolling defaults
		/// <summary>
		/// Number of lines to scroll per arrow key press (default: 1)
		/// </summary>
		public const int DefaultScrollStep = 1;

		/// <summary>
		/// Multiplier for page up/down scrolling (default: 5x viewport height)
		/// </summary>
		public const int DefaultPageScrollMultiplier = 5;

		/// <summary>
		/// Default minimum vertical scrollbar thumb height in rows (default: 1)
		/// </summary>
		public const int DefaultMinScrollbarThumbSize = 1;

		/// <summary>
		/// Shortest scrollbar track that still gets arrow buttons at both ends (default: 3).
		/// </summary>
		public const int MinArrowTrackLength = 3;

		// Input defaults
		/// <summary>
		/// Debounce delay for rapid input events in milliseconds (default: 300ms)
		/// </summary>
		public const int DefaultDebounceMs = 300;

		/// <summary>
		/// Interval for continuous mouse button press polling in milliseconds (default: 100ms)
		/// </summary>
		public const int ContinuousPressIntervalMs = 100;

		/// <summary>
		/// Cursor blink rate for text inputs in milliseconds (default: 500ms)
		/// </summary>
		public const int DefaultBlinkRateMs = 500;

		// Tree/List defaults
		/// <summary>
		/// Indentation size for nested tree nodes (default: 2 spaces)
		/// </summary>
		public const int DefaultIndentSize = 2;

		/// <summary>
		/// Icon for expanded tree nodes (default: "▼")
		/// </summary>
		public const string DefaultExpandedIcon = "▼";

		/// <summary>
		/// Icon for collapsed tree nodes (default: "▶")
		/// </summary>
		public const string DefaultCollapsedIcon = "▶";

		/// <summary>
		/// Selection indicator prefix (default: ">")
		/// </summary>
		public const string DefaultSelectionIndicator = ">";

		// Button defaults
		/// <summary>
		/// Prefix shown before focused button text (default: ">")
		/// </summary>
		public const string DefaultFocusPrefix = ">";

		/// <summary>
		/// Suffix shown after focused button text (default: "&lt;")
		/// </summary>
		public const string DefaultFocusSuffix = "<";

		/// <summary>
		/// How far a button's background moves toward its text color under the mouse (default: 0.22)
		/// </summary>
		public const double ButtonHoverMix = 0.22;

		/// <summary>
		/// How long a button looks pressed when a click starts and ends between two frames (default: 100 ms)
		/// </summary>
		public const int ButtonClickFeedbackMs = 100;

		// Dialog defaults
		/// <summary>
		/// Default width for dialog windows (default: 60 characters)
		/// </summary>
		public const int DefaultDialogWidth = 60;

		/// <summary>
		/// Default height for dialog windows (default: 20 lines)
		/// </summary>
		public const int DefaultDialogHeight = 20;

		// Double-click defaults
		/// <summary>
		/// Maximum time between clicks to register as double-click in milliseconds (default: 500ms)
		/// </summary>
		public const int DefaultDoubleClickThresholdMs = 500;

		// Window defaults
		/// <summary>
		/// Minimum height for windows in character rows (default: 3)
		/// </summary>
		public const int DefaultWindowMinimumHeight = 3;

		/// <summary>
		/// Minimum width for windows in character columns (default: 10)
		/// </summary>
		public const int DefaultWindowMinimumWidth = 10;

		/// <summary>
		/// Default height for new windows (default: 20 lines)
		/// </summary>
		public const int DefaultWindowHeight = 20;

		/// <summary>
		/// Default width for new windows (default: 40 characters)
		/// </summary>
		public const int DefaultWindowWidth = 40;

		// Window lifecycle defaults
		/// <summary>
		/// Timeout for async window thread cleanup in seconds (default: 5)
		/// </summary>
		public const int AsyncCleanupTimeoutSeconds = 5;

		/// <summary>
		/// Warning threshold during grace period in seconds (default: 3)
		/// Shows countdown when remaining time falls below this
		/// </summary>
		public const int GracePeriodWarningThresholdSeconds = 3;

		/// <summary>
		/// Delay before transforming hung window to error state in milliseconds (default: 500ms)
		/// </summary>
		public const int ErrorTransformDelayMs = 500;

		// Error window layout defaults
		/// <summary>
		/// Minimum width for error windows (default: 50 characters)
		/// </summary>
		public const int MinimumErrorWindowWidth = 50;

		/// <summary>
		/// Border offset for error window sizing (default: 4)
		/// </summary>
		public const int ErrorWindowBorderOffset = 4;

		/// <summary>
		/// Spacing offset for error window sizing (default: 6)
		/// </summary>
		public const int ErrorWindowSpacingOffset = 6;

		// MultilineEditControl defaults
		/// <summary>
		/// Fallback width for multiline editor when effective width is unknown (default: 80)
		/// </summary>
		public const int DefaultEditorWidth = 80;

		/// <summary>
		/// Default viewport height for multiline editor in lines (default: 10)
		/// </summary>
		public const int DefaultEditorViewportHeight = 10;

		/// <summary>
		/// Number of lines scrolled per mouse wheel notch, library-wide (default: 1).
		/// </summary>
		/// <remarks>
		/// Settable at runtime so an application can change the wheel step everywhere in one line.
		/// Individual controls override it with their own <c>MouseWheelScrollSpeed</c>. Values below
		/// 1 are clamped to 1. This is a property rather than a <c>const</c> so that consumers
		/// compiled against an earlier version observe the value set here instead of a compile-time
		/// copy.
		/// </remarks>
		public static int DefaultScrollWheelLines
		{
			get => _defaultScrollWheelLines;
			set => _defaultScrollWheelLines = Math.Max(1, value);
		}

		private static int _defaultScrollWheelLines = 1;

		/// <summary>
		/// Number of lines a scrolling window moves per mouse wheel notch (default: 3).
		/// </summary>
		/// <remarks>
		/// Windows have always scrolled faster than controls. This preserves that, while still
		/// following <see cref="DefaultScrollWheelLines"/> when an application sets it, so a single
		/// assignment changes the wheel step everywhere. Setting this explicitly pins the window
		/// step and stops it following. Values below 1 are clamped to 1.
		/// </remarks>
		public static int DefaultWindowScrollWheelLines
		{
			get => _defaultWindowScrollWheelLines ?? (DefaultScrollWheelLines != 1 ? DefaultScrollWheelLines : 3);
			set => _defaultWindowScrollWheelLines = Math.Max(1, value);
		}

		private static int? _defaultWindowScrollWheelLines;

		/// <summary>
		/// Unpins <see cref="DefaultWindowScrollWheelLines"/> so it resumes following
		/// <see cref="DefaultScrollWheelLines"/>. Test-only: assigning through the public setter
		/// has no way to express "go back to following," since any concrete value pins it. Internal
		/// so tests can restore true process-wide default state between runs.
		/// </summary>
		internal static void ResetDefaultWindowScrollWheelLinesForTests()
		{
			_defaultWindowScrollWheelLines = null;
		}

		/// <summary>
		/// Default tab size in spaces for multiline editor (default: 4)
		/// </summary>
		public const int DefaultTabSize = 4;

		/// <summary>
		/// Maximum allowed tab size in spaces (default: 8)
		/// </summary>
		public const int MaxTabSize = 8;

		/// <summary>
		/// Default maximum undo history depth (default: 100)
		/// </summary>
		public const int DefaultUndoLimit = 100;

		/// <summary>
		/// Character displayed for space characters when visible whitespace is enabled (middle dot U+00B7)
		/// </summary>
		public const char WhitespaceSpaceChar = '\u00B7';

		/// <summary>
		/// Number of spaces after line numbers in the gutter (default: 1)
		/// </summary>
		public const int LineNumberGutterPadding = 1;

		/// <summary>
		/// Hint text shown when the editor is focused but not in editing mode
		/// </summary>
		public const string BrowseModeHint = "Enter to edit";

		/// <summary>
		/// Hint text shown when the editor is in editing mode
		/// </summary>
		public const string EditingModeHint = "Esc to stop editing";

		// Modal window positioning defaults
		/// <summary>
		/// Left offset for modal window positioning relative to parent (default: 5)
		/// </summary>
		public const int ModalWindowLeftOffset = 5;

		/// <summary>
		/// Top offset for modal window positioning relative to parent (default: 3)
		/// </summary>
		public const int ModalWindowTopOffset = 3;

		// Terminal defaults
		/// <summary>
		/// Default number of scrollback lines retained by the terminal control (default: 1000)
		/// </summary>
		public const int DefaultTerminalScrollbackLines = 1000;

		/// <summary>
		/// Number of lines to scroll per mouse wheel tick in the terminal control (default: 3)
		/// </summary>
		public const int DefaultTerminalScrollWheelLines = 3;

		// Menu control defaults
		/// <summary>
		/// Delay in milliseconds before a submenu opens on hover (default: 150ms)
		/// </summary>
		public const int MenuSubmenuHoverDelayMs = 150;

		/// <summary>
		/// Maximum number of items visible in a dropdown before scrolling (default: 20)
		/// </summary>
		public const int MenuMaxDropdownHeight = 20;

		/// <summary>
		/// Minimum width for a dropdown menu in characters (default: 15)
		/// </summary>
		public const int MenuDropdownMinWidth = 15;

		/// <summary>
		/// Maximum width for a dropdown menu in characters (default: 50)
		/// </summary>
		public const int MenuDropdownMaxWidth = 50;

		/// <summary>
		/// Horizontal padding added to each menu bar item: " text " (default: 4, 2 each side)
		/// </summary>
		public const int MenuItemHorizontalPadding = 4;

		/// <summary>
		/// Extra padding for dropdown item width calculation including shortcut spacing (default: 10)
		/// </summary>
		public const int MenuItemDropdownPadding = 10;

		/// <summary>Submenu indicator arrow (narrow, reliably 1-wide).</summary>
		public const string MenuSubmenuIndicator = "\u25B8"; // ▸ (small right-pointing triangle)

		/// <summary>Delay in ms before switching top-level menu items when a submenu is open.</summary>
		public const int MenuAimDelayMs = 300;

		/// <summary>
		/// Text padding inside dropdown menu items: 2 left + 2 right (default: 4).
		/// </summary>
		public const int MenuDropdownItemTextPadding = 4;

		/// <summary>
		/// Width reserved for the submenu indicator character plus spacing (default: 2).
		/// </summary>
		public const int MenuSubmenuIndicatorWidth = 2;

		// Notification defaults
		/// <summary>
		/// Horizontal padding added to notification window width beyond message length (default: 8)
		/// </summary>
		public const int NotificationHorizontalPadding = 8;

		/// <summary>
		/// Vertical padding added to notification window height beyond message line count (default: 5)
		/// </summary>
		public const int NotificationVerticalPadding = 5;

		/// <summary>
		/// Default auto-dismiss timeout for notifications in milliseconds (default: 5000)
		/// </summary>
		public const int NotificationDefaultTimeoutMs = 5000;

		// Canvas control defaults
		/// <summary>
		/// Default canvas width in characters (default: 40).
		/// </summary>
		public const int DefaultCanvasWidth = 40;

		/// <summary>
		/// Default canvas height in characters (default: 20).
		/// </summary>
		public const int DefaultCanvasHeight = 20;

		/// <summary>
		/// Minimum allowed canvas dimension in either axis (default: 1).
		/// </summary>
		public const int MinCanvasSize = 1;

		// NavigationView defaults
		/// <summary>
		/// Default width of the NavigationView left pane in characters (default: 26).
		/// </summary>
		public const int DefaultNavigationViewPaneWidth = 26;

		/// <summary>
		/// Minimum width of the NavigationView left pane in characters (default: 10).
		/// </summary>
		public const int MinNavigationViewPaneWidth = 10;

		/// <summary>
		/// Red component of the NavigationView selected item background (default: 40).
		/// </summary>
		public const int NavigationViewSelectedBgR = 40;

		/// <summary>
		/// Green component of the NavigationView selected item background (default: 50).
		/// </summary>
		public const int NavigationViewSelectedBgG = 50;

		/// <summary>
		/// Blue component of the NavigationView selected item background (default: 80).
		/// </summary>
		public const int NavigationViewSelectedBgB = 80;

		/// <summary>
		/// Extra indent (in characters) applied to sub-items under a header (default: 2).
		/// </summary>
		public const int NavigationViewSubItemExtraIndent = 2;

		/// <summary>
		/// Indicator shown before expanded header text (default: "[-]").
		/// </summary>
		public const string NavigationViewExpandedIndicator = "[-]";

		/// <summary>
		/// Indicator shown before collapsed header text (default: "[+]").
		/// </summary>
		public const string NavigationViewCollapsedIndicator = "[+]";

		/// <summary>
		/// Number of blank lines rendered above a header for visual spacing (default: 1).
		/// Skipped for the first header in the list.
		/// </summary>
		public const int NavigationViewHeaderTopMargin = 1;

		/// <summary>
		/// Width threshold at or above which Auto display mode resolves to Expanded (default: 72).
		/// </summary>
		/// <remarks>
		/// Lowered from 80: the pane collapsed to Compact while there was still room to show labels,
		/// so a window a few cells short of 80 lost its navigation text for no visual benefit. The
		/// Compact threshold moved by the same amount, so each band keeps its width.
		/// </remarks>
		public const int DefaultNavigationViewExpandedThreshold = 72;

		/// <summary>
		/// Width threshold at or above which Auto display mode resolves to Compact (default: 42).
		/// Below this threshold, Auto resolves to Minimal.
		/// </summary>
		/// <remarks>
		/// Lowered from 50 alongside the Expanded threshold, by the same amount, so the Compact band
		/// keeps its width instead of being squeezed.
		/// </remarks>
		public const int DefaultNavigationViewCompactThreshold = 42;

		/// <summary>
		/// Width of the navigation pane in Compact display mode (default: 5).
		/// </summary>
		public const int DefaultNavigationViewCompactPaneWidth = 5;

		/// <summary>
		/// Duration in milliseconds for navigation pane width transition animations (default: 200).
		/// </summary>
		public const int NavigationViewTransitionDurationMs = 200;

		/// <summary>
		/// Character used as the hamburger menu icon in Compact and Minimal modes.
		/// </summary>
		public const char NavigationViewHamburgerChar = '\u2261';

		/// <summary>
		/// Width of the clickable area for the hamburger icon in the content header (default: 3).
		/// Only clicks within this many characters from the left edge open the navigation portal.
		/// </summary>
		public const int NavigationViewHamburgerClickWidth = 3;

		/// <summary>
		/// Fixed character overhead per navigation item row (leading spaces + indicator + trailing space).
		/// </summary>
		public const int NavigationViewItemOverhead = 4;

		/// <summary>
		/// Columns of a navigation header row beside its text: the two spaces in front of it.
		/// </summary>
		public const int NavigationViewHeaderOverhead = 2;

		#region CollapsiblePanel

		/// <summary>Default indicator shown on a CollapsiblePanel header when expanded (U+25BE, narrow ▾).</summary>
		public const string CollapsiblePanelExpandedIcon = "▾";

		/// <summary>Default indicator shown on a CollapsiblePanel header when collapsed (U+25B8, narrow ▸).</summary>
		public const string CollapsiblePanelCollapsedIcon = "▸";

		/// <summary>Height in rows of a borderless CollapsiblePanel header (excluding optional separator).</summary>
		public const int CollapsiblePanelBorderlessHeaderHeight = 1;

		/// <summary>Rows added below a borderless header when ShowHeaderSeparator is enabled.</summary>
		public const int CollapsiblePanelHeaderSeparatorHeight = 1;

		/// <summary>Duration in milliseconds of the CollapsiblePanel height animation when enabled.</summary>
		public const int CollapsiblePanelAnimationDurationMs = 150;

		#endregion

		#region ChatTranscript

		/// <summary>
		/// Number of trailing columns over which a collapsed-message preview row fades its foreground
		/// (opaque left → transparent right) before the dim <c>expand…</c> cue (default: 10).
		/// </summary>
		public const int ChatCollapsedPreviewFadeWidth = 10;

		/// <summary>The glyph painted down a railed message's left gutter (default: <c>'│'</c>, U+2502).</summary>
		public const char ChatMessageRailGlyph = '│';

		/// <summary>The reserved left gutter width, in columns, for a railed message — rail glyph plus gap (default: 2).</summary>
		public const int ChatMessageRailGutterWidth = 2;

		/// <summary>Alpha applied to a railed message's role color before blending toward the background, dimming the rail ~50% (default: 0x80).</summary>
		public const byte ChatMessageRailDimAlpha = 0x80;

		#endregion

		// DatePicker defaults

		/// <summary>
		/// Number of columns in the calendar grid (days of week).
		/// </summary>
		public const int CalendarGridColumns = 7;

		/// <summary>Columns a day name takes above the calendar grid, the same as a day number.</summary>
		public const int CalendarDayNameColumns = 2;

		/// <summary>
		/// Width of each day column in the calendar grid (3 chars: space + 2 digits).
		/// </summary>
		public const int CalendarDayColumnWidth = 3;

		/// <summary>
		/// Maximum number of week rows in the calendar grid.
		/// </summary>
		public const int CalendarGridRows = 6;

		/// <summary>
		/// Total width of the calendar portal in characters.
		/// </summary>
		public const int CalendarPortalWidth = 28;

		/// <summary>
		/// Total height of the calendar portal in rows.
		/// </summary>
		public const int CalendarPortalHeight = 10;

		/// <summary>
		/// Arrow character for navigating to the previous month.
		/// </summary>
		public const string CalendarPrevMonthArrow = "\u25C4";

		/// <summary>
		/// Arrow character for navigating to the next month.
		/// </summary>
		public const string CalendarNextMonthArrow = "\u25BA";

		/// <summary>
		/// Default date format when no culture-specific format is provided.
		/// </summary>
		public const string CalendarDefaultDateFormat = "yyyy-MM-dd";

		/// <summary>
		/// Default prompt text for DatePicker controls.
		/// </summary>
		public const string DatePickerDefaultPrompt = "Date:";

		/// <summary>
		/// Dropdown indicator character for the DatePicker calendar toggle.
		/// </summary>
		public const string DatePickerDropdownIndicator = "\u25BC";

		// LineGraph defaults

		/// <summary>
		/// Default height of the graph area in lines (default: 10).
		/// </summary>
		public const int LineGraphDefaultHeight = 10;

		/// <summary>
		/// Default maximum number of data points per series (default: 100).
		/// </summary>
		public const int LineGraphDefaultMaxDataPoints = 100;

		/// <summary>
		/// Minimum height of the graph area in lines (default: 3).
		/// </summary>
		public const int LineGraphMinHeight = 3;

		/// <summary>
		/// Padding between Y-axis labels and the graph area (default: 1).
		/// </summary>
		public const int LineGraphYAxisLabelPadding = 1;

		/// <summary>
		/// Default format string for Y-axis labels (default: "F1").
		/// </summary>
		public const string LineGraphDefaultAxisFormat = "F1";

		/// <summary>
		/// Color for empty braille/ASCII cells in line graphs.
		/// </summary>
		public static readonly Color LineGraphEmptyCellColor = Color.Grey19;

		/// <summary>
		/// Default character for reference lines.
		/// </summary>
		public const char LineGraphDefaultReferenceLineChar = '─';

		/// <summary>
		/// Default color for reference lines.
		/// </summary>
		public static readonly Color LineGraphDefaultReferenceLineColor = Color.Grey50;

		/// <summary>
		/// Character used for the legend color marker (horizontal line segment).
		/// </summary>
		public const char LineGraphLegendMarkerChar = '\u2501'; // ━

		/// <summary>
		/// Width of the legend marker including trailing space (marker char + space).
		/// </summary>
		public const int LineGraphLegendMarkerWidth = 2;

		/// <summary>
		/// Gap between legend entries in characters.
		/// </summary>
		public const int LineGraphLegendEntryGap = 2;

		/// <summary>
		/// Padding between graph edge and marker arrow/label.
		/// </summary>
		public const int LineGraphMarkerPadding = 1;

		/// <summary>
		/// Right-side marker arrow character (points left, towards graph).
		/// Uses small triangle (U+25C2) which is reliably 1-column wide.
		/// </summary>
		public const string LineGraphMarkerArrowRight = "\u25C2";

		/// <summary>
		/// Left-side marker arrow character (points right, towards graph).
		/// Uses small triangle (U+25B8) which is reliably 1-column wide.
		/// </summary>
		public const string LineGraphMarkerArrowLeft = "\u25B8";

		// Dropdown defaults

		/// <summary>
		/// Arrow indicator for a closed dropdown (points down).
		/// Uses small triangle (U+25BE) which is reliably 1-column wide across terminals.
		/// </summary>
		public const string DropdownClosedArrow = "\u25BE";

		/// <summary>
		/// Arrow indicator for an open dropdown (points up).
		/// Uses small triangle (U+25B4) which is reliably 1-column wide across terminals.
		/// </summary>
		public const string DropdownOpenArrow = "\u25B4";

		/// <summary>
		/// Up-arrow cap for the window border's vertical scrollbar. U+25B4 (small triangle),
		/// not U+25B2: the larger glyph is East Asian Ambiguous Width and renders 2 cells wide
		/// in many terminals, which would overflow a 1-column border.
		/// </summary>
		public const char BorderScrollUpArrow = '\u25B4';

		/// <summary>
		/// Down-arrow cap for the window border's vertical scrollbar. See
		/// <see cref="BorderScrollUpArrow"/> for why this is the small triangle.
		/// </summary>
		public const char BorderScrollDownArrow = '\u25BE';

		/// <summary>
		/// Scroll-up indicator for dropdown portal.
		/// Uses small triangle (U+25B4) which is reliably 1-column wide across terminals.
		/// </summary>
		public const string DropdownScrollUpArrow = "\u25B4";

		/// <summary>
		/// Scroll-down indicator for dropdown portal.
		/// Uses small triangle (U+25BE) which is reliably 1-column wide across terminals.
		/// </summary>
		public const string DropdownScrollDownArrow = "\u25BE";

		// TimePicker defaults

		/// <summary>
		/// Display width of a time segment (hour, minute, second) in characters.
		/// </summary>
		public const int TimeSegmentWidth = 2;

		/// <summary>
		/// Display width of the AM/PM segment in characters.
		/// </summary>
		public const int TimeAmPmSegmentWidth = 2;

		/// <summary>
		/// Step size for large increment/decrement operations (Page Up/Down).
		/// </summary>
		public const int TimeLargeIncrementStep = 10;

		/// <summary>
		/// Default prompt text for TimePicker controls.
		/// </summary>
		public const string TimePickerDefaultPrompt = "Time:";

		// Shared date/time defaults

		/// <summary>
		/// Timeout in milliseconds before a pending first digit is auto-committed.
		/// </summary>
		public const int SegmentPendingDigitTimeoutMs = 1500;

		// HorizontalSplitter defaults

		/// <summary>
		/// Minimum height for controls adjacent to a horizontal splitter (default: 3).
		/// </summary>
		public const int HorizontalSplitterMinControlHeight = 3;

		/// <summary>
		/// Number of rows moved per Shift+Arrow key press on horizontal splitter (default: 5).
		/// </summary>
		public const int HorizontalSplitterKeyboardJumpSize = 5;

		// Toolbar defaults

		/// <summary>
		/// Default row height for toolbar rows when no explicit height is set and
		/// all items measure as height 1 (default: 1).
		/// </summary>
		public const int DefaultToolbarRowHeight = 1;

		/// <summary>
		/// Character used for toolbar separator lines (horizontal box drawing: ─).
		/// </summary>
		public const char ToolbarLineCharacter = '\u2500';

		// StatusBar defaults

		/// <summary>
		/// Default height for the status bar in rows (default: 1).
		/// </summary>
		public const int StatusBarDefaultHeight = 1;

		/// <summary>
		/// Default spacing between status bar items in characters (default: 2).
		/// </summary>
		public const int StatusBarItemSpacing = 2;

		/// <summary>
		/// Default separator character between status bar sections (default: "|").
		/// </summary>
		public const string StatusBarSeparatorChar = "|";

		/// <summary>
		/// Default separator between shortcut and label text (default: ":").
		/// </summary>
		public const string StatusBarShortcutLabelSeparator = ":";

		// Slider defaults

		/// <summary>
		/// Default minimum value for slider controls (default: 0.0).
		/// </summary>
		public const double SliderDefaultMinValue = 0.0;

		/// <summary>
		/// Default maximum value for slider controls (default: 100.0).
		/// </summary>
		public const double SliderDefaultMaxValue = 100.0;

		/// <summary>
		/// Default step increment for slider controls (default: 1.0).
		/// </summary>
		public const double SliderDefaultStep = 1.0;

		/// <summary>
		/// Default large step increment for Page Up/Down and Shift+Arrow (default: 10.0).
		/// </summary>
		public const double SliderDefaultLargeStep = 10.0;

		/// <summary>
		/// Minimum allowed step value to prevent zero-step sliders (default: 0.001).
		/// </summary>
		public const double SliderMinStep = 0.001;

		/// <summary>
		/// Default minimum range gap between low and high thumbs on a RangeSlider (default: 0.0).
		/// </summary>
		public const double RangeSliderDefaultMinRange = 0.0;

		/// <summary>
		/// Minimum track length in characters for slider controls (default: 3).
		/// </summary>
		public const int SliderMinTrackLength = 3;

		/// <summary>
		/// Hit radius in characters around a thumb for mouse click detection (default: 1).
		/// </summary>
		public const int SliderThumbHitRadius = 1;

		/// <summary>
		/// Character used for the slider thumb indicator (U+25CF: ●).
		/// </summary>
		public const char SliderThumbChar = '\u25CF';

		/// <summary>
		/// Character used for the filled portion of a horizontal slider track (U+2501: ━).
		/// </summary>
		public const char SliderFilledTrackChar = '\u2501';

		/// <summary>
		/// Character used for the unfilled portion of a horizontal slider track (U+2500: ─).
		/// </summary>
		public const char SliderUnfilledTrackChar = '\u2500';

		/// <summary>
		/// Character used for unfilled portion of a vertical slider track (U+2502: │).
		/// </summary>
		public const char SliderVerticalTrackChar = '\u2502';

		/// <summary>
		/// Character used for filled portion of a vertical slider track (U+2503: ┃).
		/// </summary>
		public const char SliderVerticalFilledTrackChar = '\u2503';

		/// <summary>
		/// Default format string for the slider value label (default: "F0").
		/// </summary>
		public const string SliderDefaultValueFormat = "F0";

		/// <summary>
		/// Spacing in characters between the track and value/min/max labels (default: 1).
		/// </summary>
		public const int SliderLabelSpacing = 1;

		/// <summary>
		/// Left end-cap character for horizontal slider tracks (U+2502: │).
		/// </summary>
		public const char SliderHorizontalLeftCap = '\u2502';

		/// <summary>
		/// Right end-cap character for horizontal slider tracks (U+2502: │).
		/// </summary>
		public const char SliderHorizontalRightCap = '\u2502';

		/// <summary>
		/// Top end-cap character for vertical slider tracks (U+2500: ─).
		/// </summary>
		public const char SliderVerticalTopCap = '\u2500';

		/// <summary>
		/// Bottom end-cap character for vertical slider tracks (U+2500: ─).
		/// </summary>
		public const char SliderVerticalBottomCap = '\u2500';

		// Start menu defaults

		/// <summary>
		/// Minimum width of the left column in the Start menu two-column layout (default: 22).
		/// </summary>
		public const int StartMenuMinLeftColumnWidth = 22;

		/// <summary>
		/// Maximum width of the left column in the Start menu two-column layout (default: 35).
		/// </summary>
		public const int StartMenuMaxLeftColumnWidth = 35;

		/// <summary>
		/// Minimum width of the right column in the Start menu two-column layout (default: 20).
		/// </summary>
		public const int StartMenuMinRightColumnWidth = 24;

		/// <summary>
		/// Maximum width of the right column in the Start menu two-column layout (default: 40).
		/// </summary>
		public const int StartMenuMaxRightColumnWidth = 40;

		/// <summary>
		/// Maximum number of windows visible in the Start menu window list (default: 15).
		/// </summary>
		public const int StartMenuMaxVisibleWindows = 15;

		/// <summary>
		/// Icon prefix for the exit action in the Start menu.
		/// U+23FB: Power Symbol — rendered via MarkupParser for correct width handling.
		/// </summary>
		public const string StartMenuExitIcon = "\u23FB";

		/// <summary>
		/// Active window indicator in the Start menu window list.
		/// U+25C6: Black Diamond — rendered via MarkupParser for correct width handling.
		/// </summary>
		public const string StartMenuActiveWindowIndicator = "\u25C6";

		/// <summary>
		/// Minimized window indicator in the Start menu window list.
		/// U+25C7: White Diamond — rendered via MarkupParser for correct width handling.
		/// </summary>
		public const string StartMenuMinimizedWindowIndicator = "\u25C7";

		/// <summary>
		/// Width of the Start menu sidebar in Compact/IconRail mode (default: 4).
		/// </summary>
		public const int StartMenuCompactPaneWidth = 4;

		/// <summary>
		/// Width of the Start menu sidebar in Expanded mode (default: 14).
		/// </summary>
		public const int StartMenuExpandedPaneWidth = 14;

		/// <summary>
		/// Width of the Start menu content panel (default: 30).
		/// </summary>
		public const int StartMenuContentPanelWidth = 30;

		/// <summary>
		/// Maximum height of the Start menu content area in rows (default: 20).
		/// </summary>
		public const int StartMenuMaxHeight = 20;

		/// <summary>
		/// Icon for the "All" category in the Start menu sidebar.
		/// U+2605: Black Star — rendered via MarkupParser for correct width handling.
		/// </summary>
		public const string StartMenuAllIcon = "\u2605";

		/// <summary>
		/// Icon for the "Windows" category in the Start menu sidebar.
		/// U+25A3: White Square Containing Small Black Square.
		/// </summary>
		public const string StartMenuWindowsIcon = "\u25A3";

		/// <summary>
		/// Icon for the "System" category in the Start menu sidebar.
		/// U+2699: Gear — rendered via MarkupParser for correct width handling.
		/// </summary>
		public const string StartMenuSystemIcon = "\u2699";

		/// <summary>
		/// Icon for the "Plugins" category in the Start menu sidebar.
		/// U+29C9: Two Joined Squares — rendered via MarkupParser for correct width handling.
		/// </summary>
		public const string StartMenuPluginsIcon = "\u29C9";

		/// <summary>
		/// Icon for the "Actions" category in the Start menu sidebar.
		/// U+25B6: Black Right-Pointing Triangle — rendered via MarkupParser for correct width handling.
		/// </summary>
		public const string StartMenuActionsIcon = "\u25B6";

		// Spinner defaults
		/// <summary>Default per-frame interval for spinner animation in milliseconds (default: 100ms).</summary>
		public const int SpinnerDefaultIntervalMs = 100;

		/// <summary>Minimum allowed animation interval in milliseconds (clamp for caller-supplied zero/negative values).</summary>
		public const int AnimationMinIntervalMs = 1;

		// Per-style default animation intervals (ms). Consulted when the caller has not
		// set an explicit interval. Values from the Discussion #25 catalog where given;
		// Braille keeps the global default, Circle/Arc filled in sensibly.
		/// <summary>Default interval for the ASCII Dots style (slower; the ". .. ..." reads better paced).</summary>
		public const int SpinnerDotsIntervalMs = 360;
		/// <summary>Default interval for the DotsBounce style.</summary>
		public const int SpinnerDotsBounceIntervalMs = 200;
		/// <summary>Default interval for the BrailleDots throbber.</summary>
		public const int SpinnerBrailleDotsIntervalMs = 80;
		/// <summary>Default interval for the Star style.</summary>
		public const int SpinnerStarIntervalMs = 180;
		/// <summary>Default interval for the Grow/Arrow/Line/Circle family.</summary>
		public const int SpinnerMediumIntervalMs = 120;
		/// <summary>Default interval for the Toggle style.</summary>
		public const int SpinnerToggleIntervalMs = 240;
		/// <summary>Default interval for the BouncingBar style.</summary>
		public const int SpinnerBouncingBarIntervalMs = 210;
		/// <summary>Default interval for the AestheticBar style.</summary>
		public const int SpinnerAestheticBarIntervalMs = 360;
		/// <summary>Default interval for the Arc style (deliberately slow).</summary>
		public const int SpinnerArcIntervalMs = 300;

		/// <summary>Braille spinner frames (default style). Reliably narrow on modern terminals.</summary>
		public static readonly string[] SpinnerBrailleFrames =
			{ "\u28F7", "\u28EF", "\u28DF", "\u287F", "\u28BF", "\u28FB", "\u28FD", "\u28FE" };

		/// <summary>Circle spinner frames (quarter-circle rotation).</summary>
		public static readonly string[] SpinnerCircleFrames =
			{ "\u25D0", "\u25D3", "\u25D1", "\u25D2" };

		/// <summary>Dots spinner frames (ASCII fallback, fixed 3-column width).</summary>
		public static readonly string[] SpinnerDotsFrames =
			{ ".  ", ".. ", "..." };

		/// <summary>Line spinner frames (ASCII spinner).</summary>
		public static readonly string[] SpinnerLineFrames =
			{ "-", "\\", "|", "/" };

		/// <summary>Arc spinner frames.</summary>
		public static readonly string[] SpinnerArcFrames =
			{ "\u25DC", "\u25E0", "\u25DD", "\u25DE", "\u25E1", "\u25DF" };

		/// <summary>Bounce spinner frames (braille dot bouncing).</summary>
		public static readonly string[] SpinnerBounceFrames =
			{ "\u2801", "\u2802", "\u2804", "\u2802" };

		// The frame sets below were contributed by @changlv in GitHub Discussion #25.
		//
		// Width note (CLAUDE.md Rule E): Star/Toggle/Arrow glyphs are East Asian
		// Ambiguous width \u2014 UnicodeWidth reports them as 1-wide, but some terminals
		// render them 2-wide, which would corrupt inline layout. Each such frame is
		// padded with a trailing space so the reserved width (max frame width, used by
		// MarkupSpinnerClock.ReservedWidth and the controls' MaxFrameWidth) is a stable
		// 2 columns regardless of how the terminal draws the glyph \u2014 no reflow either way.
		// Grow*/Aesthetic block elements (U+2581-2589, U+25B0-25B1) are Narrow (Na) and
		// reliably 1-wide, so they need no padding.

		/// <summary>Star spinner frames (twinkling star). Ambiguous-width glyphs padded to a stable 2 columns.</summary>
		public static readonly string[] SpinnerStarFrames =
			{ "\u2736 ", "\u2738 ", "\u2739 ", "\u273a ", "\u2739 ", "\u2737 " };

		/// <summary>Vertical growing-bar spinner frames (pulsing block height). Reliably 1-wide.</summary>
		public static readonly string[] SpinnerGrowVerticalFrames =
			{ "\u2581", "\u2583", "\u2584", "\u2585", "\u2586", "\u2587", "\u2586", "\u2585", "\u2584", "\u2583" };

		/// <summary>Horizontal growing-bar spinner frames (pulsing block width). Reliably 1-wide.</summary>
		public static readonly string[] SpinnerGrowHorizontalFrames =
			{ "\u258f", "\u258e", "\u258d", "\u258c", "\u258b", "\u258a", "\u2589", "\u258a", "\u258b", "\u258c", "\u258d", "\u258e" };

		/// <summary>Toggle spinner frames (empty/filled square blink). Ambiguous-width glyphs padded to a stable 2 columns.</summary>
		public static readonly string[] SpinnerToggleFrames =
			{ "\u25a1 ", "\u25a0 " };

		/// <summary>Arrow spinner frames (rotating direction). Ambiguous-width glyphs padded to a stable 2 columns.</summary>
		public static readonly string[] SpinnerArrowFrames =
			{ "\u2190 ", "\u2196 ", "\u2191 ", "\u2197 ", "\u2192 ", "\u2198 ", "\u2193 ", "\u2199 " };

		/// <summary>Bouncing-bar spinner frames (ASCII, fixed 6-column width).
		/// Brackets are escaped ([[ ]]) because frames are rendered through the markup parser,
		/// where a bare [ ] would be misread as a (broken) tag.</summary>
		public static readonly string[] SpinnerBouncingBarFrames =
			{ "[[    ]]", "[[=   ]]", "[[==  ]]", "[[=== ]]", "[[====]]", "[[ ===]]", "[[  ==]]", "[[   =]]",
			  "[[    ]]", "[[   =]]", "[[  ==]]", "[[ ===]]", "[[====]]", "[[=== ]]", "[[==  ]]", "[[=   ]]" };

		/// <summary>Aesthetic progress-bar spinner frames (fixed 6-column width, reliably 1-wide each).</summary>
		public static readonly string[] SpinnerAestheticBarFrames =
			{ "\u25b0\u25b1\u25b1\u25b1\u25b1\u25b1", "\u25b0\u25b0\u25b1\u25b1\u25b1\u25b1",
			  "\u25b0\u25b0\u25b0\u25b1\u25b1\u25b1", "\u25b0\u25b0\u25b0\u25b0\u25b1\u25b1",
			  "\u25b0\u25b0\u25b0\u25b0\u25b0\u25b1", "\u25b0\u25b0\u25b0\u25b0\u25b0\u25b0",
			  "\u25b0\u25b1\u25b1\u25b1\u25b1\u25b1" };

		/// <summary>Classic braille throbber frames (the widely-recognized npm/CLI spinner). Reliably 1-wide.
		/// Distinct from <see cref="SpinnerBrailleFrames"/>, which is a heavier rotation.</summary>
		public static readonly string[] SpinnerBrailleDotsFrames =
			{ "\u280b", "\u2819", "\u2839", "\u2838", "\u283c", "\u2834", "\u2826", "\u2827", "\u2807", "\u280f" };

		/// <summary>Bouncing ASCII dots spinner frames (fixed 3-column width).</summary>
		public static readonly string[] SpinnerDotsBounceFrames =
			{ ".  ", ".. ", "...", " ..", "  .", "   " };

		/// <summary>How long (ms) the render loop keeps repainting after the last inline [spinner] was parsed.</summary>
		public const int InlineSpinnerKeepAliveMs = 500;

		// Markdown defaults

		/// <summary>Markdig DelimiterCount for double-delimiter emphasis (bold / strikethrough).</summary>
		public const int MarkdownDoubleDelimiterCount = 2;

		/// <summary>Width of a rendered Markdown thematic break (---) when actual width is unknown.</summary>
		public const int MarkdownRuleWidth = 40;

		// --- Drag-select autoscroll ---

		/// <summary>Rows just past the viewport edge that do not yet trigger autoscroll (dead-zone).</summary>
		public const int DragAutoScrollDeadZoneRows = 0;

		/// <summary>Base autoscroll speed in rows/second the instant the cursor crosses the edge.</summary>
		public const double DragAutoScrollBaseRowsPerSec = 8.0;

		/// <summary>Added rows/second per row of overshoot past the edge (distance acceleration).</summary>
		public const double DragAutoScrollAccelRowsPerSecPerRow = 6.0;

		/// <summary>Maximum autoscroll speed in rows/second (caps runaway far-overshoot speed).</summary>
		public const double DragAutoScrollMaxRowsPerSec = 60.0;

		// --- GridControl splitters ---

		/// <summary>Glyph for a GridControl COLUMN splitter handle (double vertical bar, U+2551). Reliably 1-cell wide.
		/// Double-line distinguishes the draggable splitter from single-line cell borders.</summary>
		public const char GridColumnSplitterGlyph = '║';

		/// <summary>Glyph for a GridControl ROW splitter handle (double horizontal bar, U+2550). Reliably 1-cell wide.
		/// Double-line distinguishes the draggable splitter from single-line cell borders.</summary>
		public const char GridRowSplitterGlyph = '═';

		/// <summary>
		/// Double-line cross, U+256C. Reliably 1-cell wide.
		/// </summary>
		/// <remarks>
		/// No longer painted at a splitter crossing: its vertical strokes run the full cell height while
		/// '═' sits high in its own cell, so the junction hung below the horizontal line and the vertical
		/// appeared to continue through a boundary it stops at. Crossings now take
		/// <see cref="GridRowSplitterGlyph"/>. Kept because it is public API.
		/// </remarks>
		public const char GridSplitterCrossGlyph = '╬';

		/// <summary>
		/// Glyph where a GridControl COLUMN splitter meets a ROW splitter from above and stops there
		/// (double up-and-horizontal T, U+2569). Reliably 1-cell wide.
		/// </summary>
		/// <remarks>
		/// A T, not a cross, because that is what the layout does: the vertical boundary ends at the
		/// horizontal one. '╬' was painted here until it proved to carry its lower stroke below the
		/// line in real fonts, so the vertical appeared to run on through a boundary it stops at.
		/// Matches the double-line weight of <see cref="GridColumnSplitterGlyph"/> and
		/// <see cref="GridRowSplitterGlyph"/>; U+2568 is the up-double/horizontal-single variant if a
		/// single-line row glyph is ever adopted.
		/// </remarks>
		public const char GridSplitterTeeGlyph = '╩';

		/// <summary>Cells a GridControl splitter nudges per arrow key (mirrors SplitterControl).</summary>
		public const int GridSplitterKeyboardStep = 1;

		/// <summary>Cells a GridControl splitter nudges per Shift+arrow key (mirrors SplitterControl).</summary>
		public const int GridSplitterKeyboardLargeStep = 5;

		/// <summary>How much the idle (unfocused) GridControl splitter glyph is shaded toward black below its
		/// role border colour (0..1, higher = dimmer), so the resting handle reads as a quiet line and the
		/// full-bright border is the focus highlight.</summary>
		public const double GridSplitterIdleShade = 0.5;

		/// <summary>How much an idle GridControl gridline glyph is shaded toward black below its role border
		/// colour (0..1, higher = dimmer), so a rule reads as a light structural line rather than a full border.</summary>
		public const double GridlineDimShade = 0.35;

		/// <summary>
		/// Extra display rows parsed above and below the visible viewport when a MarkupControl paints,
		/// so edge hit-testing and partial-row reveals are safe. Small constant — keeps paint O(viewport).
		/// </summary>
		public const int MarkupViewportOverscanRows = 2;

		/// <summary>Whole-document parse slots for measure/paint and natural-width probes of the current content.</summary>
		internal const int MarkupParseCacheCapacity = 4;

		/// <summary>Minimum entry budget for width/style variants of the current markup groups.</summary>
		internal const int MarkupGroupCacheMinimumBudget = 512;

		/// <summary>Group-cache entries budgeted per live group for recent parse variants.</summary>
		internal const int MarkupGroupCacheBudgetMultiplier = 4;

		/// <summary>Build generations retained by budget-based eviction to keep width probes hot.</summary>
		internal const int MarkupGroupCacheRecentBuilds = 4;

		/// <summary>Hard-reset threshold relative to the group-cache entry budget.</summary>
		internal const int MarkupGroupCacheResetMultiplier = 2;

		#region ScrollablePanel

		/// <summary>
		/// Fallback content height (in rows) for a <see cref="Controls.ScrollablePanelControl"/> that is
		/// measured with an effectively-unbounded height — i.e. it is neither given an explicit
		/// <see cref="Controls.ScrollablePanelControl.Height"/> nor placed in a host that hands it a bounded
		/// viewport. Without a cap such a panel would auto-size to its full content and let the host scroll
		/// it; this keeps it a bounded, self-scrolling viewport. Content shorter than this still shrinks to
		/// fit. In a normal window the panel fills the available space instead (host-provided bound), so this
		/// only applies in genuinely unbounded contexts.
		/// </summary>
		public const int ScrollablePanelDefaultUnboundedHeight = 10;

		/// <summary>The track length a scrollbar asks for when nothing limits it and it has no length of its own.</summary>
		public const int ScrollbarDefaultUnboundedLength = 10;

		#endregion

		#region Toast

		/// <summary>Default auto-dismiss timeout for non-error toasts, in milliseconds.</summary>
		public const int ToastDefaultTimeoutMs = 3000;

		/// <summary>Default auto-dismiss timeout for error (danger) toasts, in milliseconds.</summary>
		public const int ToastErrorTimeoutMs = 6000;

		/// <summary>
		/// Baseline maximum width of a toast overlay, in display columns. The automatic cap is half the
		/// desktop but never narrower than this, so narrow and standard terminals keep the width they
		/// have always had while wide ones get more room. Also the value to pass explicitly for the
		/// classic fixed width.
		/// </summary>
		public const int ToastMaxWidth = 48;

		/// <summary>The fraction of the desktop width the automatic toast cap uses (2 = one half).</summary>
		public const int ToastAutoWidthDivisor = 2;

		/// <summary>Default maximum number of wrapped content lines in a toast before it ellipsizes.</summary>
		public const int ToastMaxLines = 2;

		/// <summary>Chrome consumed by a toast's borders, accent bar and padding, in display columns.</summary>
		public const int ToastChromeWidth = 5;

		/// <summary>Chrome consumed by a toast's top and bottom borders, in rows.</summary>
		public const int ToastChromeHeight = 2;

		/// <summary>Margin between the stacked toasts and the screen edge, in cells.</summary>
		public const int ToastEdgeMargin = 1;

		/// <summary>Vertical gap between stacked toasts, in rows.</summary>
		public const int ToastGap = 0;

		#endregion

		#region Flow severity glyphs

		/// <summary>Severity glyph for <see cref="Core.NotificationSeverityEnum.Info"/> — a filled circle (U+25CF, narrow).</summary>
		public const string FlowGlyphInfo = "●";

		/// <summary>Severity glyph for <see cref="Core.NotificationSeverityEnum.Success"/> — a check mark (U+2713, narrow).</summary>
		public const string FlowGlyphSuccess = "✓";

		/// <summary>Severity glyph for <see cref="Core.NotificationSeverityEnum.Warning"/> — a warning sign (U+26A0, narrow).</summary>
		public const string FlowGlyphWarning = "⚠";

		/// <summary>Severity glyph for <see cref="Core.NotificationSeverityEnum.Danger"/> — a cross mark (U+2716, narrow).</summary>
		public const string FlowGlyphDanger = "✖";

		/// <summary>Severity glyph for <see cref="Core.NotificationSeverityEnum.None"/> — empty string.</summary>
		public const string FlowGlyphNone = "";

		/// <summary>Glyph for the Progress dialog — a clockwise open circle arrow (U+27F3, narrow).</summary>
		public const string FlowGlyphProgress = "⟳";

		/// <summary>
		/// Markup emitted for the progress dialog's title-band spinner. Unlike the static
		/// <see cref="FlowGlyphProgress"/> glyph, the <c>[spinner]</c> tag is animated by the render loop
		/// (via MarkupSpinnerClock) with no per-control timer.
		/// </summary>
		public const string FlowSpinnerMarkup = "[spinner]";

		/// <summary>Fraction toward black used to dim a flow window's inactive border relative to its active (role) border.</summary>
		public const double FlowInactiveBorderShade = 0.35;

		/// <summary>Absolute minimum height (rows, including chrome) for an auto-sized flow window.</summary>
		public const int FlowAutoSizeMinHeight = 7;

		/// <summary>Rows subtracted from the terminal height to form the max cap for an auto-sized flow window.</summary>
		public const int FlowAutoSizeCapMargin = 2;

		#endregion

		#region Log Viewer

		/// <summary>Width of the log viewer Time column (HH:mm:ss).</summary>
		public const int LogViewerTimeColumnWidth = 8;

		/// <summary>Width of the log viewer Level column.</summary>
		public const int LogViewerLevelColumnWidth = 11;

		/// <summary>Width of the log viewer Category column.</summary>
		public const int LogViewerCategoryColumnWidth = 14;

		/// <summary>File dialog filter used by the log viewer export action.</summary>
		public const string LogViewerExportFilter = "Log files (*.log)|*.log|Text files (*.txt)|*.txt|All files (*.*)|*.*";

		/// <summary>Default file name suggested by the log viewer export dialog.</summary>
		public const string LogViewerExportDefaultFileName = "export.log";

		#endregion

		/// <summary>How much lighter the current line of an editor is on a dark background.</summary>
		public const double CurrentLineTintOnDark = 0.12;

		/// <summary>How much lighter the current line of an editor is on a light background.</summary>
		public const double CurrentLineTintOnLight = 0.45;

		/// <summary>How much darker the current line of an editor is where the background is nearly white.</summary>
		public const double CurrentLineShadeOnWhite = 0.06;

		/// <summary>The contrast from which a lighter line can be seen on a light background.</summary>
		public const double CurrentLineVisibleContrast = 1.1;

		/// <summary>How many pairs of palette and background keep their code colors. A program has a handful.</summary>
		public const int SyntaxSurfaceCacheSize = 32;

		/// <summary>Minimum luminance gap between syntax colours and the code background.</summary>
		public const double SyntaxMinimumContrastGap = 80.0;

		/// <summary>Minimum contrast ratio of a syntax color from the theme to what it is drawn on. The WCAG value for text.</summary>
		public const double SyntaxMinimumContrastRatio = 4.5;

		/// <summary>Milliseconds a single line may spend in the TextMate tokenizer before it gives up.</summary>
		public const int SyntaxTokenizeTimeoutMs = 500;

		/// <summary>Lines of tokenized output retained per grammar before the least-recently-used is dropped.</summary>
		public const int SyntaxTokenCacheSize = 4096;

		/// <summary>
		/// Most lines a text editor colors at once to reach the line it draws (default: 500). Further down it
		/// shows a guess and goes on in the background.
		/// </summary>
		public const int SyntaxLinesAtOnce = 500;

		/// <summary>How many lines above the first one it draws a text editor starts guessing its colors (default: 100).</summary>
		public const int SyntaxGuessLinesAbove = 100;

		/// <summary>Longest a text editor colors in the background before it lets the UI thread go on, in milliseconds (default: 10).</summary>
		public const int SyntaxSliceMs = 10;

		/// <summary>The pause between two such slices, in milliseconds (default: 3).</summary>
		public const int SyntaxSlicePauseMs = 3;

		/// <summary>Minimum text columns a multiline editor needs beside its gutter and scrollbar.</summary>
		public const int MultilineEditMinimumTextColumns = 8;

		#region Tab Control

		/// <summary>Glyph marking that a TabControl header row has tabs before the first one drawn
		/// (single left-pointing angle quotation mark, U+2039). Reliably 1-cell wide.</summary>
		public const char TabScrollLeftGlyph = '‹';

		/// <summary>Glyph marking that a TabControl header row has tabs after the last one drawn
		/// (single right-pointing angle quotation mark, U+203A). Reliably 1-cell wide.</summary>
		public const char TabScrollRightGlyph = '›';

		/// <summary>Cells one scroll indicator occupies on the tab header row while it is shown.</summary>
		public const int TabScrollIndicatorWidth = 1;

		#endregion

		#region Table

		/// <summary>Cells the checkbox column takes in a TableControl's checkbox mode, room for <c>"[x] "</c> (default: 4).</summary>
		public const int TableCheckboxColumnWidth = 4;

		/// <summary>Default mark of a checked <see cref="Controls.CheckboxControl"/>.</summary>
		public const string CheckboxCheckedCharacter = "X";

		/// <summary>Default mark of an unchecked <see cref="Controls.CheckboxControl"/>.</summary>
		public const string CheckboxUncheckedCharacter = " ";

		/// <summary>Default mark of a mixed <see cref="Controls.CheckboxControl"/>. One column wide in every terminal.</summary>
		public const string CheckboxMixedCharacter = "-";

		/// <summary>The checkbox cell for a checked row. Exactly TableCheckboxColumnWidth wide.</summary>
		public const string TableCheckboxChecked = "[x] ";

		/// <summary>The checkbox cell for an unchecked row. Exactly TableCheckboxColumnWidth wide.</summary>
		public const string TableCheckboxUnchecked = "[ ] ";

		/// <summary>
		/// The checkbox cell for a row whose descendants disagree. Exactly
		/// TableCheckboxColumnWidth wide.
		/// </summary>
		public const string TableCheckboxIndeterminate = "[-] ";

		/// <summary>
		/// The checkbox cell for a row that draws no checkbox. Blank, but still exactly
		/// TableCheckboxColumnWidth wide: the column is a fixed width, so an empty string here
		/// would shift every column after it.
		/// </summary>
		public const string TableCheckboxHidden = "    ";

		/// <summary>Narrowest a TableControl column can be dragged to while resizing it (default: 3).</summary>
		public const int TableMinResizeColumnWidth = 3;

		/// <summary>Cells either side of a TableControl column border where a press still starts a resize (default: 1).</summary>
		public const int TableColumnResizeHitTolerance = 1;

		/// <summary>Fewest rows a TableControl samples when sizing an auto-width column from its content (default: 50).</summary>
		public const int TableColumnWidthSampleRows = 50;

		/// <summary>
		/// Most rows a TableControl samples when sizing an auto-width column from its content (default: 1000).
		/// More than any screen shows, so it only matters to a table that is drawn at its full height, or
		/// that has no height yet.
		/// </summary>
		public const int TableColumnWidthMaxSampleRows = 1000;

		/// <summary>Cells a ListControl keeps free after its widest item when it sizes itself (default: 4).</summary>
		public const int ListItemTrailingSpace = 4;

		/// <summary>
		/// Ends the last line of a wrapping table cell whose content did not fit in the column's
		/// MaxLines (default: U+2026 HORIZONTAL ELLIPSIS).
		/// </summary>
		/// <remarks>
		/// Deliberately a narrow glyph. The three-dot ellipsis is width 1 in every terminal, while
		/// many of the obvious alternatives are East Asian Ambiguous Width: the library would
		/// measure them as 1 and a terminal would draw them as 2, shifting every column to the
		/// right of it by one cell on exactly the rows that were truncated.
		/// </remarks>
		public const char TableWrapEllipsis = '…';

		/// <summary>
		/// Most lines one wrapping TableControl row may occupy, whatever its content or MaxLines
		/// (default: 64).
		/// </summary>
		/// <remarks>
		/// A backstop, not a feature. A cell can hold a whole file, and a column one cell wide
		/// would wrap it to as many lines as it has characters; without a ceiling a single row
		/// could ask for a height larger than any terminal and stall the paint measuring it.
		/// </remarks>
		public const int TableMaxWrapLines = 64;

		/// <summary>
		/// Most rows one insert into a sorted or filtered TableControl may add for the display rows to be
		/// updated in place; a larger insert recomputes them, which is then cheaper (default: 64).
		/// </summary>
		public const int TableIncrementalUpdateMaxRows = 64;

		#endregion

		#region Tree Guides

		/// <summary>Indicator in front of an expanded tree node with children, as plain text (narrow ASCII).</summary>
		public const string TreeExpandedIndicator = "[-] ";

		/// <summary>Indicator in front of a collapsed tree node with children, as plain text (narrow ASCII).</summary>
		public const string TreeCollapsedIndicator = "[+] ";

		/// <summary>What follows each ancestor level's guide line in a tree (default: two spaces).</summary>
		public const string DefaultTreeIndent = "  ";

		#endregion

		/// <summary>Minimum cells between chart axis ticks, so labels do not collide.</summary>
		public const int ChartMinCellsPerTick = 8;

		/// <summary>Rows an axis needs before it labels both of its ends.</summary>
		public const int ChartMinCellsPerEndTick = 3;

		/// <summary>Tolerance when walking to the end of a tick run, as a fraction of the step.</summary>
		public const double ChartTickEpsilon = 0.001;

		/// <summary>Default numeric axis label format.</summary>
		public const string ChartDefaultNumberFormat = "0.##";

		/// <summary>Default time axis label format.</summary>
		public const string ChartDefaultTimeFormat = "HH:mm";

		/// <summary>Default plot height when the chart is not filling its container.</summary>
		public const int ChartDefaultPlotHeight = 12;

		/// <summary>Smallest plot height that can still show anything.</summary>
		public const int ChartMinPlotHeight = 1;

		/// <summary>Cells between an axis label and the plot edge.</summary>
		public const int ChartAxisLabelPadding = 1;

		/// <summary>Gridline colour: dim enough to sit behind the data.</summary>
		public static readonly Color ChartGridlineColor = Color.Grey19;

		/// <summary>Axis rule colour.</summary>
		public static readonly Color ChartAxisLineColor = Color.Grey35;

		/// <summary>How far a drag must travel, in cells, to be a zoom rather than a click.</summary>
		public const int ChartMinDragCells = 2;

		/// <summary>Cells each point takes when the chart uses a fixed step.</summary>
		public const int ChartDefaultStepWidth = 2;

		/// <summary>Smallest absolute X span a zoom may leave visible.</summary>
		public const double ChartMinZoomSpan = 1e-9;

		/// <summary>Smallest zoom span as a fraction of the data range.</summary>
		public const double ChartMinZoomFraction = 0.001;

		/// <summary>How much the wheel narrows the range per notch.</summary>
		public const double ChartWheelZoomFactor = 0.8;

		/// <summary>
		/// Glyph marking the selected point.
		/// </summary>
		/// <remarks>
		/// U+25AA, not the diamond U+25C6: the diamond is East Asian Ambiguous Width
		/// and many terminals draw it two columns wide, which would shift every cell
		/// after it (CLAUDE.md rule 12E).
		/// </remarks>
		public const char ChartSelectionMarker = '\u25aa';

		/// <summary>Selected-point marker colour.</summary>
		public static readonly Color ChartSelectionColor = Color.White;

		/// <summary>Crosshair colour: visible but not competing with the data.</summary>
		public static readonly Color ChartCrosshairColor = Color.Grey50;

		/// <summary>Hover readout text colour.</summary>
		public static readonly Color ChartReadoutColor = Color.White;

		/// <summary>How near the pointer must be to a point, in cells, to hover it.</summary>
		public const int ChartHoverRadiusCells = 3;

		/// <summary>Pixels of clear space between one bar slot and the next.</summary>
		public const int ChartBarGapPixels = 2;

		/// <summary>How far an area fill is dimmed toward the plot background.</summary>
		public const double ChartAreaFillDim = 0.55;

		/// <summary>Cells between one legend entry and the next.</summary>
		public const int ChartLegendGap = 2;

		/// <summary>
		/// The most of a chart's width a Left or Right legend may take, as a percentage.
		/// </summary>
		/// <remarks>
		/// A side legend sizes itself to its longest series name, so one verbose
		/// name would otherwise leave no plot to put a legend beside.
		/// </remarks>
		public const int ChartSideLegendMaxPercent = 40;

		/// <summary>Colour of a legend entry whose series is hidden.</summary>
		public static readonly Color ChartLegendHiddenColor = Color.Grey35;

		/// <summary>
		/// Colours walked for series the caller did not colour.
		/// </summary>
		/// <remarks>
		/// Chosen to stay distinguishable from each other and to read on both light
		/// and dark backgrounds. A chart with a ColorRole uses the role instead.
		/// </remarks>
		public static readonly Color[] ChartSeriesPalette =
		{
			new(96, 165, 250), new(251, 146, 60), new(74, 222, 128), new(244, 114, 182),
			new(250, 204, 21), new(167, 139, 250), new(45, 212, 191), new(248, 113, 113),
		};

		/// <summary>Colour of the message shown when a chart has nothing to plot.</summary>
		public static readonly Color ChartEmptyTextColor = Color.Grey54;

		/// <summary>Colour of the message shown when a chart reports a failure.</summary>
		/// <remarks>
		/// Deliberately not the empty-state grey: "waiting" and "broken" must be
		/// distinguishable at a glance, or a dead feed reads as a quiet one.
		/// </remarks>
		public static readonly Color ChartErrorTextColor = Color.Red;

		/// <summary>The cell a colour-scale legend fills its bar with.</summary>
		public const char ChartColorBarChar = ' ';

		/// <summary>Below this width a colour bar shows no usable gradient.</summary>
		public const int ChartColorBarMinWidth = 4;

		/// <summary>Character the centre axis is drawn with.</summary>
		public const char ChartCentreAxisChar = '\u2504';

		/// <summary>Colour of the line between a split plot's two halves.</summary>
		public static readonly Color ChartCentreAxisColor = Color.Grey42;

		/// <summary>Horizontal reference line character.</summary>
		public const char ChartReferenceLineChar = '\u2504';

		/// <summary>Vertical reference line character.</summary>
		public const char ChartReferenceVerticalChar = '\u2506';

		/// <summary>Arrow pointing at a value marker.</summary>
		public const char ChartMarkerArrow = '\u25c4';

		/// <summary>Subtitle colour: dimmer than the title it sits under.</summary>
		public static readonly Color ChartSubtitleColor = Color.Grey62;

		/// <summary>Axis title colour.</summary>
		public static readonly Color ChartAxisTitleColor = Color.Grey70;

		/// <summary>Cells between a gauge's label, bar and value.</summary>
		public const int ChartGaugeLabelGap = 1;

		/// <summary>Filled portion of a gauge bar.</summary>
		public const char ChartGaugeFillChar = ' ';

		/// <summary>Unfilled remainder of a gauge bar.</summary>
		public const char ChartGaugeTrackChar = '\u00b7';

		/// <summary>Colour of a gauge's unfilled remainder.</summary>
		public static readonly Color ChartGaugeTrackColor = Color.Grey35;

		/// <summary>Plot character in ascii render mode.</summary>
		public const char ChartAsciiPlotChar = '\u2588';

		/// <summary>Gridline character in the modes that cannot colour a pixel.</summary>
		public const char ChartGridlineChar = '\u00b7';

		/// <summary>
		/// Pixels drawn, then skipped, along a gridline in the pixel render path.
		/// </summary>
		/// <remarks>
		/// The glyph path dots its gridlines by using a dotted character. The pixel
		/// path has no characters to choose from, so it dashes the run instead -
		/// otherwise the same chart draws a solid bar where the other draws a hint.
		/// </remarks>
		public const int ChartGridlineDashRun = 1;

		/// <summary>The gap between dashes along a pixel gridline.</summary>
		public const int ChartGridlineDashGap = 2;

		/// <summary>The widest a command palette gets, with its border.</summary>
		public const int PaletteMaxWidth = 85;

		/// <summary>The tallest a command palette gets, with its border.</summary>
		public const int PaletteMaxHeight = 22;

		/// <summary>The least rows of items a command palette has, so that it does not look squeezed with two.</summary>
		public const int PaletteMinRows = 5;

		/// <summary>Columns left free at each side of a command palette, where there is room.</summary>
		public const int PaletteSideGap = 2;

		/// <summary>The row a command palette starts at.</summary>
		public const int PaletteTop = 1;

		/// <summary>How many chosen items a command palette remembers.</summary>
		public const int PaletteMaxRecent = 10;

		/// <summary>The widest column for the categories in a command palette.</summary>
		public const int PaletteMaxCategoryWidth = 16;

		/// <summary>The most rows a command palette lists. What matches less well than these is better found by typing on.</summary>
		public const int PaletteMaxResults = 500;

		/// <summary>How far the secondary text in a command palette fades into its background.</summary>
		public const double PaletteDimAmount = 0.45;

		/// <summary>The text in the empty box of a command palette.</summary>
		public const string PalettePlaceholder = "Type to search";

		/// <summary>The close button in a border, as wide as <see cref="LayoutDefaults.TitleButtonWidth"/>.</summary>
		public const string CloseButtonLabel = " × ";

		/// <summary>How far the strongest and the weakest part of an accent are apart at least; below it is a gray.</summary>
		public const int PaletteLeastColorful = 60;

		/// <summary>The contrast an accent needs for the matching letters, which are bold and underlined too.</summary>
		public const double PaletteAccentContrast = 3.0;

		/// <summary>How much of the window is in the color of a role under the mouse.</summary>
		public const double HoverRoleMix = 0.55;

		/// <summary>The same for a single cell, such as the thumb of a scrollbar, which takes more to be seen.</summary>
		public const double HoverCellContrast = 2.0;

		/// <summary>How far red, green and blue of a slider thumb under the mouse are from those without it, together.</summary>
		public const int HoverThumbDistance = 120;

		/// <summary>The contrast between what the mouse is over and the same without the mouse.</summary>
		public const double HoverContrast = 1.25;

		/// <summary>The bar at the left of a notification and of a tooltip.</summary>
		public const char AccentBarGlyph = '▌';

		/// <summary>How long the mouse rests before a tooltip shows, in milliseconds.</summary>
		public const int TooltipDelayMs = 500;

		/// <summary>The same when another tooltip was just there, so that a toolbar can be read along.</summary>
		public const int TooltipNextDelayMs = 100;

		/// <summary>How long after a tooltip went the next one counts as following it, in milliseconds.</summary>
		public const int TooltipFollowsMs = 400;

		/// <summary>How much early a timer may be, in milliseconds.</summary>
		public const int TooltipTimerSlackMs = 20;

		/// <summary>The most columns of a tooltip, its edges included.</summary>
		public const int TooltipMaxWidth = 50;

		/// <summary>The fewest columns a tooltip can be held to.</summary>
		public const int TooltipMinWidth = 10;

		/// <summary>A control of more rows than this has its tooltip at the row of the mouse, not at its own edge.</summary>
		public const int TooltipTallControl = 3;

		/// <summary>The contrast between a tooltip and a dark window, when nobody chose its background.</summary>
		public const double TooltipContrast = 1.5;

		/// <summary>The same on a light window, where a gray box looks heavier.</summary>
		public const double TooltipContrastOnLight = 1.28;

		/// <summary>The least contrast between a selection of a generated theme and the window.</summary>
		public const double SelectionContrast = 1.6;

		/// <summary>The least contrast between the empty part of a bar graph and what is behind it.</summary>
		public const double BarGraphTrackContrast = 1.8;
	}
}
