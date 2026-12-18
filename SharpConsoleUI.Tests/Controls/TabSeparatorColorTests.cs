// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Diagnostics.Snapshots;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls
{
	/// <summary>
	/// The strip's separators, fill and scroll indicators take <see cref="TabControl.SeparatorColor"/>,
	/// and stay grey when it is not set.
	/// </summary>
	public class TabSeparatorColorTests
	{
		private static (ConsoleWindowSystem System, TabControl Tabs) Build(int tabCount, Color? separator, int width = 60)
		{
			var system = TestWindowSystemBuilder.CreateTestSystem(width, 10);
			var window = new Window(system) { Left = 0, Top = 0, Width = width, Height = 10 };
			var tabs = new TabControl { HeaderStyle = TabHeaderStyle.Classic, VerticalAlignment = VerticalAlignment.Fill, HorizontalAlignment = HorizontalAlignment.Stretch };
			if (separator.HasValue)
				tabs.SeparatorColor = separator;
			for (int i = 0; i < tabCount; i++)
				tabs.AddTab($"tab{i}", new MarkupControl(new List<string> { $"page {i}" }));
			window.AddControl(tabs);
			system.AddWindow(window);
			return (system, tabs);
		}

		private static CharacterBufferSnapshot Draw(ConsoleWindowSystem system)
		{
			system.Render.UpdateDisplay();
			system.Render.UpdateDisplay();
			return system.RenderingDiagnostics!.LastBufferSnapshot!;
		}

		private static List<Color> ForegroundsOf(CharacterBufferSnapshot snap, char glyph)
		{
			var found = new List<Color>();
			for (int y = 0; y < snap.Height; y++)
				for (int x = 0; x < snap.Width; x++)
				{
					var cell = snap.GetCell(x, y);
					if (cell.Character == new System.Text.Rune(glyph)) found.Add(cell.Foreground);
				}
			return found;
		}

		[Fact]
		public void WithNoColourSetTheMarksAreGreyAsBefore()
		{
			var (system, _) = Build(2, null);
			var snap = Draw(system);
			Assert.Contains(Color.Grey, ForegroundsOf(snap, '│'));
			Assert.Contains(Color.Grey, ForegroundsOf(snap, '─'));
			GC.KeepAlive(system);
		}

		[Fact]
		public void TheSeparatorAndTheFillTakeTheColour()
		{
			var pink = new Color(255, 105, 180);
			var (system, _) = Build(2, pink);
			var snap = Draw(system);
			Assert.Contains(pink, ForegroundsOf(snap, '│'));
			Assert.Contains(pink, ForegroundsOf(snap, '─'));
			Assert.DoesNotContain(Color.Grey, ForegroundsOf(snap, '│'));
			GC.KeepAlive(system);
		}

		[Fact]
		public void TheScrollIndicatorTakesTheColour()
		{
			var pink = new Color(255, 105, 180);
			var (system, tabs) = Build(12, pink, width: 30);
			tabs.ActiveTabIndex = 11;
			var snap = Draw(system);
			Assert.Contains(pink, ForegroundsOf(snap, ControlDefaults.TabScrollLeftGlyph));
			GC.KeepAlive(system);
		}

		[Fact]
		public void TheBuilderSetsIt()
		{
			var pink = new Color(255, 105, 180);
			var tabs = SharpConsoleUI.Builders.Controls.TabControl().WithSeparatorColor(pink).Build();
			Assert.Equal(pink, tabs.SeparatorColor);
		}
	}
}
