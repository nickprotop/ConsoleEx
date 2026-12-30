// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Reflection;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// What a control leaves behind when it is removed: running animations, window handlers, children nobody
/// disposed, and the keyboard focus.
/// </summary>
public class ControlLifetimeTests : ControlAuditBase
{
	private sealed class Leaf : ButtonControl
	{
		public Leaf() => Text = "leaf";
		public bool Gone { get; private set; }
		protected override void OnDisposing() { Gone = true; base.OnDisposing(); }
	}

	private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

	private static MarkupControl Text(string text) => new(new List<string> { text });

	private void Focus(IWindowControl control)
	{
		Window.FocusManager.SetFocus((SharpConsoleUI.Controls.IFocusableControl)control, FocusReason.Programmatic);
		Assert.Same(control, Window.FocusManager.FocusedControl);
	}

	private void Tick(int times = 1)
	{
		for (int i = 0; i < times; i++) System.Animations.Update(TimeSpan.FromMilliseconds(33));
	}

	private int Handlers(string name) =>
		(typeof(Window).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Window) as Delegate)?.GetInvocationList().Length ?? 0;

	private void FillAnimations()
	{
		while (System.Animations.ActiveCount < AnimationDefaults.MaxConcurrentAnimations)
			System.Animations.Animate(0f, 1f, TimeSpan.FromHours(1));
	}

	#region Animations

	private TableControl Table()
	{
		var table = new TableControl { Height = 6 };
		table.AddColumn("A");
		for (int i = 0; i < 3; i++) table.AddRow("r" + i);
		Show(table);
		return table;
	}

	[Fact]
	public void ATableStopsItsRowAnimationsWhenItGoes()
	{
		var table = Table();
		table.FlashRow(0, Color.Red, Second);
		table.AnimateRowRemoval(1, Second);
		Assert.Equal(2, System.Animations.ActiveCount);
		table.Dispose();
		Tick();
		Assert.Equal(0, System.Animations.ActiveCount);
		Assert.False(table.HasActiveRowAnimations);
	}

	[Fact]
	public void ARowAnimationThatCannotRunStillEnds()
	{
		var table = Table();
		FillAnimations();
		table.HighlightRow(0, Color.Red, Second);
		Assert.False(table.HasActiveRowAnimations);
		table.AnimateRowRemoval(1, Second);
		Assert.Equal(2, table.RowCount);
	}

	[Fact]
	public void ARuleStopsShimmeringWhenItGoes()
	{
		var rule = new RuleControl();
		Show(rule);
		rule.SetIndeterminate(ColorGradient.FromColors(Color.Red, Color.Blue));
		Assert.Equal(1, System.Animations.ActiveCount);
		Window.RemoveContent(rule);
		Tick(100);
		Assert.Equal(0, System.Animations.ActiveCount);
	}

	[Fact]
	public void ACollapsingPanelStopsMovingWhenItGoes()
	{
		var panel = new CollapsiblePanel { AnimationMode = CollapsibleAnimationMode.Height };
		panel.AddControl(Text("body"));
		Show(panel);
		panel.Collapse();
		Assert.Equal(1, System.Animations.ActiveCount);
		Window.RemoveContent(panel);
		Tick();
		Assert.Equal(0, System.Animations.ActiveCount);
	}

	#endregion

	#region Children

	[Fact]
	public void ClosingAWindowDisposesWhatItsColumnsHold()
	{
		var grid = new HorizontalGridControl();
		var shown = new ColumnContainer(grid);
		var hidden = new ColumnContainer(grid) { Visible = false };
		var a = new Leaf();
		var b = new Leaf();
		shown.AddContent(a);
		hidden.AddContent(b);
		grid.AddColumn(shown);
		grid.AddColumn(hidden);
		Show(grid);
		System.CloseWindow(Window);
		Assert.True(a.Gone);
		Assert.True(b.Gone);
	}

	[Fact]
	public void APanelDisposesWhatItHoldsOpenOrClosed()
	{
		foreach (bool open in new[] { true, false })
		{
			var leaf = new Leaf();
			var panel = new CollapsiblePanel();
			panel.AddControl(leaf);
			panel.IsExpanded = open;
			panel.Dispose();
			Assert.True(leaf.Gone, open ? "open" : "closed");
		}
	}

	[Fact]
	public void APortalDisposesWhatItHolds()
	{
		var child = new Leaf();
		var content = new Leaf();
		var portal = new PortalContentContainer { Content = content };
		portal.AddChild(child);
		((IDisposable)portal).Dispose();
		Assert.True(child.Gone);
		Assert.True(content.Gone);
	}

	[Fact]
	public void ANavigationViewDisposesPagesThatAreNotShowing()
	{
		var pages = new[] { new Leaf(), new Leaf() };
		var view = new NavigationView();
		foreach (var page in pages) view.SetItemContent(view.AddItem("Page"), page);
		Show(view, 100);
		view.SelectedIndex = 0;
		view.Dispose();
		Assert.All(pages, page => Assert.True(page.Gone));
	}

	#endregion

	#region Focus

	[Theory]
	[InlineData("collapse")]
	[InlineData("remove")]
	[InlineData("clear")]
	public void APanelDoesNotLeaveFocusOnAChildThatWentAway(string way)
	{
		var leaf = new Leaf();
		var panel = new CollapsiblePanel();
		panel.AddControl(leaf);
		Show(panel);
		Focus(leaf);
		if (way == "collapse") panel.Collapse();
		else if (way == "remove") panel.RemoveControl(leaf);
		else panel.ClearControls();
		Assert.Same(panel, Window.FocusManager.FocusedControl);
	}

	[Theory]
	[InlineData("remove")]
	[InlineData("extract")]
	[InlineData("replace")]
	public void ATabDoesNotLeaveFocusOnContentThatWentAway(string way)
	{
		var leaf = new Leaf();
		var tabs = new TabControl { Height = 6 };
		tabs.AddTab("one", leaf);
		tabs.AddTab("two", Text("z"));
		Show(tabs);
		Focus(leaf);
		if (way == "remove") tabs.RemoveTab(0);
		else if (way == "extract") Assert.Same(leaf, tabs.ExtractTab(0));
		else tabs.SetTabContent(0, Text("new"));
		Assert.Same(tabs, Window.FocusManager.FocusedControl);
		Assert.Null(leaf.Container);
		Assert.Equal(way != "extract", leaf.Gone);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AToolbarForgetsAButtonThatWentAway(bool clear)
	{
		var gone = new Leaf();
		var stays = new Leaf();
		var toolbar = new ToolbarControl();
		toolbar.AddItem(gone);
		toolbar.AddItem(stays);
		var after = new Leaf();
		Show(toolbar);
		Window.AddControl(after);
		Focus(gone);
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(after, Window.FocusManager.FocusedControl);
		if (clear) { toolbar.Clear(); toolbar.AddItem(stays); } else toolbar.RemoveItem(gone);
		Key(ConsoleKey.Tab, '\t');
		Assert.Same(stays, Window.FocusManager.FocusedControl);
		toolbar.RemoveItem(stays);
		Assert.NotSame(stays, Window.FocusManager.FocusedControl);
	}

	[Fact]
	public void AGridDoesNotLeaveFocusOnAChildThatWentAway()
	{
		var leaf = new Leaf();
		var docked = new Leaf();
		var grid = new GridControl();
		grid.Place(leaf, 0, 0);
		grid.DockChild(docked, Dock.Bottom);
		Show(grid);
		Focus(leaf);
		grid.RemoveControl(leaf);
		Assert.Null(Window.FocusManager.FocusedControl);
		Focus(docked);
		grid.Undock(docked);
		Assert.Null(Window.FocusManager.FocusedControl);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void APortalForgetsAFocusedChildThatWentAway(bool clear)
	{
		var child = new Leaf();
		var portal = new PortalContentContainer();
		portal.AddChild(child);
		portal.PortalFocusedControl = child;
		if (clear) portal.ClearChildren(); else portal.RemoveChild(child);
		Assert.Null(portal.PortalFocusedControl);
	}

	#endregion

	#region Window handlers

	[Fact]
	public void AMenuListensToItsWindowOnceAndStopsWhenClosed()
	{
		var menu = new MenuControl { Orientation = MenuOrientation.Vertical };
		foreach (string name in new[] { "A", "B", "C" })
		{
			var item = new MenuItem { Text = name };
			item.AddChild(new MenuItem { Text = name + "1" });
			menu.AddItem(item);
		}
		Show(menu);
		int clicks = Handlers("UnhandledMouseClick"), deactivations = Handlers("Deactivated");
		var open = typeof(MenuControl).GetMethod("OpenSubmenu", BindingFlags.Instance | BindingFlags.NonPublic)!;
		foreach (var item in menu.Items.ToList()) open.Invoke(menu, new object[] { item, true });
		Assert.Equal(clicks + 1, Handlers("UnhandledMouseClick"));
		Assert.Equal(["C"], menu.Items.Where(item => item.IsOpen).Select(item => item.Text));
		menu.CloseAllMenus();
		Assert.Equal(clicks, Handlers("UnhandledMouseClick"));
		Assert.Equal(deactivations, Handlers("Deactivated"));

		open.Invoke(menu, new object[] { menu.Items[0], true });
		Window.RemoveContent(menu);
		Assert.Equal(clicks, Handlers("UnhandledMouseClick"));
	}

	[Fact]
	public void ALogViewerStopsListeningForItsHotkeyWhenItGoes()
	{
		var viewer = new LogViewerControl(new SharpConsoleUI.Logging.LogService()) { GlobalFilterHotkey = true, VerticalAlignment = VerticalAlignment.Fill };
		Show(viewer);
		Assert.Equal(1, Handlers("PreviewKeyPressed"));
		Window.RemoveContent(viewer);
		Assert.Equal(0, Handlers("PreviewKeyPressed"));
	}

	[Fact]
	public void ANavigationViewTakesItsOpenMenuAlong()
	{
		var view = new NavigationView { PaneDisplayMode = NavigationViewDisplayMode.Minimal, VerticalAlignment = VerticalAlignment.Fill };
		view.AddItem("Overlay");
		Show(view, 100);
		view.OpenNavigationPortal();
		Assert.True(view.IsPortalOpen);
		Assert.Contains(Screen(), line => line.Contains("Overlay"));
		Window.RemoveContent(view);
		Assert.False(view.IsPortalOpen);
		Assert.DoesNotContain(Screen(), line => line.Contains("Overlay"));
	}

	[Fact]
	public void ANavigationViewStopsResizingItsMenuWhenItGoes()
	{
		var view = new NavigationView { AnimateTransitions = true, PaneDisplayMode = NavigationViewDisplayMode.Expanded };
		view.AddItem("Page");
		Show(view, 100);
		Tick(100);
		view.PaneDisplayMode = NavigationViewDisplayMode.Compact;
		Render();
		Assert.True(System.Animations.ActiveCount > 0);
		Window.RemoveContent(view);
		Tick();
		Assert.Equal(0, System.Animations.ActiveCount);
	}

	#endregion
}
