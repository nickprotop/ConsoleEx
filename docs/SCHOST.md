# schost — Desktop Host Tool

schost is a CLI tool that launches SharpConsoleUI apps in a configured terminal window and packages them for desktop distribution. End users double-click a launcher or shortcut — they never see a shell prompt.

## Table of Contents

- [Overview](#overview)
- [Installation](#installation)
- [Quick Start](#quick-start)
- [Commands](#commands)
  - [schost init](#schost-init)
  - [schost run](#schost-run)
  - [schost pack](#schost-pack)
  - [schost install](#schost-install)
- [Configuration (schost.json)](#configuration-schostjson)
- [Project Template](#project-template)
- [Terminal Support](#terminal-support)
- [End User Experience](#end-user-experience)
- [How It Works](#how-it-works)

## Overview

SharpConsoleUI apps require a terminal to run. Non-technical users don't know what a terminal is. schost bridges this gap:

- **Launches** apps in a configured terminal (Windows Terminal, Linux terminal emulators) with custom title, font, colors, and size
- **Packages** as single-file exe + portable zip + launcher shortcut
- **Optionally builds** an Inno Setup installer (Windows) or .desktop file (Linux)
- **Provides** a `dotnet new` template for quick project scaffolding

This is NOT a custom rendering driver. Apps use the real terminal, real `NetConsoleDriver`, 100% rendering fidelity. schost just handles the "open a nice terminal window" and "package for distribution" parts.

## Installation

Install from NuGet (recommended):

```bash
dotnet tool install -g SharpConsoleUI.Host
```

Then use `schost` directly from anywhere.

### Alternative: from source

If you're working from the ConsoleEx repository, you can run it directly:

```bash
dotnet run --project tools/schost/src/schost -- <command>
```

Or build and install locally:

```bash
cd tools/schost
dotnet pack src/schost -c Release
dotnet tool install --global --add-source src/schost/nupkg SharpConsoleUI.Host
```

## Quick Start

### New project

```bash
# Install the template
dotnet new install tools/schost/templates/schost-app

# Create a project
dotnet new schost-app -n MyApp --title "My App"
cd MyApp

# Run it
schost run

# Package it
schost pack --installer
```

### Existing project

```bash
# Initialize config (interactive prompts)
schost init path/to/MyApp.csproj

# Launch in configured terminal
schost run

# Package for distribution
schost pack
```

## Commands

### schost init

```
schost init [project]
```

Initializes a `schost.json` configuration file for an existing project.

- **project** — path to a `.csproj` file or directory containing one. Auto-detects if omitted; prompts if multiple found.

Interactive Spectre prompts ask for:
- Window title
- Font face and size
- Terminal columns and rows
- Color scheme (Windows Terminal scheme name)

**Example:**

```bash
schost init                              # Auto-detect .csproj in current directory
schost init MyApp/MyApp.csproj           # Specific project
schost init Examples/NavigationViewDemo  # Directory containing .csproj
```

### schost run

```
schost run [project] [--no-build] [--inline]
```

Builds and launches the app in a new terminal window with the configured settings.

| Option | Description |
|--------|-------------|
| `--no-build` | Skip building before launch |
| `--inline` | Run in the current terminal instead of opening a new one |

**Default behavior** opens a new terminal window — the developer sees exactly what the end user will see. The current terminal stays free for more commands.

**`--inline`** runs in the current terminal, equivalent to `dotnet run`. Useful for debugging or CI.

**Terminal selection:**
- **Windows**: Windows Terminal (preferred) → conhost (fallback)
- **Linux**: auto-detects best available terminal emulator

### schost pack

```
schost pack [project] [-o dir] [-r runtime] [--installer] [--no-trim] [--no-self-contained]
```

Publishes the app as a self-contained single-file executable and creates distribution artifacts.

| Option | Description |
|--------|-------------|
| `-o`, `--output` | Output directory (default: `output` in `schost.json`, or `publish/` in the project) |
| `-r`, `--runtime` | Runtime identifier, e.g. `win-x64`, `linux-x64` (default: `target` in `schost.json`, or this machine) |
| `--installer` | Build an Inno Setup installer (Windows only) |
| `--no-trim` | Disable IL trimming |
| `--no-self-contained` | Don't bundle the .NET runtime |

**Output artifacts:**

| Artifact | Description |
|----------|-------------|
| `app/` directory | Published executable + dependencies |
| Launcher | `.cmd` for Windows, `.sh` for Linux, `.command` for macOS. Finds the app next to itself, so the folder can be moved |
| `.svg` icon | Drawn from the first letter of the title, or your own icon (Linux) |
| Portable `.zip` | Ready-to-distribute archive |
| `*-setup.exe` | Inno Setup installer (if `--installer`) |

**Example:**

```bash
schost pack                          # Package for current platform
schost pack -r win-x64 --installer   # Windows installer
schost pack -o ./dist -r linux-x64   # Linux package to ./dist
```

### schost install

```
schost install [project] --exe <path> [--uninstall]
```

Registers or unregisters a terminal profile for the app.

- **Windows**: Installs a Windows Terminal fragment profile — the app appears in the WT dropdown alongside PowerShell and CMD
- **Linux**: Adds the app to the applications menu, in `~/.local/share/applications`

```bash
schost install --exe ./publish/app/MyApp.exe       # Register WT profile
schost install --uninstall                          # Remove it again
```

On Windows, the font, the font size and the colors need this profile: Windows Terminal takes them from nowhere
else. Restart it after installing. Two things to know:

- Windows Terminal sizes a new window for the font of its default profile. With a larger font of your own, fewer
  `columns` and `rows` fit than you asked for.
- After `--uninstall`, Windows Terminal may keep an entry for the profile in its own `settings.json`. schost does
  not touch that file.

## Configuration (schost.json)

Created by `schost init`, this file lives next to the `.csproj`:

```json
{
  "title": "My App",
  "font": "Cascadia Code",
  "fontSize": 14,
  "columns": 120,
  "rows": 35,
  "colorScheme": "One Half Dark",
  "icon": null,
  "selfContained": true,
  "installer": false
}
```

| Field | Type | Description |
|-------|------|-------------|
| `title` | string | Window title (defaults to AssemblyName) |
| `font` | string | Font face for terminal (on Windows, needs `schost install`) |
| `fontSize` | int | Font size (on Windows, needs `schost install`) |
| `columns` | int | Terminal width in columns |
| `rows` | int | Terminal height in rows |
| `colorScheme` | string | Windows Terminal color scheme name |
| `icon` | string | Path to custom icon file (relative to project) |
| `target` | string | Default runtime target |
| `selfContained` | bool | Bundle .NET runtime (default: true) |
| `output` | string | Default output directory |
| `installer` | bool | Build installer by default |

## Project Template

Install the template:

```bash
dotnet new install tools/schost/templates/schost-app
```

Create a project:

```bash
dotnet new schost-app -n MyApp --title "My App"
```

The template creates a fullscreen NavigationView application with:
- Maximized window, no title bar, gradient background
- NavigationView with 3 pages: Home, Settings, About
- Progress bars, checkboxes, system info display
- Pre-configured `schost.json`
- Esc to quit

This provides a clean starting point that looks like a desktop app from the moment it launches.

## Terminal Support

### Windows

| Terminal | Priority | Notes |
|----------|----------|-------|
| **Windows Terminal** | Preferred | Fragment profiles, custom fonts/colors, tabbed |
| **conhost** | Fallback | Basic console host, always available |

Windows Terminal fragments are JSON files installed to `%LOCALAPPDATA%\Microsoft\Windows Terminal\Fragments\{app}\`. They create a profile that appears in the WT dropdown without modifying the user's settings.

### Linux

The user's own choice comes first, through `xdg-terminal-exec`. When it is missing, or `schost.json` asks for a size or a font, the first of these is used:

| Terminal | Detection |
|----------|-----------|
| ghostty | `which ghostty` |
| kitty | `which kitty` |
| alacritty | `which alacritty` |
| wezterm | `which wezterm` |
| foot | `which foot` |
| gnome-terminal | `which gnome-terminal` |
| konsole | `which konsole` |
| xfce4-terminal | `which xfce4-terminal` |
| xterm | `which xterm` |

## End User Experience

The end user never interacts with schost. They receive one of:

1. **Portable ZIP, Windows**: extract, double-click the `.cmd` launcher. Opens in Windows Terminal, or the plain console, with the configured title and size. The font and colors need the profile (3). No install needed.

2. **Installer** — run `setup.exe`. No admin required. Installs to `%LOCALAPPDATA%`, creates Start Menu shortcut. Optional desktop shortcut. Post-install launch option.

3. **WT Profile** — app appears in Windows Terminal dropdown. Click to open in a new tab.

4. **Portable ZIP, Linux**: extract anywhere, then run `./MyApp.sh --install` once. The app is in the applications menu from then on, and opens in the user's own terminal, or the first known one when a size or font is configured. `./MyApp.sh --uninstall` removes it. In a terminal, `./MyApp.sh` starts it right there.

The app opens in a terminal window that looks like a desktop app — custom title, configured font, proper size, no shell prompt visible.

## How It Works

schost does not replace or wrap the terminal. It simply:

1. **Configures** terminal settings (font, colors, size) via `schost.json`
2. **Launches** the app executable inside a properly configured terminal window
3. **Packages** the executable with a launcher script that reproduces those settings

The app itself is a standard SharpConsoleUI application using `NetConsoleDriver`. No special API, no compatibility layer, no rendering differences. If it works in your terminal, it works through schost.
