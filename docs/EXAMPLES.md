# SharpConsoleUI Examples

This document provides an overview of all example applications demonstrating SharpConsoleUI capabilities.

## Videos

<p align="center">
  <a href="https://www.youtube.com/watch?v=DXEQlOmgL84"><img src="images/showcase.webp" alt="Most people think terminals are just for text. Then the apps appear: a map of books, a game, a desktop. One .NET library." width="800"></a><br>
  <strong><a href="https://www.youtube.com/watch?v=DXEQlOmgL84">Watch: every app in this video is one .NET library</a></strong><br>
  Books, games, files, coding agents and a desktop over SSH, all built with SharpConsoleUI. One minute.
</p>

| | |
|:---:|:---:|
| [![cxshell — a desktop in the terminal](https://img.youtube.com/vi/LOH_yuFBHss/mqdefault.jpg)](https://www.youtube.com/watch?v=LOH_yuFBHss)<br>**[cxshell — a desktop in the terminal](https://www.youtube.com/watch?v=LOH_yuFBHss)**<br>A full desktop environment: Start menu, taskbar, app manager, and other TUI applications running live inside its windows. | [![DemoApp showcase](https://img.youtube.com/vi/Oz8Yo50GfOs/mqdefault.jpg)](https://www.youtube.com/watch?v=Oz8Yo50GfOs)<br>**[DemoApp showcase](https://www.youtube.com/watch?v=Oz8Yo50GfOs)**<br>A tour of the bundled DemoApp — windows, controls, markup, compositor effects and dialogs. |
| [![Chronicle Workbench](https://img.youtube.com/vi/4jStrJD_EFU/mqdefault.jpg)](https://www.youtube.com/watch?v=4jStrJD_EFU)<br>**[Cratis Chronicle Workbench](https://www.youtube.com/watch?v=4jStrJD_EFU)**<br>A third-party product built on SharpConsoleUI — live event-store browsing for the [Chronicle](https://github.com/Cratis/Chronicle) platform. | [![SharpConsoleUI examples](https://img.youtube.com/vi/sl5C9jrJknM/mqdefault.jpg)](https://www.youtube.com/watch?v=sl5C9jrJknM)<br>**[Examples in action](https://www.youtube.com/watch?v=sl5C9jrJknM)**<br>The original walkthrough of the example projects. |

## Quick Start

Run any example with:
```bash
dotnet run --project Examples/<ExampleName>
```

---

## Real-World Applications

Production applications built with SharpConsoleUI.

### cxagent
A terminal AI coding agent — say what you want, watch it work.

![cxagent](images/examples/cxagent-session.png)

**Project:** [github.com/nickprotop/cxagent](https://github.com/nickprotop/cxagent)

Give it a goal in plain language and it reads your files, works out what to change, and changes them — in one context, with the real bytes in front of it. Anything outside the working folder asks permission first. Bring your own model: Ollama, any OpenAI-compatible endpoint, or Anthropic.

**Key Features:**
- Single-agent loop with permission-gated file, shell and HTTP tools
- Sub-agents (explore, review, test, planner) that report back into the parent transcript
- Live session panel: turns, tool calls, per-model and per-agent token accounting, git state
- Built-in diff view for uncommitted and untracked changes
- Usage stats broken down by project, model, agent type, and what filled the context
- MCP tool support and loadable skills

**SharpConsoleUI features on show:**
- A transcript of collapsible tool-call rows (`expand…`) beside a sticky live status panel
- Modal permission prompts with `Allow once` / `Always allow` / `Deny` buttons over the running transcript
- Markdown rendered inline in the transcript — headings, bullet lists, tables and syntax-colored code
- `FigletControl` banner, horizontal bar charts, and a status bar carrying live context percentage

| Permission prompt | Diff view | Usage stats |
|-------------------|-----------|-------------|
| ![Permission](images/examples/cxagent-permission.png) | ![Diff](images/examples/cxagent-diff.png) | ![Stats](images/examples/cxagent-stats.png) |

---

### cxshell
A complete desktop environment, running in a terminal.

![cxshell desktop](images/examples/cxshell-desktop.png)

**Project:** [github.com/nickprotop/cxshell](https://github.com/nickprotop/cxshell)

A Start menu, taskbar, system tray and movable windows, with an app manager that installs and updates terminal applications. Other TUI apps run *inside* its windows — the screenshot above has LazyDotIDE, cxtop and cxgpu each hosted in their own draggable window, live at the same time. Made for SSH: a real desktop on a remote machine without a single pixel of X11.

**Key Features:**
- Start menu, taskbar with window list, system tray with clock, network and battery
- App Manager: catalog-based install, update detection, sandboxed builds, script installers
- Built-in apps for files, settings and a terminal
- Multi-page settings dialog (colors, background, keyboard, mouse, tray, network)
- Runs over SSH; no browser, no X11

**SharpConsoleUI features on show:**
- The window manager itself: overlapping windows with drag, resize, minimize, maximize and z-order
- `TerminalControl` hosting full external TUI applications inside a window, each with its own PTY
- Independent async render loops per window — several live monitors updating at once without blocking each other
- Portal flyouts for the Start menu and tray, and modal dialogs over the running desktop

| Desktop with hosted apps | App Manager |
|--------------------------|-------------|
| ![Desktop](images/examples/cxshell-desktop.png) | ![App Manager](images/examples/cxshell-appmanager.png) |

---

### cxnet
Real-time network throughput monitor for the terminal.

![cxnet demo](images/examples/cxnet-demo.webp)

**Project:** [github.com/nickprotop/cxnet](https://github.com/nickprotop/cxnet)

Live download/upload throughput rendered as Braille waveforms, with session peaks, daily totals, per-interface selection, and a border that pulses with your transfer speed — over an alpha-blended, animated desktop background.

**SharpConsoleUI features on show:**
- Overlapping windows with a real compositor and a per-cell alpha-blended desktop background (the Matrix rain shows *through* the translucent monitor window)
- Bordered pop-over pickers (portals) for themes, connections, and interfaces
- A per-interface `TableControl` with columns, separators, and a scrollbar
- A live sparkline/waveform driven by an async per-window render loop

![cxnet still](images/examples/cxnet-hero.png)

---

### cxgpu
Multi-vendor GPU monitor for the terminal — NVIDIA and AMD in one view.

![cxgpu Overview](images/examples/cxgpu-overview.png)

**Project:** [github.com/nickprotop/cxgpu](https://github.com/nickprotop/cxgpu)

Live gauges and Braille sparkline history for utilization, memory, temperature, power and fan; a fleet dashboard for multi-GPU boxes; and a per-process tree with signal actions. Each backend declares what it can measure, so unsupported metrics are omitted rather than faked as zero.

**Key Features:**
- NVIDIA (`nvidia-smi`) and AMD (sysfs/hwmon, `amd-smi`/`rocm-smi`) side by side, each through its own backend
- Overview with gauges, sparkline history, a vitals line, and a full device spec-sheet
- Fleet dashboard with aggregate totals plus a hero panel per GPU
- Process tree with GPU filter, sorting, per-process engine usage, SIGTERM/SIGKILL
- Throttle detection, threshold alerts, session stats, and Prometheus `/metrics`
- `--demo[=N]` simulates up to 9 GPUs — no hardware required

**SharpConsoleUI features on show:**
- `BarGraphControl` gauges and Braille sparkline history driven by an async per-window render loop
- `TreeControl` with expandable rows for per-process detail, plus a filter/sort toolbar
- A responsive panel grid that reflows side-by-side or stacked with terminal width
- Toasts, a status-bar badge, and a portal flyout for alert history
- A paged settings dialog (F9) and a keyboard help overlay

| Overview | Fleet Dashboard | Processes |
|----------|-----------------|-----------|
| ![Overview](images/examples/cxgpu-overview.png) | ![Dashboard](images/examples/cxgpu-dashboard.png) | ![Processes](images/examples/cxgpu-processes.png) |

---

### cxtop
htop/btop-inspired system monitor for the terminal.

![cxtop](images/examples/cxtop-screenshot.png)

**Project:** [github.com/nickprotop/cxtop](https://github.com/nickprotop/cxtop)

Live CPU, memory, network and storage metrics with a hardware identity dashboard, sparkline history, and a sortable process list with per-process actions. Cross-platform.

**SharpConsoleUI features on show:**
- Tabbed views (Processes, Memory, CPU, Network, Storage) over a shared header of live gauges
- A sortable, mouse-selectable process table with a detail pane beside it
- Sparkline history driven by an async per-window render loop
- Double-click actions and a status bar carrying live system totals

---

### cxbooks
Search your books and documents, and see where in each book the words are.

![cxbooks search](images/examples/cxbooks-search.png)

**Project:** [github.com/nickprotop/cxbooks](https://github.com/nickprotop/cxbooks)

Point it at your folders and it reads every PDF, EPUB, Word document, web page and text file into a [LeanCorpus](https://github.com/jordansrowles/LeanCorpus) index, one document a page. From then on a word takes milliseconds, and searching works while it is still reading.

**Key Features:**
- A bar for each book, from its first page to its last, with the page at the peak open beside it
- A map of the library: books with alike words are near each other, and a search lights them up
- An X-ray of one book: the people of a novel or the subjects of a textbook, and the pages they are on
- Accents and capitals never matter, in Greek as in English
- Reads in the background and continues where it stopped

**SharpConsoleUI features on show:**
- `PixelSurface` on a `CanvasControl` for everything on the four screens: covers, bars, glowing stars and text over them
- An options dialog with a `NavigationView` rail, `RadioControl`, `SliderControl` and `CheckboxControl`, and the built-in folder picker
- One theme derived with `Theme.From` that dresses the dialogs and the folder picker
- Results and covers marshalled from background work with `EnqueueOnUIThread`, so the screen never waits
- Tests that use the whole application through the `HeadlessConsoleDriver`

| Search | Map | X-ray |
|--------|-----|-------|
| ![Search](images/examples/cxbooks-search.png) | ![Map](images/examples/cxbooks-map.png) | ![X-ray](images/examples/cxbooks-xray.png) |

---

### CXFiles
Explorer-style terminal file manager.

![CXFiles](images/examples/cxfiles-screenshot.png)

**Project:** [github.com/nickprotop/cxfiles](https://github.com/nickprotop/cxfiles)

Three-pane layout with a folder tree, file list and detail panel, plus tabs, image preview through the Kitty graphics protocol, a properties dialog and trash support.

**SharpConsoleUI features on show:**
- `TreeControl` folder tree beside a `TableControl` file list, split by draggable splitters
- Tabs for multiple locations open at once
- Inline image preview via the Kitty graphics protocol
- Modal properties and confirmation dialogs

---

### CXPost
Terminal email client.

![CXPost](images/examples/cxpost-dashboard.png)

**Project:** [github.com/nickprotop/cxpost](https://github.com/nickprotop/cxpost)

Multi-account IMAP/SMTP with conversation threading, HTML message rendering, attachment handling and an offline cache.

**SharpConsoleUI features on show:**
- Threaded conversation view built on `TreeControl`, beside a scrollable message pane
- HTML email rendered into terminal cells
- Multi-account switching through portal flyouts
- Compose and attachment dialogs over the running mailbox

---

### ServerHub
Production-ready Linux server control panel.

![ServerHub Dashboard](images/examples/serverhub-main.png)

**Project:** [github.com/nickprotop/ServerHub](https://github.com/nickprotop/ServerHub)

Terminal-based control panel for Linux servers and homelabs with 14 bundled widgets for monitoring CPU, memory, disk, network, Docker containers, systemd services, and more.

**Key Features:**
- Real-time system monitoring dashboard
- Widget-based architecture with 14 built-in widgets
- Network traffic visualization with historical trends
- Widget browser with search and filtering
- Custom widget support (any language)
- Context-aware actions system

**SharpConsoleUI features on show:**
- `SparklineControl` and `LineGraphControl` history across the monitoring widgets
- A widget grid that reflows with terminal width, each widget its own composed panel
- Modal dialogs throughout, for widget config, actions and confirmations
- `PromptControl` and `DropdownControl` inputs in the widget browser's search and filters
- Live metric polling on an async window thread, with toast notifications for threshold alerts

| Main Dashboard | Network Traffic | Widget Browser |
|----------------|-----------------|----------------|
| ![Main](images/examples/serverhub-main.png) | ![Network](images/examples/serverhub-network.png) | ![Widgets](images/examples/serverhub-widgets.png) |

---

### LazyNuGet
A lazygit-inspired terminal UI for managing NuGet packages across .NET solutions.

![LazyNuGet Dashboard](images/examples/lazynuget-dashboard.png)

**Project:** [github.com/nickprotop/lazynuget](https://github.com/nickprotop/lazynuget)

Keyboard-driven TUI for browsing projects, checking for updates, installing/removing/updating packages, searching NuGet.org, and managing multiple package sources. Cross-platform (Windows, Linux, macOS).

**Key Features:**
- Interactive dashboard with project and package browsing
- NuGet.org search with package details and dependency trees
- Update strategies (latest stable, latest including prerelease, by constraint)
- Multi-source support with credential management
- CPM (Central Package Management) migration wizard
- Operation history with undo support

**SharpConsoleUI features on show:**
- `TabControl` views over a `ScrollablePanelControl` package list, with a `ToolbarControl` and a status bar
- `DropdownControl` pickers for sources and update strategies, in portal flyouts
- Modal dialogs (`AsModal`) for confirmations and the CPM wizard, plus the built-in folder picker
- Toast notifications and a `ProgressBarControl` for restore/update operations
- A long-running package scan on an async window thread, leaving the UI responsive

| Dashboard | Search NuGet.org | Dependency Tree |
|-----------|-----------------|-----------------|
| ![Dashboard](images/examples/lazynuget-dashboard.png) | ![Search](images/examples/lazynuget-search.png) | ![Deps](images/examples/lazynuget-deps.png) |

---

### LazyDotIDE
A lightweight console-based .NET IDE with LSP IntelliSense.

![LazyDotIDE Editor](images/examples/lazydotide-editor.png)

**Project:** [github.com/nickprotop/lazydotide](https://github.com/nickprotop/lazydotide)

Console-based .NET IDE with LSP-powered IntelliSense, built-in terminal, and git integration. Works over SSH, in containers, anywhere you have a console.

**Key Features:**
- LSP IntelliSense with code completion and diagnostics
- Built-in terminal emulator (PTY-based)
- Git integration with commit dialog and change tracking
- Multi-file editing with tab navigation
- Works over SSH and in containers

**SharpConsoleUI features on show:**
- `MultilineEditControl` driven by `ISyntaxHighlighter` implementations — the framework's syntax-highlighting seam
- `TerminalControl`, the PTY-backed terminal emulator, hosted as a panel inside the IDE
- `TreeControl` file explorer beside the editor, split by draggable `SplitterControl`s
- LSP completion surfaced through portal overlays; `TabControl` for open files
- Modal git dialogs (commit, discard-confirm) over the running editor

| Editor + IntelliSense | Git Integration |
|----------------------|-----------------|
| ![IntelliSense](images/examples/lazydotide-intellisense.png) | ![Git](images/examples/lazydotide-git.png) |

---

## Showcase Examples

The best visual demonstrations of SharpConsoleUI capabilities, ordered by impact.

### WebHost — a terminal UI in a browser, with no terminal

![DemoApp running in a browser](images/examples/webhost-browser.png)

```bash
dotnet run --project Examples/WebHost     # then http://127.0.0.1:5088
```

That screenshot is a **web browser**. The application inside it is DemoApp —
[the same one below](#demoapp), unmodified — running on `HeadlessConsoleDriver` with no
terminal anywhere. Each frame is rendered to PNG and served over HTTP; clicks and keystrokes
go back through the same input dispatch a real keypress takes.

Both windows in the shot were opened by clicking in the browser. Window management, focus,
hit-testing and the taskbar all behave exactly as they do on a tty, because they are the
same code reaching the same decisions — only the final surface changed.

**Key Features:**
- DemoApp is not adapted: the host calls the same two methods `DemoApp.Main` calls
- The web layer reaches the application **only** through its diagnostics socket, so it would
  work unchanged against an app in another process that someone else started
- Browser clicks translated to cell coordinates, keys to tmux notation (`Down`, `C-c`, `S-Tab`)
- The browser window can resize the application, which a real terminal driver cannot allow
- Unchanged frames cost ~29 bytes instead of 34 KB, so polling an idle UI is nearly free

**Loopback only.** It grants full control of the application, not a read-only view. See the
[example's README](../Examples/WebHost/README.md) and
[Drivers](DRIVERS.md) for the driver story behind it.

### DemoApp
The flagship demo — every control in the library, in windows you can open at once.

![DemoApp](images/examples/demoapp-windows-live.png)

Nine windows at once, every one of them live: a FIGlet clock ticking, a 10,000-row
virtual DataGrid, braille system charts redrawing four feeds, the markup reference,
and a resizable grid dashboard — composited over a gradient desktop with a taskbar
along the bottom. Nothing here is a mock-up or a still; it is one frame of the running
application.

```bash
dotnet run --project Examples/DemoApp
```

**Key Features:**
- Six independent windows running simultaneously (Terminal, Canvas, DataGrid, System Info, Image Viewer, and the launcher)
- `TerminalControl` with PTY-backed shell
- `CanvasControl` with interactive starfield and plasma effects
- `TableControl` (DataGrid) with 10,000 virtual rows, sorting, filtering, and cell editing
- `ImageControl` rendering images directly in the terminal
- Full markup syntax showcase with colors, decorations, and gradients
- **Markdown** page — the `[markdown]` tag rendering headings, lists, tables, blockquotes, and syntax-highlighted code blocks as native markup
- **IDE Layout** page — `MultilineEditControl` with syntax highlighting (`SyntaxHighlighters.For("csharp")` / `"markdown"`)
- Async window threads with `CancellationToken`
- Theme switching and window taskbar navigation

**Controls:** Ctrl+O to open demo windows, Alt+1-6 to switch

| Launcher & Demo Windows | Markup, Gradients & International Text | File Explorer, DataGrid & Package Manager | NavigationView Launcher |
|-------------------------|----------------------------------------|--------------------------------------------|-------------------------|
| ![DemoApp](images/examples/demoapp.png) | ![Markup Demo](images/examples/demoapp-markup.png) | ![Windows Demo](images/examples/demoapp-windows.png) | ![NavigationView](images/examples/demoapp-navigationview.png) |

---

### NavigationViewDemo
Full-screen desktop-style application using the NavigationView pattern — the same sidebar + content layout found in native GUI frameworks like WinUI, GTK, and Qt.

![NavigationViewDemo Dashboard](images/examples/navigationviewdemo-dashboard.png)

```bash
dotnet run --project Examples/NavigationViewDemo
```

This example demonstrates that SharpConsoleUI applications aren't limited to traditional terminal utilities. The NavigationView pattern produces applications that look and behave like native desktop software — with a navigation sidebar, content switching, gradient backgrounds, and rich interactive controls — the only difference is that every pixel is a character cell rendered in the terminal.

**Key Features:**
- Full-screen borderless window with diagonal gradient background
- **Responsive NavigationView** with WinUI-inspired display modes (Expanded, Compact, Minimal)
- NavigationView with collapsible header groups and content switching
- 9 content pages: Dashboard, Getting Started, Buttons & Inputs, Lists & Trees, Data Visualization, Layout, Colors & Gradients, Typography, About
- Interactive controls: progress bars, sparklines, bar graphs, checkboxes, buttons, lists, trees, text input
- Keyboard-driven navigation (Tab, arrows, Enter) and mouse support
- Works on Windows, Linux, and macOS — anywhere you have a terminal

#### Responsive Navigation

The NavigationView automatically adapts to the terminal width — full nav pane at wide sizes, icon-only with hamburger at medium, and hidden with overlay at narrow:

![Responsive NavigationView](images/examples/navigationviewdemo-responsive.gif)

![Side-by-side with native desktop apps](images/examples/navigationviewdemo-desktop.png)
*The same NavigationView pattern used by GNOME Settings, rendered entirely in the terminal.*

| Dashboard | Typography |
|-----------|------------|
| ![Dashboard](images/examples/navigationviewdemo-dashboard.png) | ![Typography](images/examples/navigationviewdemo-typography.png) |

---

### CanvasDemo
Three animated windows showcasing the `CanvasControl` drawing surface with real-time graphics.

![Canvas Demo](images/examples/canvasdemo.png)

```bash
dotnet run --project Examples/CanvasDemo
```

**Key Features:**
- **Starfield:** 120 stars in 3 parallax layers with particle bursts on click
- **Plasma:** Per-cell HSV sine plasma with expanding ripple effects on click, combined retained + event-driven painting
- **Geometry:** Rotating polygon, orbiting triangle, pulsing circles, breathing ellipse, sweeping arc, radiating lines, bouncing box, gradient bar, expanding ring effects on click

**APIs Demonstrated:**
- `CanvasControl` with `BeginPaint()`/`EndPaint()` (retained mode)
- `Paint` event with `CanvasGraphics` (immediate mode)
- Combined retained + event overlay painting
- `AutoSize` with `Stretch`/`Fill` for responsive canvases
- Canvas-local mouse click events (`CanvasMouseClick`)
- Full `CanvasGraphics` API: circles, polygons, gradients, ellipses, arcs, lines, text

**Controls:** Click inside canvases for interactive effects, resize windows, Esc to quit

---

### Alpha Blending Demo
Real-time Porter-Duff alpha compositing showcase with a live cycling gradient background.

![Alpha Blending Demo](images/examples/alpha-blending.gif)

```bash
dotnet run --project Examples/DemoApp
# Navigate to Rendering → Alpha Blending
```

Five zones demonstrate every level of the alpha pipeline against a continuously cycling full-spectrum gradient (three hues 120° apart rotating through the color wheel every ~12 s):

| Zone | What it shows |
|------|--------------|
| **Alpha Ladder** | Eight panels, same orange hue, alpha 0 → 255. Each panel background composites over the live gradient — fully transparent at α=0, fully opaque at α=255. |
| **Fade to Transparent** | 60 `█` block characters with foreground alpha stepping 255 → 0. Foreground blends against the resolved background, so the blocks dissolve into the gradient rather than fading to white. |
| **Glass Panels** | Four bordered panels at 25 / 50 / 75 / 100 % opacity. The gradient shows through each panel proportionally. |
| **Live Compositor** | Interactive `Color.Blend(src, dst)` visualiser — drag the slider to change source alpha and watch the blended swatch update in real time. |
| **Pulse Panel** | Background alpha animated 0 → 255 → 0 via a sine wave in an async window thread. |

**APIs Demonstrated:**
- `Color.Blend()` — Porter-Duff "over" compositing
- `ColorGradient.FromColors()` with time-varying hues for a smooth color-wheel cycle
- `ScrollablePanel` with semi-transparent `BackgroundColor` (glass effect)
- `SliderControl` wired to a live `MarkupControl` preview
- Markup inline alpha: `[#RRGGBBAA]text[/]`
- `WithAsyncWindowThread` driving animation at 20 fps

---

### HighFreqDemo
Multi-frequency update showcase with various control update rates.

![HighFreqDemo](images/examples/highfreqdemo.png)

```bash
dotnet run --project Examples/HighFreqDemo
```

**Key Features:**
- Controls updating at different frequencies (100ms to 2s)
- Sparkline controls (Block, Braille, Bidirectional modes)
- Bar graph controls with smooth gradients
- ListControl for events and alerts
- Performance metrics overlay
- Menu system with frame rate controls

---

### CompositorEffectsExample
Compositor-style buffer manipulation — fractals, blur, particles, and wipe transitions.

![Compositor Effects](images/examples/compositor-fractal.png)

```bash
dotnet run --project Examples/CompositorEffectsExample
```

**Key Features:**
- **Fade-In Effect:** Smooth color interpolation using `PostBufferPaint`
- **Blur Effect:** Box blur post-processing algorithm
- **Screenshot Capture:** `BufferSnapshot` API for capturing window state
- **Fractal Explorer:** Animated Mandelbrot/Julia fractals using `PreBufferPaint`

**APIs Demonstrated:**
- `PreBufferPaint` - Custom backgrounds rendered before controls
- `PostBufferPaint` - Post-processing effects after controls
- `BufferSnapshot` - Immutable buffer captures

---

### AgentStudio
OpenCode-inspired TUI showcase demonstrating an AI coding agent interface aesthetic.

![AgentStudio](images/examples/agentstudio.png)

```bash
dotnet run --project Examples/AgentStudio
```

The agents are simulated; this example is the UI, not a working agent.
[cxagent](https://github.com/nickprotop/cxagent), a multi-agent coding workbench
for the terminal, grew out of this showcase and is built entirely on SharpConsoleUI.

**Key Features:**
- `ChatTranscriptControl` transcript of prompts, tool calls and streamed replies
- Command palette modal (Ctrl+P) with a searchable command list
- Session Info sidebar with live `ProgressBarControl` token and latency meters
- Session manager modal (Ctrl+J) built with `AsModal()`
- Advanced `NetConsoleDriverOptions` configuration and a custom window class

**SharpConsoleUI features on show:**
- `ChatTranscriptControl` — a composite control that arranges markup, wrapping and scroll for a message log
- Modal overlays floating above the live transcript, dismissed with Escape
- Markdown and syntax-colored code rendered inline in transcript messages, with bordered result tables
- A status bar carrying model and keybinding hints while the driver hides the chrome

---

### SpaceInvaders
A polished arcade remake built only from SharpConsoleUI parts: half-block pixel art, particles, screen shake and a data-bound HUD.

![Space Invaders](images/examples/spaceinvaders.png)

| Title screen | Wave transition (CRT on) | Pause overlay |
|--------------|--------------------------|---------------|
| ![Title](images/examples/spaceinvaders-title.png) | ![Wave](images/examples/spaceinvaders-wave.png) | ![Pause](images/examples/spaceinvaders-pause.png) |

Gradient FIGlet lettering rasterised into pixels, invaders flying in on an easing curve, and
the `PostBufferPaint` CRT filter and pause desaturation applied to the composed frame.

```bash
dotnet run --project Examples/SpaceInvaders
```

**Key Features:**
- Half-block pixel rendering: each terminal cell shows two near-square pixels, giving real sprites and shields that erode pixel by pixel
- Classic marching formation that speeds up as it thins out, a mystery UFO, three bomb types, and a combo multiplier
- Particle shatter explosions, floating score pop-ups, screen shake, hit-stop slow motion, a warp starfield between waves, and a game-over desaturation
- A keyboard model that works around the OS auto-repeat delay (terminals report no key releases). K cycles three modes: STEP (the default: one press moves one step, holding keeps moving), GLIDE (no pause while holding) and LATCH. The game learns the OS repeat delay as you play
- Mouse steering with no lag, and fire on button press (not release)
- High score saved between runs

**SharpConsoleUI features on show:**
- `CanvasControl` subclass (`AutoSize`, `BeginPaint`/`EndPaint`) that re-implements `IMouseAwareControl` to catch `Button1Pressed`
- Game loop registered with `ConsoleWindowSystem.Animations` as an `IAnimation`: the render loop advances it once per composed frame, on the UI thread, so game state, key handlers and bindings share that thread with no locks and the game keeps no clock of its own
- Because it runs on the animation clock, the diagnostics socket can freeze the game and step it by hand while the UI keeps rendering (see [Animations](ANIMATIONS.md#uncapped-delta))
- `PreviewKeyPressed` key capture, `TargetFPS: 120` frame cap, `Frameless()` maximised window with a gradient background
- FIGlet fonts (`FigletFont`/`FigletRenderer`) rasterised into gradient pixel lettering; `EasingFunctions.Bounce` fly-ins
- `PostBufferPaint` compositor hook for the damage flash (`ColorBlendHelper.ApplyColorOverlay`) and an optional CRT scanline filter
- HUD made of `FigletControl`, `ProgressBarControl`, `BarGraphControl` (animated, smooth gradients) and `SparklineControl`, all updated through `.Bind()` from an `INotifyPropertyChanged` model
- `ToastService` announcements, `WindowAnimations.FadeIn`, clickable `StatusBarControl` items

**Controls:** ←/→ or A/D to move, ↓/S to stop, Space/↑ to fire, mouse to steer and click to fire, P/Esc to pause, K for keyboard mode, C for CRT, R to restart, Q to quit

---

### SnakeGame
Snake rebuilt the way SpaceInvaders is: half-block pixel art, interpolated motion, particles and a data-bound HUD.

![Snake Game](images/examples/snakegame.png)

| Title screen | CRT filter on | Pause overlay |
|--------------|---------------|---------------|
| ![Title](images/examples/snakegame-title.png) | ![CRT](images/examples/snakegame-crt.png) | ![Pause](images/examples/snakegame-pause.png) |

The snake slides between grid cells instead of teleporting a cell at a time, fruit pops in on an
easing curve, and the `PostBufferPaint` hook carries the eat flash and the optional CRT filter.

```bash
dotnet run --project Examples/SnakeGame

# Drive it from outside: open a diagnostics socket, or run with no terminal at all
dotnet run --project Examples/SnakeGame -- --socket
dotnet run --project Examples/SnakeGame -- --headless --socket --width 120 --height 36
```

**Key Features:**
- Half-block pixel rendering: each terminal cell shows two near-square pixels, so segments are round and the arena has a visible checkerboard
- **Interpolated motion** — the snake lives on a grid but is drawn between ticks, which is the single biggest difference from classic terminal Snake
- **A buffered turn queue** — two presses inside one tick both land, instead of the second silently overwriting the first. That lost press is the most common complaint about terminal Snake, and it is an input bug rather than a timing one
- A combo multiplier that decays on a visible timer, timed bonus fruit, and a one-per-run shield that turns the snake to a survivable heading rather than merely postponing the same death
- Portal or solid walls, switchable mid-run; portal walls shimmer so the rule is readable off the board
- Particle bursts, floating score pop-ups, screen shake, hit-stop slow motion, and a death animation that dissolves the body and leaves a skull
- High score saved between runs

**SharpConsoleUI features on show:**
- `CanvasControl` subclass (`AutoSize`, `BeginPaint`/`EndPaint`) that re-implements `IMouseAwareControl` to catch `Button1Pressed`
- Game loop registered with `ConsoleWindowSystem.Animations` as an `IAnimation`: the render loop advances it once per composed frame, on the UI thread, so game state, key handlers and bindings share that thread with no locks and the game keeps no clock of its own
- Because it runs on the animation clock, the diagnostics socket can freeze the game and step it by hand while the UI keeps rendering (see [Animations](ANIMATIONS.md#uncapped-delta))
- `PreviewKeyPressed` key capture, `TargetFPS: 120` frame cap, `Frameless()` maximised window with a gradient background
- `EasingFunctions.Elastic` fruit pop-in; `ColorGradient` particle palettes
- `PostBufferPaint` compositor hook for the eat flash (`ColorBlendHelper.ApplyColorOverlay`) and an optional CRT scanline filter
- HUD made of `FigletControl`, `ProgressBarControl`, `BarGraphControl` (animated, smooth gradients) and `SparklineControl`, all updated through `.Bind()` from an `INotifyPropertyChanged` model
- `ToastService` announcements, `WindowAnimations.FadeIn`, clickable `StatusBarControl` items
- `--socket` / `--headless`: the diagnostics socket and `HeadlessConsoleDriver`, so the game can be played and screenshotted by another process with no terminal involved

**Controls:** Arrows or WASD to turn, mouse to steer, P/Space to pause, T for walls, C for CRT, R to restart, Q/Esc to quit

---

### Breakout
The third arcade game, and the one written to show a game loop that is not a loop: it runs on the window system's animation manager.

![Breakout](images/examples/breakout.png)

| Title screen | CRT filter on | Pause overlay |
|--------------|---------------|---------------|
| ![Title](images/examples/breakout-title.png) | ![CRT](images/examples/breakout-crt.png) | ![Pause](images/examples/breakout-pause.png) |

SnakeGame and SpaceInvaders used to pace themselves: a loop on the window thread, `Task.Delay`
to a frame deadline, and a `Stopwatch` nothing else could see. All three now register an
`IAnimation` with `ConsoleWindowSystem.Animations` instead, so the render loop advances them
once per composed frame and no game owns a clock of its own.

```bash
dotnet run --project Examples/Breakout

# Drive it from outside: open a diagnostics socket, or run with no terminal at all
dotnet run --project Examples/Breakout -- --socket
dotnet run --project Examples/Breakout -- --headless --socket --width 120 --height 36
```

Because the game runs on the animation clock, that clock can be frozen and advanced by hand:

```bash
cxdbg clock --target animation --fake            # the simulation stops
cxdbg clock --target animation --advance 1000    # exactly 120 steps at a 1/120 step
cxdbg image --path shot.png                      # the UI rendered throughout
```

The render loop keeps composing frames while the simulation stands still, so the window stays
responsive rather than looking hung. The HUD's LOOP panel reports the frames and steps as they
diverge.

**Key Features:**
- Ball physics with a sub-step sweep, so a fast ball cannot tunnel through a brick between frames
- The paddle steers by where the ball lands on it: edges angle it away, the middle sends it straight back
- Four power-ups that fall from broken bricks (wide paddle, slow ball, multi-ball, extra life), armoured two-hit bricks from level 3, and a combo multiplier
- An attract mode that plays itself rather than showing a static title
- Particle debris coloured from the brick that broke, score pop-ups, screen shake and a floor that glows red as the ball nears it
- High score saved between runs

**SharpConsoleUI features on show:**
- Game loop as an `IAnimation` with `WantsUncappedDelta`, registered through `TryAdd` so a refused registration is an error rather than a game that silently never starts (see [Animations](ANIMATIONS.md#uncapped-delta))
- `CanvasControl` with half-block pixel rendering and `BeginPaint`/`EndPaint`
- `PreviewKeyPressed` key capture, `Frameless()` maximised window with a gradient background
- FIGlet lettering rasterised into pixels for the title and game-over banners
- `PostBufferPaint` compositor hook for the damage flash and an optional CRT scanline filter
- HUD made of `FigletControl`, `ProgressBarControl`, `BarGraphControl` and `SparklineControl`, all updated through `.Bind()` from an `INotifyPropertyChanged` model
- `ToastService` announcements, `WindowAnimations.FadeIn`, clickable `StatusBarControl` items
- `--socket` / `--headless`: the diagnostics socket and `HeadlessConsoleDriver`

**Controls:** ←/→ or A/D to move, mouse to steer, Space to serve, P/Esc to pause, C for CRT, R to restart, Q to quit

---

### Tetris
The fourth arcade game, and the one that had to fit a fixed-proportion board into whatever
terminal it was given.

![Tetris](images/examples/tetris.png)

| Title screen | Pause overlay |
|--------------|---------------|
| ![Title](images/examples/tetris-title.png) | ![Pause](images/examples/tetris-pause.png) |

Guideline rules: SRS rotation with wall kicks, a seven-bag randomiser, hold, a ghost piece,
lock delay with a reset cap, and back-to-back scoring. Like the other three it registers an
`IAnimation` with `ConsoleWindowSystem.Animations` rather than running a loop of its own.

```bash
dotnet run --project Examples/Tetris

# Drive it from outside: open a diagnostics socket, or run with no terminal at all
dotnet run --project Examples/Tetris -- --socket
dotnet run --project Examples/Tetris -- --headless --socket --width 130 --height 38
```

A pixel on the half-block surface is a whole column wide and half a row tall, so a square
board cell needs twice as many pixels across as down. The well scales that 2:1 unit up or down
by whatever both axes can afford, so a tall window gets a tall board rather than a fixed small
one adrift in empty space, and the pair always scales together, which is what keeps the cells
square instead of squashing one axis.

**Key Features:**
- SRS rotation with wall kicks, so a piece rotating against a wall or the stack shifts into the gap rather than refusing
- A seven-bag randomiser: every piece appears once before any repeats, which removes the droughts pure random produces
- Lock delay with a reset cap: a piece resting on the stack can still be moved, but not indefinitely
- Ghost piece, hold slot, soft and hard drop, back-to-back and combo scoring
- Delayed auto shift: holding a direction slides the piece smoothly from the first cell, and a tap always moves exactly one cell
- Particle debris coloured from the cleared row, screen shake, a white flash on a tetris, and score pop-ups
- High score saved between runs

**SharpConsoleUI features on show:**
- Game loop as an `IAnimation` with `WantsUncappedDelta`, registered through `TryAdd` (see [Animations](ANIMATIONS.md#uncapped-delta))
- `CanvasControl` with half-block pixel rendering through `PixelSurface`, and `BeginPaint`/`EndPaint`
- Pixel-font lettering rasterised for the title banner, glow-masked over the well
- `PreviewKeyPressed` key capture, `Frameless()` maximised window
- HUD made of `ProgressBarControl` and `SparklineControl`, updated through `.Bind()` from an `INotifyPropertyChanged` model
- `ToastService` announcements and clickable `StatusBarControl` items
- `--socket` / `--headless`: the diagnostics socket and `HeadlessConsoleDriver`, so the game can be played and screenshotted by another process with no terminal involved

**Controls:** ←/→ to move, ↑/X to rotate, Z to rotate counter-clockwise, ↓ to soft drop, Space to hard drop, C to hold, P to pause, R to restart, Q to quit

---

### TextEditorExample
Multiline text editor with syntax highlighting and file browser.

![Text Editor](images/examples/texteditor.png)

```bash
dotnet run --project Examples/TextEditorExample
```

**Key Features:**
- Multiline edit control with scrolling
- File browser dialog integration
- Syntax highlighting via TextMate grammars (`SyntaxHighlighters.For(...)` — ~64 languages, themed by the app)
- Save/load functionality
- Line numbers and cursor position

**Controls:** Ctrl+O to open file, Ctrl+S to save, arrow keys to navigate

> See the [Syntax Highlighting](SYNTAX_HIGHLIGHTING.md) guide for the full list of built-in languages and how to register your own.

---

### Image Viewer (DemoApp)
Load and display real image files in the terminal using half-block Unicode rendering.

![Image Viewer](images/examples/imageviewer.png)

```bash
dotnet run --project Examples/DemoApp
# Navigate to Rendering → Image Viewer
```

**Key Features:**
- Load PNG, JPEG, BMP, GIF, TGA files via file picker dialog
- Half-block rendering (2 vertical pixels per character cell)
- Four scale modes: Fit, Fill, Stretch, None
- Resizable window with live image rescaling
- Keyboard shortcuts: Ctrl+O to open, S to cycle scale, Esc to close

**APIs Demonstrated:**
- `PixelBuffer.FromFile()` — decode image files via StbImageSharp
- `ImageControl` with `ScaleMode` switching
- `FileDialogs.ShowFilePickerAsync()` with format filter
- `HorizontalGridControl` for toolbar layout

---

### Video Player (DemoApp)
Play video files directly in the terminal. Kitty graphics for pixel-accurate playback on supporting terminals, with automatic fallback to cell-based rendering elsewhere.

![Video Player](images/examples/video-playback.gif)

```bash
dotnet run --project Examples/DemoApp
# Navigate to Utilities → Video Player
```

**Key Features:**
- Four render modes — Kitty graphics (Kitty/WezTerm/Ghostty), half-block, ASCII, braille
- `Auto` is the default — picks Kitty when supported, half-block otherwise
- Press **M** to cycle concrete modes live; the overlay shows the effective mode
- Press **R** in Kitty mode to manually refresh the image if the terminal ever gets stuck on black (recovery escape hatch — the Kitty virtual-placement protocol has no native "redraw" primitive)
- Kitty path uses zlib-compressed raw RGB frame updates (`a=f,r=1`, `o=z`) for smooth in-place playback
- FFmpeg subprocess decoding — no extra NuGet dependencies
- Dynamic resize — restarts at new resolution when window is dragged
- Overlay status bar — appears on keypress, auto-hides after 3 seconds
- Looping, pause/resume, frame skipping when behind
- Graceful FFmpeg-not-found message with install instructions

**APIs Demonstrated:**
- `Controls.Video()` fluent builder with `.WithOverlay()`, `.WithLooping()`
- `VideoControl.PlayFile()`, `CycleRenderMode()`, `TogglePlayPause()`
- `FileDialogs.ShowFilePickerAsync()` with video format filter
- `WithAsyncWindowThread` for non-blocking file picker

---

### Desktop Background (DemoApp)
Configurable desktop backgrounds with solid colors, gradients, patterns, and animated effects.

![Desktop Background](images/examples/consoleex-matrix-background.webp)

```bash
dotnet run --project Examples/DemoApp
# Navigate to System → Desktop Background
```

**Key Features:**
- Four background types: solid color, gradient, pattern, and animated effects
- Built-in pattern presets and animated effect presets (Matrix Rain, plasma, starfield, rain)
- Layer animated effects on top of any background type
- Cached buffer architecture — zero impact on window performance
- Configurable via Desktop Background dialog or API

**APIs Demonstrated:**
- `DesktopBackgroundService` with cached buffer rendering
- `DesktopBackground`, `DesktopPattern`, `DesktopEffectPresets`
- `DesktopBackgroundGradient` theme integration

---

### MultiDashboard
A flagship multi-window desktop: a Control Center hub that opens live dashboard windows on a
gradient "Ocean Dots" desktop, each fed by its own async update thread.

![MultiDashboard](images/examples/multidashboard.png)

```bash
dotnet run --project Examples/MultiDashboard
```

**Key Features:**
- **Control Center** — a `NavigationView` hub (a normal, movable window) that opens / focuses the
  dashboard windows; the window state manager tracks liveness (no cached references), so windows are
  closable yet always reopenable.
- **Metrics** — real-time `SparklineControl` (CPU / memory / network), per-core `BarGraphControl`
  bars, and a Braille `LineGraphControl` latency chart with Y-axis rulers.
- **Markets** — a virtualized `ITableDataSource` data grid of live, sortable tickers beside a
  multi-series price `LineGraphControl`.
- **Log Stream** — a live, filterable, searchable `LogViewerControl` (Time / Level / Category /
  Message) streaming color-coded entries.
- **App shell** — a top-bar clock, a Start menu + TaskBar window pager (bottom), and a global **F1**
  shortcut that reopens the Control Center. Quit with **Ctrl+Q**.
- Each window updates on its own `WithAsyncWindowThread` loop; the whole app is Spectre-free.

**What makes it unique:** a genuine multi-window terminal *application* — not a demo of a single
control — showcasing the compositor, real-time charts, a virtualized data grid, and per-window async
threads together on one polished desktop.

---

### FigletShowcaseExample
ASCII art font showcase demonstrating Figlet font rendering.

![Figlet Showcase](images/examples/figletshowcase.png)

```bash
dotnet run --project Examples/FigletShowcaseExample
```

**Key Features:**
- Multiple Figlet ASCII art fonts (Star Wars, Graffiti, etc.)
- Font size comparison demo
- Color cycling with animated background
- Direct font loading from FLF (FigletFont) files
- Text alignment and positioning options

**Controls:** Number keys to switch examples, Esc to close

---

### MenuDemo
Full-featured horizontal menu bar with keyboard and mouse support.

![MenuDemo](images/examples/menudemo.png)

```bash
dotnet run --project Examples/MenuDemo
```

**Key Features:**
- Horizontal menu bar with unlimited nesting depth
- Full keyboard navigation (arrows, Enter, Escape, Home/End, letter keys)
- Complete mouse support (click, hover, delayed submenu opening)
- Separators and keyboard shortcut display
- Fluent `Controls.Menu()` builder API

---

### ControlBoard

The common controls in one window, each in a box with its name: a live chart, a heatmap, a form, a tree, a code
editor, a pixel canvas, a table with 100,000 rows, bars and markup.

![ControlBoard](images/examples/control-board.png)

**What it shows:** a `GridControl` as the frame of a window, `PanelControl` boxes with titles, a chart that moves on
the UI thread, and a table that asks only for the rows it shows. Add `--headless` to run it without a terminal.

```bash
dotnet run --project Examples/ControlBoard
```

---

## More Examples

These examples demonstrate specific features without full screenshots.

| Example | What it shows | Run command |
|---------|--------------|-------------|
| **BenchmarkApp** | Render/throughput benchmark — runs a fixed frame budget and reports timing/FPS | `dotnet run --project Examples/BenchmarkApp` |
| **ClinicFlow** | Patient-management dashboard: sidebar list + per-patient detail panel, async data updates | `dotnet run --project Examples/ClinicFlow` |
| **FrameRateDemo** | Adjustable FPS (15-144), frame rate limiting, performance metrics | `dotnet run --project Examples/FrameRateDemo` |
| **FullScreenExample** | Kiosk-style maximized window, hidden taskbar, disabled chrome | `dotnet run --project Examples/FullScreenExample` |
| **[KeyRelease](../Examples/KeyRelease/README.md)** | A button that counts one click when you release Enter or Space on a supported terminal | `dotnet run --project Examples/KeyRelease` |
| **StartMenuDemo** | Windows-like Start menu, plugin integration, categorized items | `dotnet run --project Examples/StartMenuDemo` |
| **TabControlDemo** | Multi-page tabs, Ctrl+Tab switching, ScrollablePanel integration | `dotnet run --project Examples/TabControlDemo` |
| **TableDemo** | TableControl with theme switching (F1-F3), markup in cells, rounded borders | `dotnet run --project Examples/TableDemo` |
| **PanelDemo** | Panel mouse events (click, double-click, enter, leave, move) | `dotnet run --project Examples/PanelDemo` |
| **SpectreMouseExample** | Mouse events on SpectreRenderableControl, event counters | `dotnet run --project Examples/SpectreMouseExample` |
| **PluginShowcaseExample** | Plugin loading, DevDark theme, Debug Console, agnostic services | `dotnet run --project Examples/PluginShowcaseExample` |
| **TerminalHandover** | Closing the UI, giving the terminal to another program, and starting the UI again | `dotnet run --project Examples/TerminalHandover` |

---

## Feature Matrix

| Example | Async Windows | Buffer Paint | Mouse Events | Themes | Plugins | Games |
|---------|:---:|:---:|:---:|:---:|:---:|:---:|
| DemoApp | ✅ | | ✅ | ✅ | | |
| NavigationViewDemo | | | ✅ | | | |
| CanvasDemo | ✅ | ✅ | ✅ | | | |
| Alpha Blending Demo | ✅ | | ✅ | | | |
| HighFreqDemo | ✅ | | ✅ | | | |
| CompositorEffectsExample | ✅ | ✅ | | ✅ | | |
| AgentStudio | ✅ | | ✅ | | | |
| SpaceInvaders | | ✅ | ✅ | | | ✅ |
| SnakeGame | | ✅ | ✅ | | | ✅ |
| Breakout | | ✅ | ✅ | | | ✅ |
| TextEditorExample | | | | | | |
| MultiDashboard | ✅ | | | | | |
| FigletShowcaseExample | | | | | | |
| MenuDemo | | | ✅ | | | |
| ControlBoard | ✅ | | ✅ | | | |
| FrameRateDemo | | | | | | |
| FullScreenExample | | | ✅ | | | |
| StartMenuDemo | | | ✅ | | ✅ | |
| TabControlDemo | | | ✅ | | | |
| TableDemo | | | | ✅ | | |
| PanelDemo | | | ✅ | | | |
| SpectreMouseExample | | | ✅ | | | |
| PluginShowcaseExample | | | | ✅ | ✅ | |

---

## Controls Demonstrated

| Control | Examples |
|---------|----------|
| `MarkupControl` | All examples |
| `ButtonControl` | DemoApp, FullScreenExample, CompositorEffectsExample |
| `ListControl` | DemoApp, HighFreqDemo |
| `TreeControl` | DemoApp (File Explorer), NavigationViewDemo |
| `DropdownControl` | DemoApp, PluginShowcaseExample |
| `MenuControl` | MenuDemo, HighFreqDemo |
| `TableControl` | DemoApp, TableDemo |
| `PanelControl` | StartMenuDemo, PanelDemo, HighFreqDemo |
| `SparklineControl` | HighFreqDemo, NavigationViewDemo, SpaceInvaders, Breakout |
| `LineGraphControl` | DemoApp |
| `BarGraphControl` | HighFreqDemo, NavigationViewDemo, SpaceInvaders, Breakout |
| `NavigationView` | DemoApp, NavigationViewDemo |
| `ProgressBarControl` | DemoApp, NavigationViewDemo |
| `PromptControl` | DemoApp (Command Window) |
| `MultilineEditControl` | DemoApp, TextEditorExample |
| `LogViewerControl` | DemoApp |
| `TabControl` | TabControlDemo |
| `ImageControl` | DemoApp (Image Rendering, Image Viewer) |
| `CanvasControl` | CanvasDemo, DemoApp, SpaceInvaders, Breakout |
| `HorizontalGridControl` | Most examples |
| `SliderControl` | DemoApp, Alpha Blending Demo |
| `RangeSliderControl` | DemoApp |
| `SpectreRenderableControl` | SpectreMouseExample |

---

## API Patterns Demonstrated

### Fluent Builders
```csharp
// WindowBuilder
new WindowBuilder(windowSystem)
    .WithTitle("My Window")
    .WithSize(80, 25)
    .Centered()
    .Closable(true)
    .Build();

// Controls fluent API
Controls.Menu().Horizontal().AddItem("File", ...).Build();
Controls.Markup().AddLine("[bold]Hello[/]").Build();
Controls.List().MaxVisibleItems(10).Build();
```

### Async Window Threads
```csharp
new WindowBuilder(windowSystem)
    .WithAsyncWindowThread(async (window, ct) => {
        while (!ct.IsCancellationRequested) {
            // Update window content
            await Task.Delay(1000, ct);
        }
    })
    .Build();
```

### Canvas Drawing
```csharp
// Retained mode — draw from any thread, content persists
var canvas = new CanvasControl { AutoSize = true };
var g = canvas.BeginPaint();
g.DrawCircle(30, 10, 8, '*', Color.Cyan, Color.Black);
g.GradientFillRect(0, 0, 60, 20, Color.DarkBlue, Color.Black, horizontal: false);
canvas.EndPaint();

// Immediate mode — redraw each frame
canvas.Paint += (sender, e) => {
    e.Graphics.WriteStringCentered(10, "Hello!", Color.White, Color.Black);
};

// Interactive — canvas-local mouse coordinates
canvas.CanvasMouseClick += (sender, e) => {
    var g2 = canvas.BeginPaint();
    g2.FillCircle(e.CanvasX, e.CanvasY, 2, '*', Color.Red, Color.Black);
    canvas.EndPaint();
};
```

### Buffer Paint Hooks
```csharp
// PreBufferPaint - Custom backgrounds
window.PreBufferPaint += (buffer, dirty, clip) => {
    // Render background before controls
};

// PostBufferPaint - Post-processing effects
window.PostBufferPaint += (buffer, dirty, clip) => {
    // Apply effects after controls render
};
```

### Plugin Services
```csharp
// Load plugin (example uses ShowcasePlugin from Examples/PluginShowcaseExample)
windowSystem.PluginStateService.LoadPlugin<ShowcasePlugin>();

// Create window from plugin
var window = windowSystem.PluginStateService.CreateWindow("DebugConsole");

// Use service (agnostic pattern)
var service = windowSystem.PluginStateService.GetService("Diagnostics");
var result = service.Execute("GetDiagnosticsReport");
```

---

## Running All Examples

To build and verify all examples compile:
```bash
dotnet build ConsoleEx.sln
```

Each example is a standalone project that can be run independently.
