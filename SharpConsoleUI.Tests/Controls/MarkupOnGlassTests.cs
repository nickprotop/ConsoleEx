// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Controls
{
	/// <summary>Text in a see-through window has the color of the window, not a stronger one.</summary>
	public class MarkupOnGlassTests
	{
		private static ICellSurface Draw(Color background, SharpConsoleUI.Controls.IWindowControl? control = null)
		{
			var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(50, 16),
				options: new SharpConsoleUI.Configuration.ConsoleWindowSystemOptions(ShowTopPanel: false, ShowBottomPanel: false));
			new WindowBuilder(system).Maximized().WithBackgroundColor(new Color(10, 10, 10)).BuildAndShow();
			new WindowBuilder(system).WithSize(30, 8).AtPosition(4, 3).WithBackgroundColor(background)
				.AddControl(control ?? SharpConsoleUI.Builders.Controls.Markup("some text").Build())
				.BuildAndShow();
			using var running = system.RunInBackground();
			system.WaitUntilSettledAsync().GetAwaiter().GetResult();
			return system.ComposedSurface();
		}

		[Theory]
		[InlineData(150)]
		[InlineData(40)]
		[InlineData(255)]
		public void TheTextAndTheRestOfItsRowHaveTheColorOfTheWindow(byte alpha)
		{
			var screen = Draw(new Color(40, 90, 200, alpha));
			var empty = screen[12, 8].Background;
			Assert.Equal("some text", string.Concat(Enumerable.Range(5, 9).Select(x => screen[x, 4].Character.ToString())));
			Assert.Equal(empty, screen[6, 4].Background);
			Assert.Equal(empty, screen[24, 4].Background);
		}

		public static TheoryData<string, SharpConsoleUI.Controls.IWindowControl> Others => new()
		{
			{ "table", new SharpConsoleUI.Builders.TableControlBuilder().AddColumn("a").AddRow("one").StretchHorizontal().Build() },
			{ "bar", new SharpConsoleUI.Controls.ProgressBarControl { Value = 40, ShowPercentage = true } },
			{ "separator", new SharpConsoleUI.Controls.SeparatorControl() },
			{ "toolbar", new SharpConsoleUI.Controls.ToolbarControl() },
		};

		[Theory]
		[MemberData(nameof(Others))]
		public void NoControlPaintsTheGlassTwice(string what, SharpConsoleUI.Controls.IWindowControl control)
		{
			var glass = new Color(40, 90, 200, 150);
			var screen = Draw(glass, control);
			// Painted a second time, the glass loses its transparency and shows its full color.
			var twice = new Color(glass.R, glass.G, glass.B);
			for (int y = 4; y < 9; y++)
				for (int x = 5; x < 32; x++)
					Assert.True(screen[x, y].Background != twice, $"{what} at {x},{y}");
		}

		private static readonly Color Under = new(10, 10, 10);

		/// <summary>Everything that can hold controls and has a color of its own.</summary>
		private static SharpConsoleUI.Controls.IWindowControl Host(string kind, Color color, SharpConsoleUI.Controls.IWindowControl inside)
		{
			switch (kind)
			{
				case "panel":
					return SharpConsoleUI.Builders.Controls.Panel().WithBackgroundColor(color).AddControl(inside).Build();
				case "collapsible":
					var collapsible = new SharpConsoleUI.Controls.CollapsiblePanel { BackgroundColor = color, ShowHeader = false, Collapsible = false };
					collapsible.AddControl(inside);
					return collapsible;
				case "scrollable":
					var scrollable = SharpConsoleUI.Builders.Controls.ScrollablePanel().Build();
					scrollable.BackgroundColor = color;
					scrollable.AddControl(inside);
					return scrollable;
				case "column":
					var columns = new SharpConsoleUI.Controls.HorizontalGridControl();
					var column = new SharpConsoleUI.Controls.ColumnContainer(columns) { BackgroundColor = color, Width = 26 };
					column.AddContent(inside);
					columns.AddColumn(column);
					return columns;
				default:
					var grid = SharpConsoleUI.Builders.Controls.Grid()
						.Columns(SharpConsoleUI.Layout.GridLength.Star(1)).Rows(SharpConsoleUI.Layout.GridLength.Auto())
						.Place(inside, 0, 0).WithAlignment(SharpConsoleUI.Layout.HorizontalAlignment.Stretch).Build();
					grid.BackgroundColor = color;
					return grid;
			}
		}

		public static TheoryData<string, byte> Hosts
		{
			get
			{
				var data = new TheoryData<string, byte>();
				foreach (string kind in new[] { "panel", "collapsible", "scrollable", "column", "grid" })
					foreach (byte alpha in new byte[] { 40, 120, 240, 255 })
						data.Add(kind, alpha);
				return data;
			}
		}

		[Theory]
		[MemberData(nameof(Hosts))]
		public void TextHasTheColorOfThePanelAroundIt(string kind, byte alpha)
		{
			var color = new Color(200, 40, 40, alpha);
			var screen = Draw(Under, Host(kind, color, SharpConsoleUI.Builders.Controls.Markup("some text").Build()));
			var (column, row) = Find(screen, 'm');
			Assert.Equal(Color.Blend(color, Under), screen[column, row].Background);
			Assert.Equal(Color.Blend(color, Under), screen[column + 12, row].Background);
		}

		[Theory]
		[MemberData(nameof(Others))]
		public void NoControlPaintsASeeThroughPanelTwice(string what, SharpConsoleUI.Controls.IWindowControl control)
		{
			var color = new Color(200, 40, 40, 120);
			var twice = Color.Blend(color, Color.Blend(color, Under));
			var screen = Draw(Under, Host("panel", color, control));
			for (int y = 4; y < 9; y++)
				for (int x = 5; x < 32; x++)
					Assert.True(screen[x, y].Background != twice, $"{what} at {x},{y}");
		}

		[Theory]
		[InlineData(120)]
		[InlineData(255)]
		public void ACollapsiblePanelWithoutABorderFillsItsBody(byte alpha)
		{
			var color = new Color(200, 40, 40, alpha);
			var panel = new SharpConsoleUI.Controls.CollapsiblePanel { Title = "Title", BackgroundColor = color };
			panel.AddControl(SharpConsoleUI.Builders.Controls.Checkbox("some choice").Build());
			panel.AddControl(SharpConsoleUI.Builders.Controls.Markup("text").Build());
			var screen = Draw(Under, panel);
			var expected = Color.Blend(color, Under);
			var (_, choice) = Find(screen, 'h');
			Assert.Equal(expected, screen[28, choice].Background);
			Assert.Equal(expected, screen[28, choice + 1].Background);

			// The panel ends after its last control, and so does its color.
			Assert.Equal(Under, screen[28, choice + 2].Background);
		}

		[Fact]
		public void ACollapsedPanelLeavesNoColorBehind()
		{
			var color = new Color(200, 40, 40);
			var panel = new SharpConsoleUI.Controls.CollapsiblePanel { Title = "Title", BackgroundColor = color, IsExpanded = false };
			panel.AddControl(SharpConsoleUI.Builders.Controls.Markup("text").Build());
			var screen = Draw(Under, panel);
			for (int y = 7; y < 10; y++)
				Assert.Equal(Under, screen[20, y].Background);
		}

		[Fact]
		public void TextInTabsKeepsTheColorOfTheTabs()
		{
			// Tabs fill the area behind their pages when a color is set, so text leaves it alone instead of blending it twice.
			var color = new Color(200, 40, 40, 120);
			var tabs = SharpConsoleUI.Builders.Controls.TabControl().AddTab("one", SharpConsoleUI.Builders.Controls.Markup("some text").Build()).Build();
			tabs.BackgroundColor = color;
			var screen = Draw(Under, tabs);
			var (column, row) = Find(screen, 'm');
			Assert.Equal(Color.Blend(color, Under), screen[column, row].Background);
		}

		[Theory]
		[InlineData(120, 0)]
		[InlineData(255, 0)]
		[InlineData(120, 1)]
		[InlineData(255, 1)]
		public void TabsWithABackgroundColorFillTheWholePage(byte alpha, int activeTab)
		{
			var color = new Color(40, 70, 140, alpha);
			var tabs = SharpConsoleUI.Builders.Controls.TabControl()
				.AddTab("Text", SharpConsoleUI.Builders.Controls.Markup("some text").Build())
				.AddTab("Checkbox", SharpConsoleUI.Builders.Controls.Checkbox("choice").Build())
				.WithBackgroundColor(color)
				.WithAlignment(SharpConsoleUI.Layout.HorizontalAlignment.Stretch)
				.Fill()
				.Build();
			tabs.ActiveTabIndex = activeTab;
			var expected = Color.Blend(color, Under);

			var screen = Draw(Under, tabs);
			// Window inner area is x=5..32, y=4..9; row 4 is the tab header, rows 5..9 are the page.
			Assert.Equal(expected, screen[6, 5].Background);
			Assert.Equal(expected, screen[28, 5].Background);
			Assert.Equal(expected, screen[6, 9].Background);
			Assert.Equal(expected, screen[28, 9].Background);
		}

		[Theory]
		[InlineData(SharpConsoleUI.Controls.TabHeaderStyle.Classic)]
		[InlineData(SharpConsoleUI.Controls.TabHeaderStyle.Separator)]
		[InlineData(SharpConsoleUI.Controls.TabHeaderStyle.AccentedSeparator)]
		public void TheArrowsInTheTabRowHaveTheColorOfTheRow(SharpConsoleUI.Controls.TabHeaderStyle style)
		{
			var color = new Color(40, 70, 140, 120);
			var tabs = SharpConsoleUI.Builders.Controls.TabControl()
				.AddTab("One", SharpConsoleUI.Builders.Controls.Markup("some text").Build())
				.AddTab("Two", SharpConsoleUI.Builders.Controls.Markup("some text").Build())
				.WithBackgroundColor(color)
				.WithAlignment(SharpConsoleUI.Layout.HorizontalAlignment.Stretch)
				.Fill()
				.Build();
			tabs.HeaderStyle = style;
			var screen = Draw(Under, tabs);
			var (arrow, row) = Find(screen, '←');
			var expected = Color.Blend(color, Under);
			for (int x = arrow - 4; x < arrow + 4; x++)
				Assert.Equal(expected, screen[x, row].Background);
		}

		[Fact]
		public void TabsWithoutABackgroundColorLeaveThePageAlone()
		{
			var tabs = SharpConsoleUI.Builders.Controls.TabControl()
				.AddTab("Checkbox", SharpConsoleUI.Builders.Controls.Checkbox("choice").Build())
				.WithAlignment(SharpConsoleUI.Layout.HorizontalAlignment.Stretch)
				.Fill()
				.Build();
			var screen = Draw(Under, tabs);
			Assert.Equal(Under, screen[28, 5].Background);
			Assert.Equal(Under, screen[28, 9].Background);
		}

		private static (int Column, int Row) Find(ICellSurface screen, char character)
		{
			for (int y = 4; y < 11; y++)
				for (int x = 5; x < 33; x++)
					if (screen[x, y].Character.ToString() == character.ToString()) return (x, y);
			throw new Xunit.Sdk.XunitException($"'{character}' is not on the screen");
		}

		[Fact]
		public void TextInASeeThroughPanelKeepsTheColorOfThePanel()
		{
			var panel = new SharpConsoleUI.Controls.CollapsiblePanel { BackgroundColor = new Color(200, 40, 40, 120) };
			panel.AddControl(SharpConsoleUI.Builders.Controls.Markup("some text").Build());
			var screen = Draw(new Color(10, 10, 10), panel);
			int row = Enumerable.Range(4, 6).First(y => string.Concat(Enumerable.Range(5, 25).Select(x => screen[x, y].Character.ToString())).Contains("some text"));
			int column = Enumerable.Range(5, 25).First(x => screen[x, row].Character.ToString() == "s");
			Assert.NotEqual(new Color(10, 10, 10), screen[column, row].Background);
		}
	}
}
