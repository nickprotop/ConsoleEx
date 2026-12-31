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
}
