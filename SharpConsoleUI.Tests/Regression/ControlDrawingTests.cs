// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Globalization;
using System.Reflection;
using System.Text;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Controls.Terminal;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using SharpConsoleUI.Surfaces;
using SharpConsoleUI.Themes;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>What a control draws, where it draws it, and how the parts of it are reached.</summary>
public class ControlDrawingTests : ControlAuditBase
{
	private static MarkupControl Text(params string[] lines) => new(lines.ToList());

	private static object? Field(object target, string name) =>
		target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);

	private int Count(string text) => Screen().Count(line => line.Contains(text));

	private void Tick(int times = 1)
	{
		for (int i = 0; i < times; i++) System.Animations.Update(TimeSpan.FromMilliseconds(33));
	}

	#region Staying inside

	/// <summary>Writes far past its own area with every kind of write a control has.</summary>
	private sealed class Spill : BaseControl
	{
		public override int? ContentWidth => 6;
		public override global::System.Drawing.Size GetLogicalContentSize() => new(6, 4);
		public override LayoutSize MeasureDOM(LayoutConstraints constraints) => new(6, 4);

		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect, Color fg, Color bg)
		{
			SetActualBounds(bounds);
			var everywhere = new LayoutRect(-5, -5, 200, 200);
			buffer.FillRect(everywhere, 'X', fg, bg);
			buffer.SetCell(bounds.Right, bounds.Y, new Cell('Y', fg, bg));
			buffer.WriteString(bounds.X, bounds.Y - 1, "ZZZZZZZZZZ", fg, bg);
			buffer.CopyFrom(new CharacterBuffer(50, 50, Color.Red), new LayoutRect(0, 0, 50, 50), bounds.Right, bounds.Y);
		}
	}

	[Fact]
	public void AControlCannotDrawOverItsNeighbours()
	{
		var panel = new ScrollablePanelControl { Height = 5 };
		panel.AddControl(Text("one"));
		panel.AddControl(new Spill { HorizontalAlignment = HorizontalAlignment.Left, Width = 6 });
		panel.AddControl(Text("two", "three", "four"));
		Show(panel);
		Window.AddControl(Text("below"));
		panel.ScrollVerticalBy(2);
		var screen = Screen();
		Assert.Equal("XXXXXX", screen[0].Split(' ')[0]);
		Assert.Equal("XXXXXX", screen[2].Split(' ')[0]);
		Assert.StartsWith("two", screen[3]);
		Assert.Equal("below", screen[5].Trim());
		Assert.All(screen.Skip(6), line => Assert.Equal("", line));
	}

	[Fact]
	public void AWideCharacterIsNotCutInHalfWhereDrawingStops()
	{
		var view = new SurfaceViewControl { HorizontalAlignment = HorizontalAlignment.Left };
		Show(view, 5);
		view.SetSurface(new[] { MarkupParser.Parse("漢字漢字", Color.White, Color.Black).ToArray() });
		Assert.Equal("漢字", Screen()[0]);
		view.ScrollX = 1;
		Assert.Equal(" 字漢", Screen()[0]);
	}

	[Fact]
	public void ATableTooWideForItsAreaKeepsItsRightMargin()
	{
		var table = new TableControl { Margin = new Margin(0, 0, 5, 0), BorderStyle = BorderStyle.Single };
		for (int c = 0; c < 4; c++) table.AddColumn("column" + c, width: 12);
		table.AddRow("aaaaaaaaaaaa", "bbbbbbbbbbbb", "cccccccccccc", "dddddddddddd");
		Show(table, 30);
		Assert.All(Screen(), row => Assert.True(row.Length <= 25, row));
	}

	[Fact]
	public void ATransparentColumnLeavesWhatIsBehindIt()
	{
		var column = new ColumnContainer(new HorizontalGridControl());
		var buffer = new CharacterBuffer(10, 2, Color.Black);
		var area = new LayoutRect(0, 0, 10, 2);
		buffer.FillRect(area, '.', Color.White, Color.Black);
		column.PaintDOM(buffer, area, area, Color.White, Color.Black);
		Assert.Equal('.', (char)buffer.GetCell(4, 1).Character.Value);
	}

	#endregion

	#region Clicks and keys on the way up

	private sealed class Counter : ButtonControl, IInteractiveControl, IMouseAwareControl
	{
		public int Keys { get; private set; }
		public int RightClicks { get; private set; }
		bool IInteractiveControl.ProcessKey(ConsoleKeyInfo key) { Keys++; return false; }
		bool IMouseAwareControl.ProcessMouseEvent(MouseEventArgs args)
		{
			if (args.HasFlag(MouseFlags.Button3Clicked)) RightClicks++;
			return false;
		}
	}

	private static GridControl OneCell(IWindowControl? content)
	{
		var grid = new GridControl { VerticalAlignment = VerticalAlignment.Fill };
		grid.ColumnDefinitions.Add(GridLength.Star(1));
		grid.RowDefinitions.Add(GridLength.Star(1));
		if (content != null) grid.Place(content, 0, 0);
		return grid;
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AClickNobodyWantsIsOfferedOnceAndReachesTheWindow(bool columns)
	{
		var counter = new Counter { Text = "x" };
		IWindowControl root;
		if (columns)
		{
			var grid = new HorizontalGridControl();
			var column = new ColumnContainer(grid);
			column.AddContent(counter);
			grid.AddColumn(column);
			root = grid;
		}
		else root = OneCell(OneCell(counter));
		Show(root);
		int unhandled = 0;
		Window.UnhandledMouseClick += (_, e) => { if (e.HasFlag(MouseFlags.Button3Clicked)) unhandled++; };
		Mouse(1, 0, MouseFlags.Button3Pressed);
		Mouse(1, 0, MouseFlags.Button3Released, MouseFlags.Button3Clicked);
		Assert.Equal(1, counter.RightClicks);
		Assert.Equal(1, unhandled);
	}

	[Fact]
	public void AnEmptyGridDoesNotSwallowClicks()
	{
		Show(OneCell(null));
		int unhandled = 0;
		Window.UnhandledMouseClick += (_, _) => unhandled++;
		Click(5, 5);
		Assert.True(unhandled > 0);
	}

	[Fact]
	public void AKeyNobodyWantsIsOfferedOnce()
	{
		var counter = new Counter { Text = "x" };
		IWindowControl root = counter;
		for (int i = 0; i < 3; i++)
		{
			var panel = new ScrollablePanelControl();
			panel.AddControl(root);
			root = panel;
		}
		Show(root);
		Window.FocusManager.SetFocus(counter, FocusReason.Programmatic);
		Key(ConsoleKey.F9);
		Assert.Equal(1, counter.Keys);
	}

	[Fact]
	public void AStretchedButtonIsClickedWhereverItIsDrawn()
	{
		int clicks = 0;
		var button = new ButtonControl { Text = "OK", HorizontalAlignment = HorizontalAlignment.Stretch };
		button.Click += (_, _) => clicks++;
		Show(button);
		Click(35, 0);
		Assert.Equal(1, clicks);
	}

	private string ButtonStyle(int x = 1)
	{
		Render();
		return Driver.CaptureComposed()!.GetBack(x, 0).AnsiEscape;
	}

	/// <summary>Checks that a focused button distinguishes hover, press and release on screen.</summary>
	/// <remarks>Render after each input without forcing a relayout to catch missing repaints.</remarks>
	[Fact]
	public void ButtonRepaintsForHoverAndPressWithoutClickingUntilRelease()
	{
		var button = new ButtonControl { Text = "Go", Width = 12 };
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		Show(button);
		var focused = ButtonStyle();
		Mouse(1, 0, MouseFlags.ReportMousePosition);
		var hovered = ButtonStyle();
		Assert.NotEqual(focused, hovered);

		Press(1, 0);
		var pressed = ButtonStyle();
		Assert.NotEqual(hovered, pressed);
		Assert.NotEqual(focused, pressed);
		Assert.Equal(0, clicks);
		Release(1, 0);
		Assert.Equal(1, clicks);
		Assert.Equal(hovered, ButtonStyle());
		Mouse(20, 0, MouseFlags.ReportMousePosition);
		Assert.Equal(focused, ButtonStyle());
	}

	/// <summary>Checks that disabling hover leaves press feedback and click delivery active.</summary>
	/// <remarks>Toggle the option under a stationary mouse to catch missing repaints.</remarks>
	[Fact]
	public void ButtonHoverCanBeToggledIndependentlyOfPressFeedback()
	{
		var button = new ButtonControl { Text = "Go", Width = 12 };
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		Show(button);
		Assert.True(button.HoverEnabled);
		var original = ButtonStyle();
		Mouse(1, 0, MouseFlags.ReportMousePosition);
		var hovered = ButtonStyle();
		Assert.NotEqual(original, hovered);
		button.HoverEnabled = false;
		Assert.Equal(original, ButtonStyle());
		Press(1, 0);
		Assert.NotEqual(original, ButtonStyle());
		Release(1, 0);
		Assert.Equal(1, clicks);
		Assert.Equal(original, ButtonStyle());
		button.HoverEnabled = true;
		Assert.Equal(hovered, ButtonStyle());
	}

	private (Color Foreground, Color Background) ButtonLabelColors()
	{
		Render();
		var label = System.ComposedSurface()[5, 0];
		return (label.Foreground, label.Background);
	}

	/// <summary>A button's own hover colors win over its role and over the theme.</summary>
	[Theory]
	[InlineData(ColorRole.Default)]
	[InlineData(ColorRole.Danger)]
	public void ButtonHoverColors_WinOverRoleAndTheme(ColorRole role)
	{
		var button = SharpConsoleUI.Builders.Controls.Button("Go").WithWidth(12).WithColorRole(role)
			.WithHoverColors(Color.Yellow, Color.Navy).Build();
		Show(button);
		System.ThemeStateService.SetTheme(new MutableTheme().CopyFrom(HoverTheme(true, true)));
		var normal = ButtonLabelColors();
		Mouse(5, 0, MouseFlags.ReportMousePosition);
		Assert.Equal((Color.Yellow, Color.Navy), ButtonLabelColors());

		button.HoverForegroundColor = null;
		button.HoverBackgroundColor = null;
		Assert.NotEqual((Color.Yellow, Color.Navy), ButtonLabelColors());
		Mouse(5, 5, MouseFlags.ReportMousePosition);
		Assert.Equal(normal, ButtonLabelColors());
	}

	/// <summary>With only its background set, the label is readable on it, whatever text the theme has for its own.</summary>
	[Fact]
	public void ButtonHoverBackgroundAlone_KeepsTheLabelReadable()
	{
		Show(new ButtonControl { Text = "Go", Width = 12, HoverBackgroundColor = Color.Black });
		System.ThemeStateService.SetTheme(new MutableTheme().CopyFrom(HoverTheme(true, true)));
		Mouse(5, 0, MouseFlags.ReportMousePosition);
		var (text, fill) = ButtonLabelColors();
		Assert.Equal(Color.Black, fill);
		Assert.True(PaletteColors.ContrastRatio(text, fill) >= PaletteColors.TextContrast);
	}

	[Fact]
	public void ButtonBuilder_CanTurnTheHighlightOff()
	{
		Assert.True(SharpConsoleUI.Builders.Controls.Button("Go").Build().HoverEnabled);
		Assert.False(SharpConsoleUI.Builders.Controls.Button("Go").WithHoverHighlighting(false).Build().HoverEnabled);
	}

	private static ModernGrayTheme HoverTheme(bool setText, bool setFill) => new()
	{
		ButtonHoverForegroundColor = setText ? Color.Black : null,
		ButtonHoverBackgroundColor = setFill ? Color.White : null
	};

	/// <summary>Checks that the theme can override either hover colour independently.</summary>
	/// <remarks>Leave one colour unset to exercise automatic tinting or text contrast against the new fill.</remarks>
	/// <param name="setText">Set the theme text colour when true, otherwise check automatic contrast.</param>
	/// <param name="setFill">Set the hover fill when true, otherwise check the normal blend.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public void ButtonUsesThemeHoverColors(bool setText, bool setFill)
	{
		Show(new ButtonControl { Text = "Go", Width = 12 });
		var theme = HoverTheme(setText, setFill);
		System.ThemeStateService.SetTheme(new MutableTheme().CopyFrom(theme));
		var normal = ButtonLabelColors();
		Mouse(5, 0, MouseFlags.ReportMousePosition);
		var hovered = ButtonLabelColors();
		var fill = theme.ButtonHoverBackgroundColor ?? normal.Background.Mix(normal.Foreground, 0.22);
		Assert.Equal(fill, hovered.Background);
		if (setText)
			Assert.Equal(Color.Black, hovered.Foreground);
		else
			Assert.True(PaletteColors.ContrastRatio(hovered.Foreground, fill) >= PaletteColors.TextContrast);
	}

	/// <summary>Checks that role colours take precedence over both theme hover overrides.</summary>
	/// <remarks>Compare the same button before and after the theme supplies explicit hover colours.</remarks>
	[Fact]
	public void ButtonWithColorRoleKeepsItsOwnHoverMix()
	{
		Show(new ButtonControl { Text = "Go", Width = 12, ColorRole = ColorRole.Danger });
		var normal = ButtonLabelColors();
		Mouse(5, 0, MouseFlags.ReportMousePosition);
		var hovered = ButtonLabelColors();
		Assert.Equal(normal.Background.Mix(normal.Foreground, 0.22), hovered.Background);
		var theme = new MutableTheme().CopyFrom(System.Theme);
		theme.ButtonHoverBackgroundColor = Color.White;
		theme.ButtonHoverForegroundColor = Color.Black;
		System.ThemeStateService.SetTheme(theme);
		Assert.Equal(hovered, ButtonLabelColors());
	}

	/// <summary>Checks that transparent buttons tint the visible window and restore it on leave.</summary>
	/// <remarks>Use light and dark surfaces to catch blends against the RGB channels of transparent black.</remarks>
	/// <param name="light">Use a light window with dark text when true, otherwise a dark window with light text.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TransparentButtonTintsItsContainerOnHover(bool light)
	{
		var button = new ButtonControl
		{
			Text = "Go", Width = 12, BackgroundColor = Color.Transparent,
			ForegroundColor = light ? Color.Black : Color.White
		};
		Show(button);
		Window.FocusManager.SetFocus(null, FocusReason.Keyboard);
		Window.BackgroundColor = light ? new Color(230, 240, 250) : new Color(25, 50, 75);
		var normal = ButtonLabelColors();
		Assert.Equal(Window.BackgroundColor, normal.Background);
		Mouse(5, 0, MouseFlags.ReportMousePosition);
		var hovered = ButtonLabelColors();
		Assert.Equal(normal.Background.Mix(normal.Foreground, 0.22), hovered.Background);
		Assert.True(PaletteColors.ContrastRatio(hovered.Foreground, hovered.Background) >= PaletteColors.TextContrast);
		Mouse(20, 0, MouseFlags.ReportMousePosition);
		Assert.Equal(normal, ButtonLabelColors());
		Assert.Equal(Color.Transparent, button.BackgroundColor);
	}

	/// <summary>Checks that a complete click between frames still gives feedback immediately.</summary>
	/// <remarks>Advance the animation clock without sleeping to verify that the hover colour returns.</remarks>
	[Fact]
	public void ButtonQuickClickIsVisibleWithoutDelayingTheAction()
	{
		var button = new ButtonControl { Text = "Go", Width = 12 };
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		Show(button);
		Mouse(1, 0, MouseFlags.ReportMousePosition);
		var hovered = ButtonStyle();
		Click(1, 0);
		Assert.Equal(1, clicks);
		Assert.NotEqual(hovered, ButtonStyle());
		Tick(5);
		Assert.Equal(hovered, ButtonStyle());
		Assert.Equal(1, clicks);
	}

	/// <summary>Checks that a captured drag outside the button removes the pressed appearance.</summary>
	/// <remarks>Release outside and move back to catch stuck hover or an accidental activation.</remarks>
	[Fact]
	public void ButtonDragOutsideCancelsVisualFeedbackAndClick()
	{
		var button = new ButtonControl { Text = "Go", Width = 12 };
		int clicks = 0;
		button.Click += (_, _) => clicks++;
		Show(button);
		var focused = ButtonStyle();
		Press(1, 0);
		Assert.NotEqual(focused, ButtonStyle());
		Drag(20, 0);
		Assert.Equal(focused, ButtonStyle());
		Release(20, 0);
		Assert.Equal(focused, ButtonStyle());
		Assert.Equal(0, clicks);
		Mouse(1, 0, MouseFlags.ReportMousePosition);
		Assert.NotEqual(focused, ButtonStyle());
	}

	/// <summary>Checks that hovering does not move focus or leave a disabled button highlighted.</summary>
	/// <remarks>Re-enable the button after the pointer has left while mouse input was disabled.</remarks>
	[Fact]
	public void ButtonHoverPreservesFocusAndClearsWhenDisabled()
	{
		var button = new ButtonControl { Text = "Go", Width = 12 };
		Show(button);
		Window.FocusManager.SetFocus(null, FocusReason.Keyboard);
		var normal = ButtonStyle();
		Mouse(1, 0, MouseFlags.ReportMousePosition);
		Assert.NotEqual(normal, ButtonStyle());
		Assert.False(button.HasFocus);
		button.IsEnabled = false;
		var disabled = ButtonStyle();
		Mouse(20, 0, MouseFlags.ReportMousePosition);
		Assert.Equal(disabled, ButtonStyle());
		button.IsEnabled = true;
		Assert.Equal(normal, ButtonStyle());
	}

	[Fact]
	public void TextRemovedDuringADragStopsScrolling()
	{
		var text = Text("hello world");
		text.EnableSelection = true;
		Show(text);
		Press(1, 0);
		Assert.NotNull(Field(System, "_dragAutoScrollTarget"));
		Window.RemoveContent(text);
		Assert.Null(Field(System, "_dragAutoScrollTarget"));
	}

	#endregion

	#region Logs and chat

	[Fact]
	public void TheLogDetailIsForTheRowThatIsShown()
	{
		var log = new SharpConsoleUI.Logging.LogService { MinimumLevel = SharpConsoleUI.Logging.LogLevel.Trace };
		for (int i = 0; i < 10; i++) log.LogInfo("plain" + i);
		log.LogError("BOOM", null, "X");
		var viewer = new LogViewerControl(log) { ShowDetailPane = true };
		Show(viewer, 100, 24);
		viewer.ApplyFilterText("BOOM");
		Render();
		var table = (TableControl)Field(viewer, "_table")!;
		table.SelectedRowIndex = -1;
		table.SelectedRowIndex = 0;
		Assert.Equal("BOOM", ((MarkupControl)Field(viewer, "_detailContent")!).Text);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AnAttachmentStaysWithItsMessage(bool statusFirst)
	{
		var chat = new ChatTranscriptControl { VerticalAlignment = VerticalAlignment.Fill };
		Show(chat);
		var id = chat.AddMessage(ChatRole.Assistant, "words");
		var picture = Text("picture");
		if (statusFirst) chat.SetStatus(id, "Done");
		chat.SetMessageAttachment(id, picture);
		if (!statusFirst) chat.SetStatus(id, "Done");
		var screen = Screen().ToList();
		int shown = screen.FindIndex(l => l.Contains("picture")), status = screen.FindIndex(l => l.Contains("Done"));
		Assert.True(shown >= 0 && shown < status, string.Join("\n", screen));
		Assert.Equal('│', screen[shown][0]);
		Assert.Equal('│', screen[shown - 1][0]);
		chat.ClearStatus(id);
		Assert.StartsWith("picture", Screen()[shown]);
	}

	[Fact]
	public void ACollapsedMessageAddedBeforeTheFirstDrawShowsItsPreview()
	{
		var chat = new ChatTranscriptControl { VerticalAlignment = VerticalAlignment.Fill };
		chat.AddMessage(ChatRole.Tool, "Reading cafe\u0301 now");
		Show(chat);
		Render();
		Assert.Equal(1, Count("Reading cafe\u0301 now"));
	}

	#endregion

	#region Charts

	[Fact]
	public void ABarGrowsFromTheFirstChangeOn()
	{
		var bar = new BarGraphControl { MaxValue = 100, AnimateValue = true };
		Show(bar);
		bar.Value = 80;
		Assert.Equal(0, bar.DisplayValue);
		Tick(2);
		Assert.InRange(bar.DisplayValue, 1, 79);
		bar.AnimateValue = false;
		Assert.Equal(80, bar.DisplayValue);
		Tick();
		Assert.Equal(0, System.Animations.ActiveCount);
		bar.AnimateValue = true;
		bar.Value = 20;
		Window.RemoveContent(bar);
		Tick();
		Assert.Equal(0, System.Animations.ActiveCount);
	}

	[Fact]
	public void ABarMakesRoomForItsLabelColumn()
	{
		var bar = new BarGraphControl { Label = "CPU", BarWidth = 10, ShowValue = true, Value = 42 };
		int plain = bar.GetLogicalContentSize().Width;
		bar.LabelWidth = 15;
		Assert.Equal(plain + 12, bar.GetLogicalContentSize().Width);
	}

	private const char Base = '=';

	private static SparklineControl Spark(TitlePosition title, TitlePosition baseline, bool inline = false)
	{
		var spark = new SparklineControl
		{
			GraphHeight = 3, BorderStyle = BorderStyle.Single, Title = "Load", TitlePosition = title,
			ShowBaseline = true, BaselinePosition = baseline, BaselineChar = Base, InlineTitleWithBaseline = inline
		};
		spark.SetDataPoints(Enumerable.Repeat(9.0, 60));
		return spark;
	}

	private static LineGraphControl Line(TitlePosition title, TitlePosition baseline, bool inline = false)
	{
		var line = new LineGraphControl
		{
			GraphHeight = 3, BorderStyle = BorderStyle.Single, Title = "Load", TitlePosition = title,
			ShowBaseline = true, BaselinePosition = baseline, BaselineChar = Base, InlineTitleWithBaseline = inline
		};
		var series = line.AddSeries("s", Color.Red);
		for (int i = 0; i < 80; i++) line.AddDataPoint("s", i % 2 == 0 ? 0 : 9);
		return line;
	}

	public static TheoryData<bool, TitlePosition, TitlePosition> Placements()
	{
		var data = new TheoryData<bool, TitlePosition, TitlePosition>();
		foreach (bool spark in new[] { true, false })
			foreach (var title in new[] { TitlePosition.Top, TitlePosition.Bottom })
				foreach (var baseline in new[] { TitlePosition.Top, TitlePosition.Bottom })
					data.Add(spark, title, baseline);
		return data;
	}

	[Theory]
	[MemberData(nameof(Placements))]
	public void ATitleAndABaselineHaveARowEach(bool spark, TitlePosition title, TitlePosition baseline)
	{
		Show(spark ? Spark(title, baseline) : Line(title, baseline));
		var screen = Screen().ToList();
		int top = screen.FindIndex(l => l.Contains('┌')), bottom = screen.FindIndex(l => l.Contains('└'));
		int titleRow = screen.FindIndex(l => l.Contains("Load")), baseRow = screen.FindIndex(l => l.Contains(Base));
		string shown = string.Join("\n", screen);
		Assert.True(bottom - top == 6, shown);
		Assert.True(titleRow > top && titleRow < bottom && baseRow > top && baseRow < bottom && titleRow != baseRow, shown);
		Assert.Equal(title == TitlePosition.Top, titleRow < top + 3);
		Assert.Equal(baseline == TitlePosition.Top, baseRow < top + 3);
	}

	[Theory]
	[InlineData(true, TitlePosition.Top)]
	[InlineData(true, TitlePosition.Bottom)]
	[InlineData(false, TitlePosition.Top)]
	[InlineData(false, TitlePosition.Bottom)]
	public void ATitleOnTheBaselineIsDrawnOnce(bool spark, TitlePosition at)
	{
		Show(spark ? Spark(at, at, inline: true) : Line(at, at, inline: true));
		Assert.Equal(1, Count("Load"));
		Assert.Equal(1, Count("Load ="));
	}

	[Fact]
	public void ALegendWiderThanTheGraphStaysInsideIt()
	{
		var line = Line(TitlePosition.Bottom, TitlePosition.Bottom);
		line.Title = null;
		line.ShowLegend = true;
		line.AddSeries("a series with a name wider than the graph", Color.Blue);
		Show(line, 24);
		Assert.All(Screen().SkipWhile(l => !l.Contains('┌')).Skip(1).TakeWhile(l => !l.Contains('└')), row =>
		{
			Assert.Equal('│', row[0]);
			Assert.Equal('│', row[23]);
		});
	}

	private static ChartControl Gauges()
	{
		var chart = new ChartControl { PlotType = ChartPlotType.Gauge, Height = 6 };
		foreach (string name in new[] { "aa", "bb", "cc", "dd" }) chart.AddSeries(name).AddPoint(new ChartPoint(0, 5));
		return chart;
	}

	[Fact]
	public void GaugesPartlyScrolledAwayStillShowTheRest()
	{
		var panel = new ScrollablePanelControl { Height = 4 };
		panel.AddControl(Gauges());
		Show(panel);
		panel.ScrollVerticalBy(1);
		Assert.Equal(new[] { 0, 1, 1, 1 }, new[] { "aa", "bb", "cc", "dd" }.Select(Count));
	}

	[Fact]
	public void GaugesAreDrawnInsideTheBorderAndUnderTheTitles()
	{
		var chart = Gauges();
		chart.Height = 9;
		chart.BorderStyle = BorderStyle.Single;
		chart.Title = "Title";
		chart.Subtitle = "Subtitle";
		Show(chart);
		var screen = Screen();
		Assert.All(new[] { "Title", "Subtitle", "aa", "bb", "cc", "dd" }, text => Assert.True(screen.Any(l => l.Contains(text)), string.Join("\n", screen)));
		int width = screen[0].Length;
		Assert.All(screen.Take(9), row => Assert.Equal(width, row.Length));
		Assert.All(screen.Skip(1).Take(7), row => Assert.True(row[0] == '│' && row[width - 1] == '│', row));
	}

	private ChartControl Long()
	{
		var chart = new ChartControl { ResampleToWidth = true, EnableSelection = true, Height = 10 };
		var series = chart.AddSeries("s");
		for (int i = 0; i < 200; i++) series.AddPoint(new ChartPoint(1000 + i, i % 9));
		Show(chart);
		return chart;
	}

	private List<(double Column, double X)> Picks(ChartControl chart)
	{
		var picks = new List<(double, double)>();
		for (int x = 0; x < 40; x++)
			for (int y = 0; y < 10; y++)
			{
				Click(x, y);
				if (chart.SelectedPoint is { } point) { picks.Add((x, point.X)); break; }
			}
		return picks;
	}

	[Fact]
	public void AChartSqueezedToItsWidthSelectsThePointThatIsDrawn()
	{
		var picks = Picks(Long());
		Assert.InRange(picks[0].X, 1000, 1030);
		Assert.InRange(picks[^1].X, 1170, 1199);
	}

	[Fact]
	public void AChartSqueezedToItsWidthCanBeZoomed()
	{
		var chart = Long();
		foreach (var (name, value) in new[] { ("_viewXMin", 1050.0), ("_viewXMax", 1150.0) })
			typeof(ChartControl).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(chart, value);
		Screen();
		var picks = Picks(chart);
		Assert.True(picks[^1].Column - picks[0].Column > 20, string.Join(" ", picks));
		Assert.All(picks, pick => Assert.InRange(pick.X, 1049, 1151)); // the lines at the edges go on to the next point
	}

	[Fact]
	public void ASecondAxisDoesNotChangeTheRangeOfTheFirst()
	{
		var chart = new ChartControl { Height = 10 };
		var wide = chart.AddSeries("wide");
		for (int i = 0; i <= 100; i++) wide.AddPoint(new ChartPoint(i, i));
		var narrow = chart.AddSeries("narrow");
		narrow.UseSecondaryAxis = true;
		for (int i = 40; i <= 50; i++) narrow.AddPoint(new ChartPoint(i, i));
		Show(chart);
		Assert.Equal(0, chart.VisibleXMin);
		Assert.Equal(100, chart.VisibleXMax);
	}

	#endregion

	#region Terminal text, surfaces and progress

	private static string Cells(CharacterBuffer buffer, int y, int count) => string.Concat(Enumerable.Range(0, count).Select(x =>
	{
		var cell = buffer.GetCell(x, y);
		return cell.IsWideContinuation ? "~" : cell.Character + cell.Combiners;
	}));

	[Theory]
	[InlineData("🚀|", "🚀~|")]
	[InlineData("你好|", "你~好~|")]
	[InlineData("e\u0301x", "e\u0301x")]
	[InlineData("ab漢", "ab漢~")]
	[InlineData("漢\ba", "漢~a")]
	public void ATerminalShowsEveryKindOfCharacter(string written, string shown)
	{
		var machine = new VT100Machine(10, 3);
		machine.Process(Encoding.UTF8.GetBytes(written));
		Assert.StartsWith(written.Contains('\b') ? " a" : shown, Cells(machine.Screen, 0, 8));
	}

	[Fact]
	public void ATerminalWrapsAWideCharacterThatDoesNotFit()
	{
		var machine = new VT100Machine(5, 3);
		machine.Process(Encoding.UTF8.GetBytes("abcd漢e"));
		Assert.Equal("abcd ", Cells(machine.Screen, 0, 5));
		Assert.Equal("漢~e", Cells(machine.Screen, 1, 3));
	}

	[Fact]
	public void ASurfaceGivenLaterIsShown()
	{
		var view = new SurfaceViewControl();
		Show(view);
		view.SetSurface(new[] { MarkupParser.Parse("SURF", Color.White, Color.Black).ToArray() });
		Render();
		Assert.Contains(Driver.CaptureComposed()!.ToLines(), line => line.Contains("SURF"));
	}

	[Fact]
	public void AProgressBarInsideAContainerMovesAndStopsWhileHidden()
	{
		var bar = new ProgressBarControl { IsIndeterminate = true };
		var panel = new ScrollablePanelControl();
		panel.AddControl(bar);
		Show(panel);
		Assert.NotNull(Field(bar, "_animationSchedule"));
		bar.Visible = false;
		Assert.Null(Field(bar, "_animationSchedule"));
		bar.Visible = true;
		Assert.NotNull(Field(bar, "_animationSchedule"));
	}

	[Fact]
	public void AProgressBarIsAsLongAsItWasAskedToBe()
	{
		var bar = new ProgressBarControl { BarWidth = 10, ShowPercentage = true, Value = 50 };
		Show(bar);
		string row = Screen()[0];
		Assert.Equal(10, row.Count(c => c == row[0]));
		Assert.EndsWith("50%", row);
	}

	[Fact]
	public void AProgressBarKeepsItsRightMargin()
	{
		var bar = new ProgressBarControl { ShowPercentage = true, Value = 50, Margin = new Margin(1, 0, 3, 0) };
		Show(bar, 4);
		Assert.Equal("", Screen()[0]);
	}

	#endregion

	#region Parts of a control

	public static TheoryData<string> PartedControls() => new() { "range", "date", "time" };

	private (IWindowControl Control, Func<object?> Part) Parted(string kind)
	{
		IWindowControl control = kind switch
		{
			"range" => new RangeSliderControl(),
			"date" => new DatePickerControl(),
			_ => new TimePickerControl { ShowSeconds = false, Use24HourFormat = true }
		};
		return (control, () => Field(control, kind == "range" ? "_activeThumb" : "_focusedSegment"));
	}

	[Theory]
	[MemberData(nameof(PartedControls))]
	public void TabGoesThroughThePartsAndThenOn(string kind)
	{
		var (control, part) = Parted(kind);
		Show(control);
		var next = new ButtonControl { Text = "next" };
		Window.AddControl(next);
		var first = part();
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(control, Window.FocusManager.FocusedControl);
		Assert.NotEqual(first, part());
		Key(ConsoleKey.Tab, '\t', shift: true);
		Assert.Equal(first, part());
		for (int i = 0; i < 3 && ReferenceEquals(control, Window.FocusManager.FocusedControl); i++) Key(ConsoleKey.Tab, '\t');
		Assert.Same(next, Window.FocusManager.FocusedControl);
	}

	[Fact]
	public void ATimeWithFewerPartsKeepsTakingKeys()
	{
		var time = new TimePickerControl { ShowSeconds = true, Use24HourFormat = false };
		Show(time);
		for (int i = 0; i < 3; i++) Key(ConsoleKey.RightArrow);
		time.ShowSeconds = false;
		time.Use24HourFormat = true;
		var before = time.SelectedTime;
		Key(ConsoleKey.UpArrow);
		Assert.NotEqual(before, time.SelectedTime);
	}

	[Theory]
	[InlineData(1024, 65535, 8080)]
	[InlineData(-50, -10, -20)]
	[InlineData(0, 10, 5)]
	public void ASliderInAFormKeepsItsRange(double min, double max, double initial)
	{
		var form = new FormControl();
		form.AddSlider("port", "Port", min, max, initial);
		var slider = (SliderControl)form.GetEditor("port")!;
		Assert.Equal((min, max, initial), (slider.MinValue, slider.MaxValue, slider.Value));
		var built = SharpConsoleUI.Builders.Controls.Slider().WithRange(min, max).WithValue(initial).Build();
		Assert.Equal((min, max, initial), (built.MinValue, built.MaxValue, built.Value));
	}

	[Theory]
	[InlineData("ja-JP")]
	[InlineData("zh-CN")]
	[InlineData("en-US")]
	public void CalendarDayNamesLineUpWithTheDays(string culture)
	{
		var date = new DatePickerControl { Culture = CultureInfo.GetCultureInfo(culture) };
		string header = (string)typeof(DatePickerControl).GetMethod("BuildDayOfWeekHeader", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(date, null)!;
		Assert.Equal(21, SharpConsoleUI.Helpers.UnicodeWidth.GetStringWidth(header));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AnOpenDropdownShowsTheItemsThatReplacedItsOwn(bool strings)
	{
		var dropdown = new DropdownControl { MaxVisibleItems = 5, StringItems = Enumerable.Range(0, 20).Select(i => "opt" + i).ToList() };
		Show(dropdown);
		Click(2, 0);
		for (int i = 0; i < 18; i++) Key(ConsoleKey.DownArrow);
		if (strings) dropdown.StringItems = new List<string> { "alpha", "beta" };
		else dropdown.Items = new List<DropdownItem> { new("alpha"), new("beta") };
		Assert.Equal(1, Count("beta"));
	}

	[Fact]
	public void ADisposedDropdownTakesItsListAlong()
	{
		var dropdown = new DropdownControl { StringItems = new List<string> { "alpha", "beta" } };
		Show(dropdown);
		Click(2, 0);
		Assert.Equal(1, Count("beta"));
		dropdown.Dispose();
		Assert.Equal(0, Count("beta"));
	}

	#endregion
}
