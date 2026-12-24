// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Core;

/// <summary>
/// Work that has been picked up and is not finished yet is still outstanding.
/// </summary>
/// <remarks>
/// A window's pending work is cleared when a frame STARTS and a key leaves its
/// queue before it is handled, so for that long nothing was waiting and the
/// system read as settled with the old picture still on the screen. Each test
/// holds the system still at one of those moments and asks.
/// </remarks>
public class SettledWhileWorkingTests
{
	private const int TimeoutMs = 5000;

	/// <summary>Paints a word, and can be held in the middle of painting it.</summary>
	private sealed class HeldPaint : BaseControl
	{
		private readonly SemaphoreSlim _pass = new(0);
		private readonly SemaphoreSlim _painting = new(0);
		private volatile bool _held;

		public string Word { get; set; } = "old";

		public override int? ContentWidth => 10;

		/// <summary>Changes the word and holds the frame that paints it.</summary>
		public void Hold() => _held = true;

		public void Say(string word)
		{
			Word = word;
			Invalidate(Invalidation.Repaint);
		}

		public void WaitUntilPainting() => Assert.True(_painting.Wait(TimeoutMs), "the frame never started");

		public void LetOneFrameThrough() => _pass.Release();

		public void LetGo()
		{
			_held = false;
			_pass.Release();
		}

		public override LayoutSize MeasureDOM(LayoutConstraints constraints) => new(10, 1);

		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color defaultFg, Color defaultBg)
		{
			string word = Word;

			if (_held)
			{
				_painting.Release();
				_pass.Wait(TimeoutMs);
			}

			for (int i = 0; i < word.Length; i++)
				buffer.SetNarrowCell(bounds.X + i, bounds.Y, word[i], Color.White, Color.Black);
		}
	}

	/// <summary>Keeps a caller from continuing until it is let go.</summary>
	private sealed class HeldContext : SynchronizationContext
	{
		private readonly ManualResetEventSlim _open = new();

		public void LetGo() => _open.Set();

		public override void Post(SendOrPostCallback d, object? state) =>
			ThreadPool.QueueUserWorkItem(_ =>
			{
				_open.Wait(TimeoutMs);
				d(state);
			});
	}

	private static async Task<(ConsoleWindowSystem System, HeadlessConsoleDriver Driver, HeldPaint Control, Window Window, IDisposable Session)> Running()
	{
		var driver = new HeadlessConsoleDriver(60, 12);
		var system = new ConsoleWindowSystem(driver);
		var control = new HeldPaint();
		var window = new WindowBuilder(system).WithTitle("W").Maximized().AddControl(control).BuildAndShow();
		var session = system.RunInBackground();

		await system.WaitUntilSettledAsync().WaitAsync(TimeSpan.FromMilliseconds(TimeoutMs));

		return (system, driver, control, window, session);
	}

	private static bool Shows(HeadlessConsoleDriver driver, string text) =>
		string.Join('\n', driver.CaptureComposed()!.ToLines()).Contains(text);

	[Fact]
	public async Task A_frame_being_drawn_is_not_settled()
	{
		var (system, driver, control, _, session) = await Running();
		using var _s = session;

		control.Hold();
		control.Say("new");
		control.WaitUntilPainting();

		bool settled = system.IsSettled;
		string blockers = system.SettleBlockers();
		bool shown = Shows(driver, "new");
		control.LetGo();

		Assert.False(shown, "the frame was not held, so nothing was measured");
		Assert.False(settled, "settled with the old picture still on the screen");
		Assert.Contains("frame", blockers);

		await system.WaitUntilSettledAsync().WaitAsync(TimeSpan.FromMilliseconds(TimeoutMs));
		Assert.True(Shows(driver, "new"));
	}

	[Fact]
	public async Task Waiting_outlasts_the_frame_that_draws_the_change()
	{
		// The change arrives while an earlier frame is being drawn. That frame
		// satisfies "a frame since the call" without having the change in it.
		var (system, driver, control, _, session) = await Running();
		using var _s = session;

		control.Hold();
		control.Say("mid");
		control.WaitUntilPainting();
		control.Say("new");

		// The caller gets to look again only once the second frame has started:
		// the unlucky moment, on every run instead of now and then.
		var caller = new HeldContext();
		var before = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(caller);
		var wait = system.WaitUntilSettledAsync();
		SynchronizationContext.SetSynchronizationContext(before);

		control.LetOneFrameThrough();
		control.WaitUntilPainting();
		caller.LetGo();

		// The frame with the change is held, so the wait has nothing to return for.
		bool early = await Task.WhenAny(wait, Task.Delay(300)) == wait;
		bool shown = Shows(driver, "new");
		control.LetGo();

		Assert.False(shown, "the second frame was not held, so nothing was measured");
		Assert.False(early, "the wait returned before the change was on the screen");

		await wait.WaitAsync(TimeSpan.FromMilliseconds(TimeoutMs));
		Assert.True(Shows(driver, "new"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Input_being_handled_is_not_settled(bool paste)
	{
		var (system, driver, _, window, session) = await Running();
		using var _s = session;
		using var inside = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();

		void Handle()
		{
			inside.Set();
			release.Wait(TimeoutMs);
		}

		if (paste)
		{
			var prompt = SharpConsoleUI.Builders.Controls.Prompt("> ").OnInputChanged((object? _, string _) => Handle()).Build();
			system.EnqueueOnUIThread(() =>
			{
				window.AddControl(prompt);
				window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
			});
			await system.WaitUntilSettledAsync().WaitAsync(TimeSpan.FromMilliseconds(TimeoutMs));
			system.InputStateService.EnqueuePaste("text");
		}
		else
		{
			window.PreviewKeyPressed += (_, _) => Handle();
			driver.SimulateKeyPress(new ConsoleKeyInfo('a', ConsoleKey.A, false, false, false));
		}

		Assert.True(inside.Wait(TimeoutMs), "the handler never ran");
		bool settled = system.IsSettled;
		string blockers = system.SettleBlockers();
		release.Set();

		Assert.False(settled, "settled while the input was being handled");
		Assert.Contains("handler", blockers);
		await system.WaitUntilSettledAsync().WaitAsync(TimeSpan.FromMilliseconds(TimeoutMs));
	}

	[Theory]
	[InlineData("bar")]
	[InlineData("desktop")]
	[InlineData("popup")]
	public void A_part_of_the_screen_waiting_to_be_drawn_is_not_settled(string part)
	{
		var driver = new HeadlessConsoleDriver(60, 12);
		var system = new ConsoleWindowSystem(driver);
		new WindowBuilder(system).WithTitle("W").Maximized().BuildAndShow();
		if (part == "popup") system.ToastService.Show("hello", SharpConsoleUI.Core.NotificationSeverity.Info);
		system.ProcessOnce();
		system.ProcessOnce();

		if (part == "bar") system.PanelStateService.TopStatus = "busy";
		if (part == "desktop") system.Render.DesktopNeedsRender = true;
		if (part == "popup")
		{
			Assert.NotEmpty(system.DesktopPortalService.Portals);
			system.DesktopPortalService.Portals[0].IsDirty = true;
		}

		Assert.False(system.IsSettled, $"settled with the {part} still to be drawn");

		system.ProcessOnce();
		Assert.DoesNotContain("screen", system.SettleBlockers());
	}

	[Fact]
	public async Task Input_sent_and_settled_means_its_effect_is_on_the_screen()
	{
		// The real use, with nothing held: press a key, wait until the system is
		// settled, look. It was wrong almost every time once a paint took 2 ms.
		var (system, driver, control, window, session) = await Running();
		using var _s = session;
		string next = "";

		window.PreviewKeyPressed += (_, _) => control.Say(next);

		for (int i = 0; i < 50; i++)
		{
			string word = $"word{i:00}";
			next = word;
			driver.SimulateKeyPress(new ConsoleKeyInfo('a', ConsoleKey.A, false, false, false));

			Assert.True(SpinWait.SpinUntil(() => system.IsSettled, TimeoutMs), system.SettleBlockers());
			Assert.True(Shows(driver, word), $"settled without {word} on the screen");
		}
	}
}
