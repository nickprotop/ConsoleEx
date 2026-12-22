// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;
using Color = Spectre.Console.Color;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// The reactive contract has a second half that is easy to miss: setting a property to the value
/// it already holds must NOT invalidate. Without a change-guard an app that re-applies its colors
/// every frame (a theme sync, a binding that pushes on every tick) repaints forever, and nothing
/// on screen ever changes to show why.
///
/// Each test renders once to drain PendingWork to None, writes the SAME value back, and asserts
/// nothing was requested. A redundant write to one of these is appearance-only, so the failure it
/// guards against is a Repaint storm rather than a wrong pixel.
/// </summary>
public class TabControlSetterGuardTests
{
	#region Helpers

	private static (ConsoleWindowSystem system, Window window, TabControl tabs) NewTabWindow(int w = 50, int h = 20)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(w + 4, h + 4);
		var window = new Window(system)
		{
			Title = "Tabs",
			Left = 0,
			Top = 0,
			Width = w,
			Height = h
		};
		var tabs = new TabControl();
		tabs.AddTab("One", new MarkupControl(new List<string> { "page one" }));
		tabs.AddTab("Two", new MarkupControl(new List<string> { "page two" }));
		window.AddControl(tabs);
		system.AddWindow(window);
		return (system, window, tabs);
	}

	private static void Render(Window window)
	{
		var region = new List<Rectangle> { new Rectangle(0, 0, Math.Max(1, window.Width), Math.Max(1, window.Height)) };
		window.RenderAndGetVisibleContent(region);
	}

	/// <summary>
	/// Applies <paramref name="write"/> once (establishing a known value), renders to settle, then
	/// applies it a second time and asserts the redundant write requested nothing.
	/// </summary>
	private static void AssertRedundantWriteIsFree(Action<TabControl> write)
	{
		var (_, window, tabs) = NewTabWindow();

		write(tabs);
		Render(window);
		Assert.Equal(FrameWork.None, window.PendingWork);

		// Same value again: the guard must swallow it.
		write(tabs);

		Assert.Equal(FrameWork.None, window.PendingWork);
	}

	#endregion

	[Fact]
	public void HeaderStyle_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.HeaderStyle = TabHeaderStyle.Separator);

	[Fact]
	public void ActiveFocusedForegroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.ActiveFocusedForegroundColor = Color.Red);

	[Fact]
	public void ActiveFocusedBackgroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.ActiveFocusedBackgroundColor = Color.Red);

	[Fact]
	public void ActiveUnfocusedForegroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.ActiveUnfocusedForegroundColor = Color.Red);

	[Fact]
	public void ActiveUnfocusedBackgroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.ActiveUnfocusedBackgroundColor = Color.Red);

	[Fact]
	public void InactiveFocusedForegroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.InactiveFocusedForegroundColor = Color.Red);

	[Fact]
	public void InactiveFocusedBackgroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.InactiveFocusedBackgroundColor = Color.Red);

	[Fact]
	public void InactiveUnfocusedForegroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.InactiveUnfocusedForegroundColor = Color.Red);

	[Fact]
	public void InactiveUnfocusedBackgroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.InactiveUnfocusedBackgroundColor = Color.Red);

	[Fact]
	public void SeparatorColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.SeparatorColor = Color.Red);

	[Fact]
	public void BackgroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.BackgroundColor = Color.Red);

	[Fact]
	public void ForegroundColor_SetToSameValue_DoesNotInvalidate()
		=> AssertRedundantWriteIsFree(t => t.ForegroundColor = Color.Red);

	[Fact]
	public void NullToNull_DoesNotInvalidate()
	{
		// The tab-specific overrides all default to null. Writing null over null is the shape a
		// theme sync produces when the app has set no override at all, and it must also be free.
		// BackgroundColor/ForegroundColor are excluded: they are non-nullable Color with a
		// theme-resolving getter, so null is not a value they can take.
		var (_, window, tabs) = NewTabWindow();
		Render(window);
		Assert.Equal(FrameWork.None, window.PendingWork);

		tabs.ActiveFocusedForegroundColor = null;
		tabs.SeparatorColor = null;

		Assert.Equal(FrameWork.None, window.PendingWork);
	}

	[Fact]
	public void GenuineChange_StillInvalidates()
	{
		// The guard must not be a mute button: a real change still has to reach the screen.
		var (_, window, tabs) = NewTabWindow();
		tabs.ActiveFocusedForegroundColor = Color.Red;
		Render(window);
		Assert.Equal(FrameWork.None, window.PendingWork);

		tabs.ActiveFocusedForegroundColor = Color.Blue;

		Assert.Equal(FrameWork.Repaint, window.PendingWork);
	}

	[Fact]
	public void BackgroundColor_SetToTheResolvedValue_StillInvalidates()
	{
		// BackgroundColor's getter resolves through the container/theme, so it reports a colour
		// even when no override is set. A guard written against the GETTER would read that
		// resolved colour, see the incoming value match, and swallow a write that genuinely
		// changes the control from "inherit" to "pinned". The guard compares the backing field,
		// so pinning the currently-inherited colour is still a change.
		var (_, window, tabs) = NewTabWindow();
		Render(window);
		Assert.Equal(FrameWork.None, window.PendingWork);

		tabs.BackgroundColor = tabs.BackgroundColor;

		Assert.Equal(FrameWork.Repaint, window.PendingWork);
	}

	[Fact]
	public void SelectOnRightClick_SetToSameValue_RaisesNoPropertyChanged()
	{
		// This one invalidates nothing by design (it changes how a right-click is handled, not
		// how anything is drawn), so PendingWork cannot observe it. Its reactive surface is
		// INotifyPropertyChanged, and a redundant write must stay off that too.
		var (_, _, tabs) = NewTabWindow();
		tabs.SelectOnRightClick = true;

		var raised = new List<string?>();
		tabs.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

		tabs.SelectOnRightClick = true;
		Assert.Empty(raised);

		tabs.SelectOnRightClick = false;
		Assert.Single(raised);
	}

	[Fact]
	public void GenuineHeaderStyleChange_StillRelayouts()
	{
		var (_, window, tabs) = NewTabWindow();
		tabs.HeaderStyle = TabHeaderStyle.Separator;
		Render(window);
		Assert.Equal(FrameWork.None, window.PendingWork);

		tabs.HeaderStyle = TabHeaderStyle.AccentedSeparator;

		Assert.Equal(FrameWork.Relayout, window.PendingWork);
	}
}
