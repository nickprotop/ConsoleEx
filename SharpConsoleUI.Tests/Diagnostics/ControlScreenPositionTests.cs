// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Text.Json.Nodes;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Diagnostics.Socket;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.ControlLookup
{
	/// <summary>
	/// A control's <c>absolute</c> is where it is on the SCREEN, the number to
	/// hand to <c>mouse</c> and <c>inspect</c>. It was the position inside the
	/// window, so a click taken from it landed somewhere else.
	/// </summary>
	public class ControlScreenPositionTests
	{
		private const int WindowLeft = 7;
		private const int WindowTop = 3;

		private static ConsoleWindowSystem System(bool topPanel = true) =>
			new(new HeadlessConsoleDriver(80, 24),
				options: ConsoleWindowSystemOptions.Create() with
				{
					PipedInput = new PipedInputOptions(Enabled: false),
					ShowTopPanel = topPanel,
				});

		private static JsonObject Absolute(Window window, string name) =>
			DiagnosticsSerializer.Control(window, name)!["absolute"]!.AsObject();

		private static Point At(JsonObject rect) =>
			new(rect["x"]!.GetValue<int>(), rect["y"]!.GetValue<int>());

		private static string? NameUnder(ConsoleWindowSystem system, Point p) =>
			DiagnosticsSerializer.Inspect(system, p.X, p.Y)["control"]?["name"]?.GetValue<string>();

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		public void AbsoluteLeadsBackToTheSameControl(bool topPanel, bool borderless)
		{
			var system = System(topPanel);
			var builder = new WindowBuilder(system)
				.WithTitle("W").WithSize(40, 12).AtPosition(WindowLeft, WindowTop)
				.AddControl(Ctl.Checkbox("first").WithName("first").Build())
				.AddControl(Ctl.Checkbox("second").WithName("second").Build());
			if (borderless) builder = builder.Borderless();
			var window = builder.BuildAndShow();
			window.RenderAndGetVisibleContent();

			int inset = window.InsetLeft;
			Assert.Equal(new Point(WindowLeft + inset, WindowTop + window.InsetTop + system.DesktopUpperLeft.Y),
				At(Absolute(window, "first")));

			Assert.Equal("first", NameUnder(system, At(Absolute(window, "first"))));
			Assert.Equal("second", NameUnder(system, At(Absolute(window, "second"))));
		}

		[Fact]
		public void TheTreeAndTheDesktopSayTheSameAsControl()
		{
			var system = System();
			var window = new WindowBuilder(system)
				.WithTitle("W").WithSize(40, 12).AtPosition(WindowLeft, WindowTop)
				.AddControl(Ctl.Checkbox("first").WithName("first").Build())
				.BuildAndShow();
			window.RenderAndGetVisibleContent();

			string expected = Absolute(window, "first").ToJsonString();

			Assert.Equal(expected, Find(DiagnosticsSerializer.Tree(window, 32, false))!.ToJsonString());
			Assert.Equal(expected, Find(DiagnosticsSerializer.Desktop(system, 32, false))!.ToJsonString());
		}

		private static JsonNode? Find(JsonNode? node)
		{
			switch (node)
			{
				case JsonObject o:
					if (o["name"] is JsonValue v && v.TryGetValue<string>(out var n) && n == "first")
						return o["absolute"];
					foreach (var pair in o)
						if (Find(pair.Value) is { } hit) return hit;
					return null;
				case JsonArray a:
					foreach (var item in a)
						if (Find(item) is { } hit) return hit;
					return null;
				default:
					return null;
			}
		}

		/// <summary>
		/// The real path: read the position, click it, in a panel that has been
		/// scrolled inside a grid cell in a short window.
		/// </summary>
		[Fact]
		public void AClickAtAbsoluteReachesAControlInAScrolledGridCell()
		{
			var system = System();
			system.Input.RegisterEventHandlers((_, key) => system.InputStateService.EnqueueKey(key));   // Run() does this in an app

			var panel = new ScrollablePanelControl { VerticalAlignment = VerticalAlignment.Fill };
			var boxes = new CheckboxControl[20];
			for (int i = 0; i < boxes.Length; i++)
			{
				boxes[i] = new CheckboxControl($"box {i}") { Name = $"box{i}" };
				panel.AddControl(boxes[i]);
			}

			var grid = Ctl.Grid()
				.Columns(GridLength.Cells(10), GridLength.Star(1))
				.Rows(GridLength.Star(1))
				.Place(Ctl.Markup("side").Build(), 0, 0)
				.Place(panel, 0, 1)
				.WithAlignment(HorizontalAlignment.Stretch)
				.WithVerticalAlignment(VerticalAlignment.Fill)
				.Build();

			var window = new WindowBuilder(system)
				.WithTitle("W").WithSize(40, 9).AtPosition(WindowLeft, WindowTop)
				.AddControl(grid)
				.BuildAndShow();
			window.RenderAndGetVisibleContent();

			panel.ScrollVerticalBy(8);
			window.RenderAndGetVisibleContent();

			var p = At(Absolute(window, "box10"));
			Assert.Equal("box10", NameUnder(system, p));

			var driver = (HeadlessConsoleDriver)system.ConsoleDriver;
			driver.SimulateClick(p);
			system.Input.ProcessInput();
			window.RenderAndGetVisibleContent();

			Assert.True(boxes[10].Checked);
			Assert.Equal(1, boxes.Count(b => b.Checked));
		}
	}
}
