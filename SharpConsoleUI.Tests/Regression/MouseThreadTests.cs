// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Drawing;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Logging;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// The driver reads the mouse and watches the terminal's size on threads of its own. What they lead to
/// happens on the UI thread, in the order it arrived. Every test runs the real loop and plays the driver.
/// </summary>
public class MouseThreadTests
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

	private sealed class Clock : TimeProvider
	{
		private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
		public override DateTimeOffset GetUtcNow() => _now;
		public void Advance(int ms) => _now = _now.AddMilliseconds(ms);
	}

	private static (ConsoleWindowSystem System, HeadlessConsoleDriver Driver) Create(TimeProvider? time = null)
	{
		var driver = new HeadlessConsoleDriver(100, 30);
		var options = ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		};
		if (time != null) options = options with { Time = new TimeOptions { Mouse = time } };
		return (new ConsoleWindowSystem(driver, options), driver);
	}

	private static Window Show(ConsoleWindowSystem system, params IWindowControl[] controls)
	{
		var builder = new WindowBuilder(system).AtPosition(0, 0).WithSize(45, 14).HideTitleButtons().Movable(false).Resizable(false);
		foreach (var control in controls) builder.AddControl(control);
		return builder.BuildAndShow();
	}

	private static void Until(Func<bool> done, string what) =>
		Assert.True(SpinWait.SpinUntil(done, Patience), $"still waiting for {what}");

	/// <summary>Keeps the UI thread busy until disposed, as a slow frame or handler does.</summary>
	private sealed class Stall : IDisposable
	{
		private readonly ManualResetEventSlim _release = new();

		public Stall(ConsoleWindowSystem system)
		{
			var stalled = new ManualResetEventSlim();
			system.EnqueueOnUIThread(() => { stalled.Set(); _release.Wait(Patience); });
			Assert.True(stalled.Wait(Patience));
		}

		public void Dispose() => _release.Set();
	}

	[Fact]
	public void HandlersRunOnTheUiThread()
	{
		var (system, driver) = Create();
		var threads = new ConcurrentQueue<(string Who, bool OnUi)>();
		var button = Ctl.Button("press").OnClick((_, _) => threads.Enqueue(("click", system.IsOnUIThread))).Build();
		Show(system, button);
		system.PreviewMouseEvent += (_, _) => threads.Enqueue(("preview", system.IsOnUIThread));
		using var session = system.RunInBackground();

		driver.SimulateClick(new Point(3, 1));

		Until(() => threads.Any(t => t.Who == "click"), "the click");
		Assert.Contains(threads, t => t.Who == "preview");
		Assert.All(threads, t => Assert.True(t.OnUi, t.Who));
	}

	[Fact]
	public void KeysClicksAndPastes_AreHandledInTheOrderTheyArrived()
	{
		var (system, driver) = Create();
		var first = Ctl.Prompt("1:").Build();
		var second = Ctl.Prompt("2:").Build();
		var window = Show(system, first, second);
		window.FocusManager.SetFocus(first, FocusReason.Programmatic);
		using var session = system.RunInBackground();
		void Type(char c) => system.InputStateService.EnqueueKey(new ConsoleKeyInfo(c, ConsoleKey.A, false, false, false));

		using (new Stall(system))
		{
			Type('a');
			driver.SimulateClick(new Point(5, 2));
			Type('b');
			system.InputStateService.EnqueuePaste("cd");
			driver.SimulateClick(new Point(5, 1));
			Type('e');
		}

		Until(() => system.IsSettled, "the input to be handled");
		Assert.Equal("bcd", new string(second.Input.Order().ToArray()));
		Assert.Equal("ae", new string(first.Input.Order().ToArray()));
	}

	[Theory]
	[InlineData(100, 5000, true)]  // two quick clicks, seen late
	[InlineData(5000, 0, false)]   // two separate clicks, handled together
	public void AStall_DoesNotChangeWhatIsADoubleClick(int msBetween, int msStalledAfter, bool isDouble)
	{
		var clock = new Clock();
		var (system, driver) = Create(clock);
		Show(system, Ctl.Label("text"));
		int doubles = 0;
		system.PreviewMouseEvent += (_, e) => { if (e.HasFlag(MouseFlags.Button1DoubleClicked)) doubles++; };
		using var session = system.RunInBackground();

		using (new Stall(system))
		{
			driver.SimulateClick(new Point(3, 5));
			clock.Advance(msBetween);
			driver.SimulateClick(new Point(3, 5));
			clock.Advance(msStalledAfter);
		}

		Until(() => system.IsSettled, "the clicks to be handled");
		Assert.Equal(isDouble ? 1 : 0, doubles);
	}

	[Fact]
	public void AHeldButton_DoesNotRepeatWhileEarlierMouseInputIsWaiting()
	{
		if (OperatingSystem.IsWindows() && (Console.IsInputRedirected || Console.IsOutputRedirected))
			return; // the driver refuses to start under a test host there

		var driver = new NetConsoleDriver(RenderMode.Buffer);
		var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with { PipedInput = new PipedInputOptions(Enabled: false) });
		int raised = 0;
		driver.MouseEvent += (_, _, _) => raised++;

		system.InputStateService.EnqueueMouse(new MouseReport([MouseFlags.ReportMousePosition], new Point(1, 1), DateTime.UtcNow));
		driver.RepeatMouse(MouseFlags.Button1Pressed, new Point(1, 1));
		Assert.Equal(0, raised);

		system.Input.ProcessInput();
		driver.RepeatMouse(MouseFlags.Button1Pressed, new Point(1, 1));
		Assert.Equal(1, raised);
	}

	[Fact]
	public void AResize_IsAppliedOnTheUiThread()
	{
		var (system, driver) = Create();
		var window = Show(system, Ctl.Label("text"));
		var threads = new ConcurrentQueue<bool>();
		window.OnResize += (_, _) => threads.Enqueue(system.IsOnUIThread);
		using var session = system.RunInBackground();
		system.InvokeAsync(() => window.State = WindowState.Maximized).Wait(Patience);
		threads.Clear();

		driver.SimulateScreenResize(80, 24);

		Until(() => window.Width == 80 && window.Height == 24, "the window to follow");
		Assert.NotEmpty(threads);
		Assert.All(threads, Assert.True);
	}

	[Fact]
	public void AHandlerThatThrows_LosesItsOwnEventAndNothingElse()
	{
		var (system, driver) = Create();
		int clicks = 0;
		Show(system, Ctl.Button("press").OnClick((_, _) => { if (++clicks == 1) throw new InvalidOperationException("mine"); }).Build());
		using var session = system.RunInBackground();

		driver.SimulateClick(new Point(3, 1));
		Until(() => clicks == 1, "the first click");
		driver.SimulateClick(new Point(3, 1));
		Until(() => clicks == 2, "the second click");

		Assert.Null(session.Fault);
		Assert.Contains(system.LogService.GetRecentLogs(50), e => e.Level == LogLevel.Error && e.Message.Contains("mine"));
	}

	[Fact]
	public void MouseMovesArrivingFasterThanTheyAreHandled_DoNotStopThePainting()
	{
		var (system, driver) = Create();
		Show(system, Ctl.Label("text"));
		system.PreviewMouseEvent += (_, _) => Thread.Sleep(3);
		using var session = system.RunInBackground();
		using var stop = new CancellationTokenSource();
		var mover = new Thread(() =>
		{
			for (int i = 0; !stop.IsCancellationRequested; i++)
			{
				driver.SimulateMouseEvent([MouseFlags.ReportMousePosition], new Point(i % 40, 5));
				Thread.Sleep(1);
			}
		});
		mover.Start();
		int turns = 0;
		void Turn() { turns++; if (!stop.IsCancellationRequested) system.EnqueueOnUIThread(Turn); }
		Thread.Sleep(200);
		system.EnqueueOnUIThread(Turn);

		bool reached = SpinWait.SpinUntil(() => turns > 0, TimeSpan.FromSeconds(2));
		stop.Cancel();
		mover.Join();

		Assert.True(reached, "the loop never got past the mouse");
	}

	[Fact]
	public void TheSystemIsNotSettled_WhileAMouseHandlerRuns()
	{
		var (system, driver) = Create();
		using var inside = new ManualResetEventSlim();
		using var leave = new ManualResetEventSlim();
		Show(system, Ctl.Button("press").OnClick((_, _) => { inside.Set(); leave.Wait(Patience); }).Build());
		using var session = system.RunInBackground();
		Until(() => system.IsSettled, "the first frame");

		var clicker = Task.Run(() => driver.SimulateClick(new Point(3, 1)));
		Assert.True(inside.Wait(Patience));
		bool returned = clicker.Wait(TimeSpan.FromSeconds(1));
		string blockers = system.SettleBlockers();
		leave.Set();

		Assert.True(returned, "the driver's thread was held by the handler");
		Assert.Contains("a mouse handler is running", blockers);
		Until(() => system.IsSettled, "the handler to finish");
	}

	/// <summary>Clicks that open and close portals, against a loop that never stops painting.</summary>
	[Fact]
	public void ClickingThroughConstantRepaints_DoesNotStopTheLoop()
	{
		var (system, driver) = Create();
		for (int i = 0; i < 4; i++)
		{
			var dropdown = Ctl.Dropdown("pick");
			for (int item = 0; item < 12; item++) dropdown.AddItem($"item{item}");
			new WindowBuilder(system).AtPosition(i % 2 * 48, i / 2 * 14).WithSize(45, 14)
				.HideTitleButtons().Movable(false).Resizable(false).Closable(false)
				.AddControl(Ctl.Button("toast").OnClick((_, _) => system.ToastService.Show("hello", NotificationSeverity.Info)).Build())
				.AddControl(dropdown.Build())
				.AddControl(new ListControl(Enumerable.Range(0, 30).Select(n => $"row{n}").ToArray()))
				.BuildAndShow();
		}
		using var session = system.RunInBackground();
		var until = DateTime.UtcNow.AddSeconds(4);

		var painter = new Thread(() =>
		{
			while (DateTime.UtcNow < until)
			{
				system.EnqueueOnUIThread(() => { foreach (var w in system.Windows.Values) w.Invalidate(Invalidation.Relayout); });
				Thread.Sleep(1);
			}
		});
		painter.Start();
		var random = new Random(1);
		while (DateTime.UtcNow < until)
		{
			var at = new Point(random.Next(2) * 48 + random.Next(1, 14), random.Next(2) * 14 + random.Next(1, 8));
			driver.SimulateClick(at);
			driver.SimulateMouseEvent([MouseFlags.WheeledDown], at);
			if (random.Next(200) == 0) driver.SimulateScreenResize(random.Next(96, 120), random.Next(28, 40));
			Thread.Sleep(random.Next(2));
		}
		painter.Join();

		Assert.Null(session.Fault);
		Assert.Empty(system.LogService.GetRecentLogs(200).Where(e => e.Level >= LogLevel.Error).Select(e => e.Message));
		system.InvokeAsync(() => { }).Wait(Patience);
	}
}
