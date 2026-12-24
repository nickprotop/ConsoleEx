// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using ScHost.Models;
using Spectre.Console;

namespace ScHost.Terminal;

/// <summary>
/// Linux terminal emulator detection and launch support.
/// </summary>
public static class LinuxTerminal
{
	/// <summary>
	/// Terminal emulators in order of preference.
	/// </summary>
	private static readonly string[] TerminalOrder =
	[
		"ghostty", "kitty", "alacritty", "wezterm", "foot",
		"gnome-terminal", "konsole", "xfce4-terminal", "xterm"
	];

	/// <summary>
	/// Detects the terminal emulator to launch in.
	/// </summary>
	/// <returns>An emulator, or null when there is no desktop to open one on.</returns>
	/// <remarks>
	/// <para>
	/// Null when there is no X or Wayland session. The emulators below are on
	/// PATH whether or not a desktop is running - a package installs them, a
	/// session does not - so looking only at PATH made schost announce
	/// "Launched in kitty" over SSH and in CI while the emulator exited with
	/// "the DISPLAY environment variable is missing" and the app never ran.
	/// The caller falls back to running inline, which is what someone without
	/// a desktop wanted anyway.
	/// </para>
	/// <para>
	/// The user's own choice comes before any list of ours.
	/// <c>xdg-terminal-exec</c> implements the freedesktop Default Terminal
	/// Specification: it runs a command in the terminal THEY picked, which a
	/// hardcoded preference order cannot know. Ours opened kitty on a GNOME
	/// session because kitty sorted earlier.
	/// </para>
	/// <para>
	/// Mirrored in cxdbg's TerminalFinder, which needs the same answer for the
	/// same reason. The two lists are small and stable; a tenth emulator is
	/// added in both.
	/// </para>
	/// </remarks>
	public static string? DetectTerminal(SchostConfig? config = null)
	{
		// Can a window be opened RIGHT NOW? Not the same question as which
		// terminal a .desktop file should name, which is why that caller uses
		// PickTerminal instead.
		if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
			&& string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
		{
			return null;
		}

		return PickTerminal(config);
	}

	/// <summary>
	/// Which terminal to use, without asking whether one can be opened now.
	/// </summary>
	/// <param name="config">The app's configuration, or null when it has none.</param>
	/// <returns>An emulator, or null when none is installed.</returns>
	/// <remarks>
	/// For a .desktop file, which is written now and run later - possibly on a
	/// build machine with no desktop at all. Asking "is there a display"
	/// there would bake xterm into a file that outlives the question.
	/// </remarks>
	public static string? PickTerminal(SchostConfig? config = null)
	{
		foreach (var name in Candidates(config))
		{
			if (IsCommandAvailable(name))
				return name;
		}

		return null;
	}

	/// <summary>
	/// Whether the configuration asks for a window only a named emulator can give.
	/// </summary>
	/// <remarks>
	/// Styling the window is schost's job, and the default-terminal launchers
	/// offer no way to set a size or a font. So a configured one means using
	/// an emulator whose flags are known; an unconfigured one means honouring
	/// the user's choice of terminal.
	/// </remarks>
	private static bool WantsItsOwnWindow(SchostConfig? config = null) =>
		config != null
		&& (config.Columns.HasValue || config.Rows.HasValue
			|| config.Font != null || config.FontSize.HasValue);

	/// <summary>
	/// Launches the app in a detected terminal emulator with configured geometry.
	/// </summary>
	public static bool Launch(SchostConfig config, string exePath)
	{
		var terminal = DetectTerminal(config);
		if (terminal is null)
		{
			// Not a warning: no desktop is an ordinary situation, and the
			// caller runs the application inline instead.
			return false;
		}

		try
		{
			var psi = new ProcessStartInfo(terminal, LaunchArgs(terminal, config, exePath)) { UseShellExecute = false };

			Process.Start(psi);
			AnsiConsole.MarkupLineInterpolated($"[green]Launched in {terminal}:[/] {Path.GetFileName(exePath)}");
			return true;
		}
		catch (Exception ex)
		{
			AnsiConsole.MarkupLineInterpolated($"[red]Failed to launch in {terminal}:[/] {ex.Message}");
			return false;
		}
	}

	/// <summary>The arguments that open a terminal in the configured window and run a program in it.</summary>
	internal static List<string> LaunchArgs(string terminal, SchostConfig config, string program)
	{
		string title = config.GetEffectiveTitle();
		string? font = config.Font;
		int? fontSize = config.FontSize;
		bool sized = config.Columns.HasValue && config.Rows.HasValue;
		int cols = config.Columns ?? 0, rows = config.Rows ?? 0;

		var args = new List<string>();
		void Add(bool wanted, params string[] values)
		{
			if (wanted) args.AddRange(values);
		}

		switch (terminal)
		{
			case "ghostty":
				Add(true, $"--title={title}");
				Add(sized, $"--window-width={cols}", $"--window-height={rows}");
				Add(font != null, $"--font-family={font}");
				Add(fontSize != null, $"--font-size={fontSize}");
				Add(true, "-e");
				break;
			case "kitty":
				Add(true, $"--title={title}");
				Add(font != null, "--override", $"font_family={font}");
				Add(fontSize != null, "--override", $"font_size={fontSize}");
				// kitty opens at the size of its last window unless told not to.
				Add(sized, "--override", "remember_window_size=no",
					"--override", $"initial_window_width={cols}c", "--override", $"initial_window_height={rows}c");
				Add(true, "--");
				break;
			case "alacritty":
				Add(true, "--title", title);
				Add(sized, "--option", $"window.dimensions.columns={cols}", "--option", $"window.dimensions.lines={rows}");
				Add(font != null, "--option", $"font.normal.family=\"{font}\"");
				Add(fontSize != null, "--option", $"font.size={fontSize}");
				Add(true, "-e");
				break;
			case "wezterm":
				Add(sized, "--config", $"initial_cols={cols}", "--config", $"initial_rows={rows}");
				Add(font != null, "--config", $"font=wezterm.font(\"{font}\")");
				Add(fontSize != null, "--config", $"font_size={fontSize}");
				Add(true, "start", "--");
				break;
			case "foot":
				Add(true, $"--title={title}");
				Add(sized, $"--window-size-chars={cols}x{rows}");
				Add(font != null, $"--font={font}" + (fontSize != null ? $":size={fontSize}" : ""));
				break;
			case "gnome-terminal":
				Add(true, $"--title={title}");
				Add(sized, $"--geometry={cols}x{rows}");
				Add(true, "--");
				break;
			case "konsole":
				Add(true, "-p", $"tabtitle={title}", "-e");
				break;
			case "xfce4-terminal":
				Add(true, $"--title={title}");
				Add(sized, $"--geometry={cols}x{rows}");
				Add(font != null && fontSize != null, $"--font={font} {fontSize}");
				Add(true, "-x");
				break;
			case "xterm":
				Add(true, "-title", title);
				Add(sized, "-geometry", $"{cols}x{rows}");
				Add(font != null, "-fa", font!);
				Add(fontSize != null, "-fs", $"{fontSize}");
				Add(true, "-e");
				break;
			case "xdg-terminal-exec":
				Add(true, "--");
				break;
			default:
				Add(true, "-e");
				break;
		}

		args.Add(program);
		return args;
	}

	/// <summary>The terminals to look for, in order, for this configuration.</summary>
	internal static IEnumerable<string> Candidates(SchostConfig? config) =>
		// The default-terminal launcher takes a command and no geometry, so a configured size or font
		// would be silently dropped by using it.
		WantsItsOwnWindow(config) ? TerminalOrder : TerminalOrder.Prepend("xdg-terminal-exec");

	/// <summary>Where the desktop looks for the user's own menu entries.</summary>
	internal static string ApplicationsFolder
	{
		get
		{
			string? data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
			if (string.IsNullOrEmpty(data))
				data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
			return Path.Combine(data, "applications");
		}
	}

	/// <summary>
	/// Creates a .desktop file for Linux application launchers.
	/// </summary>
	public static string CreateDesktopFile(SchostConfig config, string exePath, string outputDir, string? iconPath = null)
	{
		var title = config.GetEffectiveTitle();
		var assemblyName = config.AssemblyName ?? "app";
		// PickTerminal, not DetectTerminal: this file is written now and run
		// later, so whether a display exists at packaging time says nothing
		// about the machine that will launch it.
		var terminal = PickTerminal(config) ?? "xterm";
		var desktopPath = Path.Combine(outputDir, $"{assemblyName}.desktop");

		var exec = new[] { terminal }.Concat(LaunchArgs(terminal, config, exePath).Select(DesktopQuote));

		var desktop = $"""
            [Desktop Entry]
            Type=Application
            Name={title}
            Exec={string.Join(' ', exec)}
            {(iconPath != null ? $"Icon={iconPath}" : "Icon=utilities-terminal")}
            Terminal=false
            Categories=Utility;

            """;

		File.WriteAllText(desktopPath, desktop);

		// chmod +x
		try
		{
			var psi = new ProcessStartInfo("chmod", $"+x \"{desktopPath}\"")
			{
				UseShellExecute = false
			};
			Process.Start(psi)?.WaitForExit();
		}
		catch
		{
			// Best effort
		}

		AnsiConsole.MarkupLineInterpolated($"[green]Created .desktop file:[/] {desktopPath}");
		return desktopPath;
	}

	/// <summary>Quotes one argument of an Exec line, as the desktop entry specification asks.</summary>
	/// <remarks>
	/// Escaped twice: once for the quotes, once because the line itself is a string with escapes. A percent
	/// sign starts a field code unless it is doubled.
	/// </remarks>
	internal static string DesktopQuote(string argument)
	{
		var quoted = new System.Text.StringBuilder("\"");
		foreach (char c in argument)
		{
			if (c is '"' or '`' or '$' or '\\') quoted.Append('\\');
			quoted.Append(c);
			if (c == '%') quoted.Append('%');
		}
		return quoted.Append('"').ToString().Replace("\\", "\\\\");
	}

	private static bool IsCommandAvailable(string command)
	{
		try
		{
			var psi = new ProcessStartInfo("which", command)
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				CreateNoWindow = true
			};
			using var process = Process.Start(psi);
			process?.WaitForExit();
			return process?.ExitCode == 0;
		}
		catch
		{
			return false;
		}
	}
}
