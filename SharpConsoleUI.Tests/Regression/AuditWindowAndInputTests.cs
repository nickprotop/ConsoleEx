// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Text;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Registry;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>Window state, focus, input ordering and service state found wrong by the 2026-12 audit.</summary>
public class AuditWindowAndInputTests
{
	private static (ConsoleWindowSystem System, HeadlessConsoleDriver Driver) Create(
		int width = 80, int height = 25, bool topPanel = false)
	{
		var driver = new HeadlessConsoleDriver(width, height);
		var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = topPanel,
			ShowBottomPanel = false
		});
		return (system, driver);
	}

	private static List<string> Screen(ConsoleWindowSystem system, HeadlessConsoleDriver driver)
	{
		system.Render.UpdateDisplay();
		return driver.CaptureComposed()!.ToLines().ToList();
	}

	private static void Press(ConsoleWindowSystem system, ConsoleKey key, char ch = '\0', bool shift = false)
	{
		system.InputStateService.EnqueueKey(new ConsoleKeyInfo(ch, key, shift, false, false));
		system.Input.ProcessInput();
	}

	private static Window Show(ConsoleWindowSystem system, string title, int x, int y, int w, int h, params IWindowControl[] controls)
	{
		var builder = new WindowBuilder(system).WithTitle(title).AtPosition(x, y).WithSize(w, h);
		foreach (var c in controls) builder.AddControl(c);
		return builder.BuildAndShow();
	}

	#region Focus after removal

	[Fact]
	public void RemovingAContainer_DropsFocusFromAControlInsideIt()
	{
		var (system, _) = Create();
		var inner = Ctl.Button("Inner").Build();
		var panel = Ctl.ScrollablePanel().AddControl(inner).Build();
		var window = Show(system, "W", 0, 0, 40, 12, panel);
		window.FocusManager.SetFocus(inner, FocusReason.Programmatic);
		Assert.Same(inner, window.FocusManager.FocusedControl);

		window.RemoveContent(panel);

		Assert.Null(window.FocusManager.FocusedControl);
	}

	[Fact]
	public void RemovingAControl_WhileTheWindowIsInactive_DoesNotFocusItAgainLater()
	{
		var (system, _) = Create();
		var button = Ctl.Button("Gone").Build();
		var window = Show(system, "W", 0, 0, 40, 12, button);
		window.FocusManager.SetFocus(button, FocusReason.Programmatic);
		Show(system, "Other", 5, 5, 20, 6);

		window.RemoveContent(button);
		system.SetActiveWindow(window);

		Assert.Null(window.FocusManager.FocusedControl);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RemovingTheControlThatOwnsTheSelection_ForgetsTheSelection(bool clearAll)
	{
		var (system, _) = Create();
		var edit = Ctl.MultilineEdit("select me").Build();
		var window = Show(system, "W", 0, 0, 40, 12, edit);
		window.SelectionManager.SetActiveSelection(edit);

		if (clearAll) window.ClearControls(); else window.RemoveContent(edit);

		Assert.Null(window.SelectionManager.ActiveSelection);
	}

	[Fact]
	public void Tab_VisitsTheSameControlsOnEveryLap()
	{
		var (system, _) = Create(80, 40);
		ScrollablePanelControl Panel(string prefix)
		{
			var b = Ctl.ScrollablePanel();
			for (int i = 0; i < 3; i++) b.AddControl(Ctl.Button($"{prefix}{i}").WithName($"{prefix}{i}").Build());
			return b.Build();
		}
		var window = Show(system, "W", 0, 0, 60, 30, Panel("a"), Panel("b"));
		system.Render.UpdateDisplay();
		window.FocusManager.SetFocus(null, FocusReason.Programmatic);

		List<string?> Lap()
		{
			var names = new List<string?>();
			for (int i = 0; i < 6; i++)
			{
				Press(system, ConsoleKey.Tab, '\t');
				names.Add((window.FocusManager.FocusedControl as IWindowControl)?.Name);
			}
			return names;
		}

		var first = Lap();
		Assert.Equal(new[] { "a0", "a1", "a2", "b0", "b1", "b2" }, first);
		Assert.Equal(first, Lap());
		Assert.Equal(first, Lap());
	}

	#endregion

	#region Window state

	[Fact]
	public void Maximizing_RaisesResizeOnce()
	{
		var (system, _) = Create();
		var window = Show(system, "W", 5, 5, 30, 8);
		int resizes = 0;
		window.OnResize += (_, _) => resizes++;

		window.Maximize();
		Assert.Equal(1, resizes);

		window.Restore();
		Assert.Equal(2, resizes);
	}

	[Fact]
	public void MaximizingFromMinimized_StillRemembersTheNormalBounds()
	{
		var (system, _) = Create();
		var window = Show(system, "W", 5, 6, 30, 8);

		window.Minimize();
		window.State = WindowState.Maximized;
		window.State = WindowState.Normal;

		Assert.Equal(new Rectangle(5, 6, 30, 8), new Rectangle(window.Left, window.Top, window.Width, window.Height));
	}

	[Fact]
	public void SetSize_WhenShrinking_ClearsTheVacatedArea()
	{
		var (system, driver) = Create();
		var reference = Create();
		Show(reference.System, "W", 5, 5, 20, 6);
		string expected = string.Join("\n", Screen(reference.System, reference.Driver));
		var window = Show(system, "W", 5, 5, 50, 12);
		Screen(system, driver);

		window.SetSize(20, 6);

		Assert.Equal(expected, string.Join("\n", Screen(system, driver)));
	}

	[Fact]
	public void TogglingTheTitleBarParts_ShowsOnTheNextFrame()
	{
		var (system, driver) = Create();
		var window = Show(system, "MYTITLE", 0, 0, 40, 6);
		string before = Screen(system, driver)[0];
		Assert.Contains("MYTITLE", before);

		window.ShowCloseButton = false;
		string noClose = Screen(system, driver)[0];
		Assert.NotEqual(before, noClose);

		window.ShowTitle = false;
		Assert.DoesNotContain("MYTITLE", Screen(system, driver)[0]);
	}

	[Fact]
	public void ClosingTheActiveWindow_LeavesMinimizedWindowsMinimized()
	{
		var (system, _) = Create();
		var normal = Show(system, "Normal", 0, 0, 20, 5);
		var minimized = Show(system, "Min", 2, 2, 20, 5);
		var active = Show(system, "Active", 4, 4, 20, 5);
		minimized.Minimize();
		system.SetActiveWindow(active);

		system.CloseWindow(active);

		Assert.Equal(WindowState.Minimized, minimized.State);
		Assert.Same(normal, system.ActiveWindow);
	}

	[Fact]
	public void ClosingAWindowMidDrag_EndsTheDrag()
	{
		var (system, _) = Create();
		var window = Show(system, "W", 5, 5, 30, 8);
		system.WindowStateService.StartDrag(window, new Point(10, 5));
		Assert.True(system.WindowStateService.IsDragging);

		system.CloseWindow(window);

		Assert.False(system.WindowStateService.IsDragging);
	}

	[Fact]
	public void AddingTheSameModalTwice_DoesNotLeaveAPhantomModalBehind()
	{
		var (system, _) = Create();
		Show(system, "Main", 0, 0, 40, 10);
		var modal = new Window(system) { Title = "M", Width = 20, Height = 5, IsModal = true };
		system.AddWindow(modal);
		system.AddWindow(modal);

		system.CloseWindow(modal);

		Assert.False(system.ModalStateService.HasModals);
	}

	[Fact]
	public void TheFirstWindow_AddedWithoutActivation_IsActiveInBothSenses()
	{
		var (system, _) = Create();
		var window = new Window(system) { Width = 20, Height = 5 };

		system.AddWindow(window, activateWindow: false);

		Assert.Same(window, system.ActiveWindow);
		Assert.True(window.GetIsActive());
	}

	#endregion

	#region Resizing

	[Fact]
	public void KeyboardResizeLeft_AtTheDesktopEdge_DoesNotGrowTheRightEdge()
	{
		var (system, _) = Create();
		var window = Show(system, "W", 0, 3, 30, 8);

		Press(system, ConsoleKey.LeftArrow, shift: true);

		Assert.Equal(30, window.Width);
	}

	[Fact]
	public void MouseResizeTop_PastTheDesktopEdge_KeepsTheBottomEdge()
	{
		var (system, _) = Create(topPanel: true);
		var window = Show(system, "W", 5, 2, 30, 8);
		int bottom = window.Top + window.Height;
		system.WindowStateService.StartResize(window, ResizeDirection.Top, new Point(10, 3));

		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.Button1Dragged, MouseFlags.Button1Pressed, MouseFlags.ReportMousePosition }, new Point(10, 0));

		Assert.Equal(0, window.Top);
		Assert.Equal(bottom, window.Top + window.Height);
	}

	#endregion

	#region Portals and cursor

	[Theory]
	[InlineData(3)]  // over the top border
	[InlineData(10)] // over the bottom border
	public void DismissingAPortal_RestoresTheWindowBorderUnderIt(int row)
	{
		var (system, driver) = Create(topPanel: true);
		Show(system, "TITLE", 5, 2, 40, 8, Ctl.Markup().AddLine("content").Build());
		var before = Screen(system, driver);
		var portal = system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(
			Content: Ctl.Markup().AddLine("XXXXXXXXXX").Build(), Bounds: new Rectangle(8, row, 10, 1), CapturesInput: false));
		Assert.NotEqual(before[row], Screen(system, driver)[row]);

		system.DesktopPortalService.RemovePortal(portal);

		Assert.Equal(before, Screen(system, driver));
	}

	[Fact]
	public void DesktopPortalFromAWindow_AccountsForTheTopPanel()
	{
		var (system, _) = Create(topPanel: true);
		var owner = Ctl.Button("Open").Build();
		var window = Show(system, "W", 5, 2, 40, 10, owner);
		window.UseDesktopPortals = true;

		window.CreatePortal(owner, Ctl.Markup().AddLine("menu").Build());

		var portal = Assert.Single(system.DesktopPortalService.Portals);
		Assert.Equal(window.ContentOrigin.Y + system.DesktopUpperLeft.Y, portal.Bounds.Y);
	}

	[Fact]
	public void CursorOnTheLastRowOfAFramelessWindow_IsShown()
	{
		var (system, _) = Create(topPanel: true);
		var prompt = Ctl.Prompt("> ").Build();
		var window = new WindowBuilder(system).Frameless().AtPosition(0, 3).WithSize(30, 1).AddControl(prompt).BuildAndShow();
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		system.Render.UpdateDisplay();

		system.UpdateCursor();

		Assert.True(system.CursorStateService.CurrentState.IsVisible);
	}

	[Fact]
	public void AnUnchangedCursor_IsNotRecordedAsAChange()
	{
		var (system, _) = Create();
		var prompt = Ctl.Prompt("> ").Build();
		var window = Show(system, "W", 0, 0, 30, 6, prompt);
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		system.Render.UpdateDisplay();
		system.UpdateCursor();
		int recorded = system.CursorStateService.GetHistory().Count;
		Assert.True(recorded > 0);

		for (int i = 0; i < 5; i++) { Thread.Sleep(2); system.UpdateCursor(); }

		Assert.Equal(recorded, system.CursorStateService.GetHistory().Count);
	}

	#endregion

	#region Input order

	[Fact]
	public void InjectedBytes_KeepTheirOrder_WhenTheyEndInEscape()
	{
		var (system, _) = Create();

		var described = system.Input.InjectBytes(Encoding.ASCII.GetBytes("ab\u001b"));

		Assert.Equal(3, described.Count);
		Assert.Contains("Escape", described[2]);
	}

	[Fact]
	public void AnUnknownSs3Sequence_ReportsItsBytes()
	{
		var bytes = new byte[] { 0x1B, (byte)'O', (byte)'x' };

		var events = new AnsiInputParser().Parse(bytes, bytes.Length);

		var unknown = Assert.IsType<UnknownSequenceEvent>(Assert.Single(events));
		Assert.Equal((byte)'x', unknown.Data[^1]);
	}

	[Fact]
	public void PasteTypedAfterAKey_ArrivesAfterIt()
	{
		var (system, _) = Create();
		var prompt = Ctl.Prompt("").Build();
		var window = Show(system, "W", 0, 0, 40, 6, prompt);
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);

		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('a', ConsoleKey.A, false, false, false));
		system.InputStateService.EnqueuePaste("PASTE");
		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('b', ConsoleKey.B, false, false, false));
		Assert.True(system.InputStateService.HasPendingInput);
		system.Input.ProcessInput();

		Assert.Equal("aPASTEb", prompt.Input);
	}

	[Fact]
	public void APendingPaste_IsPendingInput()
	{
		var (system, _) = Create();
		system.InputStateService.EnqueuePaste("x");

		Assert.True(system.InputStateService.HasPendingInput);
	}

	[Fact]
	public void Paste_WhileAPortalHasTheKeyboard_DoesNotReachTheWindowBehind()
	{
		var (system, _) = Create();
		var behind = Ctl.Prompt("").Build();
		var window = Show(system, "W", 0, 0, 40, 6, behind);
		window.FocusManager.SetFocus(behind, FocusReason.Programmatic);
		var search = Ctl.Prompt("").Build();
		system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(
			Content: search, Bounds: new Rectangle(2, 8, 30, 1), CapturesInput: true));

		system.InputStateService.EnqueuePaste("PASTE");
		system.Input.ProcessInput();

		Assert.Equal("", behind.Input);
		Assert.Equal("PASTE", search.Input);
	}

	#endregion

	#region Autoscroll

	private sealed class DragTarget : IDragAutoScrollTarget
	{
		public int Rows { get; private set; }
		public bool IsDragSelecting => true;
		public bool IsViewportReady => true;
		public int LastDragRelativeY => 12;
		public int ViewportHeightRows => 10;
		public void AutoScrollStep(int rows) => Rows += rows;
		public void ExtendSelectionToRevealedEdge(int direction) { }
	}

	[Fact]
	public void DragAutoScroll_AfterAnIdleSpell_DoesNotJump()
	{
		var (system, _) = Create();
		using var session = system.BeginHosted();
		system.BlockWhenIdle = false;
		for (int i = 0; i < 40; i++) { session.Tick(); Thread.Sleep(10); } // idle: ticking, nothing to paint
		var target = new DragTarget();
		system.RegisterDragAutoScroll(target);

		session.Tick();

		Assert.InRange(target.Rows, 0, 1);
	}

	#endregion

	#region Services

	[Theory]
	[InlineData("one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\nnine\nten\neleven\ntwelve")]
	[InlineData("a very long message that is certainly wider than the little terminal it has been asked to appear on, by a good way")]
	public void ANotification_StaysOnTheDesktop(string message)
	{
		var (system, _) = Create(60, 16);

		system.NotificationStateService.ShowNotification("Title", message, NotificationSeverity.Info);

		var window = Assert.Single(system.Windows.Values);
		Assert.True(window.Left >= 0 && window.Top >= 0, $"at {window.Left},{window.Top}");
		Assert.True(window.Left + window.Width <= 60, $"{window.Left}+{window.Width}");
		Assert.True(window.Top + window.Height <= 16, $"{window.Top}+{window.Height}");
	}

	[Fact]
	public void AMultiLineNotification_IsAsWideAsItsLongestLine()
	{
		var (system, _) = Create();

		system.NotificationStateService.ShowNotification("T", "short\nthe longest line\nmid", NotificationSeverity.Info);

		Assert.Equal("the longest line".Length + ControlDefaults.NotificationHorizontalPadding,
			Assert.Single(system.Windows.Values).Width);
	}

	[Fact]
	public void RegistryStateService_CanBeDisposedTwice()
	{
		var service = RegistryStateService.Create(new RegistryConfiguration(Storage: new MemoryStorage()));
		service.Dispose();

		Assert.Null(Record.Exception(service.Dispose));
	}

	private sealed class AsyncOnly : IAsyncDisposable
	{
		public int Disposals { get; private set; }
		public async ValueTask DisposeAsync() { await Task.Yield(); Disposals++; }
	}

	[Fact]
	public void DisposableManager_Dispose_ReleasesAsyncOnlyResources()
	{
		var manager = new DisposableManager();
		var resource = manager.RegisterAsync(new AsyncOnly());

		manager.Dispose();

		Assert.Equal(1, resource.Disposals);
	}

	[Theory]
	[InlineData(true, 20)]
	[InlineData(false, 18)] // macOS and the BSDs, where 20 is SIGCHLD
	public void TheSuspendSignal_IsThePlatformsOwn(bool linux, int expected) =>
		Assert.Equal(expected, NetConsoleDriver.SuspendSignal(linux));

	[Fact]
	public void HeadlessClear_ClearsTheScreen()
	{
		var (system, driver) = Create();
		Show(system, "MYTITLE", 0, 0, 40, 6);
		Assert.Contains(Screen(system, driver), l => l.Contains("MYTITLE"));

		driver.Clear();
		driver.Flush();

		Assert.DoesNotContain(driver.CaptureComposed()!.ToLines(), l => l.Contains("MYTITLE"));
	}

	#endregion
}
