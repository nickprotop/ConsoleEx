// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;
using Color = SharpConsoleUI.Color;

namespace SharpConsoleUI.Tests.Controls
{
	/// <summary>
	/// <see cref="MarkupControl.LinkAt"/> and <see cref="TabControl.HitTest"/> answer what a click there
	/// would hit, without clicking.
	/// </summary>
	public class PublicHitTestTests
	{
		private static MarkupControl Painted(string markup, int width)
		{
			var c = new MarkupControl(new List<string> { markup }) { Width = width };
			var buffer = new CharacterBuffer(width + 5, 10);
			var bounds = new LayoutRect(0, 0, width, 4);
			c.PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
			return c;
		}

		[Fact]
		public void LinkAtNamesTheLinkUnderThePosition()
		{
			var c = Painted("go [link=https://a.example]north[/] now", 40);
			var hit = c.LinkAt(4, 0);
			Assert.NotNull(hit);
			Assert.Equal("https://a.example", hit!.Value.Url);
			Assert.Equal("north", hit.Value.Text);
			Assert.Null(c.LinkAt(0, 0));
			Assert.Null(c.LinkAt(9, 0));
		}

		[Fact]
		public void LinkAtFollowsAWrappedLinkOntoItsSecondRow()
		{
			var c = Painted("aaaa bbbb [link=u]cccc[/]", 12);
			Assert.Equal("u", c.LinkAt(1, 1)?.Url);
			Assert.Null(c.LinkAt(1, 0));
		}

		[Fact]
		public void LinkAtAgreesWithWhatAClickRaises()
		{
			var c = Painted("ab [link=x]cd[/] [link=y]ef[/]", 30);
			for (int x = 0; x < 12; x++)
			{
				string? clicked = null;
				EventHandler<LinkClickedEventArgs> h = (_, e) => clicked = e.Url;
				c.LinkClicked += h;
				var p = new Point(x, 0);
				c.ProcessMouseEvent(new MouseEventArgs(new List<MouseFlags> { MouseFlags.Button1Clicked }, p, p, p));
				c.LinkClicked -= h;
				Assert.Equal(clicked, c.LinkAt(x, 0)?.Url);
			}
		}

		[Fact]
		public void LinkAtBeforeAnyPaintIsNull()
		{
			var c = new MarkupControl(new List<string> { "[link=u]x[/]" });
			Assert.Null(c.LinkAt(0, 0));
		}

		private static (ConsoleWindowSystem System, TabControl Tabs) Tabs(int width, params (string Title, bool Closable)[] tabs)
		{
			var system = TestWindowSystemBuilder.CreateTestSystem(width + 2, 10);
			var window = new Window(system) { Left = 0, Top = 0, Width = width + 2, Height = 10 };
			var control = new TabControl { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Fill };
			foreach (var (title, closable) in tabs)
				control.AddTab(title, new MarkupControl(new List<string> { title }), closable);
			window.AddControl(control);
			system.AddWindow(window);
			system.Render.UpdateDisplay();
			system.Render.UpdateDisplay();
			return (system, control);
		}

		[Fact]
		public void HitTestNamesTheTabTheCloseButtonTheHeaderAndTheContent()
		{
			// " one × │ two "  -> one at 0..5, × at 5, separator at 6, two at 7..11
			var (system, tabs) = Tabs(30, ("one", true), ("two", false));
			Assert.Equal(new TabHitTestResult(TabHitZone.Tab, 0).TabIndex, tabs.HitTest(1, 0).TabIndex);
			Assert.Equal(TabHitZone.Tab, tabs.HitTest(1, 0).Zone);
			Assert.Equal(TabHitZone.CloseButton, tabs.HitTest(5, 0).Zone);
			Assert.Equal(0, tabs.HitTest(5, 0).TabIndex);
			Assert.Equal(TabHitZone.Tab, tabs.HitTest(8, 0).Zone);
			Assert.Equal(1, tabs.HitTest(8, 0).TabIndex);
			Assert.Equal(TabHitZone.Header, tabs.HitTest(25, 0).Zone);
			Assert.Equal(TabHitZone.Content, tabs.HitTest(2, 3).Zone);
			Assert.Equal(tabs.ActiveTabIndex, tabs.HitTest(2, 3).TabIndex);
			Assert.Equal(TabHitZone.None, tabs.HitTest(-1, 0).Zone);
			GC.KeepAlive(system);
		}

		[Fact]
		public void HitTestAgreesWithWhatAClickDoes()
		{
			var (system, tabs) = Tabs(30, ("one", true), ("two", true), ("three", false));
			for (int x = 0; x < 30; x++)
			{
				tabs.ActiveTabIndex = 2;
				var hit = tabs.HitTest(x, 0);
				int closed = -1;
				EventHandler<TabEventArgs> h = (_, e) => closed = e.Index;
				tabs.TabCloseRequested += h;
				var p = new Point(x, 0);
				tabs.ProcessMouseEvent(new MouseEventArgs(new List<MouseFlags> { MouseFlags.Button1Clicked }, p, p, p));
				tabs.TabCloseRequested -= h;
				switch (hit.Zone)
				{
					case TabHitZone.CloseButton: Assert.Equal(hit.TabIndex, closed); break;
					case TabHitZone.Tab: Assert.Equal(-1, closed); Assert.Equal(hit.TabIndex, tabs.ActiveTabIndex); break;
					default: Assert.Equal(-1, closed); Assert.Equal(2, tabs.ActiveTabIndex); break;
				}
			}
			GC.KeepAlive(system);
		}

		[Fact]
		public void HitTestFollowsAStripScrolledToTheActiveTab()
		{
			var (system, tabs) = Tabs(20, Enumerable.Range(0, 10).Select(i => ($"tab{i}", false)).ToArray());
			tabs.ActiveTabIndex = 9;
			system.Render.UpdateDisplay();
			system.Render.UpdateDisplay();
			var seen = Enumerable.Range(0, 20).Select(x => tabs.HitTest(x, 0)).Where(h => h.Zone == TabHitZone.Tab).Select(h => h.TabIndex).Distinct().ToList();
			Assert.Contains(9, seen);
			Assert.DoesNotContain(0, seen);
			GC.KeepAlive(system);
		}
	}
}
