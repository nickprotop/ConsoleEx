// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Globalization;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Logging;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Popups that outlive their control, clicks that land beside what is drawn, controls that answer while
/// disabled. Found by using every control in the same way.
/// </summary>
public class ControlUseTests : ControlAuditBase
{
	private const string Thumb = "●";

	/// <summary>In a panel that is filled before there is a window, as the builders do.</summary>
	private ScrollablePanelControl ShowInPanel(params IWindowControl[] controls)
	{
		var panel = Build.ScrollablePanel().Build();
		foreach (var control in controls) panel.AddControl(control);
		Show(panel, height: 20);
		Focus(controls[0]);
		return panel;
	}

	private void Focus(IWindowControl control)
	{
		Window.FocusManager.SetFocus((IFocusableControl)control, FocusReason.Keyboard);
		Render();
	}

	private bool Shows(string text) => Screen().Any(line => line.Contains(text));

	#region Popups

	public static TheoryData<string, string> WaysToLose()
	{
		var data = new TheoryData<string, string>();
		foreach (string popup in new[] { "list", "calendar" })
			foreach (string way in new[] { "disabled", "hidden", "removed", "parent hidden", "left" })
				data.Add(popup, way);
		return data;
	}

	[Theory]
	[MemberData(nameof(WaysToLose))]
	public void APopupCloses_WhenItsControlCanNoLongerBeUsed(string popup, string way)
	{
		BaseControl control = popup == "list"
			? Build.Dropdown("Mode:").AddItems("Alpha", "Inside").SelectedIndex(0).Build()
			: Build.DatePicker("Date:").WithSelectedDate(new DateTime(2027, 1, 4)).Build();
		string inside = popup == "list" ? "Inside" : "Today";
		var other = Build.Button("Other").Build();
		var panel = ShowInPanel(control, other);
		Key(ConsoleKey.Enter, '\r');
		Render();
		Assert.True(Shows(inside), "the popup never opened");

		switch (way)
		{
			case "disabled": ((IInteractiveControl)control).IsEnabled = false; break;
			case "hidden": control.Visible = false; break;
			case "removed": panel.RemoveControl(control); break;
			case "parent hidden": panel.Visible = false; break;
			case "left": Focus(other); break;
		}
		Render();

		Assert.False(Shows(inside));
		Assert.Empty(Window.PopupOwners);
	}

	[Fact]
	public void ADropdownOpens_HoweverDeepItIs()
	{
		var dropdown = Build.Dropdown("Mode:").AddItems("Alpha", "Inside").SelectedIndex(0).Build();
		IWindowControl content = dropdown;
		for (int i = 0; i < 15; i++)
		{
			var panel = new CollapsiblePanel { Collapsible = false };
			panel.AddControl(content);
			content = panel;
		}
		Show(content, height: 30);
		Focus(dropdown);

		Key(ConsoleKey.Enter, '\r');
		Render();

		Assert.True(Shows("Inside"));
	}

	private DropdownControl ShowDropdownWithDisabledItem()
	{
		var dropdown = Build.Dropdown("Mode:").Build();
		dropdown.AddItem(new DropdownItem("one"));
		dropdown.AddItem(new DropdownItem("two") { IsEnabled = false });
		dropdown.AddItem(new DropdownItem("three"));
		dropdown.SelectedIndex = 0;
		ShowInPanel(dropdown);
		Key(ConsoleKey.Enter, '\r');
		Render();
		return dropdown;
	}

	[Fact]
	public void TheKeysSkipADisabledItem()
	{
		var dropdown = ShowDropdownWithDisabledItem();
		Key(ConsoleKey.DownArrow);
		Key(ConsoleKey.Enter, '\r');
		Assert.Equal(2, dropdown.SelectedIndex);
	}

	[Fact]
	public void AClickDoesNotPickADisabledItem()
	{
		var dropdown = ShowDropdownWithDisabledItem();
		int row = Array.FindIndex(Screen(), line => line.Contains("two"));
		Mouse(3, row, MouseFlags.ReportMousePosition);
		Click(3, row);
		Assert.Equal(0, dropdown.SelectedIndex);
		Assert.True(dropdown.IsDropdownOpen);

		Mouse(3, row + 1, MouseFlags.ReportMousePosition);
		Click(3, row + 1);
		Assert.Equal(2, dropdown.SelectedIndex);
	}

	#endregion

	#region Dates and times

	[Theory]
	[InlineData("2027-01-03", ConsoleKey.UpArrow, "2026-12-27")]
	[InlineData("2027-01-28", ConsoleKey.DownArrow, "2027-02-04")]
	[InlineData("2027-01-01", ConsoleKey.LeftArrow, "2026-12-31")]
	[InlineData("2027-02-28", ConsoleKey.RightArrow, "2027-03-01")]
	[InlineData("2027-01-13", ConsoleKey.UpArrow, "2027-01-06")]
	public void TheCalendarMovesByAWeekOrADay_AcrossMonths(string from, ConsoleKey key, string expected)
	{
		var picker = Build.DatePicker("Date:").WithSelectedDate(DateTime.Parse(from, CultureInfo.InvariantCulture)).Build();
		ShowInPanel(picker);
		Key(ConsoleKey.Enter, '\r');
		Key(key);
		Key(ConsoleKey.Enter, '\r');
		Assert.Equal(expected, picker.SelectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
	}

	[Fact]
	public void PickingADay_KeepsTheTime()
	{
		var picker = Build.DatePicker("Date:").WithFormat("yyyy-MM-dd").WithSelectedDate(new DateTime(2027, 1, 3, 14, 30, 0)).Build();
		ShowInPanel(picker);
		Key(ConsoleKey.Enter, '\r');
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.Enter, '\r');
		Assert.Equal(new DateTime(2027, 1, 4, 14, 30, 0), picker.SelectedDate);

		Key(ConsoleKey.RightArrow);
		Type("05");
		Assert.Equal(new DateTime(2027, 5, 4, 14, 30, 0), picker.SelectedDate);
	}

	[Fact]
	public void TheFirstAllowedDay_CanBePicked_WhenTheLimitCarriesATime()
	{
		var picker = Build.DatePicker("Date:").WithSelectedDate(new DateTime(2027, 1, 11)).Build();
		picker.MinDate = new DateTime(2027, 1, 10, 9, 0, 0);
		ShowInPanel(picker);
		Key(ConsoleKey.Enter, '\r');
		Key(ConsoleKey.LeftArrow);
		Key(ConsoleKey.Enter, '\r');
		Assert.Equal(picker.MinDate, picker.SelectedDate);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AHalfTypedNumber_IsForgottenWhenTheControlIsLeft(bool date)
	{
		BaseControl control = date
			? Build.DatePicker("D").WithFormat("yyyy-MM-dd").WithSelectedDate(new DateTime(2027, 1, 4)).Build()
			: Build.TimePicker("T").WithCulture(CultureInfo.InvariantCulture).WithSelectedTime(new TimeSpan(9, 30, 0)).Build();
		var other = Build.Button("Other").Build();
		ShowInPanel(control, other);
		if (date) Key(ConsoleKey.RightArrow);
		Type("1");
		Focus(other);
		Focus(control);
		Type("2");

		Assert.NotEqual(12, control is DatePickerControl d ? d.SelectedDate!.Value.Month : ((TimePickerControl)control).SelectedTime!.Value.Hours);
	}

	#endregion

	#region Mouse

	[Fact]
	public void AVerticalSlider_GoesToTheRowThatIsClicked()
	{
		for (int row = 1; row <= 10; row++)
		{
			var slider = new SliderControl { MinValue = 0, MaxValue = 100, Step = 1, Value = 20, Orientation = SliderOrientation.Vertical, Height = 12 };
			Show(slider, height: 14);
			int thumb = Array.FindIndex(Screen(), line => line.Contains(Thumb));
			if (Math.Abs(row - thumb) == 1) continue; // beside the thumb takes hold of it where it is
			Click(0, row);
			Assert.Equal(row, Array.FindIndex(Screen(), line => line.Contains(Thumb)));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ARangeSlider_PutsTheThumbUnderTheMouse(bool labels)
	{
		for (int column = labels ? 6 : 4; column < 32; column++)
		{
			var slider = new RangeSliderControl { MinValue = 0, MaxValue = 1000, Step = 1, ShowMinMaxLabels = labels };
			Show(slider);
			string before = Screen()[0];
			if (Math.Abs(column - before.IndexOf(Thumb, StringComparison.Ordinal)) < 3 || Math.Abs(column - before.LastIndexOf(Thumb, StringComparison.Ordinal)) < 3) continue;
			Click(column, 0);
			Assert.Equal(Thumb, Screen()[0].Substring(column, 1));
		}
	}

	[Fact]
	public void AChartPutsItsCrosshairAway_WhenTheMouseLeavesOrItIsDisabled()
	{
		var chart = Build.Chart().Interactive().Build();
		chart.AddSeries("a", Color.Cyan1).SetValues([3, 8, 5, 9, 2, 7]);
		chart.Height = 9;
		var panel = Build.ScrollablePanel().Build();
		panel.AddControl(chart);
		Show(panel, height: 16);
		var before = Screen();
		var (_, _, x, y) = chart.PointPositionsForTest()[1];

		Mouse(x, y, MouseFlags.ReportMousePosition);
		Assert.NotEqual(before, Screen());
		Mouse(2, 14, MouseFlags.ReportMousePosition);
		Assert.Equal(before, Screen());

		Mouse(x, y, MouseFlags.ReportMousePosition);
		chart.IsEnabled = false;
		Assert.Equal(before, Screen());
	}

	#endregion

	#region Disabled

	[Fact]
	public void ADisabledTable_DoesNotSelect()
	{
		var table = Build.Table().AddColumn("Name").AddRow("Ada").AddRow("Bob").Interactive().Build();
		table.IsEnabled = false;
		Show(table);
		int selected = table.SelectedRowIndex;
		Click(2, 4);
		Assert.Equal(selected, table.SelectedRowIndex);
	}

	[Fact]
	public void DisabledTabs_DoNotSwitch()
	{
		var tabs = Build.TabControl().AddTab("One", Build.Label("first")).AddTab("Two", Build.Label("second")).WithHeight(6).Build();
		tabs.IsEnabled = false;
		Show(tabs);
		Click(7, 0);
		Assert.Equal(0, tabs.ActiveTabIndex);
		Assert.False(tabs.CanReceiveFocus);

		tabs.IsEnabled = true;
		Click(7, 0);
		Assert.Equal(1, tabs.ActiveTabIndex);
	}

	[Fact]
	public void ADisabledNavigationView_DoesNotOpenItsMenu()
	{
		var view = new NavigationView { Height = 9, PaneDisplayMode = NavigationViewDisplayMode.Compact, AnimateTransitions = false, IsEnabled = false };
		view.AddItem("Mail", "M");
		Show(view);
		view.OpenNavigationPortal();
		Assert.Empty(Window.PopupOwners);

		view.IsEnabled = true;
		view.OpenNavigationPortal();
		Assert.Single(Window.PopupOwners);
		view.IsEnabled = false;
		Render();
		Assert.Empty(Window.PopupOwners);
	}

	#endregion

	#region Log viewer and colors

	private static LogService LogWithOneEntry()
	{
		var service = new LogService();
		service.LogError("boom", null, "Test");
		return service;
	}

	[Fact]
	public void Delete_ClearsTheLog_AlsoAfterAClickOnARow()
	{
		var service = LogWithOneEntry();
		Show(new LogViewerControl(service) { Height = 10 }, width: 60, height: 14);
		Click(5, 4);
		Assert.IsType<TableControl>(Window.FocusManager.FocusedControl);

		Key(ConsoleKey.Delete);

		Assert.Empty(service.GetRecentLogs(5));
	}

	[Fact]
	public void Delete_WhileTypingAFilter_LeavesTheLogAlone()
	{
		var service = LogWithOneEntry();
		Show(new LogViewerControl(service) { Height = 10 }, width: 60, height: 14);
		Click(5, 4);
		Type("/");
		Key(ConsoleKey.Delete);
		Assert.Single(service.GetRecentLogs(5));
	}

	[Fact]
	public void ADisabledLogViewer_AnswersNothing()
	{
		var service = LogWithOneEntry();
		Show(new LogViewerControl(service) { Height = 10, IsEnabled = false }, width: 60, height: 14);
		Click(5, 4);
		Key(ConsoleKey.Delete);
		Assert.Single(service.GetRecentLogs(5));
		Assert.Null(Window.FocusManager.FocusedControl as TableControl);
	}

	public static TheoryData<Type> ControlsWithABackground() => [typeof(SliderControl), typeof(RangeSliderControl), typeof(ProgressBarControl)];

	[Theory]
	[MemberData(nameof(ControlsWithABackground))]
	public void TheBackgroundColor_IsBehindTheWholeControl_AndNotItsMargin(Type type)
	{
		var wanted = new Color(200, 30, 90);
		var control = (BaseControl)Activator.CreateInstance(type)!;
		type.GetProperty("BackgroundColor")!.SetValue(control, wanted);
		control.Margin = new Margin(2, 0, 0, 0);
		Show(control);

		string code = $"48;2;{wanted.R};{wanted.G};{wanted.B}";
		var screen = Driver.CaptureComposed()!;
		Assert.DoesNotContain(code, screen.GetBack(1, 0).AnsiEscape);
		Assert.Contains(code, screen.GetBack(2, 0).AnsiEscape);
		Assert.Contains(code, screen.GetBack(20, 0).AnsiEscape);
	}

	#endregion
}
