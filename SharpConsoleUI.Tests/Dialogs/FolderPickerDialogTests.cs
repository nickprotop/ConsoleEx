// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------
using SharpConsoleUI.Controls;
using SharpConsoleUI.Dialogs;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Dialogs;

/// <summary>
/// Drives the folder picker with keys sent through the input path, where the list and the
/// dialog both see each key.
/// </summary>
public sealed class FolderPickerDialogTests : IDisposable
{
	private static readonly ConsoleKeyInfo Enter = new('\r', ConsoleKey.Enter, false, false, false);
	private static readonly ConsoleKeyInfo Space = new(' ', ConsoleKey.Spacebar, false, false, false);
	private static readonly ConsoleKeyInfo CtrlD = new('\u0004', ConsoleKey.D, false, false, true);

	private readonly string _root;
	private readonly string _outer;
	private readonly string _inner;

	public FolderPickerDialogTests()
	{
		_root = Directory.CreateTempSubdirectory("picker").FullName;
		_outer = Path.Combine(_root, "outer");
		_inner = Path.Combine(_outer, "inner");
		Directory.CreateDirectory(_inner);
	}

	public void Dispose() => Directory.Delete(_root, recursive: true);

	[Fact]
	public async Task EnterOnSubfolder_OpensIt()
	{
		var (sys, list, result) = Open(_outer);
		list.SelectedIndex = list.Items.FindIndex(i => i.Text.Contains("inner"));

		Press(sys, Enter);

		Assert.Equal(_inner, await SelectCurrentFolder(sys, result));
	}

	[Fact]
	public async Task EnterOnParentEntry_GoesUpOneFolder()
	{
		var (sys, list, result) = Open(_inner);
		list.SelectedIndex = 0;

		Press(sys, Enter);

		Assert.Equal(_outer, await SelectCurrentFolder(sys, result));
	}

	[Fact]
	public async Task EnterOnPlace_OpensThatPlace()
	{
		var (sys, list, result) = Open(_inner);
		Press(sys, CtrlD);
		var place = Path.GetPathRoot(_inner)!;
		list.SelectedIndex = list.Items.FindIndex(i => i.Tag is string path && path == place);
		Assert.True(list.SelectedIndex >= 0, $"no place for {place}");

		Press(sys, Enter);

		Assert.Equal(place, await SelectCurrentFolder(sys, result));
	}

	private static (ConsoleWindowSystem Sys, ListControl List, Task<string?> Result) Open(string path)
	{
		var sys = TestWindowSystemBuilder.CreateTestSystem(100, 30);
		var result = FolderPickerDialog.ShowAsync(sys, startPath: path);
		var list = sys.WindowStateService.ActiveWindow!.FindControl<ListControl>("FolderList")!;
		Assert.True(list.HasFocus);
		return (sys, list, result);
	}

	private static void Press(ConsoleWindowSystem sys, ConsoleKeyInfo key)
	{
		sys.InputStateService.EnqueueKey(key);
		sys.Input.ProcessInput();
		sys.Render.UpdateDisplay();
	}

	private static Task<string?> SelectCurrentFolder(ConsoleWindowSystem sys, Task<string?> result)
	{
		Press(sys, Space);
		Assert.True(result.IsCompleted, "Space selects the current folder and closes the dialog");
		return result;
	}
}
