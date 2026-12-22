using System.Drawing;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// A window may hang over the left, right and bottom edges of the desktop, as in a GUI, as long as
/// enough of its title bar stays visible to drag it back.
/// </summary>
public class WindowPastDesktopEdgeTests
{
	private const int ScreenWidth = 40;
	private const int ScreenHeight = 14;
	private const int PanelRows = 1;
	private const int DesktopHeight = ScreenHeight - 2 * PanelRows;
	private const int WindowWidth = 24;
	private const int WindowHeight = 8;
	private const string Frame = "║═╔╗╚╝◢";

	private static (ConsoleWindowSystem System, HeadlessConsoleDriver Driver) Create(int width = ScreenWidth, int height = ScreenHeight)
	{
		var driver = new HeadlessConsoleDriver(width, height);
		var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = true,
			ShowBottomPanel = true
		});
		return (system, driver);
	}

	private static Window Add(ConsoleWindowSystem system, int left, int top, byte alpha = 255)
	{
		var rows = Enumerable.Range(1, 20).Select(n => $"row {n:00} 漢字 abcdefg").ToList();
		var window = new WindowBuilder(system).WithTitle("Title").WithSize(WindowWidth, WindowHeight)
			.AtPosition(left, top).AddControl(new MarkupControl(rows)).Build();
		window.BackgroundColor = new SharpConsoleUI.Color(10, 20, 60, alpha);
		system.AddWindow(window);
		return window;
	}

	private static string[] Screen(ConsoleWindowSystem system, HeadlessConsoleDriver driver)
	{
		system.Render.UpdateDisplay();
		system.Render.UpdateDisplay();
		return driver.CaptureComposed()!.ToLines().ToArray();
	}

	private static string CellAt(string line, int column)
	{
		int at = 0;
		foreach (var rune in line.EnumerateRunes())
		{
			int width = Math.Max(1, UnicodeWidth.GetRuneWidth(rune));
			if (column < at + width) return rune.ToString();
			at += width;
		}
		return " ";
	}

	private static bool IsWide(string cell) => cell.EnumerateRunes().Any(r => UnicodeWidth.GetRuneWidth(r) == 2);

	#region Drawing

	[Theory]
	[InlineData(255)]
	[InlineData(120)]
	public void AtEveryPosition_ExactlyThePartInsideTheDesktopIsDrawn(byte alpha)
	{
		var (wideSystem, wideDriver) = Create(ScreenWidth * 3, ScreenHeight * 3);
		Add(wideSystem, ScreenWidth, ScreenHeight, alpha);
		var whole = Screen(wideSystem, wideDriver);

		var (system, driver) = Create();
		var window = Add(system, 5, 2, alpha);
		var wrong = new List<string>();

		for (int top = -WindowHeight - 1; top <= DesktopHeight + 1; top++)
		{
			for (int left = -WindowWidth - 1; left <= ScreenWidth + 1; left++)
			{
				window.Left = left;
				window.Top = top;
				var screen = Screen(system, driver);

				if (screen[0].Any(Frame.Contains) || screen[^1].Any(Frame.Contains))
					wrong.Add($"{left},{top}: drawn over a panel");

				for (int row = 0; row < DesktopHeight; row++)
				{
					for (int column = 0; column < ScreenWidth; column++)
					{
						string got = CellAt(screen[row + PanelRows], column);
						bool inside = column >= left && column < left + WindowWidth && row >= top && row < top + WindowHeight;
						if (!inside)
						{
							if (Frame.Contains(got) || got == "漢") wrong.Add($"{left},{top}: '{got}' left at {column},{row}");
							continue;
						}

						string want = CellAt(whole[ScreenHeight + PanelRows + row - top], column - left + ScreenWidth);
						// Half of a wide character cannot be shown: the column it is cut in is blank.
						if (IsWide(want) && column is 0 or ScreenWidth - 1 && got == " ") continue;
						if (got != want) wrong.Add($"{left},{top}: '{got}' not '{want}' at {column},{row}");
					}
				}
			}
		}

		Assert.True(wrong.Count == 0, $"{wrong.Count} wrong cells, first: {string.Join(" | ", wrong.Take(5))}");
	}

	#endregion

	#region Moving

	private static void WithRunningApp(int left, int top, Action<HeadlessConsoleDriver, Window, Action<Point, Point>> act)
	{
		var (system, driver) = Create();
		var window = Add(system, left, top);
		system.Render.UpdateDisplay();
		using var running = system.RunInBackground();
		act(driver, window, (from, to) =>
		{
			driver.SimulateMouseEvent([MouseFlags.Button1Pressed], from);
			driver.SimulateMouseEvent([MouseFlags.Button1Dragged], to);
			driver.SimulateMouseEvent([MouseFlags.Button1Released], to);
			Assert.True(SpinWait.SpinUntil(() => system.IsSettled, 5000));
		});
	}

	private static Rectangle Bounds(Window window) => new(window.Left, window.Top, window.Width, window.Height);

	// Screen row = desktop row + the top panel.
	[Theory]
	[InlineData(12, 6, 6, -1, 5)]     // one column past the left edge
	[InlineData(18, 0, 3, -10, 2)]    // as far left as keeps 4 title cells beside the buttons
	[InlineData(8, 39, 3, 33, 2)]     // as far right as keeps 4 title cells after the corner
	[InlineData(12, 12, 13, 5, 11)]   // down to the title row
	[InlineData(12, 12, 0, 5, 0)]     // the title never goes above the desktop
	public void DraggingTheTitle_StopsOnlyWhereItCouldNoLongerBeGrabbed(int fromX, int toX, int toY, int left, int top)
		=> WithRunningApp(5, 2, (_, window, drag) =>
		{
			drag(new Point(fromX, 3), new Point(toX, toY));
			Assert.Equal(new Rectangle(left, top, WindowWidth, WindowHeight), Bounds(window));
		});

	[Theory]
	[InlineData(18, 0, 3)]
	[InlineData(8, 39, 3)]
	[InlineData(12, 12, 13)]
	public void AWindowDraggedToAnExtreme_CanBeDraggedBack(int fromX, int toX, int toY)
		=> WithRunningApp(5, 2, (_, window, drag) =>
		{
			drag(new Point(fromX, 3), new Point(toX, toY));
			var there = Bounds(window);
			// Any visible title cell: just left of the buttons, or just right of the corner.
			int grab = Math.Max(there.Left + 3, 0);
			drag(new Point(grab, there.Top + PanelRows), new Point(grab + 5 - there.Left, 2 + PanelRows));
			Assert.Equal(new Rectangle(5, 2, WindowWidth, WindowHeight), Bounds(window));
		});

	[Fact]
	public void TheKeyboardStopsWhereTheMouseDoes()
	{
		var (system, driver) = Create();
		var window = Add(system, 5, 2);
		void Press(ConsoleKey key)
		{
			for (int i = 0; i < 60; i++)
			{
				system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, true));
				system.Input.ProcessInput();
			}
		}

		Press(ConsoleKey.LeftArrow);
		Assert.Equal(-10, window.Left);
		Press(ConsoleKey.RightArrow);
		Assert.Equal(33, window.Left);
		Press(ConsoleKey.DownArrow);
		Assert.Equal(11, window.Top);
		Assert.Contains("╔", Screen(system, driver)[^2]);
		Press(ConsoleKey.UpArrow);
		Assert.Equal(0, window.Top);
	}

	#endregion

	#region Resizing

	[Theory]
	[InlineData(-6, 2, 10, 10, 10, 11, -6, 2, 24, 9)]   // over the left, bottom edge down
	[InlineData(-6, 2, 17, 6, 18, 6, -6, 2, 25, 8)]     // over the left, right edge out
	[InlineData(28, 2, 34, 10, 34, 11, 28, 2, 24, 9)]   // over the right, bottom edge down
	[InlineData(28, 2, 28, 6, 27, 6, 27, 2, 25, 8)]     // over the right, left edge out
	[InlineData(28, 2, 28, 6, 0, 6, 0, 2, 52, 8)]       // wider than the desktop: the far edge stays
	[InlineData(5, 7, 5, 10, 4, 10, 4, 7, 25, 8)]       // over the bottom, left edge out
	[InlineData(-6, 2, 17, 6, 0, 6, -6, 2, 20, 8)]      // shrinking stops while the title can be grabbed
	[InlineData(5, 2, 28, 6, 39, 6, 5, 2, 35, 8)]       // an edge follows the pointer to the screen edge
	public void ResizingMovesOnlyTheEdgeBeingPulled(int left, int top, int fromX, int fromY, int toX, int toY,
		int wantLeft, int wantTop, int wantWidth, int wantHeight)
		=> WithRunningApp(left, top, (_, window, drag) =>
		{
			drag(new Point(fromX, fromY), new Point(toX, toY));
			Assert.Equal(new Rectangle(wantLeft, wantTop, wantWidth, wantHeight), Bounds(window));
		});

	[Fact]
	public void KeyboardResizing_MovesOnlyThatEdge_AndGrowthStopsAtTheDesktop()
	{
		var (system, _) = Create();
		var window = Add(system, -6, 2);
		void Press(ConsoleKey key)
		{
			for (int i = 0; i < 60; i++)
			{
				system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, true, false, false));
				system.Input.ProcessInput();
			}
		}

		Press(ConsoleKey.DownArrow);
		Assert.Equal(new Rectangle(-6, 2, WindowWidth, DesktopHeight - 2), Bounds(window));
		Press(ConsoleKey.RightArrow);
		Assert.Equal(new Rectangle(-6, 2, ScreenWidth + 6, DesktopHeight - 2), Bounds(window));
		Press(ConsoleKey.LeftArrow);
		Assert.Equal(-6, window.Left);
	}

	[Fact]
	public void ResizeWindowBy_GrowsToTheDesktopEdge_WithoutMovingTheWindow()
	{
		var (system, _) = Create();
		var window = Add(system, 5, 2);
		system.Positioning.ResizeWindowBy(window, 500, 500);
		Assert.Equal(new Rectangle(5, 2, ScreenWidth - 5, DesktopHeight - 2), Bounds(window));
	}

	#endregion

	#region The hidden part

	[Fact]
	public void ThePartUnderAPanel_IsNotHitByTheMouse()
	{
		var (system, _) = Create();
		var window = Add(system, 5, 7);
		system.Render.UpdateDisplay();
		Assert.Same(window, system.GetWindowAtPoint(new Point(10, ScreenHeight - 2)));
		Assert.Null(system.GetWindowAtPoint(new Point(10, ScreenHeight - 1)));
		window.Top = -1;
		Assert.Null(system.GetWindowAtPoint(new Point(10, 0)));
	}

	[Theory]
	[InlineData(3, true)]
	[InlineData(10, false)]
	public void TheCaretOfAnInputUnderAPanel_IsNotShown(int top, bool visible)
	{
		var (system, _) = Create();
		var prompt = new PromptControl { Prompt = "> " };
		var window = new WindowBuilder(system).WithTitle("Title").WithSize(WindowWidth, WindowHeight)
			.AtPosition(5, top).AddControl(new MarkupControl(["one"])).AddControl(prompt).Build();
		system.AddWindow(window);
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		system.Render.UpdateDisplay();
		system.UpdateCursor();
		Assert.Equal(visible, system.CursorStateService.CurrentState.IsVisible);
	}

	#endregion

	#region Desktop resize

	private static Point AfterTerminalResize(int left, int top, int width, int height)
	{
		var (system, driver) = Create();
		var window = Add(system, left, top);
		using var running = system.RunInBackground();
		Assert.True(SpinWait.SpinUntil(() => system.IsSettled, 5000));
		int applied = 0;
		system.WindowResized += (_, _) => Interlocked.Increment(ref applied);
		driver.SimulateScreenResize(width, height);
		Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref applied) > 0, 5000));
		return new Point(window.Left, window.Top);
	}

	[Fact]
	public void GrowingTheTerminal_LeavesAHangingWindowWhereItIs()
		=> Assert.Equal(new Point(32, 9), AfterTerminalResize(32, 9, ScreenWidth + 2, ScreenHeight + 1));

	[Fact]
	public void ShrinkingTheTerminal_KeepsAHangingWindowReachable()
		=> Assert.Equal(new Point(30 - 3 - 4, 10 - 2 * PanelRows - 1), AfterTerminalResize(32, 11, 30, 10));

	[Fact]
	public void ShrinkingTheTerminal_StillPullsAWholeWindowInside()
		=> Assert.Equal(new Point(30 - WindowWidth, 12 - 2 * PanelRows - WindowHeight), AfterTerminalResize(14, 3, 30, 12));

	[Theory]
	[InlineData(DesktopHeight + 1 - WindowHeight, DesktopHeight - WindowHeight)]   // whole: moves up a row
	[InlineData(9, 9)]                                                             // hanging: left alone
	public void ShowingAPanel_MovesOnlyAWindowThatWasWhole(int top, int wantTop)
	{
		var (system, _) = Create();
		system.PanelStateService.ShowBottomPanel = false;
		var window = Add(system, 5, top);
		using var running = system.RunInBackground();
		Assert.True(SpinWait.SpinUntil(() => system.IsSettled, 5000));
		system.InvokeAsync(() => system.PanelStateService.ShowBottomPanel = true).Wait(5000);
		Assert.Equal(wantTop, window.Top);
	}

	#endregion
}
