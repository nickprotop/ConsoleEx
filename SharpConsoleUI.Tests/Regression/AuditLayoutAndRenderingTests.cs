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
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Input;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using SharpConsoleUI.Rendering;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;
using Size = SharpConsoleUI.Helpers.Size;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>Layout, cell buffer and compositing behaviour found wrong by the 2026-12 audit.</summary>
public class AuditLayoutAndRenderingTests
{
	private const string Heart = "\u2764\uFE0F"; // narrow base, widened to two columns by VS16

	private static (ConsoleWindowSystem System, HeadlessConsoleDriver Driver) Create(
		int width = 60, int height = 20, bool topPanel = false, bool bottomPanel = false)
	{
		var driver = new HeadlessConsoleDriver(width, height);
		var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = topPanel,
			ShowBottomPanel = bottomPanel
		});
		return (system, driver);
	}

	private static List<string> Screen(ConsoleWindowSystem system, HeadlessConsoleDriver driver)
	{
		system.Render.UpdateDisplay();
		return driver.CaptureComposed()!.ToLines().ToList();
	}

	private static List<string> ScreenOf(IWindowControl control, int width = 60, int height = 20)
	{
		var (system, driver) = Create(width, height);
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(width, height).AddControl(control).BuildAndShow();
		Screen(system, driver);
		return Screen(system, driver);
	}

	private static MarkupControl Text(params string[] lines) => new(lines.ToList());

	private static GridControl Grid(GridLength[] cols, GridLength[] rows)
	{
		var grid = new GridControl();
		foreach (var c in cols) grid.ColumnDefinitions.Add(c);
		foreach (var r in rows) grid.RowDefinitions.Add(r);
		return grid;
	}

	#region Grid

	[Fact]
	public void DockOnlyGrid_InAScrollPanel_TakesOnlyTheRowsItsDocksNeed()
	{
		var grid = new GridControl();
		grid.DockChild(Text("DOCKED"), Dock.Top);
		var panel = Ctl.ScrollablePanel().AddControl(grid).AddControl(Text("AFTER")).Build();

		var screen = ScreenOf(panel);

		Assert.Contains(screen, l => l.Contains("DOCKED"));
		Assert.Contains(screen, l => l.Contains("AFTER"));
	}

	[Fact]
	public void DocksCountTowardsTheGridsOwnSize()
	{
		var grid = Grid(new[] { GridLength.Auto() }, new[] { GridLength.Auto() });
		grid.DockChild(Text("DOCKED"), Dock.Top);
		grid.Place(Text("CELL"), 0, 0);
		var panel = Ctl.ScrollablePanel().AddControl(grid).AddControl(Text("AFTER")).Build();

		var screen = ScreenOf(panel);

		Assert.Contains(screen, l => l.Contains("DOCKED"));
		Assert.Contains(screen, l => l.Contains("CELL"));
		Assert.Contains(screen, l => l.Contains("AFTER"));
	}

	[Fact]
	public void ContentSizedStars_WiderThanTheSpace_StillShareIt()
	{
		var grid = Grid(new[] { GridLength.Star(1), GridLength.Star(1) }, new[] { GridLength.Auto() });
		grid.HorizontalAlignment = HorizontalAlignment.Left;
		grid.ContentSizedStars = true;
		grid.Place(new MarkupControl(new List<string> { new string('A', 30) }) { Wrap = false }, 0, 0);
		grid.Place(new MarkupControl(new List<string> { new string('B', 30) }) { Wrap = false }, 0, 1);

		var node = LayoutNodeFactory.CreateSubtree(grid);
		node.Measure(LayoutConstraints.Loose(40, 10));

		Assert.Equal(40, node.DesiredSize.Width);
	}

	[Fact]
	public void AutoTracks_MakeRoomForTheCellsBorderAndPadding()
	{
		var grid = Grid(new[] { GridLength.Auto(), GridLength.Auto() }, new[] { GridLength.Auto(), GridLength.Auto() });
		grid.Place(Text("HELLO"), 0, 0);
		grid.Place(Text("NEXT"), 0, 1);
		grid.Place(Text("BELOW"), 1, 0);
		var cell = grid.Cell(0, 0);
		cell.Border = BorderStyle.Single;
		cell.Padding = new Padding(1, 0, 1, 0);

		var screen = ScreenOf(grid);

		Assert.Contains(screen, l => l.Contains("HELLO"));
		Assert.Contains(screen, l => l.Contains("BELOW"));
	}

	[Fact]
	public void StarGridInsideAFixedRow_KeepsItsHeight()
	{
		var inner = Grid(new[] { GridLength.Star(1) }, new[] { GridLength.Star(1) });
		inner.VerticalAlignment = VerticalAlignment.Top;
		inner.Place(Text("INNER"), 0, 0);
		var outer = Grid(new[] { GridLength.Star(1) }, new[] { GridLength.Cells(5) });
		outer.Place(inner, 0, 0);

		Assert.Contains(ScreenOf(outer), l => l.Contains("INNER"));
	}

	[Fact]
	public void StarTracks_MixingAMinAndAMax_FillTheSpace()
	{
		var minFirst = new[] { GridLength.Star(1, 20, null), GridLength.Star(9, null, 50) };
		Assert.Equal(new[] { 50, 50 }, GridTrackSizer.Size(minFirst, new int[2], 100, 0));

		var maxFirst = new[] { GridLength.Star(3, null, 60), GridLength.Star(1, 50, null) };
		Assert.Equal(100, GridTrackSizer.Size(maxFirst, new int[2], 100, 0).Sum());
	}

	[Fact]
	public void AGridOfOnlyStyledEmptyCells_DrawsThem()
	{
		var grid = Grid(new[] { GridLength.Star(1) }, new[] { GridLength.Star(1) });
		grid.VerticalAlignment = VerticalAlignment.Fill;
		var cell = grid.Cell(0, 0);
		cell.Border = BorderStyle.Single;

		Assert.Contains(ScreenOf(grid), l => l.Contains('┌'));
	}

	#endregion

	#region Other layouts

	[Fact]
	public void PortalHangingOutsideItsParent_CanBeHit()
	{
		var root = new LayoutNode(Text("root"), new VerticalStackLayout());
		var portal = new LayoutNode(Text("portal"));
		root.AddPortalChild(portal);
		root.Arrange(new LayoutRect(0, 0, 10, 2));
		portal.Arrange(new LayoutRect(0, 5, 10, 3));

		Assert.Same(portal, root.HitTest(1, 6));
	}

	[Fact]
	public void ChangingVerticalAlignment_TakesEffectOnTheNextFrame()
	{
		var (system, driver) = Create();
		var box = Ctl.CollapsiblePanel("BOX").Bordered().AddControl(Text("x")).Build();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(30, 12).AddControl(box).BuildAndShow();
		Screen(system, driver);

		box.VerticalAlignment = VerticalAlignment.Fill;
		Screen(system, driver);

		Assert.Equal(12, box.ActualHeight);
	}

	[Fact]
	public void TwoFillChildren_AreMeasuredAtEqualHeights()
	{
		var tall = Enumerable.Range(0, 40).Select(i => $"line {i}").ToArray();
		var a = new LayoutNode(Text(tall)) { VerticalAlignment = VerticalAlignment.Fill };
		var b = new LayoutNode(Text(tall)) { VerticalAlignment = VerticalAlignment.Fill };
		var stack = new LayoutNode(new VerticalStackLayout());
		stack.AddChild(a);
		stack.AddChild(b);

		stack.Measure(LayoutConstraints.Loose(20, 20));

		Assert.Equal(10, a.LastOfferedHeight);
		Assert.Equal(10, b.LastOfferedHeight);
	}

	[Fact]
	public void DockingAControlAfterItWasShown_MovesIt()
	{
		var (system, driver) = Create();
		var first = Text("FIRST");
		var second = Text("SECOND");
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(30, 6).AddControl(first).AddControl(second).BuildAndShow();
		Assert.StartsWith("FIRST", Screen(system, driver)[0]);

		second.Dock = Dock.Top;

		Assert.StartsWith("SECOND", Screen(system, driver)[0]);
	}

	[Fact]
	public void PinnedBandsTallerThanTheViewport_DoNotOverwriteEachOther()
	{
		var top = Text("T1", "T2", "T3");
		top.Dock = Dock.Top;
		var bottom = Text("B1", "B2", "B3");
		bottom.Dock = Dock.Bottom;
		var panel = Ctl.ScrollablePanel().AddControl(top).AddControl(Text("body")).AddControl(bottom).Build();
		panel.Height = 4;

		var screen = ScreenOf(panel);

		Assert.Equal(new[] { "T1", "T2", "T3", "B1" }, screen.Take(4).Select(l => l[..2]));
	}

	[Theory]
	[InlineData(int.MaxValue)]
	[InlineData(int.MaxValue - 2)] // unbounded, less somebody's margin
	public void CollapsiblePanel_MeasuredWithoutAWidth_IsAsWideAsItsContent(int maxWidth)
	{
		var panel = Ctl.CollapsiblePanel("P").AddControl(Text("content")).Build();
		var node = LayoutNodeFactory.CreateSubtree(panel);

		node.Measure(LayoutConstraints.Loose(maxWidth, 20));

		Assert.InRange(node.DesiredSize.Width, 1, 100);
	}

	[Fact]
	public void CollapsedPanel_ReservesNoRowsItDoesNotDraw()
	{
		var plain = Ctl.CollapsiblePanel("P").Collapsed().AddControl(Text("content")).Build();
		var padded = Ctl.CollapsiblePanel("P").Collapsed().AddControl(Text("content")).Build();
		padded.Padding = new Padding(2, 2, 2, 2);

		static int Row(IWindowControl panel) => ScreenOf(
			Ctl.ScrollablePanel().AddControl(panel).AddControl(Text("AFTER")).Build()).FindIndex(l => l.Contains("AFTER"));

		Assert.Equal(Row(plain), Row(padded));
	}

	[Fact]
	public void SubtractingFromTightConstraints_KeepsMinBelowMax()
	{
		var tight = new LayoutConstraints(10, 10, 5, 5);

		var smaller = tight.SubtractWidth(2).SubtractHeight(2);

		Assert.Equal(new LayoutConstraints(8, 8, 3, 3), smaller);
	}

	[Fact]
	public void APortalWiderThanTheScreen_IsCutToIt()
	{
		var screen = new Rectangle(0, 0, 20, 10);

		var wide = PortalPositioner.Calculate(new PortalPositionRequest(
			new Rectangle(2, 2, 5, 1), new System.Drawing.Size(40, 3), screen, PortalPlacement.Below));
		var minimum = PortalPositioner.CalculateFromPoint(
			new Point(18, 2), new System.Drawing.Size(2, 3), screen, minSize: new System.Drawing.Size(10, 3));

		Assert.True(screen.Contains(wide.Bounds), wide.Bounds.ToString());
		Assert.True(screen.Contains(minimum.Bounds), minimum.Bounds.ToString());
		Assert.Equal(10, minimum.Bounds.Width);
	}

	[Fact]
	public void CaretInANestedScrollPanel_IsHiddenWhenTheOuterPanelScrollsItAway()
	{
		var (system, driver) = Create();
		var prompt = Ctl.Prompt("> ").Build();
		var inner = Ctl.ScrollablePanel().AddControl(prompt).Build();
		inner.Height = 3;
		var outer = Ctl.ScrollablePanel().AddControl(inner)
			.AddControl(Text(Enumerable.Range(0, 60).Select(i => $"line {i}").ToArray())).Build();
		outer.Height = 8;
		var window = new WindowBuilder(system).AtPosition(0, 5).WithSize(40, 14)
			.AddControl(Text("one", "two", "three")).AddControl(outer).BuildAndShow();
		Screen(system, driver);
		window.FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		Screen(system, driver);
		system.UpdateCursor();
		Assert.True(system.CursorStateService.CurrentState.IsVisible);

		outer.ScrollVerticalBy(4);
		Screen(system, driver);
		system.UpdateCursor();

		Assert.False(system.CursorStateService.CurrentState.IsVisible);
	}

	#endregion

	#region Character buffer

	[Fact]
	public void ClippedCombiner_StaysInsideTheBufferAndTheClip()
	{
		var buffer = new CharacterBuffer(10, 2);
		var wild = new LayoutRect(0, -5, 10, 20);
		Assert.Null(Record.Exception(() => buffer.WriteStringClipped(0, 8, "e\u0301", Color.White, Color.Black, wild)));
		Assert.Null(Record.Exception(() => buffer.WriteStringClipped(0, -3, "e\u0301", Color.White, Color.Black, wild)));

		buffer.WriteString(4, 0, "Z", Color.White, Color.Black);
		buffer.WriteStringClipped(4, 0, "e\u0301x", Color.White, Color.Black, new LayoutRect(5, 0, 5, 1));

		Assert.Null(buffer.GetCell(4, 0).Combiners);
	}

	[Fact]
	public void EmojiWidenedByVs16_IsNeverHalfDrawn()
	{
		var buffer = new CharacterBuffer(5, 1);
		buffer.WriteString(4, 0, Heart, Color.White, Color.Black);
		Assert.Null(buffer.GetCell(4, 0).Combiners); // no room to widen into

		buffer = new CharacterBuffer(10, 1);
		buffer.WriteString(0, 0, "\u2764\uFE0F\uFE0Fx", Color.White, Color.Black);
		Assert.Equal(new Rune('x'), buffer.GetCell(2, 0).Character); // widened once, not twice

		var cells = MarkupParser.Parse(Heart, Color.White, Color.Black);
		Assert.Equal(2, cells.Count);
		buffer = new CharacterBuffer(10, 1);
		buffer.WriteCellsClipped(0, 0, cells, new LayoutRect(0, 0, 1, 1));
		Assert.Equal(new Rune(' '), buffer.GetCell(0, 0).Character);
		Assert.Null(buffer.GetCell(0, 0).Combiners);
		buffer.WriteCellsClipped(3, 0, cells, new LayoutRect(4, 0, 5, 1));
		Assert.False(buffer.GetCell(4, 0).IsWideContinuation);
	}

	[Fact]
	public void TurningBoldOn_DoesNotResetTheColours()
	{
		var buffer = new CharacterBuffer(2, 1);
		buffer.SetCell(0, 0, new Cell('a', Color.Red, Color.Blue));
		buffer.SetCell(1, 0, new Cell('b', Color.Red, Color.Blue, TextDecoration.Bold));

		string line = buffer.ToLines(Color.White, Color.Black)[0];

		Assert.DoesNotContain("[;", line);
		Assert.Contains("\u001b[1mb", line);
	}

	[Fact]
	public void Gradients_LeaveWideCharactersWhole()
	{
		var gradient = ColorGradient.FromColors(Color.Red, Color.Blue);
		var buffer = new CharacterBuffer(4, 1);
		buffer.WriteString(0, 0, "漢字", Color.White, Color.Black);

		GradientRenderer.FillGradientBackground(buffer, buffer.Bounds, gradient, GradientDirection.Horizontal);
		GradientRenderer.FillGradientForeground(buffer, buffer.Bounds, gradient, GradientDirection.Horizontal);

		Assert.Equal(new[] { false, true, false, true }, Enumerable.Range(0, 4).Select(x => buffer.GetCell(x, 0).IsWideContinuation));
		Assert.Equal(new Rune('漢'), buffer.GetCell(0, 0).Character);
	}

	[Fact]
	public void InvalidatedCells_AreCleanAfterCommit()
	{
		var buffer = new CharacterBuffer(6, 2);
		buffer.InvalidateAll();
		buffer.Commit();
		Assert.Empty(buffer.GetDirtyCells());

		buffer.InvalidateRect(new LayoutRect(1, 0, 2, 2));
		buffer.Commit();
		Assert.Empty(buffer.GetDirtyCells());

		buffer.Resize(8, 3);
		buffer.Commit();
		Assert.Empty(buffer.GetDirtyCells());
	}

	[Fact]
	public void CuttingABufferThroughAWideCharacter_LeavesNoHalf()
	{
		var source = new CharacterBuffer(6, 1);
		source.WriteString(0, 0, "漢字", Color.White, Color.Black);

		var copy = new CharacterBuffer(6, 1);
		copy.CopyFrom(source, new LayoutRect(1, 0, 2, 1), 0, 0); // right half of one, left half of the next
		Assert.False(copy.GetCell(0, 0).IsWideContinuation);
		Assert.Equal(new Rune(' '), copy.GetCell(1, 0).Character);

		source.Resize(3, 1);
		Assert.Equal(new Rune(' '), source.GetCell(2, 0).Character);
	}

	[Theory]
	[InlineData("e\u0301x", 1, 2)]   // the accent goes with its letter
	[InlineData("a\u2764\uFE0Fb", 2, 1)] // two columns do not fit in one: the whole emoji waits
	[InlineData("\u2764\uFE0Fb", 2, 2)]
	[InlineData("\u2764\uFE0Fb", 1, 2)] // always at least one glyph, whole
	public void TakeColumns_NeverSplitsAGlyph(string text, int columns, int expectedEnd) =>
		Assert.Equal(expectedEnd, UnicodeWidth.TakeColumns(text, 0, columns).endChar);

	[Fact]
	public void BoxedText_IsClippedWhole()
	{
		var buffer = new CharacterBuffer(10, 5);

		buffer.WriteStringInBox(new LayoutRect(0, 0, 10, 5), "hi", BoxChars.Single, Color.White, Color.Blue,
			Color.White, Color.Blue, new LayoutRect(0, 0, 5, 5));

		for (int y = 0; y < 5; y++)
			for (int x = 5; x < 10; x++)
				Assert.Equal(Color.Black, buffer.GetCell(x, y).Background);
		Assert.Equal(Color.Blue, buffer.GetCell(0, 0).Background);
	}

	#endregion

	#region Pixel surface

	[Fact]
	public void PixelRect_BeyondTheRightEdge_DrawsNothing()
	{
		var surface = new PixelSurface();
		surface.EnsureSize(4, 1);

		Assert.Null(Record.Exception(() => surface.FillRect(10, 0, 3, 2, Color.Red)));
	}

	[Fact]
	public void PixelText_KeepsMarkupBackgroundsAndWholeGlyphs()
	{
		var surface = new PixelSurface();
		surface.EnsureSize(6, 1);
		surface.Fill(Color.Green);
		surface.Text(0, 0, "[white on red]a[/]b", Color.White);
		surface.Text(5, 0, "漢", Color.White); // half of it would be off the edge

		var buffer = new CharacterBuffer(6, 1);
		surface.Present(new CanvasGraphics(buffer, 0, 0, 6, 1, buffer.Bounds), Color.Black);

		Assert.Equal(Color.Red, buffer.GetCell(0, 0).Background);
		Assert.Equal(Color.Green, buffer.GetCell(1, 0).Background);
		Assert.NotEqual(new Rune('漢'), buffer.GetCell(5, 0).Character);

		surface.ClearText();
		surface.Text(0, 0, "漢", Color.White);
		surface.Text(1, 0, "x", Color.White);
		surface.Present(new CanvasGraphics(buffer, 0, 0, 6, 1, buffer.Bounds), Color.Black);
		Assert.NotEqual(new Rune('漢'), buffer.GetCell(0, 0).Character);
	}

	#endregion

	#region Compositing

	private static readonly Color Glass = new(0, 0, 80, 128);

	[Fact]
	public void TranslucentWindow_DrawsAnEmojiTitle()
	{
		var (system, driver) = Create();
		new WindowBuilder(system).WithTitle("\U0001F4E6 Box").AtPosition(2, 2).WithSize(30, 5)
			.WithBackgroundColor(Glass).BuildAndShow();

		Assert.Contains("\U0001F4E6 Box", Screen(system, driver)[2]);
	}

	[Fact]
	public void TranslucentFramelessWindow_HasNoFrame()
	{
		var (system, driver) = Create();
		new WindowBuilder(system).Frameless().AtPosition(2, 2).WithSize(20, 5)
			.WithBackgroundColor(Glass).AddControl(Text(Enumerable.Repeat(new string('a', 20), 5).ToArray())).BuildAndShow();

		var screen = Screen(system, driver);

		Assert.All(screen.Skip(2).Take(5), l => Assert.Equal("  " + new string('a', 20), l.TrimEnd()));
	}

	[Theory]
	[InlineData(255)]
	[InlineData(128)]
	public void AWindowHangingOffTheDesktop_DoesNotPaintOverTheBottomPanel(byte alpha)
	{
		var (system, driver) = Create(bottomPanel: true);
		var window = new WindowBuilder(system).AtPosition(0, 0).WithSize(30, 10)
			.WithBackgroundColor(new Color(0, 0, 80, alpha))
			.AddControl(Text(Enumerable.Range(0, 30).Select(_ => "XXXXXXXX").ToArray())).BuildAndShow();
		string panel = Screen(system, driver)[^1];

		window.Top = system.DesktopDimensions.Height - 4;
		window.Invalidate(Invalidation.Relayout);

		Assert.Equal(panel, Screen(system, driver)[^1]);
	}

	[Fact]
	public void WideCharacterHalfCoveredByGlassText_IsNotHalfDrawn()
	{
		var (system, driver) = Create();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).AddControl(Text("-", " 漢字")).BuildAndShow();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).WithBackgroundColor(Glass)
			.AddControl(Text("-", "  X")).BuildAndShow();
		system.Render.UpdateDisplay();

		var row = driver.CaptureComposed()!;

		Assert.Equal(new Rune('X'), row.GetBack(2, 1).Character);
		Assert.Equal(new Rune(' '), row.GetBack(1, 1).Character);
	}

	[Fact]
	public void WideCharacterOnGlass_KeepsBothHalves_OverText()
	{
		var (system, driver) = Create();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).AddControl(Text("-", "abcdef")).BuildAndShow();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).WithBackgroundColor(Glass)
			.AddControl(Text("-", " 漢")).BuildAndShow();
		system.Render.UpdateDisplay();

		var row = driver.CaptureComposed()!;

		Assert.Equal(new Rune('a'), row.GetBack(0, 1).Character);
		Assert.Equal(new Rune('漢'), row.GetBack(1, 1).Character);
		Assert.True(row.GetBack(2, 1).IsWideContinuation);
		Assert.Equal(new Rune('d'), row.GetBack(3, 1).Character);
	}

	[Fact]
	public void WideCharacterBelowGlass_ShowsWhole_WhereNothingCoversIt()
	{
		var (system, driver) = Create();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).AddControl(Text("-", " 漢字")).BuildAndShow();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).WithBackgroundColor(Glass)
			.AddControl(Text("-", "X   X")).BuildAndShow();
		system.Render.UpdateDisplay();

		var row = driver.CaptureComposed()!;

		Assert.Equal(new Rune('漢'), row.GetBack(1, 1).Character);
		Assert.True(row.GetBack(2, 1).IsWideContinuation);
		Assert.Equal(new Rune(' '), row.GetBack(3, 1).Character);
		Assert.Equal(new Rune('X'), row.GetBack(4, 1).Character);
	}

	[Fact]
	public void GlassOverAFramelessWindow_ShowsTheTextAtItsEdge()
	{
		var (system, driver) = Create();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).AddControl(Text("EDGE")).BuildAndShow();
		new WindowBuilder(system).Frameless().AtPosition(0, 0).WithSize(20, 3).WithBackgroundColor(Glass).BuildAndShow();

		Assert.StartsWith("EDGE", Screen(system, driver)[0]);
	}

	[Fact]
	public void TranslucentDesktop_KeepsItsColour_WhenRedrawn()
	{
		var (system, _) = Create();
		system.DesktopBackgroundService.Config = new DesktopBackgroundConfig { BackgroundColor = new Color(200, 0, 0, 60) };
		system.DesktopBackgroundService.Render(60, 20);
		var first = system.DesktopBackgroundService.Buffer!.GetCell(0, 0).Background;

		for (int i = 0; i < 5; i++) system.DesktopBackgroundService.Render(60, 20);

		Assert.Equal(first, system.DesktopBackgroundService.Buffer!.GetCell(0, 0).Background);
	}

	#endregion

	#region Services and input

	[Fact]
	public void DismissingAllToasts_CountsThem()
	{
		var (system, _) = Create();
		system.ToastService.Show("one", NotificationSeverity.Info);
		system.ToastService.Show("two", NotificationSeverity.Info);

		system.ToastService.DismissAll();

		Assert.Equal(2, system.ToastService.CurrentState.TotalDismissed);
	}

	[Fact]
	public void TopToast_ClearsTheTopPanel()
	{
		var (system, driver) = Create(topPanel: true);
		string panel = Screen(system, driver)[0];
		system.ToastService.Show("HELLO", NotificationSeverity.Info, new ToastOptions { Position = ToastPosition.TopRight });
		var toast = Assert.Single(system.DesktopPortalService.Portals);

		var screen = Screen(system, driver);

		Assert.Equal(panel, screen[0]);
		int firstRow = toast.BufferOrigin.Y + toast.Bounds.Y;
		Assert.True(firstRow >= system.DesktopUpperLeft.Y, $"starts at screen row {firstRow}");
	}

	[Fact]
	public void ThemeChanges_AreReportedInOrder()
	{
		var (system, _) = Create();
		var seen = new List<string>();
		using var done = new ManualResetEventSlim();
		var themes = Enumerable.Range(0, 200).Select(i => new SharpConsoleUI.Themes.ModernGrayTheme()).ToList();
		var order = new List<int>();
		system.ThemeStateService.ThemeChanged += (_, e) =>
		{
			lock (order)
			{
				order.Add(themes.IndexOf((SharpConsoleUI.Themes.ModernGrayTheme)e.NewTheme));
				if (order.Count == themes.Count) done.Set();
			}
		};

		foreach (var theme in themes) system.ThemeStateService.SetTheme(theme);

		Assert.True(done.Wait(5000));
		Assert.Equal(Enumerable.Range(0, themes.Count), order);
	}

	[Fact]
	public void ShowingAPanel_RefitsAPlacedWindow()
	{
		var (system, _) = Create();
		var window = new WindowBuilder(system).WithSize(20, 5).BuildAndShow();
		window.Placement = Placement.Anchor(Anchor.BottomLeft, 20, 5);
		int bottomBefore = window.Top + window.Height;
		Assert.Equal(system.DesktopDimensions.Height, bottomBefore);

		system.PanelStateService.ShowTopPanel = true;
		Assert.Equal(system.DesktopDimensions.Height, window.Top + window.Height);
		system.PanelStateService.ShowTopPanel = false;

		Assert.Equal(system.DesktopDimensions.Height, window.Top + window.Height);
	}

	[Fact]
	public void AModalWhoseParentIsGone_StillBlocks()
	{
		var (system, _) = Create();
		var other = new WindowBuilder(system).WithTitle("Other").WithSize(20, 5).BuildAndShow();
		var parent = new WindowBuilder(system).WithTitle("Parent").WithSize(20, 5).AsModal().BuildAndShow();
		var child = new Window(system, parent) { Title = "Child", Width = 20, Height = 5, IsModal = true };
		system.AddWindow(child);

		system.CloseWindow(parent, force: true);

		Assert.True(system.ModalStateService.IsActivationBlocked(other));
	}

	[Fact]
	public void ReleasingAnotherButton_DoesNotEndTheDrag()
	{
		var recognizer = new MouseGestureRecognizer();
		recognizer.Recognize(new[] { MouseFlags.Button1Pressed }, new Point(1, 1));

		recognizer.Recognize(new[] { MouseFlags.Button3Released }, new Point(1, 1));

		Assert.Equal(MouseFlags.Button1Pressed, recognizer.HeldButton);
	}

	[Fact]
	public void X10Release_NamesTheButtonThatWentDown()
	{
		var bytes = Encoding.ASCII.GetBytes("\u001b[M\u0022!!\u001b[M#!!"); // right press, then "a release"

		var events = new AnsiInputParser().Parse(bytes, bytes.Length).Cast<MouseInputEvent>().ToList();

		Assert.Contains(MouseFlags.Button3Pressed, events[0].Flags);
		Assert.Contains(MouseFlags.Button3Released, events[1].Flags);
	}

	[Theory]
	[InlineData("\u001b[?1u")]    // the reply to a kitty protocol query, not Ctrl+A
	[InlineData("\u001b[>97u")]
	public void PrivateCsiReplies_AreNotKeys(string sequence)
	{
		var bytes = Encoding.ASCII.GetBytes(sequence);

		Assert.DoesNotContain(new AnsiInputParser().Parse(bytes, bytes.Length), e => e is KeyInputEvent);
	}

	[Fact]
	public void KittySubParameters_AreNotRunTogether()
	{
		var bytes = Encoding.ASCII.GetBytes("\u001b[97:65;1:1u"); // 'a', shifted 'A', press

		var key = Assert.IsType<KeyInputEvent>(Assert.Single(new AnsiInputParser().Parse(bytes, bytes.Length)));

		Assert.Equal(ConsoleKey.A, key.KeyInfo.Key);
	}

	[Fact]
	public void AnEndlessCsi_IsGivenUpOn()
	{
		var parser = new AnsiInputParser();
		var bytes = Encoding.ASCII.GetBytes("\u001b[" + new string('1', 100_000) + "ux");

		var events = parser.Parse(bytes, bytes.Length);

		Assert.InRange(Assert.IsType<UnknownSequenceEvent>(events[0]).Data.Length, 1, 1000); // not hoarded
		Assert.Equal('x', Assert.IsType<KeyInputEvent>(Assert.Single(events.Skip(1))).KeyInfo.KeyChar);
	}

	[Fact]
	public async Task WaitingForAnIdleUiToSettle_Completes()
	{
		var (system, _) = Create();
		using var session = system.RunInBackground();
		await Task.Delay(300);
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

		await system.WaitUntilSettledAsync(timeout.Token);
	}

	#endregion
}
