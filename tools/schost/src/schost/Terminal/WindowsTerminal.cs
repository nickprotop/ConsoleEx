// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScHost.Models;
using Spectre.Console;

namespace ScHost.Terminal;

/// <summary>
/// Windows Terminal integration — profile fragments and launch support.
/// </summary>
public static class WindowsTerminal
{
	/// <summary>
	/// Checks if Windows Terminal (wt.exe) is available on PATH.
	/// </summary>
	public static bool IsAvailable()
	{
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			return false;

		try
		{
			// Looked up, not started: "wt --version" opens a dialog and waits for it to be closed.
			var psi = new ProcessStartInfo("where.exe", "wt.exe")
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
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

	private static string FragmentFolder(string? assemblyName) => Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
		"Microsoft", "Windows Terminal", "Fragments", assemblyName ?? "App");

	private static string ProfilePath(SchostConfig config) => Path.Combine(FragmentFolder(config.AssemblyName), "profile.json");

	/// <summary>The title as a command line can carry it. The profile has the same name, or it is not found.</summary>
	private static string WindowTitle(SchostConfig config) => config.GetEffectiveTitle().Replace("\"", "'");

	/// <summary>Whether the configuration asks for something only a profile can give.</summary>
	private static bool WantsProfile(SchostConfig config) =>
		config.Font is not null || config.FontSize.HasValue || config.ColorScheme is not null;

	/// <summary>
	/// Installs a Windows Terminal fragment profile for the app.
	/// </summary>
	public static void InstallFragment(SchostConfig config, string exePath)
	{
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			return;

		var profilePath = ProfilePath(config);
		Directory.CreateDirectory(Path.GetDirectoryName(profilePath)!);
		File.WriteAllText(profilePath, ProfileJson(config, exePath));

		AnsiConsole.MarkupLineInterpolated($"[green]WT fragment installed:[/] {profilePath}");
	}

	/// <summary>The fragment that adds the app's profile. What is not configured is left out, and stays the user's.</summary>
	internal static string ProfileJson(SchostConfig config, string exePath)
	{
		var profile = new
		{
			profiles = new[]
			{
				new
				{
					name = WindowTitle(config),
					commandline = $"\"{exePath}\"",
					font = config.Font is not null || config.FontSize.HasValue ? new { face = config.Font, size = config.FontSize } : null,
					colorScheme = config.ColorScheme,
					startingDirectory = Path.GetDirectoryName(exePath)
				}
			}
		};

		return JsonSerializer.Serialize(profile, new JsonSerializerOptions
		{
			WriteIndented = true,
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
		});
	}

	/// <summary>
	/// Removes the Windows Terminal fragment for the app.
	/// </summary>
	public static void UninstallFragment(string assemblyName)
	{
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			return;

		var fragmentDir = FragmentFolder(assemblyName);

		if (Directory.Exists(fragmentDir))
		{
			Directory.Delete(fragmentDir, recursive: true);
			AnsiConsole.MarkupLineInterpolated($"[green]WT fragment removed:[/] {fragmentDir}");
		}
	}

	/// <summary>The option that sizes the window, or nothing. It belongs to the window, so it goes before new-tab.</summary>
	internal static string SizeArgument(SchostConfig config) =>
		config.Columns.HasValue && config.Rows.HasValue ? $"--size {config.Columns},{config.Rows} " : string.Empty;

	/// <summary>The arguments that open the app, with its profile when there is one to use.</summary>
	internal static string LaunchArguments(SchostConfig config, bool profileInstalled, string exePath)
	{
		string profile = WantsProfile(config) && profileInstalled ? $"--profile \"{WindowTitle(config)}\" " : string.Empty;
		return $"{SizeArgument(config)}new-tab --title \"{WindowTitle(config)}\" {profile}-- \"{exePath}\"";
	}

	/// <summary>What will not look as configured, or null. Windows Terminal says nothing about either.</summary>
	internal static string? ProfileHint(SchostConfig config, bool profileInstalled, string exePath)
	{
		if (!WantsProfile(config)) return null;
		if (!profileInstalled)
			return "The font and colors need a profile in Windows Terminal. Add it once with: "
				+ $"schost install --exe \"{exePath}\"";

		// It works out the size with the font of its default profile, not with the one the tab uses.
		return (config.Font is not null || config.FontSize.HasValue) && SizeArgument(config).Length > 0
			? $"Windows Terminal sizes the window for its default font, so with this one it may not be {config.Columns} x {config.Rows}."
			: null;
	}

	/// <summary>
	/// Launches the app in a new Windows Terminal tab with configured size.
	/// </summary>
	public static bool Launch(SchostConfig config, string exePath)
	{
		if (!IsAvailable())
			return false;

		bool installed = File.Exists(ProfilePath(config));
		if (ProfileHint(config, installed, exePath) is { } hint)
			AnsiConsole.MarkupLineInterpolated($"[yellow]{hint}[/]");

		var psi = new ProcessStartInfo("wt.exe")
		{
			Arguments = LaunchArguments(config, installed, exePath),
			UseShellExecute = false,
			CreateNoWindow = true
		};

		try
		{
			Process.Start(psi);
			return true;
		}
		catch
		{
			return false;
		}
	}
}
