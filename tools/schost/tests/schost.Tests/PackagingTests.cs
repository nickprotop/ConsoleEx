// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.IO.Compression;
using ScHost.Commands;
using ScHost.Models;
using ScHost.Packaging;
using ScHost.Terminal;
using Xunit;

namespace ScHost.Tests;

/// <summary>
/// What a user gets: a folder that works wherever it is put, on the platform it was packed for.
/// </summary>
public sealed class PackagingTests : IDisposable
{
	/// <summary>Everything a shell, a batch file and a desktop entry each treat as special.</summary>
	private const string AwkwardTitle = "It's 100% [\"mine\"] $HOME `x`";

	private readonly string _dir = Directory.CreateTempSubdirectory("schost it's $1 ").FullName;

	public void Dispose() => Directory.Delete(_dir, recursive: true);

	private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_dir, name)).FullName;

	private static void WriteProgram(string path, string script)
	{
		File.WriteAllText(path, "#!/bin/sh\n" + script + "\n");
		if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
	}

	private static string Run(string program, IEnumerable<string> args, params (string Name, string? Value)[] environment)
	{
		var start = new ProcessStartInfo(program, args) { RedirectStandardOutput = true, RedirectStandardError = true };
		foreach (var (name, value) in environment)
		{
			if (value == null) start.Environment.Remove(name);
			else start.Environment[name] = value;
		}
		using var process = Process.Start(start)!;
		string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
		process.WaitForExit();
		return output;
	}

	/// <summary>Packs a stand-in application, then moves the folder away from where it was packed.</summary>
	private string PackAndMove(SchostConfig config)
	{
		string packed = Folder("packed");
		WriteProgram(Path.Combine(packed, config.AssemblyName!), "echo \"app got: $*\"");
		ShortcutCreator.CreateLauncher(config, "linux-x64", packed);
		string moved = Path.Combine(_dir, "moved \"here\" 50%");
		Directory.Move(packed, moved);
		return moved;
	}

	[Theory]
	[InlineData("win-x64", "App.cmd")]
	[InlineData("linux-arm64", "App.sh")]
	[InlineData("osx-arm64", "App.command")]
	public void TheLauncherIsForThePlatformThatWasPackedFor(string runtime, string expected)
	{
		string dir = Folder(runtime);
		string path = ShortcutCreator.CreateLauncher(new SchostConfig { AssemblyName = "App" }, runtime, dir);
		Assert.Equal(expected, Path.GetFileName(path));
		Assert.DoesNotContain(_dir, File.ReadAllText(path));
	}

	[Fact]
	public void TheLinuxLauncherStartsTheProgramWhereverTheFolderIs()
	{
		if (OperatingSystem.IsWindows()) return;
		string moved = PackAndMove(new SchostConfig { AssemblyName = "My.App", Title = AwkwardTitle });
		string output = Run(Path.Combine(moved, "My.App.sh"), ["one", "two words"], ("DISPLAY", null), ("WAYLAND_DISPLAY", null));
		Assert.Equal("app got: one two words\n", output);
	}

	[Theory]
	[InlineData(null, "xdg-terminal-exec", "[--]")]
	[InlineData(100, "kitty", "[--title=" + AwkwardTitle + "]")]
	public void TheLinuxLauncherOpensTheUsersTerminal(int? columns, string terminal, string expected)
	{
		if (OperatingSystem.IsWindows()) return;
		string moved = PackAndMove(new SchostConfig { AssemblyName = "App", Title = AwkwardTitle, Columns = columns, Rows = columns });

		// A machine with only this terminal, which says how it was called and runs what it was given.
		string bin = Folder("bin");
		foreach (string tool in new[] { "sh", "dirname", "readlink" }) File.CreateSymbolicLink(Path.Combine(bin, tool), $"/bin/{tool}");
		WriteProgram(Path.Combine(bin, terminal), "for a; do echo \"[$a]\"; program=$a; done; exec \"$program\" started");

		string output = Run(Path.Combine(moved, "App.sh"), [], ("DISPLAY", ":99"), ("PATH", bin));
		Assert.Contains(expected, output);
		Assert.Contains("app got: started", output);
	}

	[Fact]
	public void TheLinuxLauncherAddsItselfToTheMenuAndRemovesItself()
	{
		if (OperatingSystem.IsWindows()) return;
		string moved = PackAndMove(new SchostConfig { AssemblyName = "App", Title = "My App" });
		string data = Folder("data");
		string entry = Path.Combine(data, "applications", "App.desktop");

		Run(Path.Combine(moved, "App.sh"), ["--install"], ("XDG_DATA_HOME", data));
		string[] lines = File.ReadAllLines(entry);
		Assert.Contains("Name=My App", lines);
		Assert.Contains($"Exec=sh {LinuxTerminal.DesktopQuote(Path.Combine(moved, "App.sh"))}", lines);
		Assert.Contains($"Icon={Path.Combine(moved, "App.svg")}", lines);

		Run(Path.Combine(moved, "App.sh"), ["--uninstall"], ("XDG_DATA_HOME", data));
		Assert.False(File.Exists(entry));
	}

	[Fact]
	public void AWindowsLauncherSizesTheWindowAndKeepsTheTitle()
	{
		var config = new SchostConfig { AssemblyName = "App", Title = "100% \"mine\"", Columns = 120, Rows = 35 };
		string text = File.ReadAllText(ShortcutCreator.CreateLauncher(config, "win-x64", Folder("w")));
		Assert.Contains("wt.exe --size 120,35 new-tab --title \"100%% 'mine'\" -- \"%~dp0App.exe\"", text);
		Assert.Equal(text.Count(c => c == '\n'), text.Count(c => c == '\r'));
	}

	[Fact]
	public void WindowsTerminalUsesTheProfileOnlyWhenItIsThere()
	{
		var config = new SchostConfig { AssemblyName = "App", Title = "\"mine\"", Columns = 120, Rows = 35, FontSize = 20 };

		Assert.Equal("--size 120,35 new-tab --title \"'mine'\" -- \"C:\\App.exe\"", WindowsTerminal.LaunchArguments(config, false, @"C:\App.exe"));
		Assert.Contains("schost install --exe \"C:\\App.exe\"", WindowsTerminal.ProfileHint(config, false, @"C:\App.exe"));

		Assert.Contains("--profile \"'mine'\"", WindowsTerminal.LaunchArguments(config, true, @"C:\App.exe"));
		Assert.Contains("may not be 120 x 35", WindowsTerminal.ProfileHint(config, true, @"C:\App.exe"));

		Assert.Null(WindowsTerminal.ProfileHint(new SchostConfig { Columns = 120, Rows = 35 }, false, @"C:\App.exe"));
	}

	[Fact]
	public void TheWindowsProfileHasTheNameItIsStartedByAndOnlyWhatIsConfigured()
	{
		string json = WindowsTerminal.ProfileJson(new SchostConfig { Title = "\"mine\"", FontSize = 20 }, "/my apps/App");
		var profile = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("profiles")[0];
		Assert.Equal("'mine'", profile.GetProperty("name").GetString());
		Assert.Equal("\"/my apps/App\"", profile.GetProperty("commandline").GetString());
		Assert.Equal(20, profile.GetProperty("font").GetProperty("size").GetInt32());
		Assert.False(profile.GetProperty("font").TryGetProperty("face", out _));
		Assert.False(profile.TryGetProperty("colorScheme", out _));
	}

	[Fact]
	public void TheZipMarksItsProgramsAsPrograms()
	{
		string folder = Folder("z");
		File.WriteAllText(Path.Combine(folder, "App"), "x");
		File.WriteAllText(Path.Combine(folder, "data.txt"), "x");
		string zip = Path.Combine(_dir, "a.zip");
		PackCommand.CreateZip(folder, zip, ["App"]);
		using var read = ZipFile.OpenRead(zip);
		Assert.Equal(0b111_101_101, (read.GetEntry("App")!.ExternalAttributes >> 16) & 0b111_111_111);
		Assert.Equal(0, (read.GetEntry("data.txt")!.ExternalAttributes >> 16) & 0b001_001_001);
	}

	[Theory]
	[InlineData("My App", "My App")]
	[InlineData("a/b: \"c\"?", "a_b_ _c__")]
	public void ATitleBecomesAFileNameEverySystemAccepts(string title, string expected) =>
		Assert.Equal(expected, PackCommand.FileNameFrom(title));

	[Fact]
	public void RunFindsTheNewestBuildOfAnyFramework()
	{
		string name = OperatingSystem.IsWindows() ? "My.App.exe" : "My.App";
		void Built(string framework, int minutesAgo)
		{
			string dir = Folder(Path.Combine("bin", "Debug", framework));
			File.WriteAllText(Path.Combine(dir, name), "");
			File.WriteAllText(Path.Combine(dir, "My.App.dll"), "");
			File.SetLastWriteTimeUtc(Path.Combine(dir, "My.App.dll"), DateTime.UtcNow.AddMinutes(-minutesAgo));
		}
		Built("net8.0", 1);
		Built("net10.0", 60);
		Built(Path.Combine("net12.0", "publish"), 0);
		Assert.Equal(Path.Combine(_dir, "bin", "Debug", "net8.0", name), RunCommand.FindBuiltExecutable("My.App", _dir));
		Assert.Null(RunCommand.FindBuiltExecutable("Other", _dir));
	}
}
