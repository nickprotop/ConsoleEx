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

	private static BaseControl DisposingChildren(BaseControl container)
	{
		((IDisposesChildrenOnRemove)container).DisposeChildrenOnRemove = true;
		return container;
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

	/// <summary>With DisposeChildrenOnRemove, removing a container for good takes its children with it.</summary>
	[Theory]
	[MemberData(nameof(Kinds))]
	public void AContainerThatAsksForItDisposesItsChildrenWhenItIsRemoved(string kind)
	{
		var leaf = new Leaf();
		var container = DisposingChildren(Holding(kind, leaf));
		Show(container, 100);
		Assert.True(Shown());
		Assert.False(leaf.Gone);

		Window.RemoveContent(container);
		Assert.True(leaf.Gone);
		Assert.False(Shown());
	}

	[Theory]
	[MemberData(nameof(Kinds))]
	public void ClearingTheWindowDisposesTheChildrenOfAContainerThatAsksForIt(string kind)
	{
		var leaf = new Leaf();
		Show(DisposingChildren(Holding(kind, leaf)), 100);
		Window.ClearControls();
		Assert.True(leaf.Gone);
	}

	public static TheoryData<string> WaysOut => new()
	{
		"column", "clear column", "collapsible", "clear collapsible", "tab", "tab content", "scroll", "clear scroll",
		"grid", "grid cell", "clear grid", "replace", "empty cell", "undock", "toolbar", "clear toolbar"
	};

	/// <summary>Shows a container inside another one, and returns the action that takes it out again.</summary>
	private Action ShowInside(string way, IWindowControl inner)
	{
		var columns = new HorizontalGridControl();
		var column = new ColumnContainer(columns);
		var collapsible = new CollapsiblePanel();
		var tabs = new TabControl { Height = 6 };
		var scroll = new ScrollablePanelControl();
		var grid = new GridControl { VerticalAlignment = VerticalAlignment.Fill };
		grid.ColumnDefinitions.Add(GridLength.Star(1));
		grid.RowDefinitions.Add(GridLength.Star(1));
		var toolbar = new ToolbarControl();
		switch (way)
		{
			case "column":
			case "clear column":
				columns.AddColumn(column);
				column.AddContent(inner);
				Show(columns, 100);
				return way == "column" ? () => column.RemoveContent(inner) : column.ClearContents;
			case "collapsible":
			case "clear collapsible":
				collapsible.AddControl(inner);
				Show(collapsible, 100);
				return way == "collapsible" ? () => collapsible.RemoveControl(inner) : collapsible.ClearControls;
			case "tab":
			case "tab content":
				tabs.AddTab("one", inner);
				Show(tabs, 100);
				return way == "tab" ? () => tabs.RemoveTab(0) : () => tabs.SetTabContent(0, new ButtonControl());
			case "scroll":
			case "clear scroll":
				scroll.AddControl(inner);
				Show(scroll, 100);
				return way == "scroll" ? () => scroll.RemoveControl(inner) : scroll.ClearContents;
			case "undock":
				grid.DockChild(inner, Dock.Top);
				Show(grid, 100);
				return () => grid.Undock(inner);
			case "toolbar":
			case "clear toolbar":
				toolbar.AddItem(inner);
				Show(toolbar, 100);
				return way == "toolbar" ? () => toolbar.RemoveItem(inner) : toolbar.Clear;
			default:
				grid.Place(inner, 0, 0);
				Show(grid, 100);
				return way switch
				{
					"grid" => () => grid.RemoveControl(inner),
					"grid cell" => () => grid.RemoveAt(0, 0),
					"clear grid" => grid.ClearControls,
					"replace" => () => grid.ReplaceControl(inner, new ButtonControl()),
					_ => () => grid[0, 0].Clear(),
				};
		}
	}

	[Theory]
	[MemberData(nameof(WaysOut))]
	public void ANestedContainerThatAsksForItDisposesItsChildrenHoweverItIsTakenOut(string way)
	{
		var leaf = new Leaf();
		var takeOut = ShowInside(way, DisposingChildren(Holding("scroll panel", leaf)));
		if (!way.Contains("toolbar")) Assert.True(Shown()); // a toolbar does not paint what a container in it holds
		Assert.False(leaf.Gone);
		takeOut();
		Assert.True(leaf.Gone);
		Assert.False(Shown());
	}

	[Theory]
	[MemberData(nameof(WaysOut))]
	public void ANestedContainerKeepsItsChildrenByDefaultHoweverItIsTakenOut(string way)
	{
		var leaf = new Leaf();
		var inner = Holding("scroll panel", leaf);
		var takeOut = ShowInside(way, inner);
		takeOut();
		Assert.False(leaf.Gone);
		Window.AddControl(inner);
		Assert.True(Shown());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AColumnThatAsksForItDisposesItsChildrenWhenItIsRemoved(bool clear)
	{
		var leaf = new Leaf();
		var grid = new HorizontalGridControl();
		var column = new ColumnContainer(grid) { DisposeChildrenOnRemove = true };
		column.AddContent(leaf);
		grid.AddColumn(column);
		Show(grid, 100);
		if (clear) grid.ClearColumns();
		else grid.RemoveColumn(column);
		Assert.True(leaf.Gone);
		Assert.False(Shown());
	}

	/// <summary>The setting is about removing the container itself, not one it happens to be in.</summary>
	[Fact]
	public void RemovingTheParentOfAContainerThatAsksForItKeepsEverything()
	{
		var leaf = new Leaf();
		var outer = Holding("collapsible", DisposingChildren(Holding("scroll panel", leaf)));
		Show(outer, 100);
		Window.RemoveContent(outer);
		Assert.False(leaf.Gone);
		Window.AddControl(outer);
		Assert.True(Shown());
	}

	[Fact]
	public void ExtractingATabKeepsTheChildrenOfAContainerThatDisposesThem()
	{
		var leaf = new Leaf();
		var inner = DisposingChildren(Holding("scroll panel", leaf));
		var tabs = new TabControl { Height = 6 };
		tabs.AddTab("one", inner);
		Show(tabs, 100);
		tabs.ExtractTab(0);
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
