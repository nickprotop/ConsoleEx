// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using ScHost.Models;
using ScHost.Terminal;
using Spectre.Console;

namespace ScHost.Packaging;

/// <summary>
/// Creates the script a user starts a packaged application with. It finds the application next to itself, so
/// the folder can be put anywhere, and picks a terminal on the user's machine.
/// </summary>
public static class ShortcutCreator
{
	/// <summary>Creates the launcher for the platform the application was published for.</summary>
	/// <returns>The path of the launcher.</returns>
	public static string CreateLauncher(SchostConfig config, string runtime, string outputDir)
	{
		string name = config.AssemblyName ?? "App";
		var (fileName, content) =
			runtime.StartsWith("win", StringComparison.OrdinalIgnoreCase) ? ($"{name}.cmd", WindowsLauncher(config, name))
			: runtime.StartsWith("osx", StringComparison.OrdinalIgnoreCase) ? ($"{name}.command", MacLauncher(name))
			: ($"{name}.sh", LinuxLauncher(config, name));

		string path = Path.Combine(outputDir, fileName);
		File.WriteAllText(path, content);
		if (!OperatingSystem.IsWindows())
			File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);

		AnsiConsole.MarkupLineInterpolated($"[green]Created launcher:[/] {path}");
		return path;
	}

	private static string WindowsLauncher(SchostConfig config, string name)
	{
		// In a batch file a percent sign starts a variable, and a quote would end the title.
		string title = config.GetEffectiveTitle().Replace("%", "%%").Replace("\"", "'");
		string size = WindowsTerminal.SizeArgument(config);
		return $"""
            @echo off
            where wt >nul 2>nul
            if %errorlevel% equ 0 (
                start "" wt.exe {size}new-tab --title "{title}" -- "%~dp0{name}.exe"
            ) else (
                start "" "%~dp0{name}.exe"
            )

            """.ReplaceLineEndings("\r\n");
	}

	/// <summary>Finder opens a .command file in Terminal.</summary>
	private static string MacLauncher(string name) => $"""
        #!/bin/sh
        exec "$(cd "$(dirname "$0")" && pwd)"/{ShellQuote(name)}

        """.ReplaceLineEndings("\n");

	private static string LinuxLauncher(SchostConfig config, string name)
	{
		var terminals = LinuxTerminal.Candidates(config).Select(terminal =>
		{
			// The program comes last and is a variable of the script; the rest is fixed text.
			var args = LinuxTerminal.LaunchArgs(terminal, config, string.Empty).SkipLast(1).Select(ShellQuote);
			return $"command -v {terminal} >/dev/null 2>&1 && exec {string.Join(' ', args.Prepend(terminal))} \"$app\"";
		});

		return $$"""
            #!/bin/sh
            # Starts the application in a terminal window.
            #   --install     adds it to the applications menu
            #   --uninstall   removes it from the menu
            here=$(dirname "$(readlink -f "$0")")
            name={{ShellQuote(name)}}
            title={{ShellQuote(config.GetEffectiveTitle())}}
            app="$here/$name"
            entry="${XDG_DATA_HOME:-$HOME/.local/share}/applications/$name.desktop"

            case "$1" in
            --install)
                mkdir -p "$(dirname "$entry")" || exit 1
                script=$(printf '%s' "$here/$name.sh" | sed -e 's/\\/\\\\\\\\/g' -e 's/["`$]/\\\\&/g' -e 's/%/%%/g')
                {
                    echo '[Desktop Entry]'
                    echo 'Type=Application'
                    printf 'Name=%s\n' "$title"
                    # Through sh: a desktop accepts a doubled percent sign in an argument, not in the program.
                    printf 'Exec=sh "%s"\n' "$script"
                    printf 'Icon=%s\n' "$here/{{Path.GetFileName(IconGenerator.IconFileName(config))}}"
                    echo 'Terminal=false'
                    echo 'Categories=Utility;'
                } > "$entry" || exit 1
                echo "Added to the applications menu: $entry"
                exit 0 ;;
            --uninstall)
                rm -f "$entry"
                echo "Removed from the applications menu"
                exit 0 ;;
            esac

            # Started from a terminal, or with no desktop to open a window on: run right here.
            if [ -t 1 ] || [ -z "$DISPLAY$WAYLAND_DISPLAY" ]; then
                exec "$app" "$@"
            fi

            {{string.Join("\n", terminals)}}

            echo "No terminal found to start $title in" >&2
            exit 1

            """.ReplaceLineEndings("\n");
	}

	/// <summary>Quotes text for a POSIX shell.</summary>
	internal static string ShellQuote(string text) => $"'{text.Replace("'", "'\\''")}'";
}
