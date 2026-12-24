// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using ScHost.Packaging;
using ScHost.Terminal;
using Spectre.Console;
using Spectre.Console.Cli;

namespace ScHost.Commands;

public sealed class PackCommandSettings : CommandSettings
{
	[Description("Path to .csproj file or directory")]
	[CommandArgument(0, "[project]")]
	public string? Project { get; set; }

	[Description("Output directory")]
	[CommandOption("-o|--output")]
	public string? Output { get; set; }

	[Description("Runtime identifier (e.g., win-x64, linux-x64)")]
	[CommandOption("-r|--runtime")]
	public string? Runtime { get; set; }

	[Description("Build Inno Setup installer (Windows only)")]
	[CommandOption("--installer")]
	public bool Installer { get; set; }

	[Description("Disable IL trimming")]
	[CommandOption("--no-trim")]
	public bool NoTrim { get; set; }

	[Description("Do not bundle the .NET runtime")]
	[CommandOption("--no-self-contained")]
	public bool NoSelfContained { get; set; }
}

public sealed class PackCommand : Command<PackCommandSettings>
{
	protected override int Execute(CommandContext context, PackCommandSettings settings, CancellationToken ct)
	{
		try
		{
			var config = ProjectReader.LoadConfig(settings.Project);
			var projectDir = Path.GetDirectoryName(config.CsprojPath)!;

			// Determine output directory
			var outputDir = settings.Output is not null
				? Path.GetFullPath(settings.Output)
				: Path.GetFullPath(config.Output ?? "publish", projectDir);
			Directory.CreateDirectory(outputDir);

			// Determine runtime
			var runtime = settings.Runtime ?? config.Target ?? GetDefaultRuntime();
			var selfContained = !(settings.NoSelfContained || config.SelfContained == false);
			var trim = !settings.NoTrim;

			// Publish
			AnsiConsole.MarkupLineInterpolated($"[blue]Publishing for {runtime}...[/]");
			var publishDir = Path.Combine(outputDir, "app");
			RemoveLastPackage(publishDir, config.AssemblyName!);

			var publishArgs = $"publish \"{config.CsprojPath}\" " +
							  $"-c Release " +
							  $"-r {runtime} " +
							  $"--self-contained {selfContained.ToString().ToLowerInvariant()} " +
							  $"-p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false " +
							  (trim ? "-p:PublishTrimmed=true " : "") +
							  $"-o \"{publishDir}\"";

			var buildResult = RunProcess("dotnet", publishArgs, projectDir);
			if (buildResult != 0)
			{
				AnsiConsole.MarkupLine("[red]Publish failed.[/]");
				return 1;
			}

			// Find the published executable
			var assemblyName = config.AssemblyName!;
			var exeName = runtime.StartsWith("win", StringComparison.OrdinalIgnoreCase)
				? $"{assemblyName}.exe"
				: assemblyName;
			var exePath = Path.Combine(publishDir, exeName);

			if (!File.Exists(exePath))
			{
				AnsiConsole.MarkupLineInterpolated($"[red]Published executable not found:[/] {exePath}");
				return 1;
			}

			// Both go into the zip. Windows has no use for a drawn icon.
			bool forWindows = exeName.EndsWith(".exe", StringComparison.Ordinal);
			if (!forWindows || !string.IsNullOrEmpty(config.Icon))
				IconGenerator.GenerateIcon(config, publishDir);
			var launcherPath = ShortcutCreator.CreateLauncher(config, runtime, publishDir);

			// Install WT fragment
			if (forWindows && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				WindowsTerminal.InstallFragment(config, exePath);

			// Create portable zip from app dir
			var zipName = $"{FileNameFrom(config.GetEffectiveTitle())}-{config.Version ?? "1.0.0"}-{runtime}.zip";
			var zipPath = Path.Combine(outputDir, zipName);
			if (File.Exists(zipPath))
				File.Delete(zipPath);
			CreateZip(publishDir, zipPath, forWindows ? [] : [exeName, Path.GetFileName(launcherPath)]);
			AnsiConsole.MarkupLineInterpolated($"[green]Portable zip:[/] {zipPath}");

			// Installer (Windows only, optional)
			string? installerPath = null;
			if (settings.Installer || config.Installer == true)
			{
				installerPath = InstallerBuilder.Build(config, exePath, outputDir);
			}

			// Summary
			AnsiConsole.WriteLine();
			var table = new Table()
				.Border(TableBorder.Rounded)
				.AddColumn("Artifact")
				.AddColumn("Path");

			table.AddRow("Executable", Markup.Escape(exePath));
			table.AddRow("Launcher", Markup.Escape(launcherPath));
			table.AddRow("Portable ZIP", Markup.Escape(zipPath));
			if (installerPath is not null)
				table.AddRow("Installer", Markup.Escape(installerPath));

			AnsiConsole.Write(new Panel(table)
			{
				Header = new PanelHeader("Pack Summary"),
				Border = BoxBorder.Rounded
			});

			return 0;
		}
		catch (Exception ex)
		{
			AnsiConsole.MarkupLineInterpolated($"[red]Error:[/] {ex.Message}");
			return 1;
		}
	}

	/// <summary>
	/// Clears the folder of an earlier package, whose files would end up in this one. Only a folder that
	/// holds this application is touched.
	/// </summary>
	private static void RemoveLastPackage(string publishDir, string assemblyName)
	{
		if (File.Exists(Path.Combine(publishDir, assemblyName)) || File.Exists(Path.Combine(publishDir, $"{assemblyName}.exe")))
			Directory.Delete(publishDir, recursive: true);
	}

	/// <summary>Zips a folder, marking the given files as programs also when packing on Windows.</summary>
	internal static void CreateZip(string folder, string zipPath, string[] programs)
	{
		const int UnixProgram = 0b1_000_000_111_101_101 << 16; // a regular file, rwxr-xr-x
		using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
		foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
		{
			string name = Path.GetRelativePath(folder, file).Replace('\\', '/');
			var entry = zip.CreateEntryFromFile(file, name);
			if (programs.Contains(name)) entry.ExternalAttributes = UnixProgram;
		}
	}

	/// <summary>A title as part of a file name, without the characters some system refuses in one.</summary>
	internal static string FileNameFrom(string title) =>
		string.Concat(title.Select(c => c < ' ' || "<>:\"/\\|?*".Contains(c) ? '_' : c));

	private static string GetDefaultRuntime()
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			return RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "win-arm64" : "win-x64";
		if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			return RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "osx-arm64" : "osx-x64";
		return RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "linux-arm64" : "linux-x64";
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
