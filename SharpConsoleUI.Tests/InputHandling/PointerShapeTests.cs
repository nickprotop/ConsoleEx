// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Project author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Themes;
using Xunit;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace SharpConsoleUI.Tests.InputHandling;

public class PointerShapeTests
{
	private sealed class PointerDriver : HeadlessConsoleDriver, IConsoleDriver
	{
		internal List<string?> Shapes { get; } = new();

		/// <inheritdoc/>
		void IConsoleDriver.SetPointerShape(string? shape) => Shapes.Add(shape);
	}

	private readonly PointerDriver _driver = new();
	private readonly ConsoleWindowSystem _system;
	private readonly Window _window;

	/// <summary>Creates a window with a driver that records actual pointer requests.</summary>
	/// <remarks>Use the screen coordinates of this window to exercise normal dispatch and mouse capture.</remarks>
	public PointerShapeTests()
	{
		_system = new ConsoleWindowSystem(_driver, new ConsoleWindowSystemOptions(
			ShowTopPanel: false, ShowBottomPanel: false));
		_window = new Window(_system) { Left = 2, Top = 2, Width = 48, Height = 14 };
	}

	private void Show(IWindowControl control)
	{
		_window.AddControl(control);
		_system.AddWindow(_window);
		_system.Render.UpdateDisplay();
	}

	private void Move(int x, int y = 0) => At(_window.Left + _window.InsetLeft + x, _window.Top + _window.InsetTop + y);

	private void At(int x, int y)
	{
		_system.Input.InjectMouseEvent([MouseFlags.ReportMousePosition], new Point(x, y));
		_system.Render.UpdateDisplay();
	}

	/// <summary>Checks that normal controls leave the terminal alone and explicit shapes are deduplicated.</summary>
	/// <remarks>Change the pointer under a stationary mouse and then jump straight to the desktop.</remarks>
	[Fact]
	public void UnsetIsSilentAndAnExplicitDefaultDiffersFromReset()
	{
		var button = new ButtonControl { Text = "Go", Width = 10 };
		Show(button);
		Move(2);
		Assert.Empty(_driver.Shapes);
		button.PointerShape = PointerShape.Hand;
		Move(3);
		Move(4);
		button.PointerShape = PointerShape.Default;
		Move(5);
		At(60, 2);
		At(61, 2);
		Assert.Equal(new string?[] { "pointer", "default", null }, _driver.Shapes);
	}

	/// <summary>Checks that a drag retains the hand outside the button until release.</summary>
	/// <remarks>Drag across the right edge, then release on the desktop without another motion event.</remarks>
	[Fact]
	public void ButtonMarginsAndCapturedDragOutsideRestoreThePointer()
	{
		var button = new ButtonControl { Text = "Go", Width = 10, Margin = new Margin(2, 0, 0, 0), PointerShape = PointerShape.Hand };
		Show(button);
		Move(0);
		Assert.Empty(_driver.Shapes);
		Move(3);
		var start = new Point(_window.Left + _window.InsetLeft + 3, _window.Top + _window.InsetTop);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Pressed], start);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Pressed, MouseFlags.ReportMousePosition], new Point(60, start.Y));
		Assert.Equal(new[] { "pointer" }, _driver.Shapes);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Released], new Point(60, start.Y));
		Assert.Equal(new string?[] { "pointer", null }, _driver.Shapes);
	}

	/// <summary>Checks inheritance, a child override and an explicit arrow inside a container.</summary>
	/// <remarks>Hide the parent without moving the mouse to verify the whole hierarchy is observed.</remarks>
	[Fact]
	public void ChildInheritsAndCanOverrideAnAncestor()
	{
		var panel = new ScrollablePanelControl { Height = 5, PointerShape = PointerShape.Text };
		var button = new ButtonControl { Text = "Child", Width = 10 };
		panel.AddControl(button);
		Show(panel);
		Move(2);
		button.PointerShape = PointerShape.Default;
		button.PointerShape = null;
		button.PointerShape = PointerShape.Hand;
		panel.Visible = false;
		Assert.Equal(new string?[] { "text", "default", "text", "pointer", null }, _driver.Shapes);
	}

	/// <summary>Checks pointer cleanup without another motion event.</summary>
	/// <remarks>Disable, hide and remove the hovered button, then mutate it again to detect stale subscriptions.</remarks>
	[Fact]
	public void StationaryPointerTracksAvailabilityAndDetachment()
	{
		var button = new ButtonControl { Text = "Go", Width = 12, PointerShape = PointerShape.Hand };
		Show(button);
		Move(1);
		button.IsEnabled = false;
		button.IsEnabled = true;
		button.Visible = false;
		button.Visible = true;
		_window.RemoveContent(button);
		button.PointerShape = PointerShape.Text;
		Assert.Equal(new string?[] { "pointer", null, "pointer", null, "pointer", null }, _driver.Shapes);
	}

	/// <summary>Checks that opening a dialog ends the old window's pointer ownership.</summary>
	/// <remarks>Change the inactive button to detect writes from a stale property subscription.</remarks>
	[Fact]
	public void DeactivatingWindowResetsItsPointer()
	{
		var button = new ButtonControl { Text = "Go", PointerShape = PointerShape.Hand };
		Show(button);
		Move(1);
		_system.AddWindow(new Window(_system) { Width = 20, Height = 6 });
		button.PointerShape = PointerShape.Text;
		Assert.Equal(new string?[] { "pointer", null }, _driver.Shapes);
	}

	/// <summary>Checks that links change the pointer only over their painted text.</summary>
	/// <remarks>Move between text and link within one control to catch implementations relying solely on MouseEnter.</remarks>
	[Fact]
	public void MarkupLinkUsesThePaintedRangeAndRestoresText()
	{
		var markup = new MarkupControl(new List<string> { "aa [link=go]link[/] zz" })
		{
			PointerShape = PointerShape.Text,
			Width = 18
		};
		Show(markup);
		Move(1);
		Move(3);
		Move(6);
		markup.LinkPointerShape = null;
		markup.LinkPointerShape = PointerShape.Crosshair;
		Move(7);
		Assert.Equal(new[] { "text", "pointer", "text", "crosshair", "text" }, _driver.Shapes);
	}

	/// <summary>Checks the HTML link range against a rendered page.</summary>
	/// <remarks>Check adjacent plain text as well as a link so the entire page cannot take the hand.</remarks>
	[Fact]
	public void HtmlPointerMatchesTheLinkRange()
	{
		var html = HtmlBuilder.Create().WithContent("<p>a <a href='test'>link</a> b</p>").WithHeight(5).Build();
		Show(html);
		var line = html.LayoutLines.First(l => l.Links?.Length > 0);
		var link = line.Links![0];
		Move(line.X + link.StartX, line.Y);
		html.LinkPointerShape = PointerShape.Wait;
		html.LinkPointerShape = null;
		html.LinkPointerShape = PointerShape.Hand;
		Move(line.X + link.EndX, line.Y);
		Assert.Equal(new string?[] { "pointer", "wait", null, "pointer", null }, _driver.Shapes);
	}

	/// <summary>Checks that both splitter orientations get the appropriate resize shape.</summary>
	/// <remarks>Use the laid-out divider positions and move into a neighbouring cell to check reset.</remarks>
	[Fact]
	public void GridResizePointersStayOnDividers()
	{
		var grid = new GridControl
		{
			Width = 36,
			Height = 10,
			ColumnGap = 1,
			RowGap = 1,
			ColumnSplitterPointerShape = PointerShape.ColumnResize,
			RowSplitterPointerShape = PointerShape.RowResize
		};
		grid.ColumnDefinitions.Add(GridLength.Star(1));
		grid.ColumnDefinitions.Add(GridLength.Star(1));
		grid.RowDefinitions.Add(GridLength.Star(1));
		grid.RowDefinitions.Add(GridLength.Star(1));
		grid.AddColumnSplitterAfter(0);
		grid.AddRowSplitterAfter(0);
		Show(grid);
		At(grid.GetColumnSplitterScreenX(0, _window), _window.Top + 2);
		grid.ColumnSplitterPointerShape = PointerShape.HorizontalResize;
		At(_window.Left + 2, grid.GetRowSplitterScreenY(0, _window));
		grid.RowSplitterPointerShape = PointerShape.VerticalResize;
		Move(1, 1);
		Assert.Equal(new string?[] { "col-resize", "ew-resize", "row-resize", "ns-resize", null }, _driver.Shapes);
	}

	/// <summary>Checks the table column drag handle against normal header and body cells.</summary>
	/// <remarks>Switch to read-only mode to confirm a disabled resize handle does not advertise an action.</remarks>
	[Fact]
	public void TableResizeRequiresAnEditableHeaderEdge()
	{
		var table = new TableControl
		{
			ColumnResizeEnabled = true,
			ReadOnly = false,
			ShowHeader = true,
			ColumnResizePointerShape = PointerShape.ColumnResize
		};
		table.AddColumn(new TableColumn("A", TextJustification.Left, 10));
		table.AddColumn(new TableColumn("B", TextJustification.Left, 10));
		table.AddRow("one", "two");
		Show(table);
		int x = table.Columns[0].RenderedX + table.Columns[0].RenderedWidth;
		int y = table.HeaderRowYForTest();
		Move(3, y);
		Move(x, y);
		table.ColumnResizePointerShape = PointerShape.Move;
		Move(x, y + 1);
		table.ReadOnly = true;
		Move(x, y);
		Assert.Equal(new string?[] { "col-resize", "move", null }, _driver.Shapes);
	}

	/// <summary>Checks that the initial column cursor survives a drag away from the table header.</summary>
	/// <remarks>Release over a data row without sending any further movement to restore the table pointer.</remarks>
	[Fact]
	public void ColumnDragRetainsItsPointerUntilReleaseOverData()
	{
		var table = new TableControl
		{
			ColumnResizeEnabled = true,
			ReadOnly = false,
			ShowHeader = true,
			ColumnResizePointerShape = PointerShape.ColumnResize,
			PointerShape = PointerShape.Text
		};
		table.AddColumn(new TableColumn("A", TextJustification.Left, 10));
		table.AddColumn(new TableColumn("B", TextJustification.Left, 10));
		table.AddRow("one", "two");
		Show(table);
		int edge = table.Columns[0].RenderedX + table.Columns[0].RenderedWidth;
		var start = new Point(_window.ContentScreenOrigin.X + edge, _window.ContentScreenOrigin.Y + table.HeaderRowYForTest());
		var end = new Point(start.X + 2, start.Y + 2);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Pressed], start);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Dragged], end);
		table.ColumnResizePointerShape = PointerShape.Crosshair;
		Assert.Equal(new[] { "col-resize" }, _driver.Shapes);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Released], end);
		Assert.Equal(new[] { "col-resize", "text" }, _driver.Shapes);
	}

	/// <summary>Checks that tab labels and the unused part of the strip have different pointers.</summary>
	/// <remarks>Use the same header row for both hits to catch overly broad header checks.</remarks>
	[Fact]
	public void TabHeaderUsesTheClickableRangeOnly()
	{
		var tabs = new TabControl { HeaderPointerShape = PointerShape.Hand };
		tabs.AddTab("One", new ButtonControl());
		Show(tabs);
		Move(2);
		tabs.HeaderPointerShape = PointerShape.Wait;
		Move(30);
		Assert.Equal(new string?[] { "pointer", "wait", null }, _driver.Shapes);
	}

	/// <summary>Checks menu actions, separators and the submenu border.</summary>
	/// <remarks>Use a scrolled menu so item eligibility is based on the visible row.</remarks>
	[Fact]
	public void MenuItemsRespectDisabledAndSeparatorRows()
	{
		var menu = new MenuControl { ItemPointerShape = PointerShape.Hand };
		menu.AddItem(new MenuItem("File"));
		Show(menu);
		Move(2);
		menu.ItemPointerShape = PointerShape.Crosshair;
		menu.ItemPointerShape = PointerShape.Hand;
		Move(35);
		Assert.Equal(new string?[] { "pointer", "crosshair", "pointer", null }, _driver.Shapes);
		var list = new MenuDropdown
		{
			Bounds = new Rectangle(0, 0, 10, 5),
			ScrollOffset = 1,
			MaxVisibleItems = 3,
			VisibleItems = [new MenuItem("Hidden"), new MenuItem("Open"),
				new MenuItem { IsSeparator = true }, new MenuItem("Save") { IsEnabled = false }]
		};
		var popup = new MenuPortalContent(menu, list);
		Assert.Equal(PointerShape.Hand, popup.GetPointerShape(new Point(2, 1)));
		Assert.Null(popup.GetPointerShape(new Point(0, 1)));
		Assert.Null(popup.GetPointerShape(new Point(2, 2)));
		Assert.Null(popup.GetPointerShape(new Point(2, 3)));
	}

	/// <summary>Checks pointer ownership inside dropdowns and cleanup when the popup closes.</summary>
	/// <remarks>Exercise both popup hosts because desktop portals bypass window mouse routing.</remarks>
	/// <param name="desktop">Use a desktop portal when true, otherwise render inside the window.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DropdownResetsOnClose(bool desktop)
	{
		_window.UseDesktopPortals = desktop;
		var dropdown = new DropdownControl("Pick") { ItemPointerShape = PointerShape.Hand };
		dropdown.AddItem("First");
		dropdown.AddItem("Second");
		Show(dropdown);
		_window.FocusManager.SetFocus(dropdown, FocusReason.Keyboard);
		dropdown.ProcessKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
		_system.Render.UpdateDisplay();
		var bounds = dropdown.GetPortalBounds();
		Move(bounds.X + 1, bounds.Y);
		dropdown.ItemPointerShape = PointerShape.Crosshair;
		dropdown.ProcessKey(new ConsoleKeyInfo('\x1b', ConsoleKey.Escape, false, false, false));
		dropdown.ItemPointerShape = PointerShape.Hand;
		Assert.Equal(new string?[] { "pointer", "crosshair", null }, _driver.Shapes);
	}

	/// <summary>Checks opt-in title buttons and directional resize borders.</summary>
	/// <remarks>Disable resizing before another edge hit and leave the window without crossing its client area.</remarks>
	[Fact]
	public void WindowChromeUsesTheSameZonesAsClicks()
	{
		_window.IsResizable = true;
		_window.IsClosable = true;
		_window.TitleButtonPointerShape = PointerShape.Hand;
		_window.ResizePointersEnabled = true;
		Show(new ButtonControl());
		int right = _window.Left + _window.Width - 1;
		int bottom = _window.Top + _window.Height - 1;
		At(right - 2, _window.Top);
		_window.TitleButtonPointerShape = PointerShape.Wait;
		At(right, _window.Top + 3);
		_window.ResizePointersEnabled = false;
		_window.ResizePointersEnabled = true;
		At(right, bottom);
		At(_window.Left, bottom);
		At(10, bottom);
		At(60, 20);
		_window.IsResizable = false;
		At(right, _window.Top + 3);
		Assert.Equal(new string?[] { "pointer", "wait", "ew-resize", null, "ew-resize", "nwse-resize", "nesw-resize", "ns-resize", null }, _driver.Shapes);
	}

	/// <summary>Checks that the window keeps the resize pointer until release over a control.</summary>
	/// <remarks>Start without a hover event and change the frame setting during the gesture.</remarks>
	[Fact]
	public void FrameDragRetainsItsPointerUntilReleaseOverControl()
	{
		_window.IsResizable = true;
		_window.ResizePointersEnabled = true;
		Show(new ButtonControl { Text = "Go", Width = 10, PointerShape = PointerShape.Hand });
		var edge = new Point(_window.Left + _window.Width - 1, _window.Top + 3);
		var button = new Point(_window.ContentScreenOrigin.X + 2, _window.ContentScreenOrigin.Y);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Pressed], edge);
		_window.ResizePointersEnabled = false;
		Assert.Equal(new[] { "ew-resize" }, _driver.Shapes);
		_system.Input.InjectMouseEvent([MouseFlags.Button1Released], button);
		Assert.Equal(new[] { "ew-resize", "pointer" }, _driver.Shapes);
	}

	/// <summary>Checks that a popup can change the pointer under a stationary mouse.</summary>
	/// <remarks>Change the removed popup again to catch a stale subscription.</remarks>
	[Fact]
	public void PortalPointerStopsUpdatingOnRemoval()
	{
		Show(new ButtonControl());
		var toast = new ToastContent("Saved", NotificationSeverity.Info, ColorRole.Info);
		var dispatcher = _window.EventDispatcher!;
		dispatcher.UpdatePortalPointer(toast, Point.Empty);
		toast.PointerShape = PointerShape.Wait;
		dispatcher.ForgetPortalPointer(toast);
		toast.PointerShape = PointerShape.Hand;
		Assert.Equal(new string?[] { "wait", null }, _driver.Shapes);
	}

	/// <summary>Checks that changing a regional pointer raises one notification with its public name.</summary>
	/// <remarks>Assign the same value again to catch redundant notifications, even when no window is attached.</remarks>
	[Fact]
	public void RegionalPointerNotifiesOncePerChange()
	{
		var tabs = new TabControl();
		var changes = new List<string?>();
		tabs.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
		tabs.HeaderPointerShape = PointerShape.Hand;
		tabs.HeaderPointerShape = PointerShape.Hand;
		Assert.Equal(new[] { nameof(tabs.HeaderPointerShape) }, changes);
	}
}
