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
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Controls
{
	/// <summary>A series that changes redraws its chart, without the application asking for it.</summary>
	public class ChartSeriesRedrawTests
	{
		private static (Window Window, ChartControl Chart, ChartSeries Series) Shown()
		{
			var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(60, 20));
			var chart = SharpConsoleUI.Builders.Controls.Chart().WithYRange(0, 100).WithPlotHeight(8)
				.AddSeries("a", Color.Cyan1, new double[] { 1, 1, 1 }).Build();
			var window = new WindowBuilder(system).WithSize(50, 14).AddControl(chart).BuildAndShow();
			Draw(window);
			return (window, chart, chart.Series[0]);
		}

		private static void Draw(Window window)
		{
			window.RenderAndGetVisibleContent(new List<System.Drawing.Rectangle> { new(0, 0, window.Width, window.Height) });
			Assert.Equal(FrameWork.None, window.PendingWork);
		}

		public static TheoryData<string, Action<ChartSeries>> Changes => new()
		{
			{ "values", s => s.SetValues(new double[] { 90, 90, 90 }) },
			{ "points", s => s.SetPoints(new[] { new ChartPoint(0, 5) }) },
			{ "categories", s => s.SetCategories(new[] { ("x", 5d) }) },
			{ "time", s => s.SetTimeSeries(new[] { (DateTime.UnixEpoch, 5d) }) },
			{ "add", s => s.AddPoint(new ChartPoint(3, 5)) },
			{ "trim", s => s.TrimTo(1) },
			{ "clear", s => s.Clear() },
			{ "grid", s => s.SetGrid(new double[,] { { 1, 2 } }) },
			{ "cells", s => s.SetGrid(new[] { (0, 0, 1d) }) },
			{ "thresholds", s => s.SetThresholds(new ChartThreshold(50, Color.Red)) },
			{ "color", s => s.Color = Color.Red },
			{ "plot type", s => s.PlotType = ChartPlotType.Bar },
			{ "gradient", s => s.Gradient = SharpConsoleUI.Helpers.ColorGradient.FromColors(Color.Red, Color.Blue) },
			{ "gradient axis", s => s.GradientAxis = ChartGradientAxis.Y },
			{ "visible", s => s.IsVisible = false },
			{ "axis", s => s.UseSecondaryAxis = true },
		};

		[Theory]
		[MemberData(nameof(Changes))]
		public void AChangeAsksForARedraw(string what, Action<ChartSeries> change)
		{
			var (window, _, series) = Shown();
			change(series);
			Assert.True(window.PendingWork != FrameWork.None, what);
		}

		[Fact]
		public void AnAxisThatChangesAsksForANewLayout()
		{
			var (window, chart, _) = Shown();
			chart.YAxis.Max = 100;
			Assert.Equal(FrameWork.None, window.PendingWork);
			chart.YAxis.Max = 50;
			Assert.Equal(FrameWork.Relayout, window.PendingWork);
			Draw(window);
			chart.XAxis.SetCategories(new[] { "x" });
			Assert.Equal(FrameWork.Relayout, window.PendingWork);
		}

		[Fact]
		public void TheSameAppearanceAgainAsksForNothing()
		{
			var (window, _, series) = Shown();
			series.Color = Color.Cyan1;
			series.IsVisible = true;
			series.AddPoint(new ChartPoint(double.NaN, 1));
			series.TrimTo(10);
			Assert.Equal(FrameWork.None, window.PendingWork);
		}

		[Fact]
		public void ARemovedSeriesLeavesTheChartAlone()
		{
			var (window, chart, series) = Shown();
			var other = chart.AddSeries("b", Color.Red);
			chart.RemoveSeries("a");
			chart.ClearSeries();
			Draw(window);
			series.SetValues(new double[] { 5 });
			other.SetValues(new double[] { 5 });
			Assert.Equal(FrameWork.None, window.PendingWork);
		}

		[Fact]
		public async Task ALiveFeedIsSeenOnTheScreen()
		{
			var driver = new HeadlessConsoleDriver(60, 20);
			var system = new ConsoleWindowSystem(driver, options: new SharpConsoleUI.Configuration.ConsoleWindowSystemOptions(ShowTopPanel: false, ShowBottomPanel: false));
			var chart = SharpConsoleUI.Builders.Controls.Chart().WithYRange(0, 100).WithPlotHeight(8).WithPlotType(ChartPlotType.Area)
				.AddSeries("a", Color.Cyan1, new double[40]).Build();
			new WindowBuilder(system).WithSize(50, 14).AddControl(chart).BuildAndShow();
			using var running = system.RunInBackground();
			await system.WaitUntilSettledAsync();
			string low = system.ComposedSurface().ToText();

			// From a background thread, like a feed.
			await Task.Run(() => chart.Series[0].SetValues(Enumerable.Repeat(95d, 40)));
			string high = low;
			for (int i = 0; i < 60 && high == low; i++)
			{
				await Task.Delay(50);
				high = system.ComposedSurface().ToText();
			}
			Assert.NotEqual(low, high);
		}
	}
}
