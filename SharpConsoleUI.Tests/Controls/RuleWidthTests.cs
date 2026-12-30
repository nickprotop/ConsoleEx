// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>A rule without a width takes the room there is, so it must not claim any of its own (#138).</summary>
public class RuleWidthTests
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
	public void InAFlexibleColumn_LeavesTheColumnInsideTheWindow()
	{
		var rule = Ctl.Rule();
		var bar = Ctl.ProgressBar().WithValue(50).Stretch().Build();
		var system = Show(Ctl.HorizontalGrid()
			.Column(c => c.Width(20).Add(Ctl.Label("Left")))
			.Column(c => c.Flex().Add(rule).Add(bar))
			.Build());

		Assert.Equal(40, bar.ActualWidth);
		Assert.Equal(40, rule.ActualWidth);
		Assert.Equal("Left".PadRight(20) + new string('─', 40), Row(system, 0));

		rule.Title = "Title";
		system.Render.UpdateDisplay();

		Assert.Equal(40, bar.ActualWidth);
		Assert.Equal("Left".PadRight(20) + "─ Title ".PadRight(40, '─'), Row(system, 0));
	}

	/// <summary>The rule is the widest thing in its column, and used to push the next one out of the window.</summary>
	[Theory]
	[InlineData(HorizontalAlignment.Left)]
	[InlineData(HorizontalAlignment.Center)]
	[InlineData(HorizontalAlignment.Stretch)]
	public void InAColumnSizedByItsContent_LeavesRoomForTheNextColumn(HorizontalAlignment alignment)
	{
		var rule = Ctl.Rule();
		var grid = Ctl.HorizontalGrid()
			.Column(c => c.Add(Ctl.Label("Left")).Add(rule))
			.Column(c => c.Add(Ctl.Label("Right")))
			.Build();
		grid.HorizontalAlignment = alignment;
		var system = Show(grid);

		string labels = Row(system, 0);
		string line = Row(system, 1);
		Assert.Contains("Left", labels);
		Assert.Contains("Right", labels);
		Assert.Equal(labels.IndexOf("Left", StringComparison.Ordinal), line.IndexOf('─'));
		Assert.True(line.LastIndexOf('─') < labels.IndexOf("Right", StringComparison.Ordinal));
	}

	[Fact]
	public void WithAFixedWidth_KeepsItInAColumn()
	{
		var rule = new RuleControl { Width = 16, Margin = new Margin(2, 0, 2, 0) };
		var system = Show(Ctl.HorizontalGrid()
			.Column(c => c.Add(rule))
			.Column(c => c.Add(Ctl.Label("Right")))
			.Build());

		Assert.Equal(20, rule.ContentWidth);
		Assert.StartsWith("  ────────────    ", Row(system, 0));
		Assert.Contains("Right", Row(system, 0));
	}
}
