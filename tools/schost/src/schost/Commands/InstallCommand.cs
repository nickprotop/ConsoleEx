// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Runtime.InteropServices;
using ScHost.Packaging;
using ScHost.Terminal;
using Spectre.Console;
using Spectre.Console.Cli;

namespace ScHost.Commands;

public sealed class InstallCommandSettings : CommandSettings
{
	[Description("Path to .csproj file or directory")]
	[CommandArgument(0, "[project]")]
	public string? Project { get; set; }

	[Description("Path to the built executable")]
	[CommandOption("--exe")]
	public string? ExePath { get; set; }

	[Description("Uninstall instead of install")]
	[CommandOption("--uninstall")]
	public bool Uninstall { get; set; }
}

public sealed class InstallCommand : Command<InstallCommandSettings>
{
	protected override int Execute(CommandContext context, InstallCommandSettings settings, CancellationToken ct)
	{
		try
		{
			var config = ProjectReader.LoadConfig(settings.Project);

			if (settings.Uninstall)
				return Uninstall(config);

			return Install(config, settings.ExePath);
		}
		catch (Exception ex)
		{
			AnsiConsole.MarkupLineInterpolated($"[red]Error:[/] {ex.Message}");
			return 1;
		}
	}

	private static int Install(Models.SchostConfig config, string? exePath)
	{
		if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
		{
			AnsiConsole.MarkupLine("[red]--exe is required and must point to an existing executable.[/]");
			return 1;
		}

		exePath = Path.GetFullPath(exePath);

		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			WindowsTerminal.InstallFragment(config, exePath);
			AnsiConsole.MarkupLine("[green]Windows Terminal profile installed.[/] Restart Windows Terminal to use it.");
		}
		else
		{
			string menu = LinuxTerminal.ApplicationsFolder;
			string icons = Path.GetDirectoryName(exePath)!;
			Directory.CreateDirectory(menu);
			string icon = Path.Combine(icons, IconGenerator.IconFileName(config));
			LinuxTerminal.CreateDesktopFile(config, exePath, menu, File.Exists(icon) ? icon : IconGenerator.GenerateIcon(config, icons));
			AnsiConsole.MarkupLine("[green]Added to the applications menu.[/]");
		}

		return 0;
	}

	private static int Uninstall(Models.SchostConfig config)
	{
		var assemblyName = config.AssemblyName ?? "App";

		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			WindowsTerminal.UninstallFragment(assemblyName);
			AnsiConsole.MarkupLine("[green]Windows Terminal profile removed.[/]");
		}
		else
		{
			string entry = Path.Combine(LinuxTerminal.ApplicationsFolder, $"{assemblyName}.desktop");
			bool installed = File.Exists(entry);
			File.Delete(entry);
			AnsiConsole.MarkupLine(installed ? "[green]Removed from the applications menu.[/]" : "[yellow]It was not in the applications menu.[/]");
		}

		return 0;
	}
}
