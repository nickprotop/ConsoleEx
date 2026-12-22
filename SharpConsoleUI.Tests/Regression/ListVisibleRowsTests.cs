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
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// A list follows its selection only if it knows how many of its rows can be seen. The window used to
/// answer "unknown" for every control that was not sticky.
/// </summary>
public class ListVisibleRowsTests
{
	private const int ItemCount = 50;

	private static MarkupControl Lines(params string[] lines) => new(lines.ToList());

	private static ListControl Items() => new(Enumerable.Range(0, ItemCount).Select(i => $"item{i:00}").ToArray());

	private static (ConsoleWindowSystem System, HeadlessConsoleDriver Driver, Window Window) Show(params IWindowControl[] controls)
	{
		var driver = new HeadlessConsoleDriver(60, 20);
		var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
		var builder = new WindowBuilder(system).AtPosition(0, 0).WithSize(40, 12);
		foreach (var control in controls) builder.AddControl(control);
		var window = builder.BuildAndShow();
		system.Render.UpdateDisplay();
		return (system, driver, window);
	}

	private static string Screen(ConsoleWindowSystem system, HeadlessConsoleDriver driver)
	{
		system.Render.UpdateDisplay();
		return string.Join("\n", driver.CaptureComposed()!.ToLines());
	}

	private static void Press(ConsoleWindowSystem system, ConsoleKey key)
	{
		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, false));
		system.Input.ProcessInput();
	}

	private static IWindowControl[] Arrange(string layout, ListControl list)
	{
		switch (layout)
		{
			case "footer":
				var footer = Lines("foot");
				footer.StickyPosition = StickyPosition.Bottom;
				return new IWindowControl[] { list, footer };
			case "header":
				return new IWindowControl[] { Lines("h1", "h2", "h3"), list };
			case "margin":
				list.Margin = new Margin(1, 1, 1, 1);
				list.VerticalAlignment = VerticalAlignment.Fill;
				return new IWindowControl[] { list };
			case "title":
				list.Title = "Things";
				return new IWindowControl[] { Lines("h1", "h2"), list };
			case "fill under header":
				list.VerticalAlignment = VerticalAlignment.Fill;
				return new IWindowControl[] { Lines("h1", "h2", "h3"), list };
			case "column":
				return new IWindowControl[] { Lines("h1", "h2"), Ctl.HorizontalGrid().Column(c => c.Add(list)).Build() };
			case "scroll panel":
				list.VerticalAlignment = VerticalAlignment.Fill;
				return new IWindowControl[]
				{
					Ctl.ScrollablePanel().AddControl(Lines("h1", "h2", "h3")).AddControl(list)
						.WithVerticalAlignment(VerticalAlignment.Fill).Build()
				};
			default:
				return new IWindowControl[] { list };
		}
	}

	[Theory]
	[InlineData("alone")]
	[InlineData("footer")]
	[InlineData("header")]
	[InlineData("margin")]
	[InlineData("title")]
	[InlineData("fill under header")]
	[InlineData("column")]
	[InlineData("scroll panel")]
	public void TheSelectionStaysOnScreen_AllTheWayDownAndBack(string layout)
	{
		var list = Items();
		var (system, driver, window) = Show(Arrange(layout, list));
		window.FocusManager.SetFocus(list, FocusReason.Programmatic);
		Screen(system, driver);
		var lost = new List<string>();

		foreach (var key in new[] { ConsoleKey.DownArrow, ConsoleKey.UpArrow })
		{
			for (int i = 0; i < ItemCount; i++)
			{
				Press(system, key);
				if (!Screen(system, driver).Contains($"item{list.SelectedIndex:00}"))
					lost.Add($"{key} {list.SelectedIndex}");
			}
			if (key == ConsoleKey.DownArrow) Assert.Equal(ItemCount - 1, list.SelectedIndex);
		}

		Assert.Empty(lost);
	}

	[Fact]
	public void ItemsAddedAndSelectedBeforeAFrame_FillTheList()
	{
		var list = new ListControl(new[] { "one", "two" }) { VerticalAlignment = VerticalAlignment.Fill };
		var (system, driver, _) = Show(list);

		for (int i = 0; i < ItemCount; i++) list.AddItem($"item{i:00}");
		list.SelectedIndex = list.Items.Count - 1;
		string screen = Screen(system, driver);

		Assert.Contains("item49", screen);
		Assert.Contains("item40", screen); // ten rows, none of them blank
	}

	[Fact]
	public void TheWindowSaysHowMuchOfAControlCanBeSeen()
	{
		var tall = Items();
		tall.VerticalAlignment = VerticalAlignment.Fill;
		var footer = Lines("foot");
		footer.StickyPosition = StickyPosition.Bottom;
		var (_, _, window) = Show(Lines("h1", "h2", "h3"), tall, footer);

		Assert.Equal(6, window.GetVisibleHeightForControl(tall)); // 10 rows, less 3 and 1
		Assert.Null(window.GetVisibleHeightForControl(Lines("not in the window")));
	}
}
