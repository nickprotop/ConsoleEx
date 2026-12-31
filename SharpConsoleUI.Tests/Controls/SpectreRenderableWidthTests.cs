// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using Spectre.Console.Rendering;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;
using SpectrePanel = Spectre.Console.Panel;
using SpectreRule = Spectre.Console.Rule;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>A Spectre renderable must report the width it draws at, not a fixed 80 columns (#140).</summary>
public class SpectreRenderableWidthTests
{
	private const int ContentWidth = 60;

	private static ConsoleWindowSystem Show(IWindowControl control)
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver());
		var window = new Window(system) { Left = 0, Top = 0, Width = ContentWidth + 2, Height = 8 };
		window.AddControl(control);
		system.AddWindow(window);
		system.Render.UpdateDisplay();
		Assert.Equal(ContentWidth, window.Width - window.InsetLeft - window.InsetRight);
		return system;
	}

	private static string Row(ConsoleWindowSystem system, int row)
	{
		var window = system.Windows.Values.Single();
		var frame = system.ComposedSurface();
		int y = system.DesktopUpperLeft.Y + window.Top + window.InsetTop + row;
		return string.Concat(Enumerable.Range(window.Left + window.InsetLeft, ContentWidth).Select(x => frame[x, y].Character.ToString()));
	}

	[Fact]
	public void RuleInAFlexibleColumn_TakesTheRoomTheColumnHas()
	{
		var rule = new SpectreRenderableControl(new SpectreRule("Status"));
		var system = Show(Ctl.HorizontalGrid()
			.Column(c => c.Width(20).Add(Ctl.Label("Left")))
			.Column(c => c.Flex().Add(rule))
			.Build());

		Assert.Equal(40, rule.ActualWidth);
		Assert.Equal("Left".PadRight(20) + RuleRow("Status", 40), Row(system, 0));
	}

	[Fact]
	public void RuleWithoutAWidth_HasNoContentWidthOfItsOwn()
	{
		var rule = new SpectreRenderableControl(new SpectreRule("Status"));

		Assert.Null(rule.ContentWidth);
	}

	[Fact]
	public void WithoutAWidth_LogicalContentSize_IsNotEightyColumns()
	{
		var rule = new SpectreRenderableControl(new SpectreRule("Status"));
		var panel = new SpectreRenderableControl(new SpectrePanel("hello"));

		Assert.Equal(0, rule.GetLogicalContentSize().Width);
		Assert.Equal(9, panel.GetLogicalContentSize().Width);
	}

	[Fact]
	public void SmallPanel_ReportsItsOwnWidth_AndLeavesTheNextColumnVisible()
	{
		var panel = new SpectreRenderableControl(new SpectrePanel("hello"));
		Assert.Equal(9, panel.ContentWidth);

		var grid = Ctl.HorizontalGrid()
			.Column(c => c.Add(panel))
			.Column(c => c.Add(Ctl.Label("Right")))
			.Build();
		grid.HorizontalAlignment = HorizontalAlignment.Left;
		var system = Show(grid);

		Assert.Equal(9, panel.ActualWidth);
		Assert.Contains("Right", Row(system, 0));
		Assert.StartsWith("┌───────┐", Row(system, 0));
	}

	[Fact]
	public void ExpandedPanel_TakesTheRoomItsColumnHas()
	{
		var panel = new SpectreRenderableControl(new SpectrePanel("hello") { Expand = true });
		Assert.Null(panel.ContentWidth);

		var system = Show(Ctl.HorizontalGrid()
			.Column(c => c.Width(20).Add(Ctl.Label("Left")))
			.Column(c => c.Flex().Add(panel))
			.Build());

		Assert.Equal(40, panel.ActualWidth);
		Assert.StartsWith("Left".PadRight(20) + "┌", Row(system, 0));
		Assert.Contains("hello", Row(system, 1));
	}

	[Fact]
	public void LongTextInAFlexibleColumn_WrapsAtTheColumn()
	{
		const string words = "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi rho sigma tau";
		var text = new SpectreRenderableControl(new Spectre.Console.Text(words));
		var system = Show(Ctl.HorizontalGrid()
			.Column(c => c.Width(20).Add(Ctl.Label("Left")))
			.Column(c => c.Flex().Add(text))
			.Build());

		Assert.Equal(40, text.ActualWidth);
		var wrapped = string.Join(" ", Enumerable.Range(0, 4)
			.Select(row => Row(system, row).Substring(20, 40).Trim())
			.Where(line => line.Length > 0));
		Assert.Equal(words, wrapped);
	}

	[Fact]
	public void WithAFixedWidth_KeepsItInAColumn()
	{
		var rule = new SpectreRenderableControl(new SpectreRule("x")) { Width = 16, Margin = new Margin(2, 0, 2, 0) };
		var system = Show(Ctl.HorizontalGrid()
			.Column(c => c.Add(rule))
			.Column(c => c.Add(Ctl.Label("Right")))
			.Build());

		Assert.Equal(20, rule.ContentWidth);
		Assert.StartsWith("  ", Row(system, 0));
		Assert.Contains("Right", Row(system, 0));
	}

	[Fact]
	public void LongTextWithoutAWidth_ReportsItsFullWidth()
	{
		const string words = "alpha beta gamma delta epsilon zeta eta theta iota kappa lambda mu nu xi omicron pi rho sigma tau";
		var text = new SpectreRenderableControl(new Spectre.Console.Markup(words));

		Assert.Equal(words.Length, text.ContentWidth);
	}

	[Fact]
	public void FillWhenDrawnRenderable_IsProbedAtANarrowWidth_NotTenThousandColumns()
	{
		var renderable = new RecordingRenderable(reportedWidth: 9, fillsWhenDrawn: true);
		var control = new SpectreRenderableControl(renderable);

		Assert.Null(control.ContentWidth);
		Assert.NotEmpty(renderable.RenderedWidths);
		Assert.All(renderable.RenderedWidths, w => Assert.InRange(w, 1, 9 + LayoutDefaults.NaturalWidthProbeSlack));

		var bounded = new RecordingRenderable(reportedWidth: 9, fillsWhenDrawn: true);
		var sized = new SpectreRenderableControl(bounded);
		var size = sized.MeasureDOM(LayoutConstraints.Loose(40, 10));

		Assert.Equal(40, size.Width);
		Assert.All(bounded.RenderedWidths, w => Assert.InRange(w, 1, 40));
	}

	[Fact]
	public void NaturalRenderable_IsProbedAtANarrowWidth_NotTenThousandColumns()
	{
		var renderable = new RecordingRenderable(reportedWidth: 9, fillsWhenDrawn: false);
		var control = new SpectreRenderableControl(renderable);

		Assert.Equal(9, control.ContentWidth);
		Assert.All(renderable.RenderedWidths, w => Assert.InRange(w, 1, 9 + LayoutDefaults.NaturalWidthProbeSlack));
	}

	[Fact]
	public void GridWhoseOnlyContentFillsTheWidth_ReportsNoIntrinsicWidth_AndDrawsAcrossTheWindow()
	{
		var grid = Ctl.HorizontalGrid()
			.Column(c => c.Add(new SpectreRenderableControl(new SpectreRule("Status"))))
			.Build();
		Assert.Equal(0, grid.ContentWidth);

		var system = Show(grid);
		Assert.Equal(RuleRow("Status", ContentWidth), Row(system, 0));
	}

	private sealed class RecordingRenderable : IRenderable
	{
		private readonly int _reportedWidth;
		private readonly bool _fillsWhenDrawn;

		public RecordingRenderable(int reportedWidth, bool fillsWhenDrawn)
		{
			_reportedWidth = reportedWidth;
			_fillsWhenDrawn = fillsWhenDrawn;
		}

		public List<int> RenderedWidths { get; } = new();

		public Measurement Measure(RenderOptions options, int maxWidth)
		{
			int width = Math.Min(_reportedWidth, maxWidth);
			return new Measurement(width, width);
		}

		public IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
		{
			RenderedWidths.Add(maxWidth);
			int width = _fillsWhenDrawn ? maxWidth : Math.Min(_reportedWidth, maxWidth);
			yield return new Segment(new string('─', width), new Spectre.Console.Style());
		}
	}

	private static string RuleRow(string title, int width)
	{
		int dashSpace = width - title.Length - 2;
		int left = dashSpace / 2;
		return new string('─', left) + " " + title + " " + new string('─', dashSpace - left);
	}
}
