// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Windows;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.FocusManagement;

public class KeyReleaseTests
{
	private static readonly ConsoleKeyInfo Enter = new('\r', ConsoleKey.Enter, false, false, false);
	private static readonly ConsoleKeyInfo Space = new(' ', ConsoleKey.Spacebar, false, false, false);

	private sealed class ReleaseButton : ButtonControl, IInteractiveControl
	{
		internal bool WantsRelease { get; set; } = true;
		internal bool Accept { get; set; } = true;
		internal Action? OnPress { get; set; }
		internal List<ConsoleKeyInfo> Presses { get; } = new();
		internal List<(ConsoleKeyInfo Key, bool Cancelled)> Releases { get; } = new();

		bool IInteractiveControl.WantsKeyRelease => WantsRelease;

		/// <inheritdoc/>
		bool IInteractiveControl.ProcessKey(ConsoleKeyInfo key)
		{
			Presses.Add(key);
			OnPress?.Invoke();
			return Accept;
		}

		/// <inheritdoc/>
		void IInteractiveControl.ProcessKeyRelease(ConsoleKeyInfo key, bool cancelled) =>
			Releases.Add((key, cancelled));
	}

	private static (ConsoleWindowSystem System, Window Window, ReleaseButton Button) Setup()
	{
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system) { Width = 60, Height = 10 };
		var button = new ReleaseButton();
		window.AddControl(button);
		system.AddWindow(window);
		window.FocusManager.SetFocus(button, FocusReason.Keyboard);
		return (system, window, button);
	}

	private static void Send(ConsoleWindowSystem system, ConsoleKeyInfo key, KeyPhase phase)
	{
		system.InputStateService.EnqueueTransition(new KeyInputEvent(key, phase));
		system.Input.ProcessInput();
	}

	/// <summary>Checks that normal keys work without either opt-in or physical phase information.</summary>
	/// <remarks>Exercise fallback input before and after the application requests release reports.</remarks>
	[Fact]
	public void RequiresBothOptInsAndAPhysicalPress()
	{
		var (system, window, button) = Setup();
		var focus = window.FocusManager;
		Assert.False(focus.TrackKeyRelease);
		Assert.False(((IInteractiveControl)new ListControl()).WantsKeyRelease);
		button.OnPress = () => Assert.Null(focus.PressedControl);
		Send(system, Enter, KeyPhase.Down);
		Send(system, Enter, KeyPhase.Up);
		focus.TrackKeyRelease = true;
		button.WantsRelease = false;
		Send(system, Space, KeyPhase.Down);
		Send(system, Space, KeyPhase.Up);
		button.WantsRelease = true;
		system.InputStateService.EnqueueKey(Enter);
		system.Input.ProcessInput();
		Assert.Equal(new[] { Enter, Space, Enter }, button.Presses);
		Assert.Empty(button.Releases);
	}

	private static (ConsoleWindowSystem System, Window Window, ButtonControl Button) SetupNavigationButton()
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(100, 30);
		var window = new Window(system) { Width = 100, Height = 30 };
		var button = new ButtonBuilder().WithText("Primary Action").WithWidth(24).Build();
		var nav = new NavigationViewBuilder()
			.AddItem("Buttons", content: panel => panel.AddControl(button))
			.Build();
		window.AddControl(nav);
		system.AddWindow(window);
		system.Render.UpdateDisplay();
		window.FocusManager.SetFocus(button, FocusReason.Keyboard);
		Assert.True(button.HasFocus);
		return (system, window, button);
	}

	private static Cell PaintLabel(ButtonControl button)
	{
		var buffer = new CharacterBuffer(24, 1);
		var bounds = new LayoutRect(0, 0, 24, 1);
		button.PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
		return buffer.GetCell(5, 0);
	}

	/// <summary>Checks the native button's appearance and click timing inside a navigation page.</summary>
	/// <remarks>Hold the key across a repeat and release it twice to catch premature or duplicate clicks.</remarks>
	/// <param name="key">Choose Enter or Space to exercise both keyboard activation paths.</param>
	[Theory]
	[InlineData(ConsoleKey.Enter)]
	[InlineData(ConsoleKey.Spacebar)]
	public void NavigationButtonClicksOnceOnRelease(ConsoleKey key)
	{
		var (system, window, button) = SetupNavigationButton();
		window.FocusManager.TrackKeyRelease = true;
		var activation = key == ConsoleKey.Enter ? Enter : Space;
		int clicks = 0, mouseClicks = 0;
		button.Click += (_, _) => clicks++;
		button.MouseClick += (_, _) => mouseClicks++;
		var ready = PaintLabel(button);

		Send(system, activation, KeyPhase.Down);
		Send(system, activation, KeyPhase.Repeat);
		var held = PaintLabel(button);
		Assert.Same(button, window.FocusManager.PressedControl);
		Assert.NotEqual(ready.Background, held.Background);
		Assert.Equal(ready.Character, held.Character);
		Assert.Equal((0, 0), (clicks, mouseClicks));

		Send(system, activation, KeyPhase.Up);
		Send(system, activation, KeyPhase.Up);
		Assert.Equal((1, 1), (clicks, mouseClicks));
		Assert.Equal(ready, PaintLabel(button));
	}

	/// <summary>Checks immediate activation on windows and terminals without tracked key releases.</summary>
	/// <remarks>Test a physical key with tracking off and a plain press with tracking on.</remarks>
	[Fact]
	public void NavigationButtonDoesNotWaitForAnUnavailableRelease()
	{
		var (system, window, button) = SetupNavigationButton();
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		Send(system, Enter, KeyPhase.Down);
		Assert.Equal(1, clicks);
		Send(system, Enter, KeyPhase.Up);
		window.FocusManager.TrackKeyRelease = true;
		system.InputStateService.EnqueueKey(Space);
		system.Input.ProcessInput();
		Assert.Equal(2, clicks);
		Assert.Null(window.FocusManager.PressedControl);
	}

	/// <summary>Checks that moving focus cancels the pressed appearance and the pending click.</summary>
	/// <remarks>Refocus the button before releasing Enter to verify that the old press stays cancelled.</remarks>
	[Fact]
	public void NavigationButtonLosesItsPressWhenFocusMoves()
	{
		var (system, window, button) = SetupNavigationButton();
		var focus = window.FocusManager;
		focus.TrackKeyRelease = true;
		button.FocusedBackgroundColor = Color.Transparent;
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		var ready = PaintLabel(button);

		Send(system, Enter, KeyPhase.Down);
		var held = PaintLabel(button);
		Assert.NotEqual(Color.Transparent, held.Foreground);
		Assert.NotEqual(held.Background, held.Foreground);
		focus.SetFocus(null, FocusReason.Keyboard);
		focus.SetFocus(button, FocusReason.Keyboard);
		Assert.Equal(ready, PaintLabel(button));
		Send(system, Enter, KeyPhase.Up);
		Assert.Equal(0, clicks);
	}

	/// <summary>Checks that cancelling a press restores the button and leaves the next press usable.</summary>
	/// <remarks>Restore the original focus and settings before key-up to detect stale activation.</remarks>
	/// <param name="disableButton">Disable the button when true, otherwise turn off tracking for the window.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void NavigationButtonCancelsHeldKey(bool disableButton)
	{
		var (system, window, button) = SetupNavigationButton();
		window.FocusManager.TrackKeyRelease = true;
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		var ready = PaintLabel(button);
		Send(system, Space, KeyPhase.Down);
		if (disableButton)
			button.IsEnabled = false;
		else
			window.FocusManager.TrackKeyRelease = false;
		button.IsEnabled = true;
		window.FocusManager.TrackKeyRelease = true;

		Assert.Null(window.FocusManager.PressedControl);
		Assert.Equal(ready, PaintLabel(button));
		Send(system, Space, KeyPhase.Up);
		Assert.Equal(0, clicks);
		Send(system, Enter, KeyPhase.Down);
		Send(system, Enter, KeyPhase.Up);
		Assert.Equal(1, clicks);
	}

	/// <summary>Checks the full input path from pressing a key to its matching release.</summary>
	/// <remarks>Interleave repeats and unrelated releases and change modifiers while holding the key.</remarks>
	[Fact]
	public void OnlyMatchingReleaseCompletesPressOnce()
	{
		var (system, window, button) = Setup();
		var focus = window.FocusManager;
		focus.TrackKeyRelease = true;
		button.OnPress = () => Assert.Same(button, focus.PressedControl);
		var shifted = new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, true, false, false);
		Send(system, shifted, KeyPhase.Down);
		Send(system, shifted, KeyPhase.Repeat);
		Send(system, Enter, KeyPhase.Up);
		Assert.Empty(button.Releases);
		Assert.Same(button, focus.PressedControl);
		Send(system, Space, KeyPhase.Up);
		Send(system, Space, KeyPhase.Up);
		Assert.Null(focus.PressedControl);
		Assert.Equal(shifted, Assert.Single(button.Presses));
		Assert.Equal((shifted, false), Assert.Single(button.Releases));
	}

	/// <summary>Checks that shortcuts and preview handlers get first refusal.</summary>
	/// <remarks>A consumed press must never arm the focused control or generate a release for it.</remarks>
	[Fact]
	public void GlobalShortcutThenPreviewCanConsumeThePress()
	{
		var (system, window, button) = Setup();
		window.FocusManager.TrackKeyRelease = true;
		int shortcuts = 0, previews = 0;
		system.RegisterGlobalShortcut(ConsoleModifiers.None, ConsoleKey.Enter, () => { shortcuts++; });
		window.PreviewKeyPressed += (_, args) =>
		{
			previews++;
			args.Handled = true;
		};
		Send(system, Enter, KeyPhase.Down);
		Send(system, Enter, KeyPhase.Up);
		Send(system, Space, KeyPhase.Down);
		Send(system, Space, KeyPhase.Up);
		Assert.Equal(1, shortcuts);
		Assert.Equal(1, previews);
		Assert.Empty(button.Presses);
		Assert.Empty(button.Releases);
		Assert.Null(window.FocusManager.PressedControl);
	}

	/// <summary>Checks that Tab cancels the original press, even if focus comes back before key-up.</summary>
	/// <remarks>Include a repeat after traversal to detect accidental activation of the next control.</remarks>
	[Fact]
	public void FocusChangeCancelsImmediatelyAndRepeatCannotRetarget()
	{
		var (system, window, button) = Setup();
		var other = new ReleaseButton();
		window.AddControl(other);
		var focus = window.FocusManager;
		focus.TrackKeyRelease = true;
		focus.SetFocus(button, FocusReason.Keyboard);
		Send(system, Enter, KeyPhase.Down);
		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\t', ConsoleKey.Tab, false, false, false));
		system.Input.ProcessInput();
		Assert.Same(other, focus.FocusedControl);
		Assert.Null(focus.PressedControl);
		Assert.Equal((Enter, true), Assert.Single(button.Releases));
		Send(system, Enter, KeyPhase.Repeat);
		Assert.Empty(other.Presses);
		Assert.Empty(other.Releases);
		focus.SetFocus(button, FocusReason.Keyboard);
		Send(system, Enter, KeyPhase.Up);
		Assert.Single(button.Releases);
	}

	/// <summary>Checks that a capturing portal cancels the gesture without moving focus.</summary>
	/// <remarks>A passive overlay must leave the same gesture intact.</remarks>
	/// <param name="captures">True for an interactive menu, false for a passive overlay.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void OnlyAKeyboardCaptureCancelsTheWindowPress(bool captures)
	{
		var (system, window, button) = Setup();
		window.FocusManager.TrackKeyRelease = true;
		Send(system, Enter, KeyPhase.Down);
		system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(
			Content: new ListControl(),
			Bounds: new System.Drawing.Rectangle(5, 5, 20, 6),
			CapturesInput: captures));
		system.Input.ProcessInput();
		Assert.Equal(captures, window.FocusManager.PressedControl == null);
		Send(system, Enter, KeyPhase.Up);
		Assert.Equal((Enter, captures), Assert.Single(button.Releases));
	}

	/// <summary>Checks that a change in the control's opt-in ends its press.</summary>
	/// <remarks>Exercise cancellation on an idle tick before the terminal mode is restored.</remarks>
	[Fact]
	public void WithdrawingReleaseInterestCancelsWithoutWaitingForKeyUp()
	{
		var (system, window, button) = Setup();
		window.FocusManager.TrackKeyRelease = true;
		Send(system, Space, KeyPhase.Down);
		button.WantsRelease = false;
		system.Input.ProcessInput();
		Assert.Null(window.FocusManager.PressedControl);
		Assert.Equal((Space, true), Assert.Single(button.Releases));
	}

	/// <summary>Checks cleanup on an unhandled press or loss of tracking.</summary>
	/// <remarks>Use the same control for consecutive gestures to catch stale ownership.</remarks>
	[Fact]
	public void DeclinedPressDoesNotArmAndTurningOffCancels()
	{
		var (system, window, button) = Setup();
		var focus = window.FocusManager;
		focus.TrackKeyRelease = true;
		button.Accept = false;
		Send(system, Space, KeyPhase.Down);
		Assert.Null(focus.PressedControl);
		Send(system, Space, KeyPhase.Up);
		Assert.Empty(button.Releases);
		button.Accept = true;
		Send(system, Enter, KeyPhase.Down);
		focus.TrackKeyRelease = false;
		Assert.Null(focus.PressedControl);
		Send(system, Enter, KeyPhase.Up);
		Assert.Equal((Enter, true), Assert.Single(button.Releases));
	}
}
