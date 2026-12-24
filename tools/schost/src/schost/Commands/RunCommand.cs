// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using ScHost.Packaging;
using ScHost.Terminal;
using Spectre.Console;
using Spectre.Console.Cli;

namespace ScHost.Commands;

public sealed class RunCommandSettings : CommandSettings
{
	[Description("Path to .csproj file or directory")]
	[CommandArgument(0, "[project]")]
	public string? Project { get; set; }

	[Description("Skip building before launch")]
	[CommandOption("--no-build")]
	public bool NoBuild { get; set; }

	[Description("Run in current terminal (for debugging/CI)")]
	[CommandOption("--inline")]
	public bool Inline { get; set; }
}

public sealed class RunCommand : Command<RunCommandSettings>
{
	protected override int Execute(CommandContext context, RunCommandSettings settings, CancellationToken ct)
	{
		return ExecuteSync(settings);
	}

	private static int ExecuteSync(RunCommandSettings settings)
	{
		try
		{
			var config = ProjectReader.LoadConfig(settings.Project);
			var projectDir = Path.GetDirectoryName(config.CsprojPath)!;

			// Build
			if (!settings.NoBuild)
			{
				AnsiConsole.MarkupLine("[blue]Building...[/]");
				var buildResult = RunProcess("dotnet", $"build \"{config.CsprojPath}\" -c Debug", projectDir);
				if (buildResult != 0)
				{
					AnsiConsole.MarkupLine("[red]Build failed.[/]");
					return 1;
				}
			}

			// Find the built executable
			var exePath = FindBuiltExecutable(config.AssemblyName!, projectDir);
			if (exePath is null)
			{
				AnsiConsole.MarkupLine("[red]Could not find built executable.[/]");
				return 1;
			}

			// Inline mode: run in current terminal
			if (settings.Inline)
			{
				AnsiConsole.MarkupLineInterpolated($"[blue]Running inline:[/] {Path.GetFileName(exePath)}");
				return RunProcess(exePath, "", projectDir);
			}

			// Launch in new terminal window
			AnsiConsole.MarkupLineInterpolated($"[blue]Launching:[/] {config.GetEffectiveTitle()}");

			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				if (WindowsTerminal.Launch(config, exePath))
				{
					AnsiConsole.MarkupLine("[green]Launched in Windows Terminal.[/]");
					return 0;
				}

				if (Conhost.Launch(config, exePath))
					return 0;
			}
			else
			{
				if (LinuxTerminal.Launch(config, exePath))
					return 0;

				// Fallback: run inline. Over SSH and in CI this is the normal
				// path, not a failure - there is no desktop to open a window
				// on, and running here is what was wanted anyway.
				AnsiConsole.MarkupLine(
					"[yellow]No desktop to open a window on. Running inline.[/]");

				return RunProcess(exePath, "", projectDir);
			}

			AnsiConsole.MarkupLine("[red]Failed to launch application.[/]");
			return 1;
		}
		catch (Exception ex)
		{
			AnsiConsole.MarkupLineInterpolated($"[red]Error:[/] {ex.Message}");
			return 1;
		}
	}

	/// <summary>The program that was built last, for any framework or runtime.</summary>
	internal static string? FindBuiltExecutable(string assemblyName, string projectDir)
	{
		string name = OperatingSystem.IsWindows() ? $"{assemblyName}.exe" : assemblyName;
		string bin = Path.Combine(projectDir, "bin");
		if (!Directory.Exists(bin)) return null;

		return Directory.EnumerateFiles(bin, name, SearchOption.AllDirectories)
			.Where(path => !Path.GetRelativePath(bin, path).Split(Path.DirectorySeparatorChar).Contains("publish"))
			.MaxBy(path =>
			{
				// The program itself is copied, and keeps an old date. Its library next to it is what a build writes.
				string library = Path.Combine(Path.GetDirectoryName(path)!, $"{assemblyName}.dll");
				return File.GetLastWriteTimeUtc(File.Exists(library) ? library : path);
			});
	}

	private static int RunProcess(string fileName, string arguments, string workingDirectory)
	{
		var psi = new ProcessStartInfo(fileName)
		{
			Arguments = arguments,
			WorkingDirectory = workingDirectory,
			UseShellExecute = false
		};

		using var process = Process.Start(psi);
		process?.WaitForExit();
		return process?.ExitCode ?? 1;
	}
}
