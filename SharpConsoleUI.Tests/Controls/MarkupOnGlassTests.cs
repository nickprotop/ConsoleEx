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
