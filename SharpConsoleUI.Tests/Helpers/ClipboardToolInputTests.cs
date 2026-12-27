// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Charlie
// Email: linux-charlie@ogmaintelligence.ai
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Helpers;
using Xunit;

namespace SharpConsoleUI.Tests.Helpers;

/// <summary>
/// The bytes a copy hands to the clipboard tool, which become the clipboard as they are.
/// </summary>
/// <remarks>
/// A script stands in for each tool, first on the PATH, and keeps what it reads. The real tools are not started, so
/// the clipboard of the person running the tests stays as it was. Windows has none of these tools.
/// </remarks>
[Collection("EnvSerial")]
public class ClipboardToolInputTests : IDisposable
{
	private static readonly TimeSpan CopyTimeout = TimeSpan.FromSeconds(10);

	private readonly string _dir = Directory.CreateTempSubdirectory("clip-input-").FullName;
	private readonly string? _savedPath = Environment.GetEnvironmentVariable("PATH");

	public ClipboardToolInputTests() =>
		Environment.SetEnvironmentVariable("PATH", _dir + Path.PathSeparator + _savedPath);

	public void Dispose()
	{
		Environment.SetEnvironmentVariable("PATH", _savedPath);
		ClipboardHelper.ForceBackendForTests(ClipboardBackend.InternalFallback);
		Directory.Delete(_dir, recursive: true);
	}

	/// <summary>
	/// THE TEXT AND NOTHING BEFORE IT. A UTF-8 BOM went first, so a pasted command started with an invisible
	/// character and the shell did not find it.
	/// </summary>
	[Theory]
	[InlineData(ClipboardBackend.WlClipboard, "wl-copy")]
	[InlineData(ClipboardBackend.Xclip, "xclip")]
	[InlineData(ClipboardBackend.Xsel, "xsel")]
	[InlineData(ClipboardBackend.Pbcopy, "pbcopy")]
	public void ACopy_GivesTheToolTheTextAsUtf8_WithoutABom(ClipboardBackend backend, string tool)
	{
		if (OperatingSystem.IsWindows())
			return;

		const string text = "echo naïve 中文 🚀";

		Assert.Equal(Encoding.UTF8.GetBytes(text), CopyThrough(backend, tool, text));
	}

	/// <summary>Copying nothing clears the clipboard. With the BOM it held one invisible character.</summary>
	[Fact]
	public void ACopyOfNothing_GivesTheToolNothing()
	{
		if (OperatingSystem.IsWindows())
			return;

		Assert.Empty(CopyThrough(ClipboardBackend.Xclip, "xclip", string.Empty));
	}

	private byte[] CopyThrough(ClipboardBackend backend, string tool, string text)
	{
		string script = Path.Combine(_dir, tool);
		string received = script + ".received";

		// Renamed once complete, so the file is never read half written.
		File.WriteAllText(script, "#!/bin/sh\ncat > \"$0.part\"\nmv \"$0.part\" \"$0.received\"\n");
		File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);

		ClipboardHelper.ForceBackendForTests(backend);
		ClipboardHelper.SetText(text);

		Assert.True(SpinWait.SpinUntil(() => File.Exists(received), CopyTimeout), $"{tool} was not given the copy.");
		return File.ReadAllBytes(received);
	}
}
