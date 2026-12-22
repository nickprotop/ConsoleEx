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
using SharpConsoleUI.Layout;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Bugs a user could see on screen, each driven through the real render and input paths.
/// </summary>
public class AuditVisibleBugTests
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

	private static void Click(ConsoleWindowSystem system, int x, int y)
	{
		var at = new Point(x, y);
		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.Button1Pressed }, at);
		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.Button1Released }, at);
	}

	#region Coverage

	[Fact]
	public void WindowUnderAMinimizedWindow_StillPaints()
	{
		var (system, driver) = Create();
		var text = Ctl.Markup().AddLine("BEFORE").Build();
		new WindowBuilder(system).WithTitle("A").AtPosition(2, 2).WithSize(30, 6).AddControl(text).BuildAndShow();
		var cover = new WindowBuilder(system).WithTitle("B").AtPosition(0, 0).WithSize(50, 12).BuildAndShow();
		Screen(system, driver);

		cover.Minimize();
		Assert.Contains(Screen(system, driver), l => l.Contains("BEFORE"));

		text.SetContent(new List<string> { "AFTER" });
		Assert.Contains(Screen(system, driver), l => l.Contains("AFTER"));
	}

	[Fact]
	public void WindowUnderATranslucentWindow_KeepsUpdating()
	{
		var (system, driver) = Create();
		var text = Ctl.Markup().AddLine("BEFORE").Build();
		var under = new WindowBuilder(system).WithTitle("A").AtPosition(2, 2).WithSize(30, 6).AddControl(text).BuildAndShow();
		new WindowBuilder(system).WithTitle("B").AtPosition(0, 0).WithSize(50, 12)
			.WithBackgroundColor(new Color(0, 0, 0, 100)).BuildAndShow();
		Screen(system, driver);

		text.SetContent(new List<string> { "AFTER" });
		Assert.Contains(Screen(system, driver), l => l.Contains("AFTER"));
	}

	#endregion

	#region Parser

	private static List<InputEvent> Parse(AnsiInputParser parser, params byte[] bytes) =>
		parser.Parse(bytes, bytes.Length);

	[Fact]
	public void AltUnderscore_DoesNotSwallowLaterKeys()
	{
		var parser = new AnsiInputParser();
		var events = Parse(parser, 0x1B, (byte)'_', (byte)'x', 0x11);

		var keys = events.OfType<KeyInputEvent>().Select(e => e.KeyInfo).ToList();
		Assert.Equal(3, keys.Count);
		Assert.Equal('_', keys[0].KeyChar);
		Assert.True(keys[0].Modifiers.HasFlag(ConsoleModifiers.Alt));
		Assert.Equal('x', keys[1].KeyChar);
		Assert.Equal(ConsoleKey.Q, keys[2].Key);
	}

	[Fact]
	public void AltUnderscore_IsDeliveredByTheTimeoutFlush()
	{
		var parser = new AnsiInputParser();
		Assert.Empty(Parse(parser, 0x1B, (byte)'_'));

		var key = Assert.IsType<KeyInputEvent>(Assert.Single(parser.Flush())).KeyInfo;
		Assert.Equal('_', key.KeyChar);
		Assert.True(key.Modifiers.HasFlag(ConsoleModifiers.Alt));
	}

	[Fact]
	public void UnterminatedReply_EndsAtTheNextEscapeSequence()
	{
		var parser = new AnsiInputParser();
		var bytes = Encoding.ASCII.GetBytes("\u001b_Gi=3\u001b[Aq");

		var keys = parser.Parse(bytes, bytes.Length).OfType<KeyInputEvent>().Select(e => e.KeyInfo.Key).ToList();
		Assert.Equal(new[] { ConsoleKey.UpArrow, ConsoleKey.Q }, keys);
	}

	[Fact]
	public void UnterminatedReply_CannotSwallowInputForever()
	{
		var parser = new AnsiInputParser();
		var bytes = Encoding.ASCII.GetBytes("\u001b_G" + new string('a', 5000));
		parser.Parse(bytes, bytes.Length);

		Assert.NotEmpty(Parse(parser, (byte)'z'));
	}

	[Fact]
	public void TypedEmoji_ArrivesWhole()
	{
		var bytes = Encoding.UTF8.GetBytes("\U0001F600");
		var typed = new string(new AnsiInputParser().Parse(bytes, bytes.Length)
			.OfType<KeyInputEvent>().Select(e => e.KeyInfo.KeyChar).ToArray());

		Assert.Equal("\U0001F600", typed);
	}

	[Fact]
	public void TypedEmoji_ReachesAFocusedPromptWhole()
	{
		var (system, driver) = Create();
		var prompt = Ctl.Prompt("> ").Build();
		var window = new WindowBuilder(system).WithSize(40, 6).AddControl(prompt).BuildAndShow();
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		Screen(system, driver);

		system.Input.InjectBytes(Encoding.UTF8.GetBytes("\U0001F600"));
		system.Input.ProcessInput();
		Screen(system, driver);

		Assert.Equal("\U0001F600", prompt.Input);
	}

	#endregion

	#region Passive portals and the mouse

	[Fact]
	public void Toast_DoesNotStopTheWheelElsewhere()
	{
		var (system, driver) = Create();
		var panel = Ctl.ScrollablePanel().Build();
		for (int i = 0; i < 60; i++) panel.AddControl(Ctl.Markup().AddLine($"line {i}").Build());
		panel.VerticalAlignment = VerticalAlignment.Fill;
		new WindowBuilder(system).AtPosition(0, 0).WithSize(40, 12).AddControl(panel).BuildAndShow();
		Screen(system, driver);

		system.ToastService.Show("hello", NotificationSeverity.Info);
		Screen(system, driver);
		Assert.True(system.DesktopPortalService.HasPortals);

		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.WheeledDown }, new Point(5, 5));
		Screen(system, driver);

		Assert.True(panel.VerticalScrollOffset > 0);
	}

	[Fact]
	public void ToastExpiring_DoesNotTakeFocusBackToAnOlderWindow()
	{
		var (system, driver) = Create();
		var a = new WindowBuilder(system).WithTitle("A").AtPosition(0, 0).WithSize(20, 6).BuildAndShow();
		var b = new WindowBuilder(system).WithTitle("B").AtPosition(30, 0).WithSize(20, 6).BuildAndShow();
		system.SetActiveWindow(a);
		var id = system.ToastService.Show("hello", NotificationSeverity.Info);
		system.SetActiveWindow(b);
		Screen(system, driver);

		system.ToastService.Dismiss(id);

		Assert.Same(b, system.WindowStateService.ActiveWindow);
	}

	#endregion

	#region Modal

	[Fact]
	public void ClosingTheParentOfAModal_FromItsTitleBar_IsBlocked()
	{
		var (system, driver) = Create();
		var parent = new WindowBuilder(system).WithTitle("Parent").AtPosition(0, 0).WithSize(30, 10).BuildAndShow();
		var modal = new WindowBuilder(system).WithTitle("Modal").AtPosition(40, 10).WithSize(20, 6).AsModal().BuildAndShow();
		Screen(system, driver);

		Click(system, parent.Left + parent.Width - 3, parent.Top);

		Assert.Contains(parent, system.Windows.Values);
		Assert.Same(modal, system.WindowStateService.ActiveWindow);
	}

	[Fact]
	public void DraggingTheParentOfAModal_IsBlocked()
	{
		var (system, driver) = Create();
		var parent = new WindowBuilder(system).WithTitle("Parent").AtPosition(0, 0).WithSize(30, 10).BuildAndShow();
		new WindowBuilder(system).WithTitle("Modal").AtPosition(40, 10).WithSize(20, 6).AsModal().BuildAndShow();
		Screen(system, driver);

		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.Button1Pressed }, new Point(12, 0));
		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.ReportMousePosition }, new Point(17, 4));
		system.Input.InjectMouseEvent(new List<MouseFlags> { MouseFlags.Button1Released }, new Point(17, 4));

		Assert.Equal((0, 0), (parent.Left, parent.Top));
	}

	[Fact]
	public void WindowCycling_DoesNotLeaveAModal()
	{
		var (system, driver) = Create();
		new WindowBuilder(system).WithTitle("One").AtPosition(0, 0).WithSize(30, 8).BuildAndShow();
		new WindowBuilder(system).WithTitle("Two").AtPosition(30, 0).WithSize(30, 8).BuildAndShow();
		var modal = new WindowBuilder(system).WithTitle("Modal").WithSize(20, 6).AsModal().BuildAndShow();
		Screen(system, driver);

		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\x14', ConsoleKey.T, false, false, true));
		system.Input.ProcessInput();

		Assert.Same(modal, system.WindowStateService.ActiveWindow);
	}

	#endregion

	#region Layout

	[Theory]
	[InlineData(SnapZone.Full, 1)]
	[InlineData(SnapZone.TopLeft, 1)]
	public void Placement_WithATopPanel_StartsRightBelowIt(SnapZone zone, int expectedRow)
	{
		var (system, driver) = Create(topPanel: true);
		var window = new WindowBuilder(system).WithTitle("PLACED").WithSize(30, 8).BuildAndShow();
		window.Placement = Placement.Snap(zone);

		var lines = Screen(system, driver);
		Assert.Equal(expectedRow, lines.FindIndex(l => l.Contains("PLACED")));
		Assert.Equal(0, window.Top);

		driver.SimulateScreenResize(90, 30);
		Assert.Equal(0, window.Top);
	}

	[Theory]
	[InlineData(HorizontalAlignment.Left, 1)]
	[InlineData(HorizontalAlignment.Center, 18)]
	[InlineData(HorizontalAlignment.Right, 34)]
	public void StickyTopControl_HonoursItsAlignment(HorizontalAlignment alignment, int expectedLeft)
	{
		var (system, driver) = Create();
		var header = Ctl.Markup().AddLine("HEADR").WithWidth(5).WithAlignment(alignment).StickyTop().Build();
		new WindowBuilder(system).AtPosition(0, 0).WithSize(40, 8).AddControl(header).BuildAndShow();

		var row = Screen(system, driver).First(l => l.Contains("HEADR"));
		Assert.InRange(row.IndexOf("HEADR", StringComparison.Ordinal), expectedLeft - 1, expectedLeft + 1);
	}

	[Fact]
	public void BorderlessWindow_HasNoInvisibleCloseButton()
	{
		var (system, driver) = Create();
		var window = new WindowBuilder(system).AtPosition(0, 0).WithSize(30, 8).Borderless().BuildAndShow();
		Screen(system, driver);

		Click(system, window.Width - 3, 0);

		Assert.Contains(window, system.Windows.Values);
	}

	[Fact]
	public void ContentSizedStar_WiderThanItsMax_IsCappedNotThrown()
	{
		var (system, driver) = Create();
		var grid = new GridControl { ContentSizedStars = true };
		grid.ColumnDefinitions.Add(GridLength.Star(1, null, 5));
		grid.RowDefinitions.Add(GridLength.Auto());
		grid.Place(Ctl.Markup().AddLine("abcdefghijklmnopqrstuvwxyz").Build(), 0, 0);
		new WindowBuilder(system).AtPosition(0, 0).WithSize(50, 12).AddControl(grid).BuildAndShow();

		Assert.Contains(Screen(system, driver), l => l.Contains("abcde"));
	}

	#endregion
}
