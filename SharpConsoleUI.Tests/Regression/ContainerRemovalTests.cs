// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Removing a container is not destroying it: its children stay in it and stay alive, so it can be shown
/// again, or they can be moved to another one. Destroying it, or closing its window, destroys them.
/// </summary>
public class ContainerRemovalTests : ControlAuditBase
{
	private sealed class Leaf : ButtonControl
	{
		public Leaf() => Text = "leaf";
		public bool Gone { get; private set; }
		protected override void OnDisposing() { Gone = true; base.OnDisposing(); }
	}

	public static TheoryData<string> Kinds => new()
	{
		"horizontal grid", "grid", "docked", "scroll panel", "collapsible", "panel", "tabs", "toolbar", "navigation", "nested"
	};

	private static BaseControl Holding(string kind, IWindowControl child)
	{
		switch (kind)
		{
			case "horizontal grid":
				var columns = new HorizontalGridControl();
				var column = new ColumnContainer(columns);
				column.AddContent(child);
				columns.AddColumn(column);
				return columns;
			case "grid":
			case "docked":
				var grid = new GridControl { VerticalAlignment = VerticalAlignment.Fill }; // a star row needs a height to share
				grid.ColumnDefinitions.Add(GridLength.Star(1));
				grid.RowDefinitions.Add(GridLength.Star(1));
				if (kind == "grid") grid.Place(child, 0, 0);
				else grid.DockChild(child, Dock.Top);
				return grid;
			case "scroll panel":
				var scroll = new ScrollablePanelControl();
				scroll.AddControl(child);
				return scroll;
			case "collapsible":
				var collapsible = new CollapsiblePanel();
				collapsible.AddControl(child);
				return collapsible;
			case "panel":
				var panel = new PanelControl();
				panel.AddControl(child);
				return panel;
			case "tabs":
				var tabs = new TabControl { Height = 6 };
				tabs.AddTab("one", child);
				return tabs;
			case "toolbar":
				var toolbar = new ToolbarControl();
				toolbar.AddItem(child);
				return toolbar;
			case "navigation":
				var view = new NavigationView();
				view.SetItemContent(view.AddItem("Page"), child);
				view.SelectedIndex = 0;
				return view;
			default:
				return Holding("horizontal grid", Holding("tabs", Holding("scroll panel", child)));
		}
	}

	private bool Shown() => Screen().Any(line => line.Contains("leaf"));

	[Theory]
	[MemberData(nameof(Kinds))]
	public void ARemovedContainerCanBeShownAgainWithItsChildren(string kind)
	{
		var leaf = new Leaf();
		var container = Holding(kind, leaf);
		Show(container, 100);
		Assert.True(Shown());

		Window.RemoveContent(container);
		Assert.False(Shown());
		Assert.False(leaf.Gone);

		Window.AddControl(container);
		Assert.True(Shown());

		System.CloseWindow(Window);
		Assert.True(leaf.Gone);
	}

	[Theory]
	[MemberData(nameof(Kinds))]
	public void ClearingTheWindowKeepsTheChildrenOfWhatItHeld(string kind)
	{
		var leaf = new Leaf();
		var container = Holding(kind, leaf);
		Show(container, 100);
		Window.ClearControls();
		Assert.False(leaf.Gone);
		Window.AddControl(container);
		Assert.True(Shown());
	}

	[Theory]
	[MemberData(nameof(Kinds))]
	public void DestroyingAContainerDestroysItsChildren(string kind)
	{
		var leaf = new Leaf();
		Holding(kind, leaf).Dispose();
		Assert.True(leaf.Gone);
	}

	/// <summary>The way an app rebuilds its layout: the new one is built around the live pane, then swapped in.</summary>
	[Fact]
	public void APaneMovedToANewGridSurvivesTheOldOne()
	{
		var pane = new ScrollablePanelControl { VerticalAlignment = VerticalAlignment.Fill };
		pane.AddControl(new MarkupControl(new List<string> { "first line" }));
		var old = Holding("horizontal grid", pane);
		Show(old, 60);

		for (int i = 0; i < 3; i++)
		{
			var next = Holding("horizontal grid", pane);
			Window.RemoveContent(old);
			Window.InsertControl(0, next);
			old = next;
			Assert.Contains(Screen(), line => line.Contains("first line"));
		}
	}

	/// <summary>A container taken out of another container follows the same rule as one taken out of a window.</summary>
	[Theory]
	[InlineData("column")]
	[InlineData("collapsible")]
	[InlineData("tab")]
	[InlineData("clear")]
	public void ANestedContainerKeepsItsChildrenWhenItIsTakenOut(string way)
	{
		var leaf = new Leaf();
		var inner = Holding("grid", leaf);
		var host = new HorizontalGridControl();
		var column = new ColumnContainer(host);
		host.AddColumn(column);
		var outer = new CollapsiblePanel();
		var tabs = new TabControl { Height = 6 };
		var scroll = new ScrollablePanelControl();
		switch (way)
		{
			case "column": column.AddContent(inner); Show(host); column.RemoveContent(inner); break;
			case "collapsible": outer.AddControl(inner); Show(outer); outer.RemoveControl(inner); break;
			case "tab": tabs.AddTab("one", inner); Show(tabs); tabs.RemoveTab(0); break;
			default: scroll.AddControl(inner); Show(scroll); scroll.ClearContents(); break;
		}
		Assert.False(leaf.Gone);
		Window.AddControl(inner);
		Assert.True(Shown());
	}

	[Fact]
	public void ASplitterStillWorksAfterItsGridWasMoved()
	{
		var grid = new HorizontalGridControl();
		var left = new ColumnContainer(grid) { Width = 10 };
		var right = new ColumnContainer(grid) { Width = 20 };
		left.AddContent(new Leaf());
		right.AddContent(new Leaf());
		grid.AddColumn(left);
		grid.AddColumn(right);
		grid.AddSplitter(0, new SplitterControl());
		Show(grid, 60);
		Window.RemoveContent(grid);
		Window.AddControl(grid);
		Render();
		Press(10, 0);
		Drag(14, 0);
		Release(14, 0);
		Render();
		Assert.Equal(14, left.Width);
	}
}
