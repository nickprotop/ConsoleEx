// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Globalization;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>Small controls light the part that a click would act on, and only that.</summary>
public class HoverPartsTests
{
	private static readonly Color Ink = new(200, 30, 90), Paper = new(20, 60, 30);
	private static readonly Point Nowhere = new(38, 14);

	private ConsoleWindowSystem _system = null!;
	private Window _window = null!;

	private static BaseControl Make(string control) => control switch
	{
		"checkbox" => Build.Checkbox("Quick").Build(),
		"radio" => new RadioControl<int>(new RadioGroup<int>(), 1, "Quick"),
		"dropdown" => Build.Dropdown("Mode:").AddItems("Quick", "Exact", "Loose").SelectedIndex(0).Build(),
		"date" => Build.DatePicker("Date:").WithFormat("yyyy-MM-dd").WithSelectedDate(new DateTime(2027, 1, 14)).Build(),
		"time" => Build.TimePicker("Time:").WithCulture(CultureInfo.InvariantCulture).WithSelectedTime(new TimeSpan(9, 30, 0)).Build(),
		"slider" => new SliderControl { Value = 40 },
		_ => new RangeSliderControl { LowValue = 20, HighValue = 80 },
	};

	private void Show(BaseControl control, string theme = "ModernGray", bool focus = false)
	{
		_system = new ConsoleWindowSystem(new HeadlessConsoleDriver(40, 16), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			ShowTopPanel = false,
			ShowBottomPanel = false
		});
		if (theme != "ModernGray") Assert.True(_system.ThemeStateService.SwitchTheme(theme));
		_window = new WindowBuilder(_system).Frameless().WithSize(40, 16).AtPosition(0, 0).AddControl(control).Build();
		_system.AddWindow(_window);
		Render();
		_window.FocusManager.SetFocus(focus ? control as IFocusableControl : null, FocusReason.Programmatic);
		Render();
	}

	private void Render() => _system.Render.UpdateDisplay();

	private void MoveTo(Point at)
	{
		_system.Input.InjectMouseEvent([MouseFlags.ReportMousePosition], at);
		Render();
	}

	private Cell At(int x, int y = 0) => _window.ContentBuffer!.GetCell(x, y);

	private List<Cell> Row(int y = 0) => Enumerable.Range(0, 38).Select(x => At(x, y)).ToList();

	private int Find(string text, int y = 0) =>
		string.Concat(Row(y).Select(cell => cell.Character.ToString())).IndexOf(text, StringComparison.Ordinal);

	private (int From, int To) Changed(List<Cell> before)
	{
		var now = Row();
		var cells = Enumerable.Range(0, now.Count).Where(x => now[x] != before[x]).ToList();
		return cells.Count == 0 ? (-1, -1) : (cells[0], cells[^1]);
	}

	public static TheoryData<string, string, bool> Everywhere()
	{
		var data = new TheoryData<string, string, bool>();
		foreach (string control in new[] { "checkbox", "radio", "dropdown", "date", "time", "slider", "range" })
			foreach (string theme in new ThemeRegistryStateService().GetAvailableThemeNames())
				foreach (bool focus in new[] { true, false })
					data.Add(control, theme, focus);
		return data;
	}

	[Theory]
	[MemberData(nameof(Everywhere))]
	public void ItLights_CanBeRead_AndGoesOut(string control, string theme, bool focus)
	{
		Show(Make(control), theme, focus);
		var before = Row();
		int x = control switch { "date" => Find("14"), "time" => Find("30"), "slider" or "range" => 10, _ => Find("Quick") };

		MoveTo(new Point(x, 0));
		var (from, to) = Changed(before);
		Assert.True(from >= 0, "nothing lights");
		for (int i = from; i <= to; i++)
		{
			var cell = At(i);
			if (cell == before[i] || cell.Character.Value == ' ') continue;
			if (control is "slider" or "range")
			{
				// Only the thumb changes, not the cell behind it, and by more than a shade.
				Assert.Equal(before[i].Background, cell.Background);
				int apart = Math.Abs(cell.Foreground.R - before[i].Foreground.R) + Math.Abs(cell.Foreground.G - before[i].Foreground.G)
					+ Math.Abs(cell.Foreground.B - before[i].Foreground.B);
				Assert.True(apart >= ControlDefaults.HoverThumbDistance, $"{before[i].Foreground} to {cell.Foreground}");
				Color behind = Color.Blend(cell.Background, _window.BackgroundColor);
				Assert.True(PaletteColors.ContrastRatio(cell.Foreground, behind) >= PaletteColors.GraphicContrast);
				continue;
			}
			Color under = Color.Blend(cell.Background, _window.BackgroundColor), was = Color.Blend(before[i].Background, _window.BackgroundColor);
			Assert.True(PaletteColors.ContrastRatio(under, was) >= ControlDefaults.HoverContrast - 0.05, $"{PaletteColors.ContrastRatio(under, was):F2}");
			Assert.True(PaletteColors.ContrastRatio(Color.Blend(cell.Foreground, under), under) >= PaletteColors.GraphicContrast - 0.05,
				$"'{cell.Character}' {PaletteColors.ContrastRatio(Color.Blend(cell.Foreground, under), under):F2}");
		}

		MoveTo(Nowhere);
		Assert.Equal(before, Row());
	}

	[Fact]
	public void ADatePicker_LightsOnePart()
	{
		Show(Make("date"));
		var before = Row();
		int day = Find("14"), year = Find("2027"), arrow = Find(ControlDefaults.DatePickerDropdownIndicator);
		MoveTo(new Point(day, 0));
		Assert.Equal((day, day + 1), Changed(before));
		MoveTo(new Point(year + 1, 0));
		Assert.Equal((year, year + 3), Changed(before));
		MoveTo(new Point(arrow, 0));
		Assert.Equal(arrow - 1, Changed(before).From);
		MoveTo(new Point(1, 0)); // the prompt: a click there only takes the focus
		Assert.Equal(before, Row());
	}

	[Fact]
	public void ARangeSlider_LightsTheThumbThatAClickWouldMove()
	{
		var slider = new RangeSliderControl { LowValue = 20, HighValue = 80 };
		Show(slider);
		var before = Row();
		var thumbs = Enumerable.Range(0, before.Count).Where(x => before[x].Character.ToString() == "●").ToList();

		MoveTo(new Point(3, 0));
		Assert.Equal((thumbs[0], thumbs[0]), Changed(before));
		MoveTo(new Point(36, 0));
		Assert.Equal((thumbs[1], thumbs[1]), Changed(before));
		MoveTo(new Point(36, 0) with { Y = 3 });
		Assert.Equal(before, Row());
	}

	[Theory]
	[InlineData("checkbox")]
	[InlineData("radio")]
	[InlineData("dropdown")]
	[InlineData("date")]
	[InlineData("time")]
	[InlineData("slider")]
	[InlineData("range")]
	public void DisabledOrSwitchedOff_NothingLights(string name)
	{
		var control = Make(name);
		Show(control);
		control.GetType().GetProperty("HoverEnabled")!.SetValue(control, false);
		Render();
		var before = Row();
		MoveTo(new Point(12, 0));
		Assert.Equal(before, Row());

		control.GetType().GetProperty("HoverEnabled")!.SetValue(control, true);
		MoveTo(new Point(13, 0));
		((IInteractiveControl)control).IsEnabled = false;
		Render();
		((IInteractiveControl)control).IsEnabled = true;
		Render();
		Assert.Equal(before, Row());
	}

	[Fact]
	public void InAnOpenList_WhatEnterPicksStaysStrongest()
	{
		var dropdown = (DropdownControl)Make("dropdown");
		Show(dropdown, focus: true);
		dropdown.IsDropdownOpen = true;
		Render();
		var picked = At(3, 1);
		var normal = At(3, 3);

		MoveTo(new Point(3, 3));
		var lit = At(3, 3);
		Assert.Equal(picked, At(3, 1));
		Assert.NotEqual(normal.Background, lit.Background);
		Assert.NotEqual(picked.Background, lit.Background);
		double Strength(Cell cell) => PaletteColors.ContrastRatio(Color.Blend(cell.Background, _window.BackgroundColor), Color.Blend(normal.Background, _window.BackgroundColor));
		Assert.True(Strength(picked) > Strength(lit));
	}

	[Fact]
	public void InTheCalendar_ADayLights_AndNoDayLeavesNothingLit()
	{
		var picker = (DatePickerControl)Make("date");
		Show(picker, focus: true);
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
		_system.Input.ProcessInput();
		Render();
		int y = Enumerable.Range(1, 13).First(row => Find(" 14 ", row) >= 0);
		int chosen = Find("14", y), other = Find("13", y);
		var normal = At(other, y);

		MoveTo(new Point(other, y));
		Assert.NotEqual(normal.Background, At(other, y).Background);
		Assert.NotEqual(At(chosen, y).Background, At(other, y).Background);

		MoveTo(new Point(other, 2)); // the name of the month
		Assert.Equal(normal, At(other, y));
	}

	[Theory]
	[InlineData("ModernGray")]
	[InlineData("Ocean")]
	[InlineData("Daylight")]
	[InlineData("Contrast")]
	public void TheChosenDayOfTheCalendar_CanBeRead(string theme)
	{
		Show(Make("date"), theme, focus: true);
		_system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false));
		_system.Input.ProcessInput();
		Render();
		int y = Enumerable.Range(1, 13).First(row => Find(" 14 ", row) >= 0);
		var cell = At(Find("14", y), y);
		Color under = Color.Blend(cell.Background, _window.BackgroundColor);
		Assert.True(PaletteColors.ContrastRatio(Color.Blend(cell.Foreground, under), under) >= PaletteColors.TextContrast - 0.05);
	}

	[Fact]
	public void ChosenColorsAreUsed_AndTheBuildersSetThem()
	{
		BaseControl[] controls =
		[
			Build.Checkbox("Quick").WithHoverColors(Ink, Paper).Build(),
			new RadioBuilder<int>(new RadioGroup<int>(), 1, "Quick").WithHoverColors(Ink, Paper).Build(),
			Build.Dropdown("Mode:").AddItems("Quick").WithHoverColors(Ink, Paper).Build(),
			Build.DatePicker("Date:").WithHoverForegroundColor(Ink).WithHoverBackgroundColor(Paper).Build(),
			Build.TimePicker("Time:").WithHoverForegroundColor(Ink).WithHoverBackgroundColor(Paper).Build(),
		];
		foreach (var control in controls)
		{
			Show(control);
			MoveTo(new Point(control is DatePickerControl or TimePickerControl ? 7 : 2, 0));
			Assert.Contains(Row(), cell => cell.Background == Paper && cell.Foreground == Ink);
		}

		var slider = Build.Slider().WithHoverThumbColor(Ink).Build();
		Show(slider);
		MoveTo(new Point(10, 0));
		Assert.Contains(Row(), cell => cell.Foreground == Ink);
		Assert.False(Build.Slider().WithHoverHighlighting(false).Build().HoverEnabled);
	}
}
