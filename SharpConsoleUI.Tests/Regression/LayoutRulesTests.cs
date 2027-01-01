// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Rules that hold for every control in every container: what is on screen after a change is what a full
/// layout would show, and it does not depend on the sizes the window had before.
/// </summary>
public class LayoutRulesTests
{
	private const int MaxFrames = 12;

	/// <summary>A window on a headless driver that draws until nothing more is asked for, like a running app.</summary>
	private sealed class Shown
	{
		private readonly HeadlessConsoleDriver _driver;
		private readonly ConsoleWindowSystem _system;
		private readonly Window _window;

		public Shown(IWindowControl control, int width, int height, bool frameless = false)
		{
			_driver = new HeadlessConsoleDriver(width, height);
			_system = new ConsoleWindowSystem(_driver, ConsoleWindowSystemOptions.Create() with
			{
				PipedInput = new PipedInputOptions(Enabled: false),
				ShowTopPanel = false,
				ShowBottomPanel = false,
				EnableAnimations = false
			});
			var builder = new WindowBuilder(_system).WithSize(width, height).AtPosition(0, 0).AddControl(control);
			if (frameless) builder.Frameless();
			_window = builder.Build();
			_system.AddWindow(_window);
			Settle();
		}

		public void Settle()
		{
			int frames = 0;
			do _system.Render.UpdateDisplay();
			while (_window.PendingWork != FrameWork.None && ++frames < MaxFrames);
			Assert.True(frames < MaxFrames, "the window never stops asking for another frame");
		}

		public void Resize(int width, int height)
		{
			_driver.SimulateScreenResize(width, height);
			_window.SetSize(width, height);
			Settle();
		}

		/// <summary>The screen after everything is measured again.</summary>
		public string AfterFullLayout()
		{
			_window.RootLayoutNode?.Visit(node => node.NeedsMeasure = true);
			_window.Invalidate(Invalidation.Relayout);
			Settle();
			return Screen();
		}

		public string Screen()
		{
			var buffer = _window.ContentBuffer!;
			var text = new StringBuilder();
			for (int y = 0; y < buffer.Height; y++)
			{
				for (int x = 0; x < buffer.Width; x++)
					if (buffer.GetCell(x, y) is { IsWideContinuation: false } cell) text.Append(cell.Character);
				text.Append('\n');
			}
			return text.ToString();
		}

		/// <summary>The screen with its colors.</summary>
		public string Cells()
		{
			var buffer = _window.ContentBuffer!;
			var cells = new StringBuilder();
			for (int y = 0; y < buffer.Height; y++)
				for (int x = 0; x < buffer.Width; x++)
					cells.Append(buffer.GetCell(x, y)).Append(x == buffer.Width - 1 ? '\n' : '|');
			return cells.ToString();
		}

		public FrameWork Pending => _window.PendingWork;

		public string[] Lines() => Screen().Split('\n').Select(line => line.TrimEnd()).ToArray();
	}

	private static MarkupControl Text(string text) => new(new List<string> { text });

	private static TableControl Table() => Ctl.Table().WithTitle("People").WithColumns("Name", "Language", "Year")
		.AddRow("a longer name", "Python", "1991").AddRow("b", "C#", "2000").AddRow("c", "Go", "2009").Build();

	private static TreeControl Tree(params string[] nodes) =>
		Ctl.Tree().AddRootNodes(nodes.Select(text => new TreeNode(text)).ToArray()).Build();

	private static HorizontalGridControl Columns(HorizontalAlignment alignment, params IWindowControl[] contents)
	{
		var builder = Ctl.HorizontalGrid();
		foreach (var content in contents) builder.Column(column => column.Add(content));
		var grid = builder.Build();
		grid.HorizontalAlignment = alignment;
		return grid;
	}

	#region Columns of a horizontal grid

	private static GridControl StarGrid(params IWindowControl[] cells)
	{
		var grid = Ctl.Grid().WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill)
			.Rows(GridLength.Star(1)).Columns(cells.Select(_ => GridLength.Star(1)).ToArray());
		for (int i = 0; i < cells.Length; i++) grid.Place(cells[i], 0, i, 1, 1);
		return grid.Build();
	}

	/// <summary>A text whose word is in the middle, below the first row, where a cell cut to one row loses it.</summary>
	private static MarkupControl WordInTheMiddle(string word) =>
		new(Enumerable.Range(0, 16).Select(row => row == 8 ? word : " ").ToList()) { HorizontalAlignment = HorizontalAlignment.Stretch };

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void GridOfStarRowsBesideASidebar_TakesTheWholeHeight(bool nested)
	{
		var content = nested
			? StarGrid(StarGrid(WordInTheMiddle("left")), StarGrid(WordInTheMiddle("right")))
			: StarGrid(WordInTheMiddle("left"), WordInTheMiddle("right"));
		var shown = new Shown(Ctl.HorizontalGrid()
			.WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill)
			.Column(c => c.Width(10).Add(Text("sidebar")))
			.Column(c => c.Flex(1).Add(content)).Build(), 62, 20);

		Assert.Contains("left", shown.Screen());
		Assert.Contains("right", shown.Screen());

		shown.Resize(50, 19);
		Assert.Contains("left", shown.Screen());
		Assert.Equal(shown.Screen(), shown.AfterFullLayout());
	}

	[Fact]
	public void TwoLongTexts_WrapBesideEachOther()
	{
		var shown = new Shown(Columns(HorizontalAlignment.Stretch,
			Text("a long text on the left that wraps in its half of the window"),
			Text("and a long text on the right that wraps in its half as well")), 52, 8);

		var lines = shown.Lines();
		Assert.StartsWith("a long text on the left", lines[0]);
		Assert.Equal(25, lines[0].IndexOf("and a long text", StringComparison.Ordinal));
		Assert.Contains("window", shown.Screen());
		Assert.Contains("as well", shown.Screen());
	}

	[Fact]
	public void ATableBesideAButton_IsNotCut_WhereThereIsRoom()
	{
		var shown = new Shown(Columns(HorizontalAlignment.Left, Table(), Ctl.Button("Press me").Build()), 62, 12);

		Assert.Contains("│a longer name│Python  │1991│", shown.Screen());
		Assert.Contains("Press me", shown.Screen());
	}

	[Fact]
	public void AColumn_FollowsItsContent()
	{
		var label = Text("Status: ok");
		var shown = new Shown(Columns(HorizontalAlignment.Left, label, Text("Next")), 52, 5);
		Assert.Equal("Status: okNext", shown.Lines()[0]);

		label.SetContent(new List<string> { "Status: something longer" });
		shown.Settle();
		Assert.Equal("Status: something longerNext", shown.Lines()[0]);

		label.SetContent(new List<string> { "x" });
		shown.Settle();
		Assert.Equal("xNext", shown.Lines()[0]);

		label.Visible = false;
		shown.Settle();
		Assert.Equal("Next", shown.Lines()[0]);
	}

	[Fact]
	public void AColumnThatNeedsLittle_LeavesTheRestToTheOthers()
	{
		var shown = new Shown(Columns(HorizontalAlignment.Stretch,
			Text("a text that is much longer than the window is wide, and so has to wrap somewhere"), Text("Short")), 42, 8);

		Assert.EndsWith("Short", shown.Lines()[0]);
		Assert.Equal(35, shown.Lines()[0].IndexOf("Short", StringComparison.Ordinal));
	}

	[Fact]
	public void NestedGridsWithoutRoom_DoNotMultiplyTheMeasuring()
	{
		IWindowControl content = Text("a text that is much longer than there is room for");
		for (int i = 0; i < 8; i++)
			content = Columns(HorizontalAlignment.Left, content, Ctl.Button("b").Build());
		var shown = new Shown(content, 40, 40);

		LayoutNode.ClearMeasureTrace();
		using (LayoutNode.BeginMeasureTracing())
			shown.AfterFullLayout();

		// Two more answers at each level would be thousands. The trace itself stops counting at 1024.
		Assert.InRange(LayoutNode.ConsumeMeasureTrace().Count, 1, 1000);
	}

	#endregion

	#region Tables

	[Fact]
	public void ATableInAWindowThatGrew_HasNoEmptyRow()
	{
		var shown = new Shown(Table(), 14, 6);
		shown.Resize(50, 16);

		var lines = shown.Lines();
		int last = Array.FindIndex(lines, line => line.Contains("│c "));
		Assert.StartsWith("└", lines[last + 1]);
	}

	[Theory]
	[InlineData("title")]
	[InlineData("margin")]
	[InlineData("separators")]
	[InlineData("scrollbar")]
	public void ATableThatChanges_IsRightAtOnce(string change)
	{
		var table = Table();
		var shown = new Shown(table, 50, 16);

		switch (change)
		{
			case "title": table.Title = ""; break;
			case "margin": table.Margin = new Margin(1, 1, 1, 1); break;
			case "separators": table.ShowRowSeparators = true; break;
			case "scrollbar": table.HorizontalScrollbarVisibility = ScrollbarVisibility.Always; break;
		}
		shown.Settle();

		string atOnce = shown.Screen();
		Assert.Equal(shown.AfterFullLayout(), atOnce);
	}

	#endregion

	#region Frameless windows

	[Theory]
	[InlineData(24, 6)]
	[InlineData(24, 14)]
	public void AFramelessWindow_IsFullAfterAResize(int width, int height)
	{
		var panel = Ctl.ScrollablePanel().WithBorderStyle(BorderStyle.Single).AddControl(Text("text")).Build();
		panel.VerticalAlignment = VerticalAlignment.Fill;
		panel.HorizontalAlignment = HorizontalAlignment.Stretch;

		var shown = new Shown(panel, 24, 9, frameless: true);
		shown.Resize(width, height);

		Assert.Equal(width, shown.Lines()[0].Length);
	}

	[Fact]
	public void AFramelessWindow_GetsItsScrollbarColumnWithTheText()
	{
		var shown = new Shown(Text(string.Join(" ", Enumerable.Repeat("word", 60))), 24, 30, frameless: true);
		shown.Resize(24, 6);

		string atOnce = shown.Screen();
		Assert.Equal(shown.AfterFullLayout(), atOnce);
	}

	#endregion

	#region Properties that asked for nothing

	[Fact]
	public void TreeMaxVisibleItems_TakesEffectOnScreen()
	{
		var tree = Tree("one", "two", "three");
		var shown = new Shown(tree, 30, 10);
		tree.MaxVisibleItems = 1;
		shown.Settle();

		Assert.Contains("one", shown.Screen());
		Assert.DoesNotContain("three", shown.Screen());
	}

	[Fact]
	public void HtmlBlockSpacing_TakesEffectOnALoadedPage()
	{
		// As wide as the page is laid out before it has been shown, so no resize gets in the way
		var html = new HtmlControl { ScrollbarVisibility = ScrollbarVisibility.Never };
		html.SetContent("<p>first</p><p>second</p>");
		var shown = new Shown(html, 82, 10);
		Assert.Equal(new[] { "first", "", "second" }, shown.Lines().Take(3));

		html.BlockSpacing = 0;
		shown.Settle();
		Assert.Equal(new[] { "first", "second" }, shown.Lines().Take(2));
	}

	#endregion

	#region Spectre content

	[Fact]
	public void SpectreContent_WithoutAnyWidth_DoesNotThrow()
	{
		var content = new SpectreRenderableControl(new Spectre.Console.Panel("inside"));
		var shown = new Shown(content, 30, 8);
		content.Width = 0;
		shown.Settle();
	}

	#endregion

	#region Changes of the look

	[Fact]
	public void ALineGraphSeries_PaintsItsNewLookAtOnce()
	{
		var graph = Ctl.LineGraph().Build();
		graph.Title = "load";
		graph.HorizontalAlignment = HorizontalAlignment.Stretch;
		graph.ShowLegend = true;
		var series = graph.AddSeries("cpu", Color.Red);
		graph.AddDataPoint("cpu", 1);
		graph.AddDataPoint("cpu", 5);
		var shown = new Shown(graph, 40, 16);
		string before = shown.Cells();

		series.LineColor = new Color(1, 200, 3);
		Assert.Equal(FrameWork.Repaint, shown.Pending);
		shown.Settle();
		string recolored = shown.Cells();
		Assert.NotEqual(before, recolored);

		series.Gradient = SharpConsoleUI.Helpers.ColorGradient.FromColors(Color.Blue, Color.Yellow);
		shown.Settle();
		Assert.NotEqual(recolored, shown.Cells());

		series.Name = "memory";
		shown.Settle();
		Assert.Contains("memory", shown.Screen());

		graph.RemoveSeries("memory");
		shown.Settle();
		series.LineColor = Color.Red;
		Assert.Equal(FrameWork.None, shown.Pending);
	}

	public static TheoryData<string> EveryContent()
	{
		var data = new TheoryData<string>();
		foreach (string content in Contents.Keys) data.Add(content);
		return data;
	}

	/// <summary>Colors, color roles and the enabled state paint without measuring, and show the same.</summary>
	[Theory]
	[MemberData(nameof(EveryContent))]
	public void AChangeOfTheLook_NeedsNoLayout(string content)
	{
		var look = Contents[content]().GetType().GetProperties()
			.Where(p => p.SetMethod is { IsPublic: true } && (p.Name == "IsEnabled"
				|| p.PropertyType == typeof(Color) || p.PropertyType == typeof(Color?) || p.PropertyType == typeof(ColorRole)));

		foreach (var property in look)
		{
			var control = Contents[content]();
			var shown = new Shown(Ctl.ScrollablePanel().AddControl(control).Build(), 44, 16);
			shown.AfterFullLayout();

			property.SetValue(control, property.PropertyType == typeof(bool) ? false
				: property.PropertyType == typeof(ColorRole) ? ColorRole.Danger : new Color(1, 200, 3));

			Assert.True(shown.Pending != FrameWork.Relayout, $"{property.Name} asks for a layout");
			shown.Settle();
			string atOnce = shown.Cells();
			shown.AfterFullLayout();
			Assert.True(shown.Cells() == atOnce, $"{property.Name} looks different after a layout");
		}
	}

	#endregion

	#region Everything, everywhere

	private static readonly Dictionary<string, Func<IWindowControl>> Contents = new()
	{
		["text"] = () => Text("The quick brown fox jumps over the lazy dog and 日本語 too"),
		["button"] = () => Ctl.Button("Press me").Build(),
		["list"] = () => Ctl.List("Files").AddItems("alpha", "beta", "gamma", "delta", "epsilon").Build(),
		["table"] = Table,
		["tree"] = () => Tree("one", "a longer two"),
		["editor"] = () => Ctl.MultilineEdit("line one\nline two is longer\nthree\nfour").Build(),
		["prompt"] = () => Ctl.Prompt("Name: ").Build(),
		["slider"] = () => Ctl.Slider().WithRange(0, 100).WithValue(40).Build(),
		["dropdown"] = () => Ctl.Dropdown("Pick:").AddItems("one", "a longer two").Build(),
		["toolbar"] = () => Ctl.Toolbar().WithWrap().AddButton(Ctl.Button("New")).AddButton(Ctl.Button("Save as")).Build(),
		["status"] = () => Ctl.StatusBar().AddLeft("F1", "Help").AddRightText("right").Build(),
	};

	private static readonly Dictionary<string, Func<IWindowControl, IWindowControl>> Containers = new()
	{
		["window"] = content => content,
		["panel"] = content => Ctl.ScrollablePanel().WithBorderStyle(BorderStyle.Single).AddControl(content).Build(),
		["collapsible"] = content => Ctl.CollapsiblePanel("Section").AddControl(content).Build(),
		["tabs"] = content => Ctl.TabControl().AddTab("One", content).Build(),
		["grid"] = content => Ctl.Grid().Columns(GridLength.Auto(), GridLength.Star(1)).Rows(GridLength.Auto())
			.Place(content, 0, 0).Place(Text("beside"), 0, 1).Build(),
		["columns"] = content => Columns(HorizontalAlignment.Left, content, Text("beside")),
		["stretched columns"] = content => Columns(HorizontalAlignment.Stretch, content, Text("beside")),
	};

	public static TheoryData<string, string> Everything()
	{
		var data = new TheoryData<string, string>();
		foreach (string container in Containers.Keys)
			foreach (string content in Contents.Keys) data.Add(container, content);
		return data;
	}

	[Theory]
	[MemberData(nameof(Everything))]
	public void AWindow_LooksTheSame_WhateverSizeItHadBefore(string container, string content)
	{
		IWindowControl Make() => Containers[container](Contents[content]());

		foreach (var (width, height) in new[] { (60, 20), (30, 12), (23, 8) })
		{
			string expected = new Shown(Make(), width, height).Screen();

			foreach (var (fromWidth, fromHeight) in new[] { (80, 30), (12, 5) })
			{
				var shown = new Shown(Make(), fromWidth, fromHeight);
				shown.Resize(width, height);
				string resized = shown.Screen();

				Assert.Equal(shown.AfterFullLayout(), resized);
				if (shown.Screen() != expected && height >= 20) // smaller, the focused control is scrolled to
					Assert.Fail($"{width}x{height} from {fromWidth}x{fromHeight}:\n{resized}\ninstead of\n{expected}");
			}
		}
	}

	#endregion
}
