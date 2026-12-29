# SharpConsoleUI

<p align="center">
  <img src="docs/images/logo.svg" alt="SharpConsoleUI Logo" width="400">
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/SharpConsoleUI"><img src="https://img.shields.io/nuget/v/SharpConsoleUI.svg" alt="NuGet"></a>
  <a href="https://www.nuget.org/packages/SharpConsoleUI"><img src="https://img.shields.io/nuget/dt/SharpConsoleUI.svg" alt="NuGet Downloads"></a>
  <a href="https://github.com/nickprotop/ConsoleEx/actions/workflows/code-quality.yml"><img src="https://github.com/nickprotop/ConsoleEx/actions/workflows/code-quality.yml/badge.svg?branch=master" alt="Build and tests"></a>
  <a href="LICENSE.txt"><img src="https://img.shields.io/badge/license-MIT-green" alt="License"></a>
  <a href="https://dotnet.microsoft.com"><img src="https://img.shields.io/badge/.NET-8.0%2B-purple" alt=".NET"></a>
  <a href="docs/AOT.md"><img src="https://img.shields.io/badge/NativeAOT-ready-brightgreen" alt="NativeAOT Ready"></a>
</p>

<p align="center">
  <strong><a href="https://nickprotop.github.io/ConsoleEx/">sharpconsoleui — documentation, controls and showcase</a></strong>
</p>

<p align="center">
  <a href="https://nickprotop.github.io/ConsoleEx/docs/tutorials/README.html">Get started</a> &nbsp;·&nbsp;
  <a href="https://nickprotop.github.io/ConsoleEx/controls.html">Controls</a> &nbsp;·&nbsp;
  <a href="https://nickprotop.github.io/ConsoleEx/showcase.html">Showcase</a>
</p>

**A terminal application framework for .NET.** The terminal, as an application surface.

Build complete applications that run in a terminal: overlapping windows, 47 controls, mouse, animation and
real transparency, written in C#. They run in any modern terminal, and over SSH.

<p align="center">
  <a href="https://www.youtube.com/watch?v=DXEQlOmgL84"><img src="docs/images/showcase.webp" alt="Most people think terminals are just for text. Then the apps appear: a map of books, a game, a desktop. One .NET library." width="800"></a><br>
  <strong><a href="https://www.youtube.com/watch?v=DXEQlOmgL84">Watch: every app in this video is one .NET library</a></strong><br>
  Books, games, files, coding agents and a desktop over SSH, all built with SharpConsoleUI. One minute.
</p>

## Quick start

See it before reading about it:

```bash
dotnet tool install -g cxdemo
cxdemo
```

Then build your own:

```bash
dotnet add package SharpConsoleUI
```

```csharp
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;

var system = new ConsoleWindowSystem(new NetConsoleDriver(RenderMode.Buffer));
var samples = new double[136];

var chart = Controls.Chart()
    .WithPlotType(ChartPlotType.Area)
    .WithRenderMode(ChartRenderMode.Braille)
    .WithYRange(0, 100)
    .AddSeries("requests", Color.Cyan1, samples)
    .Build();

new WindowBuilder(system).WithTitle("Requests per second").WithSize(74, 15).AtPosition(1, 1)
    .AddControl(chart)
    .WithWindowThreadOnUI(async (window, stop) =>
    {
        for (int i = 0; !stop.IsCancellationRequested; i++)
        {
            Array.Copy(samples, 1, samples, 0, samples.Length - 1);
            samples[^1] = 50 + 32 * Math.Sin(i / 11.0) + Random.Shared.Next(-6, 6);
            chart.Series[0].SetValues(samples);    // the chart redraws itself
            await Task.Delay(50, stop);
        }
    })
    .BuildAndShow();

new WindowBuilder(system).WithTitle("Glass").WithSize(34, 7).AtPosition(34, 7)
    .WithBackgroundColor(new Color(40, 90, 200, 150))    // the last number makes it see-through
    .AddControl(Controls.Markup("The chart moves [bold]behind[/] me.")
        .WithMargin(1, 1, 1, 1).Build())
    .AddControl(Controls.Button("Say hello").WithMargin(1, 0, 0, 0)
        .OnClick((_, _) => system.ToastService.Show("Hello!", NotificationSeverity.Success))
        .Build())
    .BuildAndShow();

system.Run();
```

This is what it draws. The chart is live, and keeps moving behind the blue window, wherever you drag it:

![A live chart, and a see-through window in front of it with the chart moving behind](docs/images/quickstart.webp)

Next: the [tutorials](https://nickprotop.github.io/ConsoleEx/docs/tutorials/README.html), or a
[project template](#project-templates) with everything in place.

---

## What you get

![A video plays in a window, over an animated desktop, in a terminal](docs/images/examples/consoleex-matrix-background.gif)

A video player, in a window, over an animated desktop. In a terminal.

- **[Real windows](docs/WINDOWS.md):** drag, resize, minimize and maximize them, with [per-cell transparency](docs/ALPHA_BLENDING.md) between them.
- **[47 controls](#controls):** tables, trees, forms, charts, a code editor, Markdown, menus, and a terminal with a real shell inside.
- **[Pixels](docs/controls/CanvasControl.md), images and [video](docs/VIDEO_PLAYBACK.md):** a canvas with twice the vertical resolution, and Kitty graphics where the terminal has them.
- **[Tests without a terminal](#test-your-ui-without-a-terminal):** the whole application runs headless: type, click and check the screen, also in CI.
- **[A debugger](tools/cxdbg/README.md):** `cxdbg` attaches to a running application, and shows its screen, its layout and why a control has its size.
- **[One native file](docs/AOT.md):** NativeAOT is checked on every push.

More to watch: [cxshell, a desktop in the terminal](https://www.youtube.com/watch?v=LOH_yuFBHss) · [the DemoApp](https://www.youtube.com/watch?v=Oz8Yo50GfOs) ·
[Cratis Chronicle Workbench](https://www.youtube.com/watch?v=4jStrJD_EFU), a product built on it ·
[the examples](https://www.youtube.com/watch?v=sl5C9jrJknM)

---

## Going further

### A taskbar, a start menu and a gradient

```csharp
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Panel;
using SharpConsoleUI.Rendering;

var windowSystem = new ConsoleWindowSystem(
    new NetConsoleDriver(RenderMode.Buffer),
    options: new ConsoleWindowSystemOptions(
        BottomPanelConfig: panel => panel
            .Left(Elements.StartMenu())
            .Center(Elements.TaskBar())
            .Right(Elements.Clock())
    ));

var window = new WindowBuilder(windowSystem)
    .WithTitle("Hello")
    .WithSize(60, 20)
    .Centered()
    .WithBackgroundGradient(
        ColorGradient.FromColors(new Color(0, 20, 60), new Color(0, 5, 20)),
        GradientDirection.Vertical)
    .Build();

window.AddControl(Controls.Markup()
    .AddLine("[bold cyan]Real compositor. Full alpha blending.[/]")
    .AddLine("[#FF000080]This text has 50% alpha — composited over the gradient.[/]")
    .Build());

windowSystem.AddWindow(window);
windowSystem.Run();
```

### A window with its own loop

This loop runs on the UI thread, so it changes controls directly, and
`await` keeps the screen alive:

```csharp
var clockWindow = new WindowBuilder(windowSystem)
    .WithTitle("Digital Clock")
    .WithSize(40, 12)
    .AddControl(Controls.Markup().WithName("time").Build())
    .WithWindowThreadOnUI(async (window, ct) =>
    {
        while (!ct.IsCancellationRequested)
        {
            var time = window.FindControl<MarkupControl>("time");
            time?.SetContent(new List<string> { $"[bold cyan]{DateTime.Now:HH:mm:ss}[/]" });
            await Task.Delay(1000, ct);
        }
    })
    .Build();
```

Heavy work goes in `WithAsyncWindowThread` instead, which runs in the background and hands its results over with
`windowSystem.InvokeAsync`. See [Threading & Async](docs/THREADING_AND_ASYNC.md).

### Test your UI without a terminal

The same application runs with no terminal at all: type into it, click, resize it, and check what is on the
screen. No mocks, and it works in CI.

```csharp
var driver = new HeadlessConsoleDriver(width: 60, height: 12);
var system = new ConsoleWindowSystem(driver);
var greeting = Controls.Markup("Who are you?").Build();
var name = Controls.Prompt("Name: ").OnEntered((_, text) => greeting.Text = $"Hello, {text}!").Build();
new WindowBuilder(system).WithTitle("Greeter").Maximized().AddControls(name, greeting).BuildAndShow();

using var running = system.RunInBackground();
foreach (char c in "Ada\r")
    driver.SimulateKeyPress(new ConsoleKeyInfo(c, c == '\r' ? ConsoleKey.Enter : ConsoleKey.A, false, false, false));
await system.WaitUntilSettledAsync();

Assert.Contains(driver.CaptureComposed()!.ToLines(), line => line.Contains("Hello, Ada!"));
```

`WaitUntilSettledAsync` returns when the input is handled and the screen is painted, so tests need no sleeps.
SharpMUTerm, WinASM65, Cratis and besm6.net test their UI this way. More in [Drivers](docs/DRIVERS.md).

### Project templates

```bash
dotnet new install SharpConsoleUI.Templates

dotnet new tui-app -n MyApp            # One full-screen window: input, list, background work
dotnet new tui-dashboard -n MyDash     # Live zoomable chart, gauges, table, resizable panels
dotnet new tui-multiwindow -n MyApp    # Two windows that work together
dotnet new tui-workbench -n MyTool     # Menu, file tree, code editor, 100,000-row table, charts, log

cd MyApp && dotnet run
```

### AI assistants

An assistant can build a terminal application and check its own work: it starts the program without a terminal,
reads the screen, presses keys and looks again.

- **[The skill](skills/sharpconsoleui/SKILL.md)** has the rules, working examples and that loop. Copy
  `skills/sharpconsoleui` into your project's skills folder, or install it with
  [dotnet-skills](https://github.com/managedcode/dotnet-skills): `dotnet skills install sharpconsoleui`.
- **The [templates](docs/TEMPLATES.md)** carry an `AGENTS.md`, and start without a terminal with `--headless`.
- **[llms.txt](https://nickprotop.github.io/ConsoleEx/llms.txt)** lists the whole documentation, one line a page.

### Desktop distribution (schost)

Package your app so end users can double-click to launch — no terminal knowledge required.

```bash
dotnet tool install -g SharpConsoleUI.Host
schost init        # Initialize terminal config
schost run         # Launch in a configured terminal window
schost pack --installer  # Package as portable zip + optional installer
```

See the [schost guide](https://nickprotop.github.io/ConsoleEx/docs/SCHOST.html) for details.

---

## Built with SharpConsoleUI

### cxagent — terminal AI coding agent

![cxagent](docs/images/examples/cxagent-session.png)

Give it a goal in plain language: it reads your files, works out what to change, and changes them — with permission-gated file, shell and HTTP tools, sub-agent reports, and a live session panel. Bring your own model (Ollama, any OpenAI-compatible endpoint, or Anthropic).
[github.com/nickprotop/cxagent](https://github.com/nickprotop/cxagent)

### cxshell — a desktop in your terminal

![cxshell](docs/images/examples/cxshell-desktop.png)

Start menu, taskbar, system tray, movable windows and an app store, with built-in apps for files, settings and a terminal. Other TUI apps run inside its windows — above, LazyDotIDE, cxtop and cxgpu are each hosted live in their own window. Made for SSH: a real desktop on a remote machine without a single pixel of X11.
[github.com/nickprotop/cxshell](https://github.com/nickprotop/cxshell)

### LazyCaddy — Caddy server dashboard

Read and edit a running [Caddy](https://caddyserver.com/) server through its admin API: routes, handler chains, TLS certificates, upstream health and a visual routing map. Every change is atomic and snapshotted first, so nothing is one-way.
[github.com/nickprotop/lazycaddy](https://github.com/nickprotop/lazycaddy)

### cxbooks — search your books and documents

![cxbooks](docs/images/examples/cxbooks-search.png)

Reads your folders of PDF, EPUB, Word, HTML and text files, and shows where in each book a word is. A map puts alike books near each other, and an X-ray follows the people or subjects of one book from the first page to the last. Full-text search by [LeanCorpus](https://github.com/jordansrowles/LeanCorpus).
[github.com/nickprotop/cxbooks](https://github.com/nickprotop/cxbooks)

### CXPost — terminal email client

![CXPost](docs/images/examples/cxpost-dashboard.png)

Multi-account IMAP/SMTP, conversation threading, HTML rendering, attachments, offline cache.
[github.com/nickprotop/cxpost](https://github.com/nickprotop/cxpost)

### cxtop — system monitor

![cxtop](docs/images/examples/cxtop-screenshot.png)

htop/btop-inspired. Hardware identity dashboard, sparkline graphs, process management. Cross-platform.
[github.com/nickprotop/cxtop](https://github.com/nickprotop/cxtop)

### cxnet — network throughput monitor

![cxnet](docs/images/examples/cxnet-demo.gif)

Live download/upload Braille waveforms, session peaks and daily totals, per-interface pickers, a speed-reactive border — over an alpha-blended, animated desktop background. Cross-platform.
[github.com/nickprotop/cxnet](https://github.com/nickprotop/cxnet)

### cxgpu — multi-vendor GPU monitor

![cxgpu](docs/images/examples/cxgpu-overview.png)

NVIDIA and AMD side by side. Live gauges with Braille sparkline history, a multi-GPU fleet dashboard, a process tree with signal actions, throttle detection, and Prometheus metrics.
[github.com/nickprotop/cxgpu](https://github.com/nickprotop/cxgpu)

### LazyDotIDE — a .NET IDE in the terminal

![LazyDotIDE with IntelliSense](docs/images/examples/lazydotide-intellisense.png)

LSP-powered IntelliSense, built-in PTY terminal, git integration.
Works over SSH and in containers.
[github.com/nickprotop/lazydotide](https://github.com/nickprotop/lazydotide)

### ServerHub — Linux server control panel

![ServerHub Dashboard](docs/images/examples/serverhub-main.png)

14 monitoring widgets. Real-time CPU, memory, disk, network, Docker, systemd.
[github.com/nickprotop/ServerHub](https://github.com/nickprotop/ServerHub)

### CXFiles — terminal file manager

![CXFiles](docs/images/examples/cxfiles-screenshot.png)

Explorer-style three-pane layout with folder tree, file list, and detail panel. Tabs, image preview with Kitty graphics protocol, properties dialog, trash support.
[github.com/nickprotop/cxfiles](https://github.com/nickprotop/cxfiles)

### LazyNuGet — NuGet package manager TUI

![LazyNuGet](docs/images/examples/lazynuget-dashboard.png)

lazygit-inspired. Browse, update, install, search NuGet.org. Cross-platform.
[github.com/nickprotop/lazynuget](https://github.com/nickprotop/lazynuget)

---

### Used by

#### Cratis CLI — Chronicle Workbench

Interactive TUI dashboard for the [Chronicle](https://github.com/Cratis/Chronicle) event-sourcing platform. Live-updating views for observers, jobs, projections, event types, failed partitions, and more. Invoked via `cratis chronicle workbench`.
[github.com/Cratis/cli](https://github.com/Cratis/cli)

#### dotnet-skills — installable .NET skill catalog

Interactive CLI for managing skills across AI coding tools (Codex, Claude Code, GitHub Copilot, Gemini). By [ManagedCode](https://github.com/managedcode).
[github.com/managedcode/dotnet-skills](https://github.com/managedcode/dotnet-skills)

#### SharpMUTerm — MU* terminal client

Cross-platform TUI client for MUSH/MUCK/MUD worlds: telnet negotiation, ANSI/MXP/Pueblo parsing, Lua scripting, and inline Kitty-protocol graphics. Split panes, tabs and resizable windows on SharpConsoleUI; renders its own documentation screenshots through the `HeadlessConsoleDriver`. By [SharpMUSH](https://github.com/SharpMUSH).
[github.com/SharpMUSH/SharpMUTerm](https://github.com/SharpMUSH/SharpMUTerm)

#### CxSql — terminal SQL client

Cross-platform database client bringing a Navicat-like management workflow to the terminal. A heavy user of the data-grid surface: `ITableDataSource` virtualization, modal dialogs, portals, and the result-grid filter. By [dameng324](https://github.com/dameng324).
[github.com/dameng324/CxSql](https://github.com/dameng324/CxSql)

#### WinASM65 — 6502 assembler and monitor

Assembler for 6502 based systems with an interactive monitor: a file tree, a tabbed source editor with its own 6502 syntax highlighter and a listing gutter, and a RAM pane fed by emulator write watchpoints rather than polling. Drives Mesen2 and MesenCE over a Lua bridge. By [CodewinBzn](https://github.com/CodewinBzn).
[github.com/CodewinBzn/WinASM65](https://github.com/CodewinBzn/WinASM65)

#### besm6.net: BESM-6 emulator

The console of a Soviet BESM-6 computer: registers, memory, lamps, printers, punch cards and the job queue of its operating system, with a code editor that highlights BESM-6 assembler. Tests its UI with the `HeadlessConsoleDriver`. By [EntityFX](https://github.com/EntityFX).
[github.com/EntityFX/besm6.net](https://github.com/EntityFX/besm6.net)

#### anya-assistant: personal AI assistant

A Russian-language assistant for everyday tasks. Its terminal chat is built on `ChatTranscriptControl`, with Markdown answers, input history and command suggestions. By [anya27007](https://github.com/anya27007).
[github.com/anya27007/anya-assistant](https://github.com/anya27007/anya-assistant)

#### qairt-tui — Snapdragon NPU model runner

Keyboard-driven .NET 10 console for taking HuggingFace models onto a Qualcomm Snapdragon X2 Elite NPU via the `geniex` runtime — find, convert, pull, chat, serve, and benchmark. Self-contained win-arm64/x64 releases, built on compositor windows, dialogs, toasts, and markup. By [Forrest Technologies](https://github.com/Forrest-Technologies).
[github.com/Forrest-Technologies/geniex-qairt-tools](https://github.com/Forrest-Technologies/geniex-qairt-tools)

---

## Controls

47 built-in controls, including:

**Input:** Button, Checkbox, Prompt, MultilineEdit (syntax highlighting, ~64 languages),
Slider, RangeSlider, DatePicker, TimePicker, Dropdown, Menu, Toolbar

**Display:** MarkupControl (Spectre-compatible markup everywhere), FigletControl,
LogViewer, SpectreRenderableControl, Chart, LineGraph, SparklineControl, BarGraph

**Layout:** NavigationView (WinUI-inspired, responsive), TabControl,
HorizontalGrid, ScrollablePanel, ScrollbarControl (standalone, can drive multiple views),
SplitterControl, StatusBarControl

**Drawing:** CanvasControl (30+ cell primitives, plus `PixelSurface` for half-block pixel art at double vertical resolution), ImageControl (Kitty graphics protocol + half-block fallback),
VideoControl (FFmpeg — Kitty graphics + half-block/ASCII/braille fallbacks), TerminalControl (PTY, Linux)

Images decode as PNG, JPEG, BMP, GIF and TGA, identified by content rather than by file
extension. TIFF is not decodable at all: images often arrive from somewhere the application does
not control, and TIFF decoders have carried two heap out-of-bounds writes and a header that never
terminates, so no TIFF decoder is linked into the library.

**Selection:** ListControl, TableControl (virtual data, 10k+ rows, sort, filter,
inline edit), TreeTableControl (nested rows, tree-aware sort and filter), TreeControl

Full reference: [nickprotop.github.io/ConsoleEx/docs/CONTROLS.html](https://nickprotop.github.io/ConsoleEx/docs/CONTROLS.html)

---

## How it works

A single UI thread owns rendering and input; work that must not block it goes on
a per-window background task, with built-in marshalling back to the UI
thread. A DOM-based layout engine measures, arranges, and paints a tree of controls,
including responsive panes and flexible grids with fixed, auto-sized, and proportional
tracks, spans, and splitters. The compositor merges per-window buffers with per-cell
alpha blending, so overlapping windows, animated backgrounds, and tween/easing
animations all composite cleanly. A portal system for dropdowns, overlays, and toast
notifications. 47 controls (including an embedded PTY terminal that runs a real shell,
a video player, data tables, tree views, and markdown), a plugin architecture, and
NativeAOT-ready.

SharpConsoleUI gives each window its own `CharacterBuffer`. A compositor merges
them — with occlusion culling, per-cell Porter-Duff alpha blending, and a
Measure→Arrange→Paint layout pipeline. A single UI thread owns rendering and
input; work that must not block it goes on a per-window background task.
Gradient backgrounds propagate through every transparent control automatically.

Because rendering goes through a diff-based cell buffer rather than writing
directly to stdout, the output is equally clean over a local terminal or an
SSH connection — latency and flicker are determined by what actually changed,
not by a full-screen repaint.

This architecture makes things possible that other .NET terminal libraries
don't do: transparent windows that blend with whatever is under them, animated
desktop backgrounds, and compositor hooks for blur, fade, and custom effects.
It is also what the exotic controls are built on: a canvas with a half-block
pixel surface you draw into in memory, an HTML control that renders real web
pages with images, video playback with Kitty graphics and cell-based fallbacks,
and a terminal control with a real shell running inside it.

Everything it draws ends at a [**console driver**](docs/DRIVERS.md): the layer that turns
cells into bytes and terminal bytes back into keys and mouse events. One drives a real
terminal; one drives nothing at all. That second one is not a stub — `HeadlessConsoleDriver`
runs the full system with no terminal and no pty, which is what makes an app
scriptable in CI, and what lets [**WebHost**](Examples/WebHost/README.md) run the demo
unmodified in a browser: every frame rendered to PNG, every click and keystroke coming back
as real input. The interface is public, so a third driver is yours to write.

A running application can also be **inspected and driven from outside**, over a local
socket: read the screen as text or as a PNG, read what the layout engine believes, ask why a
control is the size it is, then send real keys and clicks. [**cxdbg**](tools/cxdbg/README.md)
is the debugger that speaks it — `dotnet tool install -g cxdbg` — and the wire protocol
underneath it is documented in [Debugging](docs/DEBUGGING.md), so a script or an agent can
talk to an app directly.

It's also [NativeAOT-compatible](docs/AOT.md) — the full control set runs as a
self-contained native binary, verified on every push by a publish-and-run CI gate.

| Capability | Built on | More |
|---|---|---|
| Overlapping windows with drag, resize, minimize, maximize | Per-window buffers merged by a compositor | [Windows](docs/WINDOWS.md) |
| Transparent windows and translucent controls | Per-cell alpha blending between window buffers | [Alpha Blending](docs/ALPHA_BLENDING.md) |
| Blur, fade and custom post-processing | `PreBufferPaint` / `PostBufferPaint` hooks | [Compositor Effects](docs/COMPOSITOR_EFFECTS.md) |
| Hidden regions cost nothing to render | Occlusion culling in the compositor | [Rendering Pipeline](docs/RENDERING_PIPELINE.md) |
| Dropdowns and overlays that escape their window | Portal system | [Portals](docs/PORTAL_SYSTEM.md) |
| A per-window background task | A UI thread model with marshalling | [Threading & Async](docs/THREADING_AND_ASYNC.md) |
| A real shell running inside a control | PTY-backed terminal emulator | [Examples](docs/EXAMPLES.md) |
| Video playback, not still frames | Kitty graphics with cell-based fallback | [Video Playback](docs/VIDEO_PLAYBACK.md) |
| Animated desktop backgrounds | Gradient and pattern compositing | [Desktop Background](docs/DESKTOP_BACKGROUND.md) |
| Themes, controls, windows and services as plugins | Plugin architecture | [Plugins](docs/PLUGINS.md) |
| The composed desktop is a buffer, not a stream of escapes | `ConsoleBuffer` sits between the compositor and the device, so the app never writes to a terminal directly | [Rendering Pipeline](docs/RENDERING_PIPELINE.md) |
| Anything that accepts cells can be the display | `IConsoleDriver` — a terminal, a headless buffer, or a browser canvas | [Drivers](docs/DRIVERS.md) · [WebHost](Examples/WebHost/README.md) |
| The same app with no terminal at all | Headless driver + a hosted or background loop | [Drivers](docs/DRIVERS.md) |
| Inspect and drive a running app from outside | Diagnostics socket — text, PNG, layout tree, real input | [Debugging](docs/DEBUGGING.md) |
| Export a window, a region or the desktop | `ICellSurface` → PNG, TGA, JPEG, ANSI or markup | [Screen Export](docs/EXPORT.md) |

What makes this work is *where* the blending happens: between per-window buffers, during
compositing, rather than inside a single shared one. That is what overlapping translucent
windows and compositor effects are built on, and it is the reason they cost nothing until a
cell actually changes. [Why SharpConsoleUI](https://nickprotop.github.io/ConsoleEx/docs/WHY.html)
explains the architecture, and is candid about what the framework is not.

---

## Requirements

| Platform | Minimum version |
|----------|----------------|
| **.NET** | 8.0 or later |
| **Windows** | Windows 10 (1511+) / Server 2016+ |
| **Linux** | Any modern distribution with a terminal supporting 24-bit color |
| **macOS** | macOS 10.15+ |

---

## Documentation

| | |
|---|---|
| [Get Started](https://nickprotop.github.io/ConsoleEx/docs/BUILDERS.html) | Fluent builder API reference |
| [Tutorials](https://nickprotop.github.io/ConsoleEx/docs/tutorials/README.html) | Three step-by-step tutorials |
| [Controls](https://nickprotop.github.io/ConsoleEx/docs/CONTROLS.html) | All 47 controls |
| [Examples](https://nickprotop.github.io/ConsoleEx/docs/EXAMPLES.html) | 20+ runnable example projects |
| [Alpha Blending](https://nickprotop.github.io/ConsoleEx/docs/ALPHA_BLENDING.html) | Transparent windows & TransparencyBrush |
| [Rendering Pipeline](docs/RENDERING_PIPELINE.md) | The layers a frame passes through: DOM layout, compositor, buffers, driver |
| [Compositor Effects](https://nickprotop.github.io/ConsoleEx/docs/COMPOSITOR_EFFECTS.html) | PreBufferPaint / PostBufferPaint |
| [Video Playback](https://nickprotop.github.io/ConsoleEx/docs/VIDEO_PLAYBACK.html) | VideoControl reference |
| [Panel System](https://nickprotop.github.io/ConsoleEx/docs/PANELS.html) | Taskbar, Start Menu, Clock |
| [Desktop Background](https://nickprotop.github.io/ConsoleEx/docs/DESKTOP_BACKGROUND.html) | Gradients, patterns, animations |
| [Plugins](https://nickprotop.github.io/ConsoleEx/docs/PLUGINS.html) | Extending the framework |
| [State Services](https://nickprotop.github.io/ConsoleEx/docs/STATE-SERVICES.html) | All 11 built-in services |
| [Notifications](https://nickprotop.github.io/ConsoleEx/docs/NOTIFICATIONS.html) | Corner toasts (ToastService) + modal notifications |
| [Dialogs](docs/DIALOGS.md) | Standalone Confirm / Prompt / Progress dialogs + file and system dialogs |
| [Composable Flows](docs/FLOWS.md) | Multi-step wizards + FlowContext over the dialog primitives |
| [Logging](docs/LOGGING.md) | The log service, LogViewerControl, file output, and the two-way Microsoft.Extensions.Logging bridge |
| [Debugging](docs/DEBUGGING.md) | Inspect and drive a running app over a socket — snapshot, PNG, layout tree, real input |
| [Drivers & Render Modes](docs/DRIVERS.md) | The driver, buffered rendering, and running headless |
| [Screen Export](docs/EXPORT.md) | A window, a region or the desktop, as an image or text |
| [Threading & Async](docs/THREADING_AND_ASYNC.md) | The UI thread model, async events, and the unresponsive watchdog |
| [NativeAOT](docs/AOT.md) | AOT compatibility, the CI smoke gate, and the HtmlControl caveat |
| [Clipboard, Copy & Paste](docs/CLIPBOARD.md) | OSC 52 remote copy (works over SSH), bracketed paste, and configuration |
| [Benchmarks](docs/benchmarks/README.md) | Headless BenchmarkDotNet regression suite + baseline (distinct from the live `BenchmarkApp` showcase) |
| [Themes](https://nickprotop.github.io/ConsoleEx/docs/THEMES.html) | Built-in and custom themes |
| [Why SharpConsoleUI](https://nickprotop.github.io/ConsoleEx/docs/WHY.html) | What it is, what it is not |
| [API Reference](https://nickprotop.github.io/ConsoleEx/api/index.html) | Full API docs |

---

## License

MIT — [Nikolaos Protopapas](https://github.com/nickprotop), a
[.NET Foundation](https://dotnetfoundation.org) member.

SharpConsoleUI is an independent project.

## Acknowledgments

**Contributors**

- [@changlv](https://github.com/changlv) — CJK and wide-character handling, theme derivation and
  control colour roles, markup and CollapsiblePanel behaviour
- [@DerPeit](https://github.com/DerPeit) — TreeTableControl and the extensible TableControl it
  stands on, scrolling, focus and panel fixes, a private security report
- [@OzeroHAX](https://github.com/OzeroHAX) — MarkupControl parse-cache lifetime: obsolete
  documents are released when content is replaced, which is what streaming Markdown does on
  every token
- [@joezearing](https://github.com/joezearing) — mouse input decoding, column sizing, scrollbars
- [@3x0dv5](https://github.com/3x0dv5) — LogViewerControl auto-follow, no-colour terminal handling
- [@HarryCordewener](https://github.com/HarryCordewener) — TabControl header overflow: the active
  tab stays visible when the header row runs out of room
- [@nanov](https://github.com/nanov) — macOS ARM64 ioctl crash fix

**Prior art and analysis**

- [Spectre.Console](https://github.com/spectreconsole/spectre.console) integration via SpectreRenderableControl
- Unix raw I/O approach inspired by [Terminal.Gui v2](https://github.com/gui-cs/Terminal.Gui)
- The caret-tracking root-cause analysis — that `ControlContentBounds` is refreshed only by mouse
  events, so the text cursor froze once a window had seen one — came from the
  [SharpMUTerm](https://github.com/SharpMUSH/SharpMUTerm) project

## Development Notes

SharpConsoleUI was initially developed manually with core windowing functionality and double-buffered rendering. The project evolved to include modern features (DOM-based layout system, fluent builders, plugin architecture, theme system) with AI assistance. Architectural decisions and feature design came from the project author, while AI generated code implementations based on those decisions.
