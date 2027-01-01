// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------


using System.Drawing;
using System.Reflection;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Layout;
using Xunit;
using Build = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>Every control that has the events says once that the mouse came and once that it left, and when it moves.</summary>
public class MouseEnterLeaveTests
{
	private const int Width = 50, Height = 14;

	public static TheoryData<Type> Controls()
	{
		var data = new TheoryData<Type>();
		foreach (var type in typeof(BaseControl).Assembly.GetExportedTypes()
			.Where(type => type is { IsAbstract: false } && type.IsSubclassOf(typeof(BaseControl)) && typeof(IMouseAwareControl).IsAssignableFrom(type) && !type.IsDefined(typeof(ObsoleteAttribute)))
			.OrderBy(type => type.Name))
			data.Add(type.IsGenericTypeDefinition ? type.MakeGenericType(typeof(int)) : type);
		return data;
	}

	private static ConsoleWindowSystem Show(params IWindowControl[] controls)
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(Width, Height), ConsoleWindowSystemOptions.Create() with
		{ PipedInput = new PipedInputOptions(Enabled: false), ShowTopPanel = false, ShowBottomPanel = false });
		var builder = new WindowBuilder(system).Frameless().WithSize(Width, Height).AtPosition(0, 0);
		foreach (var control in controls) builder = builder.AddControl(control);
		system.AddWindow(builder.Build());
		system.Render.UpdateDisplay();
		system.Render.UpdateDisplay();
		return system;
	}

	private static List<string> Listen(IMouseAwareControl control)
	{
		var said = new List<string>();
		control.MouseEnter += (sender, _) => said.Add(ReferenceEquals(sender, control) ? "enter" : "enter from another");
		control.MouseLeave += (sender, _) => said.Add(ReferenceEquals(sender, control) ? "leave" : "leave from another");
		return said;
	}

	private static void Move(ConsoleWindowSystem system, Point at)
	{
		system.Input.InjectMouseEvent([MouseFlags.ReportMousePosition], at);
		system.Render.UpdateDisplay();
	}

	[Theory]
	[MemberData(nameof(Controls))]
	public void OnceEach(Type type)
	{
		if (PropertyContractTests.Create(type) is not { } control) return;
		switch (control)
		{
			case ButtonControl button: button.Text = "Press me"; break;
			case MarkupControl markup: markup.SetContent(["Some words"]); break;
			case ScrollablePanelControl panel: panel.AddControl(new MarkupControl(["Some words", "and more"])); break;
			case ToolbarControl toolbar: toolbar.AddItem(new ButtonControl { Text = "Press me" }); break;
			case GridControl grid: grid.ColumnDefinitions.Add(GridLength.Star(1)); grid.RowDefinitions.Add(GridLength.Star(1)); grid.Place(new MarkupControl(["Words"]), 0, 0); break;
			case TabControl tabs: tabs.AddTab("First", new MarkupControl(["Words"])); break;
			case StatusBarControl bar: bar.AddLeft("F1", "Help", null); break;
			case ScrollbarControl bar: bar.Maximum = 100; bar.ViewportLength = 10; break;
			case CollapsiblePanel panel: panel.Title = "Title"; break;
		}
		if (type != typeof(ScrollbarControl)) control.Width = 30;
		control.Height = type == typeof(StatusBarControl) ? null : 5;
		var system = Show(control);
		if (control.ActualWidth == 0 || control.ActualHeight == 0) return; // shows nothing on its own
		if (!((IMouseAwareControl)control).WantsMouseEvents) return; // a chart and a surface view leave the mouse to the window until asked
		var said = Listen((IMouseAwareControl)control);
		int moves = 0;
		((IMouseAwareControl)control).MouseMove += (sender, _) => { Assert.Same(control, sender); moves++; };

		for (int y = control.ActualY; y < control.ActualY + Math.Min(3, control.ActualHeight); y++)
			for (int x = control.ActualX; x < control.ActualX + Math.Min(5, control.ActualWidth); x++)
				Move(system, new Point(x, y));
		Move(system, new Point(Width - 1, Height - 1));
		Assert.Equal(["enter", "leave"], said);
		Assert.True(moves > 0, "no move");
	}
}
