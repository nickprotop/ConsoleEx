# Controls Reference

SharpConsoleUI's built-in controls, what each one is for, and how to write your own.

> **New to SharpConsoleUI?** Start with the [Tutorials](tutorials/README.md) — step-by-step guides that build real apps from scratch.


## Overview

All controls implement the `IWindowControl` interface and can be added to windows. Interactive controls implement additional interfaces like `IInteractiveControl`, `IFocusableControl`, and `IMouseAwareControl`.

### Common Control Properties

All controls support:
- `Name` - Unique identifier for `FindControl<T>(name)` lookups
- `Visible` - Show/hide control
- `Container` - Reference to parent container
- `Tag` - Store custom data
- `Tooltip` - Text that shows while the mouse rests on it, see [Tooltips](#tooltips)
- Layout properties (Width, Margin, Alignment, StickyPosition)
- `Role` / `Outline` - Available on controls implementing `IRoleableControl`. Apply a semantic [Control Role](THEMES.md#control-roles) (Primary, Success, Danger, …) so the control's colors come from the theme's palette instead of being set by hand. `Role.Default` (the default) leaves color resolution unchanged. Most controls implement `IRoleableControl`; a few non-themed ones (Canvas, Image, Video, Html, …) do not and have no `Role`/`Outline`.

### Under the Mouse

What a click would act on lights up under the mouse: a button, a row, a tab, the part of a date, the thumb of a slider
or a scrollbar. It needs no focus, and it goes out when the mouse leaves, when the rows scroll and when the control is
disabled. What is selected stays the stronger one. A disabled control does not light, and neither does a window behind a
dialog.

Nothing has to be set for it. To change it for one control:

```csharp
var choice = Controls.Checkbox("Send a report")
    .WithHoverColors(Color.White, Color.DarkGreen)   // or WithHoverHighlighting(false)
    .Build();
```

`HoverEnabled`, `HoverBackgroundColor` and `HoverForegroundColor` do the same on the control. Four differ: a list has
`HoverHighlightsItems` for the switch, sliders and the scrollbar control have `HoverThumbColor`, and a grid has
`SplitterHoverEnabled` and `SplitterHoverForeground`.

For the whole application there is one switch, in the options the system is created with:

```csharp
var windowSystem = new ConsoleWindowSystem(
    new NetConsoleDriver(RenderMode.Buffer),
    options: new ConsoleWindowSystemOptions(HoverHighlighting: false));
```

It can also be changed while the application runs:

```csharp
windowSystem.Options = windowSystem.Options with { HoverHighlighting = false };
```

The scrollbars inside lists, trees, tables, panels, editors and HTML pages light too. Where the control has a switch for
its rows, the switch is for its scrollbar as well. In panels, editors and HTML pages only the switch of the application
turns it off. Menus and charts are not part of this: there the mouse opens a submenu or shows a value. For the colors of a theme see [Under the mouse](THEMES.md#under-the-mouse).

### Tooltips

Every control built on `BaseControl` has a `Tooltip`. Set it, and it shows when the mouse rests on the control:

```csharp
var save = Controls.Button("Save")
    .WithTooltip("Writes the file to disk  [bold]Ctrl+S[/]")
    .Build();
```

It goes when the mouse moves away, on a key, a click or the wheel, and when the control moves or is gone. Clicks go
through it to what is under it. A disabled control shows it too, so it can say why it is disabled. A control without one
shows that of the nearest container that has one. The terminal control has none.

| Property | Builder | Default | What it does |
|----------|---------|---------|--------------|
| `Tooltip` | `WithTooltip` | `null` | The text, with markup. Long text wraps, `\n` starts a new line |
| `TooltipPlacement` | `WithTooltipPlacement` | `Auto` | `Below`, `Above`, `Right`, `Left` or `Mouse` |
| `TooltipColorRole` | `WithTooltipColorRole` | `Default` | A [color role](THEMES.md#control-roles) of its own, not that of the control |
| `TooltipAccentBar` | `WithTooltipAccentBar` | `null` | Whether a colored bar runs down the left edge. Null does as the application says |
| `TooltipForegroundColor`, `TooltipBackgroundColor` | `WithTooltipColors` | `null` | The text and what is behind it |
| `TooltipAccentColor` | `WithTooltipAccentColor` | `null` | The bar |

With the bar the role colors the bar, without it the whole tooltip. The first that is set wins: the color of the control,
the role, the color of the [theme](THEMES.md#tooltips), one derived from the window.

The placement is the side it takes when there is room. Without room it takes another one, and it never covers its
control. `Auto` is below. In a control of more than three rows, such as a list, it is next to the row of the mouse.

#### A text for each row, cell or tab

`TooltipRequested` asks for the text when the mouse rested. `Part` says what is under it:

```csharp
var files = Controls.List()
    .OnTooltipRequested((_, e) =>
    {
        if (e.Part is ListItem item) e.Text = SizeOf(item);
    })
    .Build();
```

| Control | `Part` | Where the tooltip goes |
|---------|--------|------------------------|
| List, tree | `ListItem`, `TreeNode` | After the text of the row, below without room |
| Table, tree table | `TableHitTestResult` with the zone, the row and the column | Below the cell |
| Tab control | `TabPage` | Below the tab |
| Navigation view | `NavigationItem` | Beside the pane |
| Status bar | `StatusBarItem` | Below or above the item |
| Date picker, calendar open | `DateTime`, also of a day out of the range | Beside the calendar |

`Part` is null on other controls and between the parts. `Text` starts as the `Tooltip` of the control, so a handler sets
only what differs. Null or empty shows none, or that of the container. `Placement` can be set too. It is asked once for a
part, not for every move, on the UI thread.

A `TabPage` also has a `Tooltip` of its own, for when the text is fixed.

The properties can be [bound](BINDING.md) like any other. A tooltip on the screen changes with them:

```csharp
save.Bind(document, d => d.SaveHelp, b => b.Tooltip);
```

For the whole application there are the [tooltip options](CONFIGURATION.md#tooltips).

### Creating Your Own Control

Need something the built-in controls don't cover? There are two ways to build one, and a step-by-step tutorial for each. **Reach for composition first** — it's simpler and covers most cases.

- **Compose existing controls** — wrap a grid, labels, buttons, etc. into a reusable unit. No custom rendering, no `IWindowControl` plumbing. Start here.
  → [Contributor Tutorial 1: Composite Controls](tutorials/contributing/01-composite-controls.md)

- **Write a primitive from scratch** — a control that paints its own cells (a gauge, a badge, a sparkline). You derive from `BaseControl` and override its four abstract/virtual layout members: `ContentWidth`, `GetLogicalContentSize()`, `MeasureDOM(LayoutConstraints) → LayoutSize`, and `PaintDOM(...)`. The tutorial builds a `BadgeControl` end to end.
  → [Contributor Tutorial 2: Adding a Control](tutorials/contributing/02-adding-a-control.md)

Before hand-rolling a primitive, know these two things — they save the most time:

- **Don't parse markup yourself.** The framework already turns `[red]…[/]` tags into colored runs. Host or compose a [`MarkupControl`](controls/MarkupControl.md) for text, or call `SharpConsoleUI.Parsing.MarkupParser` if you paint directly. Writing raw markup strings straight into buffer cells renders the literal `[red]` tags on screen — the tags must be parsed to runs first. See [Markup Syntax](MARKUP_SYNTAX.md).
- **`MeasureDOM` and `PaintDOM` are not on `IWindowControl`.** Both come from the `IDOMPaintable` contract, which `BaseControl` implements — that's why deriving from `BaseControl` is the normal path. See the [Interfaces](#interfaces) section below for the exact signatures.

For the bigger picture of how paints, layout, and the character buffer fit together, see the [DOM Layout System](DOM_LAYOUT_SYSTEM.md) and [Rendering Pipeline](RENDERING_PIPELINE.md).

## Basic Input Controls

Controls for user input and interaction.

| Control | Description | Details |
|---------|-------------|---------|
| **[ButtonControl](controls/ButtonControl.md)** | Clickable button with text | Click events, keyboard/mouse support |
| **[CheckboxControl](controls/CheckboxControl.md)** | Toggle checkbox with label | Checked, unchecked and mixed state, change events |
| **[DatePickerControl](controls/DatePickerControl.md)** | Locale-aware date picker | Segmented editing, calendar popup, min/max dates |
| **[PromptControl](controls/PromptControl.md)** | Text input, single-line or wrapping | Enter key events, optional multiline with grow-to-fit, placeholder, max length, read-only, history, tab completion, atomic tokens |
| **[TimePickerControl](controls/TimePickerControl.md)** | Locale-aware time picker | 12h/24h modes, seconds toggle, min/max times |
| **[MultilineEditControl](controls/MultilineEditControl.md)** | Multi-line text editor | [Syntax highlighting](SYNTAX_HIGHLIGHTING.md) (~64 languages via TextMate grammars, `SyntaxHighlighters.For(...)`), pluggable gutter, find/replace, undo/redo, word wrap |
| **[SliderControl](controls/SliderControl.md)** | Value slider with thumb | Horizontal/vertical, step/large-step, keyboard/mouse drag |
| **[RangeSliderControl](controls/RangeSliderControl.md)** | Dual-thumb range slider | MinRange enforcement, tab to switch thumbs, range events |
| **[FormControl](controls/FormControl.md)** | Labeled-input form | Two-column grid (label \| editor), typed field overloads (text/multiline/checkbox/dropdown/radio/slider), custom `AddField`, sections with collapse, row packing, validation, `GetValues`/`Submit`/`Submitted`, declarative [XML loader](FORM_XML.md) |

## Selection Controls

Controls for selecting items from lists or hierarchies.

| Control | Description | Details |
|---------|-------------|---------|
| **[ListControl](controls/ListControl.md)** | Scrollable list with selection | Single selection, item activation, keyboard navigation |
| **[TableControl](controls/TableControl.md)** | Interactive data grid | Virtual data, sorting, filtering (AND/OR), inline editing, multi-select, cell navigation, scrollbars |
| **[TreeControl](controls/TreeControl.md)** | Hierarchical tree view | Expand/collapse nodes, selection, keyboard navigation |
| **[TreeTableControl](controls/TreeTableControl.md)** | Table whose rows nest | Expandable rows with every table feature, tree-aware sorting, filtering and checkboxes, lazy loading |
| **[DropdownControl](controls/DropdownControl.md)** | Dropdown selection list | Click to expand, keyboard navigation, portal rendering |
| **[RadioControl](controls/RadioControl.md)** | Single-select radio group | Typed `RadioGroup<T>` coordination, `Required`/`AllowDeselect` policies, label wrap, cross-layout grouping |
| **[MenuControl](controls/MenuControl.md)** | Menu bar with dropdowns | Horizontal/vertical menus, submenus, separators, keyboard shortcuts |

## Display Controls

Controls for displaying formatted content.

| Control | Description | Details |
|---------|-------------|---------|
| **[MarkupControl](controls/MarkupControl.md)** | Rich text with markup | Colors, bold, italic, **clickable & keyboard-navigable links** (`[link=url]`); renders Markdown (incl. links) via the [`[markdown]` tag](MARKUP_SYNTAX.md#markdown), optional border/header |
| **[HtmlControl](controls/HtmlControl.md)** | HTML content renderer | Parse & render HTML with images, links, tables, keyboard navigation |
| **[FigletControl](controls/FigletControl.md)** | ASCII art text (Figlet) | Large stylized text, multiple fonts |
| **[ChatTranscriptControl](controls/ChatTranscriptControl.md)** | Agent/chat transcript | Role-tagged messages (User/Assistant/System/Tool/Error), token-by-token streaming, collapsible tool messages, thinking indicator, gradient headers, alpha bubbles |
| **[LogViewerControl](controls/LogViewerControl.md)** | Log message viewer | Auto-scroll, filtering, severity colors |
| **[SpectreRenderableControl](controls/SpectreRenderableControl.md)** | Wrapper for Spectre widgets | Display Tables, Trees, Panels, Charts, etc. |
| **[PanelControl](controls/PanelControl.md)** | Bordered container panel | Hosts child controls; headers, border styles, padding, mouse. For bordered *text*, use [MarkupControl](controls/MarkupControl.md) with `.WithBorder()`. |
| **[RuleControl](controls/RuleControl.md)** | Horizontal rule/separator | Optional title with alignment, colors, border styles; doubles as an inline progress bar (`SetProgress`/`SetIndeterminate`). Backs both `Controls.Rule(title)` and `Controls.Separator()` |
| **[SparklineControl](controls/SparklineControl.md)** | Time-series sparkline graph | Block, braille, or bidirectional modes; borders; titles |
| **[ChartControl](controls/ChartControl.md)** | Full chart: line, area, bar, scatter | Real axes with nice-number ticks, gridlines, legend, split view, gradients by X or value, hover readout, selection, zoom |
| **[LineGraphControl](controls/LineGraphControl.md)** | Multi-series line graph | Braille and ASCII rendering modes, gradients, Y-axis labels, live updates |
| **[BarGraphControl](controls/BarGraphControl.md)** | Horizontal bar graph | Gradient color thresholds, labels, value display |
| **[ProgressBarControl](controls/ProgressBarControl.md)** | Task progress indicator | Determinate fill with percentage, or indeterminate pulsing animation |
| **[SpinnerControl](controls/SpinnerControl.md)** | Animated indeterminate-progress spinner | Preset styles + custom frames, per-frame markup, auto-animates via the animation manager. Also available as the inline `[spinner]` markup tag. |

## Drawing Controls

Controls for custom graphics and free-form drawing.

| Control | Description | Details |
|---------|-------------|---------|
| **[CanvasControl](controls/CanvasControl.md)** | Free-form drawing surface | 30+ cell primitives plus `PixelSurface` for pixel art at double vertical resolution, retained & immediate modes, thread-safe async painting |
| **[ImageControl](controls/ImageControl.md)** | Image display with Kitty graphics | Full-resolution via Kitty/WezTerm/Ghostty with half-block fallback; PNG/JPEG/BMP/GIF/TGA; async loading |
| **[VideoControl](controls/VideoControl.md)** | Terminal video player | Kitty graphics + half-block/ASCII/braille fallbacks (auto-detected); FFmpeg decode; overlay bar; dynamic resize; looping |
| **[SurfaceViewControl](controls/SurfaceViewControl.md)** | Another app's screen, as cells | Shows a cell grid from a diagnostics socket, a remote host or a recording; scrolls a viewport over it; reports the surface cell a click landed on |

## Layout Controls

Controls for organizing other controls.

For laying out a window itself - edges, a scrolling body, and replacing the root layout -
see [Window layout](WINDOW_LAYOUT.md) and [Docking](DOCKING.md).

| Control | Description | Details |
|---------|-------------|---------|
| **ColumnContainer** | Vertical stack container | Stack controls vertically, padding, alignment |
| **[ScrollablePanelControl](controls/ScrollablePanelControl.md)** | Scrollable content area | Vertical scrolling, contains multiple controls |
| **[ScrollbarControl](controls/ScrollbarControl.md)** | Standalone scrollbar | Decoupled from any single view; `ValueChanged`/`UserValueChanged` let one bar drive several views (e.g. a side-by-side diff) with no echo |
| **[HorizontalGridControl](controls/HorizontalGridControl.md)** | Multi-column layout | Variable-width columns, alignment, splitters |
| **[GridControl](controls/GridControl.md)** | WinUI-style 2D grid | Fixed/Auto/Star rows & columns, row/col spans, gaps, per-cell styling, any control per cell, [docked edges](controls/GridControl.md#docking) outside the tracks |
| **[FlowControl](controls/FlowControl.md)** | Renders a flow inline in a region | Embeds `Flow.Run`/`Flow.Wizard` in a pane (vs. a modal); idle/done placeholder; normal focus scope |
| **[WizardControl](controls/WizardControl.md)** | Runs a multi-step wizard inline | A `FlowControl` preconfigured for wizards, so the feature is findable by name; `wizard.Run(Flow.Wizard<T>()...)`; inline, not modal |
| **[HorizontalSplitterControl](controls/HorizontalSplitterControl.md)** | Draggable horizontal divider | Resizes the control above against the one below; mouse drag + Up/Down (Shift for 5-row jumps), min-height floors, `SplitterMoved` |
| **SplitterControl** | Vertical column divider | Internal to [HorizontalGridControl](controls/HorizontalGridControl.md) — created by `AddSplitter`/`AddSplitterBefore`. For grid splitters use [GridControl](controls/GridControl.md#splitters) |
| **[TabControl](controls/TabControl.md)** | Multi-page tab container | Tab headers, keyboard/mouse switching, state preservation |
| **[CollapsiblePanel](controls/CollapsiblePanel.md)** | Click-to-expand container | Borderless/bordered header, markup title, custom icons, MaxContentHeight, IControlHost. Can also serve as a plain, non-collapsible panel hosting any control via `.NonCollapsible()` / `.HideHeader()` |
| **[NavigationView](controls/NavigationView.md)** | Sidebar navigation + content area | WinUI-inspired nav pane, responsive display modes (Expanded/Compact/Minimal), content factories, gradient-transparent |
| **[ToolbarControl](controls/ToolbarControl.md)** | Horizontal button toolbar | Auto-height, wrapping, separator lines, content padding, Tab navigation |
| **[StatusBarControl](controls/StatusBarControl.md)** | Three-zone status bar | Left/center/right zones, clickable items, shortcut hints, above line separator |
| **SeparatorControl** | Vertical separator line | Non-interactive single vertical line (`Controls.VerticalSeparator()`); placed automatically by ToolbarControl and NavigationView. Documented in [RuleControl](controls/RuleControl.md#vertical-separators-separatorcontrol) |
| **[CommandPalette](controls/CommandPalette.md)** | Find a command and run it | Ranked matches with the letters highlighted, sources behind a prefix, background loading, recent items, live preview; on the desktop or in a window |
| **PortalContentContainer** | Portal overlay container | Host child controls in [portal overlays](PORTAL_SYSTEM.md), mouse/keyboard routing, focus tracking |

## Utility Controls

Special-purpose controls.

| Control | Description | Details |
|---------|-------------|---------|
| **[TerminalControl](controls/TerminalControl.md)** | PTY-backed terminal emulator | Full xterm-256color, keyboard/mouse passthrough, auto-resize. **Linux only.** |

## Interfaces

Controls implement these interfaces based on their capabilities:

### IWindowControl (Base Interface)

All controls implement this interface. It defines identity, layout, and sizing — **not** painting (see the note below):

```csharp
public interface IWindowControl : IDisposable
{
    // Identity
    IContainer? Container { get; set; }
    string? Name { get; set; }
    object? Tag { get; set; }
    bool Visible { get; set; }

    // Layout & sizing
    int? ContentWidth { get; }                    // intrinsic width of the content, or null
    HorizontalAlignment HorizontalAlignment { get; set; }
    VerticalAlignment VerticalAlignment { get; set; }
    Margin Margin { get; set; }
    StickyPosition StickyPosition { get; set; }
    int? Width { get; set; }
    int? Height { get; set; }
    int ActualX { get; }                          // where it was last rendered
    int ActualY { get; }
    int ActualWidth { get; }
    int ActualHeight { get; }

    // Intrinsic content size — returns System.Drawing.Size
    Size GetLogicalContentSize();

    // Invalidation (Repaint vs Relayout)
    void Invalidate(Invalidation work);
    void Invalidate();                            // default impl → Invalidate(Relayout)
    void Invalidate(bool redrawAll);              // default impl → Relayout / Repaint
}
```

> **Where are measure and paint?** `IWindowControl` has neither. Both come from the
> `IDOMPaintable` contract (`SharpConsoleUI/Layout/IDOMPaintable.cs`), which `BaseControl`
> implements and re-declares as abstract members you override:
> ```csharp
> public interface IDOMPaintable
> {
>     LayoutSize MeasureDOM(LayoutConstraints constraints);
>     void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect,
>                   Color defaultForeground, Color defaultBackground);
> }
> ```
> (`IDOMMeasurable` declares `MeasureDOM` alone, for controls that measure but don't paint.)
> This is why the normal way to write a custom primitive is to **derive from `BaseControl`**
> and override `MeasureDOM` and `PaintDOM` — see
> [Creating Your Own Control](#creating-your-own-control) and
> [Contributor Tutorial 2](tutorials/contributing/02-adding-a-control.md).
>
> **Namespaces:** `IWindowControl`, `IContainer`, `Margin`, `StickyPosition`, `BaseControl` →
> `SharpConsoleUI.Controls`; `HorizontalAlignment`, `VerticalAlignment`, `CharacterBuffer`,
> `LayoutRect`, `LayoutSize`, `LayoutConstraints`, `IDOMPaintable`, `IDOMMeasurable` →
> `SharpConsoleUI.Layout`; `Invalidation`, `Color` → `SharpConsoleUI`;
> `MarkupParser` → `SharpConsoleUI.Parsing`; **`Size` is `System.Drawing.Size`** (not a
> SharpConsoleUI type).

### IInteractiveControl

Controls that handle keyboard input:

```csharp
public interface IInteractiveControl : IWindowControl
{
    bool IsEnabled { get; set; }
    bool ProcessKey(KeyEventArgs e);
}
```

Implemented by: Button, Checkbox, Prompt, MultilineEdit, List, Tree, Table, Dropdown, Menu, Canvas, Grid

### IFocusableControl

Controls that can receive keyboard focus:

```csharp
public interface IFocusableControl : IInteractiveControl
{
    bool HasFocus { get; }
    bool CanReceiveFocus { get; }
    event EventHandler? GotFocus;
    event EventHandler? LostFocus;
    void SetFocus();
}
```

Implemented by: Button, Checkbox, Prompt, MultilineEdit, List, Tree, Table, Dropdown, Canvas, Grid

### IMouseAwareControl

Controls that handle mouse events:

```csharp
public interface IMouseAwareControl : IWindowControl
{
    bool WantsMouseEvents { get; }
    bool CanFocusWithMouse { get; }
    event EventHandler<MouseEventArgs>? MouseClick;
    event EventHandler<MouseEventArgs>? MouseEnter;
    event EventHandler<MouseEventArgs>? MouseLeave;
    event EventHandler<MouseEventArgs>? MouseMove;
    bool ProcessMouseEvent(MouseEventArgs args);
}
```

Implemented by: Button, List, Tree, Table, Dropdown, Menu, Toolbar, ScrollablePanel, Canvas, Grid

### IContainer

The container surface used by child controls for rendering — colors, dirty tracking, and invalidation. It is *not* a child-mutation API; for that, see `IControlHost` below.

```csharp
public interface IContainer
{
    Color BackgroundColor { get; set; }
    Color ForegroundColor { get; set; }
    ConsoleWindowSystem? GetConsoleWindowSystem { get; }
    void Invalidate(Invalidation work, IWindowControl? callerControl = null);
    int? GetVisibleHeightForControl(IWindowControl control);
}
```

Implemented by: ColumnContainer, ScrollablePanelControl, HorizontalGridControl, GridControl, NavigationView, Window, and other containers.

### IControlHost

Capability interface for containers whose children are a flat list of `IWindowControl`. Lets you add, remove, clear, and enumerate children without binding to a concrete container type.

```csharp
public interface IControlHost
{
    void AddControl(IWindowControl control);
    void RemoveControl(IWindowControl control);
    void ClearControls();
    IReadOnlyList<IWindowControl> Children { get; }
}
```

Implemented by: `ScrollablePanelControl`, `ColumnContainer`, `CollapsiblePanel`, `GridControl`, `Window`.

Not implemented by `TabControl` (tabs are title-keyed pages), `MenuControl` (children are `MenuItem`, not `IWindowControl`), `ToolbarControl`, or `NavigationView` — their child models are not a flat `IWindowControl` list, so forcing the contract would mean throwing `NotSupportedException`.

```csharp
// Write once against the capability, reuse anywhere.
void PopulateForm(IControlHost host)
{
    host.AddControl(Controls.Label("Name:"));
    host.AddControl(Controls.Prompt().Build());
}

PopulateForm(scrollablePanel);
PopulateForm(column);
PopulateForm(window);
```

`ColumnContainer` and `Window` keep their existing native names (`AddContent`/`Contents` on `ColumnContainer`; `RemoveContent`/`GetControls()` on `Window`); the `IControlHost` members are implemented via explicit interface forwarding so the public APIs are unchanged.

`ColumnContainer.RemoveContent` **disposes** the control it removes, which is
what you want when it is going away for good. To take a control out and put it
back later — swapping pages in and out of one slot, say — use `DetachContent`
instead: same removal, no disposal, so the control is still usable afterwards.
Removing a page with `RemoveContent` and re-adding it later gives you a disposed
control that renders blank.

**Disposing a container disposes the controls inside it**, all the way down, and
closing a window does the same. A control you want to keep has to be taken out
first.

## Quick Reference

### Creating Controls

```csharp
// Using builders (recommended)
var button = Controls.Button("Click Me")
    .WithWidth(20)
    .OnClick((s, e, w) => { })
    .Build();

// Using constructors
var button = new ButtonControl
{
    Text = "Click Me",
    Width = 20
};
button.Click += (s, e) => { };

// Using static helpers
var label = Controls.Label("Simple text");
var header = Controls.Header("Title");

// Canvas control
var canvas = new CanvasControl(80, 24);
```

### Adding to Windows

```csharp
window.AddControl(control);
```

### Finding Controls by Name

```csharp
// Name a control
window.AddControl(
    Controls.Prompt("Name:")
        .WithName("nameInput")
        .Build()
);

// Find it later
var input = window.FindControl<PromptControl>("nameInput");
if (input != null)
{
    string text = input.Text;
}
```

### Common Patterns

#### Input Form

```csharp
window.AddControl(Controls.Header("Contact Form"));
window.AddControl(Controls.Prompt("Name:").WithName("name").Build());
window.AddControl(Controls.Prompt("Email:").WithName("email").Build());
window.AddControl(Controls.Button("Submit")
    .OnClick((s, e, w) =>
    {
        var name = w.FindControl<PromptControl>("name")?.Input;
        var email = w.FindControl<PromptControl>("email")?.Input;
        // Process form...
    })
    .Build());
```

#### Data Display

```csharp
var list = Controls.List()
    .AddItem("Item 1")
    .AddItem("Item 2")
    .AddItem("Item 3")
    .OnItemActivated((s, item, w) =>
    {
        windowSystem.NotificationStateService.ShowNotification(
            "Selected", item.Text, NotificationSeverity.Info);
    })
    .Build();

window.AddControl(list);
```

#### Layout

```csharp
var grid = Controls.HorizontalGrid()
    .WithAlignment(HorizontalAlignment.Stretch)
    .Column(col => col.Add(Controls.Label("Left")))
    .Column(col => col.Add(Controls.Label("Center")))
    .Column(col => col.Add(Controls.Label("Right")))
    .Build();

window.AddControl(grid);
```

## Next Steps

Browse detailed documentation for specific controls:

### Essential Controls
- [ButtonControl](controls/ButtonControl.md) - Interactive buttons
- [PromptControl](controls/PromptControl.md) - Text input
- [ListControl](controls/ListControl.md) - Item lists
- [MarkupControl](controls/MarkupControl.md) - Formatted text

### Input Controls
- [DatePickerControl](controls/DatePickerControl.md) - Date picker with calendar popup
- [TimePickerControl](controls/TimePickerControl.md) - Time picker with 12h/24h modes

### Layout & Status Controls
- [ToolbarControl](controls/ToolbarControl.md) - Horizontal button toolbar with wrapping
- [StatusBarControl](controls/StatusBarControl.md) - Three-zone status bar with clickable items

### Advanced Controls
- [TableControl](controls/TableControl.md) - Interactive data grid with virtual data
- [TreeTableControl](controls/TreeTableControl.md) - Table whose rows nest, with tree-aware sorting, filtering and checkboxes
- [TabControl](controls/TabControl.md) - Multi-page tab container
- [CollapsiblePanel](controls/CollapsiblePanel.md) - Click-to-expand container for progressive disclosure
- [NavigationView](controls/NavigationView.md) - Sidebar navigation with content area
- [CanvasControl](controls/CanvasControl.md) - Free-form drawing surface
- [TerminalControl](controls/TerminalControl.md) - Embedded PTY terminal (Linux)

### Cross-Cutting Features
- [Syntax Highlighting](SYNTAX_HIGHLIGHTING.md) - ~64 languages via TextMate grammars, themed by your app, used by MultilineEditControl and Markdown code blocks
- [Markup Syntax](MARKUP_SYNTAX.md) - Colors, decorations, spinners, and the `[markdown]` tag

---

[Back to Main Documentation](https://nickprotop.github.io/ConsoleEx/)
