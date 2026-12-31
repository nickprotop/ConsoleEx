# Roadmap

SharpConsoleUI is actively maintained and driven by real use, in our own apps ([ServerHub](https://github.com/nickprotop/ServerHub), [LazyNuGet](https://github.com/nickprotop/lazynuget), [LazyDotIDE](https://github.com/nickprotop/lazydotide), [cxshell](https://github.com/nickprotop/cxshell)) and in the apps of others.

This page says where the library is going. It is not a promise of dates, and an app that works today keeps working: nothing here removes or changes an existing API.

*Last updated: 31 December 2026, version 2.18.0.*

## Recently shipped

From June 2026 up to version 2.17.

**Controls**

- [TreeTableControl](docs/controls/TreeTableControl.md): a tree with columns, with checkboxes that understand nesting
- [HtmlControl](docs/controls/HtmlControl.md): tables with real content in their cells, text selection and copy, readable page colors
- [ChartControl](docs/controls/ChartControl.md): real axes, legends, heatmaps and gauges, in braille, ASCII or blocks
- [TableControl](docs/controls/TableControl.md): wrapped cells and rows of different heights, checkboxes with select all, and drawing that stays fast with 100,000 rows
- [ScrollbarControl](docs/controls/ScrollbarControl.md), [SpinnerControl](docs/controls/SpinnerControl.md) and [SurfaceViewControl](docs/controls/SurfaceViewControl.md), which shows the screen of another app
- A third state for [CheckboxControl](docs/controls/CheckboxControl.md), and tokens in [PromptControl](docs/controls/PromptControl.md)
- [Docking](docs/DOCKING.md) in grids and at the window root

**Mouse and keyboard**

- One place decides what a click, a double click and a drag is, the same on every system
- The mouse pointer can change its shape for each control
- Hover and press colors for buttons
- Key release, for apps and terminals that support it
- On Windows: large pastes, and arrows, pastes and the mouse over SSH

**Tools**

- [cxdbg](tools/cxdbg/README.md): look into a running app and drive it, from the command line
- Running [without a terminal](docs/DEBUGGING.md), for tests and pictures
- [WebHost](Examples/WebHost/README.md): an example that shows an app in a browser
- `dotnet new` [templates](docs/TEMPLATES.md), with a new one for workbench apps

**Under the hood**

- .NET 10, next to .NET 8 and 9
- An idle app stops drawing completely
- A color change can repaint without measuring the layout again
- [Logging](docs/LOGGING.md) in both directions with `Microsoft.Extensions.Logging`

## Next

- **Repaint instead of layout for more properties.** A change that only affects the look should never measure the layout again. Colors, color roles and the enabled state work this way now. What remains are the properties that may or may not change a size, like titles and formats, and those are gone through one by one.
- **Alt+1 to 9 when no window is active.** The keys are ignored then, but they should select a window.
- **Faster key input on Windows.** Reading a key can wait up to 10 ms. Linux and macOS already read without this wait.
- **Ctrl+Q on Windows when the terminal itself is stuck.** If the app hangs while it writes to the terminal, the key that should end it is not read either.

## Later

- **Styling with CSS.** Names, classes and states for controls, windows and the desktop, set from a CSS file that can change while the app runs. A theme becomes a set of variables the file can use. An experiment works; the design is open.
- **CommandPaletteControl.** A palette to search and run commands, with matches that are ranked and highlighted.
- **A list with a virtual data source,** like the table has, for lists too large to keep in memory.
- **Keyboard for desktop portals.** Popups on the desktop should pass keys to the control inside them, so nobody has to do it by hand.
- **The right height for controls inside a portal.** A list that shares a popup with other controls is told it has the whole popup.
- **Scroll to the cursor in nested editors.** When an editor is taller than the scroll panel around it, the panel should follow the cursor.
- **WrapPanel.** A layout that moves items to the next line when there is no room, for toolbars and tags.
- **NumericSpinner, ColorPicker, a property inspector and a diff viewer.**
- **Native plugins.** Plugins loaded from a `.dll` or `.so` while the app runs, for services and themes. Today a plugin is compiled into the app.

## Future

- **Sending cells instead of escape codes.** An app could run on one machine and show in a browser or on another machine, by sending only the cells that changed, and getting keys and mouse back. The far end then doesn't have to guess what the terminal can do. This would be one more driver. SSH into a normal terminal keeps working as it does now.
- **A plugin ecosystem.** Controls and themes made by the community.

---

Do you miss something? [Open a discussion](https://github.com/nickprotop/ConsoleEx/discussions/categories/ideas) or [create an issue](https://github.com/nickprotop/ConsoleEx/issues/new).
