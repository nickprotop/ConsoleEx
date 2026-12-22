// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Runtime.CompilerServices;
using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Registry;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Failures that used to leave no trace: a dead input thread, a window thread that outlived its
/// window, settings that were never written, controls disposed while still on screen.
/// </summary>
[Collection("TimingSensitive")]
public class AuditSilentFailureTests
{
	private static bool WaitFor(Func<bool> condition, int timeoutMs = 3000)
	{
		var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
		while (DateTime.UtcNow < deadline) { if (condition()) return true; Thread.Sleep(10); }
		return condition();
	}

	private static ConsoleWindowSystem NewSystem() => new(new HeadlessConsoleDriver(80, 25));

	#region Input thread

	[Fact]
	public void AHandlerThatThrows_DoesNotStopTheInputReader()
	{
		using var stdin = new MemoryStream(Encoding.ASCII.GetBytes("ab"));
		using var reader = new UnixStdinReader(stdin, new AnsiInputParser());
		var seen = new List<char>();

		reader.ReadLoop(CancellationToken.None,
			key =>
			{
				seen.Add(key.KeyChar);
				if (key.KeyChar == 'a') throw new InvalidOperationException("application bug");
			},
			(_, _) => { }, _ => { }, (_, _) => { });

		Assert.Equal(new[] { 'a', 'b' }, seen);
	}

	[Fact]
	public void AnEmptyAnsiSequence_IsNotAKey()
	{
		// The terminal can send ESC [ and nothing else. No console is touched on this path.
		var driver = (NetConsoleDriver)RuntimeHelpers.GetUninitializedObject(typeof(NetConsoleDriver));

		var (key, isMouse) = driver.MapAnsiToConsoleKeyInfo(string.Empty, new List<ConsoleKeyInfo>());

		Assert.Null(key);
		Assert.False(isMouse);
	}

	#endregion

	#region Watchdog

	[Fact]
	public void Watchdog_StartedLongAfterConstruction_DoesNotReportAStall()
	{
		using var watchdog = new MainLoopWatchdog(staleThresholdMs: 400, unresponsiveThresholdMs: 5000, pollIntervalMs: 20);
		Thread.Sleep(600); // the application builds its windows between construction and Run()
		int scans = 0;

		watchdog.Start(() => { Interlocked.Increment(ref scans); return false; }, () => { }, () => { });
		Thread.Sleep(150);

		Assert.Equal(0, Volatile.Read(ref scans));
	}

	[Fact]
	public void Watchdog_AnUnresponsiveHandlerThatThrows_StillAllowsTheEmergencyExit()
	{
		using var watchdog = new MainLoopWatchdog(staleThresholdMs: 30, unresponsiveThresholdMs: 40, pollIntervalMs: 10);
		int scans = 0;
		int calls = 0;

		watchdog.Start(() => { Interlocked.Increment(ref scans); return false; }, () => { }, () => { },
			onUnresponsive: _ => { Interlocked.Increment(ref calls); throw new InvalidOperationException("application bug"); });

		Assert.True(WaitFor(() => Volatile.Read(ref calls) == 1));
		int before = Volatile.Read(ref scans);
		Assert.True(WaitFor(() => Volatile.Read(ref scans) > before));
	}

	#endregion

	#region Exit

	[Fact]
	public void RequestExit_SavesTheRegistry()
	{
		var storage = new MemoryStorage();
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(80, 25), options: null,
			registryConfiguration: new RegistryConfiguration(Storage: storage));
		system.RegistryStateService!.OpenSection("app").SetString("name", "kept");
		system.EnqueueOnUIThread(() => system.RequestExit(0));

		system.Run();

		Assert.NotNull(storage.Load());
		Assert.Contains("kept", storage.Load()!.ToJsonString());
	}

	[Fact]
	public void RequestExit_RemovesTheDiagnosticsSocket()
	{
		if (OperatingSystem.IsWindows()) return;
		string path = Path.Combine(Path.GetTempPath(), $"cxaudit-{Guid.NewGuid():N}.sock");
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(80, 25),
			ConsoleWindowSystemOptions.Create() with { DiagnosticsSocket = path });
		try
		{
			Assert.True(File.Exists(path), "the socket was never opened, so this test would prove nothing");
			system.EnqueueOnUIThread(() => system.RequestExit(0));

			system.Run();

			Assert.False(File.Exists(path));
		}
		finally
		{
			system.Shutdown();
		}
	}

	[Fact]
	public void AfterRunEnds_DriverInputNoLongerReachesTheSystem()
	{
		var driver = new HeadlessConsoleDriver(80, 25);
		var system = new ConsoleWindowSystem(driver);
		system.EnqueueOnUIThread(() => system.RequestExit(0));
		system.Run();

		driver.SimulateKeyPress(new ConsoleKeyInfo('x', ConsoleKey.X, false, false, false));

		Assert.Null(system.InputStateService.DequeueKey());
	}

	[Fact]
	public void EnqueueAfterShutdown_DoesNotThrow()
	{
		var system = NewSystem();
		system.Shutdown();

		Assert.Null(Record.Exception(() => system.EnqueueOnUIThread(() => { })));
	}

	[Fact]
	public void StartupFailure_StillRestoresTheTerminal()
	{
		var driver = new StopCountingDriver();
		var system = new ConsoleWindowSystem(driver);
		driver.FailNextStart = true;

		Assert.Throws<InvalidOperationException>(() => system.Run());

		Assert.Equal(1, driver.Stops);
	}

	private sealed class StopCountingDriver : HeadlessConsoleDriver, IConsoleDriver
	{
		public StopCountingDriver() : base(80, 25) { }
		public bool FailNextStart { get; set; }
		public int Stops { get; private set; }

		void IConsoleDriver.Start()
		{
			if (FailNextStart) throw new InvalidOperationException("no terminal");
			Start();
		}

		void IConsoleDriver.Stop()
		{
			Stops++;
			Stop();
		}
	}

	#endregion

	#region Closing

	[Fact]
	public void CloseWindow_CancelsTheWindowThread()
	{
		var system = NewSystem();
		var cancelled = new ManualResetEventSlim();
		var started = new ManualResetEventSlim();
		var window = new Window(system, async (_, token) =>
		{
			started.Set();
			try { await Task.Delay(Timeout.Infinite, token); }
			finally { cancelled.Set(); }
		});
		system.AddWindow(window);
		Assert.True(started.Wait(3000));

		// What the title bar [X] and Ctrl+X call.
		Assert.True(system.CloseWindow(window));

		Assert.True(cancelled.Wait(3000), "the window is gone but its thread is still running");
	}

	[Fact]
	public void Close_WhenRefused_AsksOnce_AndLeavesTheWindowAlone()
	{
		var system = NewSystem();
		var window = new Window(system) { Title = "Unsaved", Width = 30, Height = 8 };
		system.AddWindow(window);
		int asked = 0, closed = 0;
		window.OnClosing += (_, e) => { asked++; e.Allow = asked > 1; };
		window.OnClosed += (_, _) => closed++;

		bool result = window.Close();

		Assert.False(result);
		Assert.Equal(1, asked);
		Assert.Equal(0, closed);
		Assert.Contains(window, system.Windows.Values);
	}

	#endregion

	#region UI affinity

	[Fact]
	public void WindowThreadOnUI_StaysOnTheUIThread_AcrossSeveralAwaits()
	{
		var system = NewSystem();
		var onUi = new List<bool>();
		var done = new ManualResetEventSlim();
		var window = new Window(system, async (_, token) =>
		{
			for (int i = 0; i < 3; i++)
			{
				await Task.Delay(5, token);
				onUi.Add(system.IsOnUIThread);
			}
			done.Set();
		}, onUIThread: true);

		using var session = system.RunInBackground();
		Assert.True(done.Wait(3000));

		Assert.Equal(new[] { true, true, true }, onUi);
	}

	[Fact]
	public void SynchronizationContextSend_AfterTheLoopEnded_ThrowsInsteadOfWaitingForever()
	{
		bool ended = false;
		var context = new ConsoleUISynchronizationContext((_, _) => { }, () => false, () => ended);
		Exception? thrown = null;
		var caller = new Thread(() => thrown = Record.Exception(() => context.Send(_ => { }, null))) { IsBackground = true };
		caller.Start();
		Assert.False(caller.Join(200)); // still legitimately waiting

		ended = true;

		Assert.True(caller.Join(3000), "Send never returned");
		Assert.IsType<InvalidOperationException>(thrown);
	}

	[Fact]
	public void PipedInputDialog_IsBuiltOnTheUIThread()
	{
		var system = NewSystem();
		bool? onUi = null;
		system.WindowStateService.WindowCreated += (_, _) => onUi ??= system.IsOnUIThread;
		var capture = new PipedInputCapture(new NeverEndingReader());

		using var session = system.RunInBackground();
		_ = Task.Run(() => system.ShowPipedInputDialogAsync(capture));

		Assert.True(WaitFor(() => onUi.HasValue), "the dialog never appeared");
		Assert.True(onUi);
	}

	private sealed class NeverEndingReader : TextReader
	{
		private readonly ManualResetEventSlim _never = new();
		public override int Read(char[] buffer, int index, int count) { _never.Wait(); return 0; }
		public override int Read() { _never.Wait(); return -1; }
		public override string ReadToEnd() { _never.Wait(); return string.Empty; }
		public override string? ReadLine() { _never.Wait(); return null; }
	}

	#endregion

	#region Dock surface

	private static (Window Window, ButtonControl[] Buttons) DockedButtons(ConsoleWindowSystem system, int count)
	{
		var window = new Window(system) { Width = 40, Height = 12 };
		system.AddWindow(window);
		var buttons = Enumerable.Range(0, count).Select(i => Ctl.Button($"B{i}").WithName($"b{i}").Build()).ToArray();
		foreach (var b in buttons) window.DockTop.Add(b);
		return (window, buttons);
	}

	private static string Order(Window window) => string.Join(",", window.DockTop.Select(c => c.Name));

	[Fact]
	public void DockInsert_LeavesTheOtherControlsAlive()
	{
		var system = NewSystem();
		var (window, _) = DockedButtons(system, 1);
		var probe = new DisposeProbe();
		window.DockTop.Add(probe);

		window.DockTop.Insert(0, Ctl.Button("New").WithName("new").Build());

		Assert.Equal(0, probe.Disposals);
		Assert.Contains(probe, window.DockTop);
	}

	private sealed class DisposeProbe : MarkupControl
	{
		public DisposeProbe() : base(new List<string> { "probe" }) { }
		public int Disposals { get; private set; }
		protected override void OnDisposing() { Disposals++; base.OnDisposing(); }
	}

	[Fact]
	public void DockInsert_KeepsFocus()
	{
		var (window, buttons) = DockedButtons(NewSystem(), 2);
		window.FocusManager.SetFocus(buttons[1], FocusReason.Programmatic);

		window.DockTop.Insert(0, Ctl.Button("New").WithName("new").Build());

		Assert.Same(buttons[1], window.FocusManager.FocusedControl);
	}

	[Theory]
	[InlineData(1, 1, "b0,b1,b2")] // onto itself: nothing moves, nothing is lost
	[InlineData(0, 3, "b1,b2,b0")] // to the end
	[InlineData(2, 0, "b2,b0,b1")] // to the front
	public void DockInsert_MovesAnExistingControl(int from, int to, string expected)
	{
		var (window, buttons) = DockedButtons(NewSystem(), 3);

		window.DockTop.Insert(to, buttons[from]);

		Assert.Equal(expected, Order(window));
	}

	#endregion
}
