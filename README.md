# SharpConsoleUI

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/logo-dark.svg">
    <img src="docs/images/logo.svg" alt="SharpConsoleUI" width="480">
  </picture>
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
real transparency, written in C#. They run on Linux, macOS and Windows, and over SSH.

<p align="center">
  <a href="https://www.youtube.com/watch?v=DXEQlOmgL84"><img src="docs/images/showcase.webp" alt="Most people think terminals are just for text. Then the apps appear: a map of books, a game, a desktop. One .NET library." width="800"></a><br>
  <strong><a href="https://www.youtube.com/watch?v=DXEQlOmgL84">Watch: every app in this video is one .NET library</a></strong><br>
  Books, games, files, coding agents and a desktop over SSH, all built with SharpConsoleUI. One minute.
</p>

Also [used by](#used-by) Cratis, dotnet-skills, SharpMUTerm and other projects.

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
    .WithBackgroundColor(new Color(40, 90, 200, 150))    // 150 of 255: see-through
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

## Highlights

![A video plays in a window, over an animated desktop, in a terminal](docs/images/examples/consoleex-matrix-background.webp)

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

## Is it for you?

- **Yes,** if you are building an application that stays open: a dashboard, an editor, a client, a monitor, a tool for a server.
- **No,** if you want colors, a table or a progress bar in a command-line tool. [Spectre.Console](https://spectreconsole.net) does that better.
- **Think about it,** if a large community matters most to you. [Terminal.Gui](https://github.com/gui-cs/Terminal.Gui) is older, and has more people around it.

More, just as honest: [Why SharpConsoleUI](https://nickprotop.github.io/ConsoleEx/docs/WHY.html).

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

**[cxshell](https://github.com/nickprotop/cxshell)**, a desktop in your terminal

[![cxshell](docs/images/examples/cxshell-desktop.png)](https://github.com/nickprotop/cxshell)

Start menu, taskbar, movable windows and an app store. Other terminal apps run inside its windows: above, LazyDotIDE, cxtop and cxgpu, each live in its own. Made for SSH: a real desktop on a remote machine, without X11.

<table>
<tr>
<td width="50%" valign="top">

**[cxagent](https://github.com/nickprotop/cxagent)**

<a href="https://github.com/nickprotop/cxagent"><img src="docs/images/examples/cxagent-session.png" alt="cxagent" width="100%"></a>

An AI coding agent. It asks before it changes a file or runs a command, and works with Ollama, any OpenAI-compatible endpoint, or Anthropic.

</td>
<td width="50%" valign="top">

**[cxbooks](https://github.com/nickprotop/cxbooks)**

<a href="https://github.com/nickprotop/cxbooks"><img src="docs/images/examples/cxbooks-search.png" alt="cxbooks" width="100%"></a>

Search your books and documents, and see where in each book a word is. Full-text search by [LeanCorpus](https://github.com/jordansrowles/LeanCorpus).

</td>
</tr>
<tr>
<td width="50%" valign="top">

**[LazyDotIDE](https://github.com/nickprotop/lazydotide)**

<a href="https://github.com/nickprotop/lazydotide"><img src="docs/images/examples/lazydotide-intellisense.png" alt="LazyDotIDE" width="100%"></a>

A .NET IDE: IntelliSense through LSP, a built-in terminal, and git. Works over SSH and in containers.

</td>
<td width="50%" valign="top">

**[ServerHub](https://github.com/nickprotop/ServerHub)**

<a href="https://github.com/nickprotop/ServerHub"><img src="docs/images/examples/serverhub-main.png" alt="ServerHub" width="100%"></a>

A Linux server control panel with 14 widgets: CPU, memory, disk, network, Docker, systemd.

</td>
</tr>
<tr>
<td width="50%" valign="top">

**[CXPost](https://github.com/nickprotop/cxpost)**

<a href="https://github.com/nickprotop/cxpost"><img src="docs/images/examples/cxpost-dashboard.png" alt="CXPost" width="100%"></a>

An email client: several IMAP accounts, conversations, HTML mail, attachments, and an offline cache.

</td>
<td width="50%" valign="top">

**[CXFiles](https://github.com/nickprotop/cxfiles)**

<a href="https://github.com/nickprotop/cxfiles"><img src="docs/images/examples/cxfiles-screenshot.png" alt="CXFiles" width="100%"></a>

A file manager with a folder tree, tabs, details, image preview, and trash support.

</td>
</tr>
<tr>
<td width="50%" valign="top">

**[cxtop](https://github.com/nickprotop/cxtop)**

<a href="https://github.com/nickprotop/cxtop"><img src="docs/images/examples/cxtop-screenshot.png" alt="cxtop" width="100%"></a>

A system monitor inspired by htop and btop: hardware, graphs, and processes. Cross-platform.

</td>
<td width="50%" valign="top">

**[cxgpu](https://github.com/nickprotop/cxgpu)**

<a href="https://github.com/nickprotop/cxgpu"><img src="docs/images/examples/cxgpu-overview.png" alt="cxgpu" width="100%"></a>

A monitor for NVIDIA and AMD cards side by side: gauges, history, processes, and Prometheus metrics.

</td>
</tr>
<tr>
<td width="50%" valign="top">

**[cxnet](https://github.com/nickprotop/cxnet)**

<a href="https://github.com/nickprotop/cxnet"><img src="docs/images/examples/cxnet-demo.webp" alt="cxnet" width="100%"></a>

A network monitor: live waveforms, session peaks, and daily totals, over an animated desktop.

</td>
<td width="50%" valign="top">

**[LazyNuGet](https://github.com/nickprotop/lazynuget)**

<a href="https://github.com/nickprotop/lazynuget"><img src="docs/images/examples/lazynuget-dashboard.png" alt="LazyNuGet" width="100%"></a>

A NuGet package manager inspired by lazygit: browse, update, install, and search NuGet.org.

</td>
</tr>
</table>

And **[LazyCaddy](https://github.com/nickprotop/lazycaddy)**, a dashboard for a running [Caddy](https://caddyserver.com/) server: routes, TLS certificates, upstream health and a visual routing map. A snapshot is taken before every change.

---

### Used by

- **[Cratis CLI](https://github.com/Cratis/cli):** the Workbench of the [Chronicle](https://github.com/Cratis/Chronicle) event sourcing platform.
- **[dotnet-skills](https://github.com/managedcode/dotnet-skills):** a catalog of .NET skills for AI coding tools, by ManagedCode.
- **[SharpMUTerm](https://github.com/SharpMUSH/SharpMUTerm):** a client for MUSH, MUCK and MUD worlds, by SharpMUSH.
- **[CxSql](https://github.com/dameng324/CxSql):** a database client, by dameng324.
- **[WinASM65](https://github.com/CodewinBzn/WinASM65):** a 6502 assembler with an interactive monitor, by CodewinBzn.
- **[besm6.net](https://github.com/EntityFX/besm6.net):** an emulator of the Soviet BESM-6 computer, by EntityFX.
- **[anya-assistant](https://github.com/anya27007/anya-assistant):** a personal AI assistant in Russian, by anya27007.
- **[qairt-tui](https://github.com/Forrest-Technologies/geniex-qairt-tools):** runs AI models on Snapdragon NPUs, by Forrest Technologies.

---

## Controls

![One window with a chart, a heatmap, a form, a tree, a code editor, a pixel drawing, a table and bars, each titled with its name](docs/images/examples/control-board.png)

One window, from [an example you can run](Examples/ControlBoard/Board.cs). There are 47 controls:

- **Show data:** tables with sorting, filters and editing in the cell, trees, lists, charts, sparklines
- **Ask for something:** text, dates, times, sliders, dropdowns, checkboxes, whole forms
- **Write and read:** a code editor for about 64 languages, Markdown, web pages, logs
- **Arrange:** grids, tabs, splitters, scrolling panels, menus, toolbars, a navigation pane
- **Draw and play:** a pixel canvas, images, video, a terminal with a real shell

**[See them all, with a page each](https://nickprotop.github.io/ConsoleEx/docs/CONTROLS.html)**

---

## How it works

Every window draws into its own buffer, and a compositor merges them, the way a desktop does. That is why windows can
overlap, be see-through, and blur or fade what is under them. Only the cells that changed are sent to the terminal, so
it stays quick over SSH.

One UI thread draws and handles input, and slow work runs in the background. What finally shows the screen is a
replaceable driver: a real terminal, nothing at all in tests, or [a browser](Examples/WebHost/README.md).

More: [the rendering pipeline](https://nickprotop.github.io/ConsoleEx/docs/RENDERING_PIPELINE.html) · [threading](https://nickprotop.github.io/ConsoleEx/docs/THREADING_AND_ASYNC.html) ·
[drivers](https://nickprotop.github.io/ConsoleEx/docs/DRIVERS.html)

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
| [Tutorials](https://nickprotop.github.io/ConsoleEx/docs/tutorials/README.html) | From an empty project to a running application |
| [Controls](https://nickprotop.github.io/ConsoleEx/docs/CONTROLS.html) | All 47, with a page each |
| [Examples](https://nickprotop.github.io/ConsoleEx/docs/EXAMPLES.html) | The example projects, and what each one shows |
| [Themes](https://nickprotop.github.io/ConsoleEx/docs/THEMES.html) | Built-in themes, and your own |
| [Threading and async](https://nickprotop.github.io/ConsoleEx/docs/THREADING_AND_ASYNC.html) | The UI thread, and how to keep slow work off it |
| [Drivers](https://nickprotop.github.io/ConsoleEx/docs/DRIVERS.html) | Running without a terminal, for tests |
| [cxdbg](https://nickprotop.github.io/ConsoleEx/docs/CXDBG.html) | The debugger |
| [API reference](https://nickprotop.github.io/ConsoleEx/api/index.html) | Every public type |

**[All the guides](https://nickprotop.github.io/ConsoleEx/docs/index.html)**, by subject.

---

## License

MIT — [Nikolaos Protopapas](https://github.com/nickprotop), a
[.NET Foundation](https://dotnetfoundation.org) member.

SharpConsoleUI is an independent project.

## Contributors

<p>
  <a href="https://github.com/DerPeit"><img src="https://github.com/DerPeit.png?size=120" width="60" height="60" alt="DerPeit" title="DerPeit"></a>
  <a href="https://github.com/HarryCordewener"><img src="https://github.com/HarryCordewener.png?size=120" width="60" height="60" alt="HarryCordewener" title="HarryCordewener"></a>
  <a href="https://github.com/3x0dv5"><img src="https://github.com/3x0dv5.png?size=120" width="60" height="60" alt="3x0dv5" title="3x0dv5"></a>
  <a href="https://github.com/OzeroHAX"><img src="https://github.com/OzeroHAX.png?size=120" width="60" height="60" alt="OzeroHAX" title="OzeroHAX"></a>
  <a href="https://github.com/joezearing"><img src="https://github.com/joezearing.png?size=120" width="60" height="60" alt="joezearing" title="joezearing"></a>
  <a href="https://github.com/changlv"><img src="https://github.com/changlv.png?size=120" width="60" height="60" alt="changlv" title="changlv"></a>
  <a href="https://github.com/voida6"><img src="https://github.com/voida6.png?size=120" width="60" height="60" alt="voida6" title="voida6"></a>
  <a href="https://github.com/FilipNowakowicz"><img src="https://github.com/FilipNowakowicz.png?size=120" width="60" height="60" alt="FilipNowakowicz" title="FilipNowakowicz"></a>
  <a href="https://github.com/borasarii"><img src="https://github.com/borasarii.png?size=120" width="60" height="60" alt="borasarii" title="borasarii"></a>
  <a href="https://github.com/nourddinak"><img src="https://github.com/nourddinak.png?size=120" width="60" height="60" alt="nourddinak" title="nourddinak"></a>
  <a href="https://github.com/sarthakshetty94"><img src="https://github.com/sarthakshetty94.png?size=120" width="60" height="60" alt="sarthakshetty94" title="sarthakshetty94"></a>
  <a href="https://github.com/Pybsama"><img src="https://github.com/Pybsama.png?size=120" width="60" height="60" alt="Pybsama" title="Pybsama"></a>
  <a href="https://github.com/GrampHoang"><img src="https://github.com/GrampHoang.png?size=120" width="60" height="60" alt="GrampHoang" title="GrampHoang"></a>
  <a href="https://github.com/nanov"><img src="https://github.com/nanov.png?size=120" width="60" height="60" alt="nanov" title="nanov"></a>
  <a href="https://github.com/Sherifelshryf"><img src="https://github.com/Sherifelshryf.png?size=120" width="60" height="60" alt="Sherifelshryf" title="Sherifelshryf"></a>
  <a href="https://github.com/mhaseebhassan"><img src="https://github.com/mhaseebhassan.png?size=120" width="60" height="60" alt="mhaseebhassan" title="mhaseebhassan"></a>
  <a href="https://github.com/ttbhh892"><img src="https://github.com/ttbhh892.png?size=120" width="60" height="60" alt="ttbhh892" title="ttbhh892"></a>
  <a href="https://github.com/Noamcelermajer"><img src="https://github.com/Noamcelermajer.png?size=120" width="60" height="60" alt="Noamcelermajer" title="Noamcelermajer"></a>
</p>

- **[DerPeit](https://github.com/DerPeit):** TreeTableControl and the extensible TableControl it stands on, scrolling, focus and panel fixes, a private security report
- **[HarryCordewener](https://github.com/HarryCordewener):** editor scrolling, line breaking rules, mouse events, tabs, syntax styles, and image renderers of your own
- **[3x0dv5](https://github.com/3x0dv5):** a safe start and end on any terminal, the clipboard on Linux, a log viewer that follows, terminals without color, compact title buttons for rounded windows, buttons that react to the mouse and to a key's release, a mouse pointer for every control
- **[OzeroHAX](https://github.com/OzeroHAX):** streaming Markdown without growing memory, and scroll notifications
- **[joezearing](https://github.com/joezearing):** selecting many table rows with mouse and keyboard, column sizes, scrollbars, a thread safety fix
- **[changlv](https://github.com/changlv):** Chinese text and wide characters, theme colors and roles, spinners, markup, and dozens of ideas and reports
- **[voida6](https://github.com/voida6):** containers that dispose their children when they are removed
- **[FilipNowakowicz](https://github.com/FilipNowakowicz):** the folder picker opens the right folder
- **[borasarii](https://github.com/borasarii):** tabs that fill their page with their color
- **[nourddinak](https://github.com/nourddinak):** no more strange titles inside tmux
- **[sarthakshetty94](https://github.com/sarthakshetty94):** a Windows console that stays as it was when a program stops early
- **[Pybsama](https://github.com/Pybsama):** the selected row stays in view when a table, list or tree gets shorter
- **[GrampHoang](https://github.com/GrampHoang):** a tree whose scrollbar no longer covers the end of its widest rows
- **[nanov](https://github.com/nanov):** a fix for a crash on Macs with Apple processors
- **[Sherifelshryf](https://github.com/Sherifelshryf):** a rule in a grid that no longer pushes the next column out of the window
- **[mhaseebhassan](https://github.com/mhaseebhassan):** Spectre.Console content that takes the width it needs instead of 80 columns
- **[ttbhh892](https://github.com/ttbhh892):** the old window title comes back on Windows when a program ends
- **[Noamcelermajer](https://github.com/Noamcelermajer):** the Windows console is put back when a Ctrl+C signal ends the app

Thanks also to those who reported problems and proposed ideas: [krokots](https://github.com/krokots), [davidkudera](https://github.com/davidkudera), [wokket](https://github.com/wokket), [richardcarrmaker](https://github.com/richardcarrmaker), [CarrnellTech](https://github.com/CarrnellTech), [alex09x](https://github.com/alex09x) and [sqlnew](https://github.com/sqlnew).

Want to join them? Start with a [good first issue](https://github.com/nickprotop/ConsoleEx/issues?q=is%3Aissue+is%3Aopen+label%3A%22good+first+issue%22) and [CONTRIBUTING.md](CONTRIBUTING.md).

## Acknowledgments

- [Spectre.Console](https://github.com/spectreconsole/spectre.console) integration via SpectreRenderableControl
- [Terminal.Gui](https://github.com/gui-cs/Terminal.Gui) was the inspiration for this library. The names of the mouse
  events and part of the mouse reading on Windows are its code, and the raw input on Unix follows its approach
- Everything included from others, with the licenses: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)
- The caret-tracking root-cause analysis — that `ControlContentBounds` is refreshed only by mouse
  events, so the text cursor froze once a window had seen one — came from the
  [SharpMUTerm](https://github.com/SharpMUSH/SharpMUTerm) project

## Development Notes

SharpConsoleUI was initially developed manually with core windowing functionality and double-buffered rendering. The project evolved to include modern features (DOM-based layout system, fluent builders, plugin architecture, theme system) with AI assistance. Architectural decisions and feature design came from the project author, while AI generated code implementations based on those decisions.
