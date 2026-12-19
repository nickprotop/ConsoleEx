// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using Xunit;

namespace SharpConsoleUI.Tests.InputHandling;

/// <summary>
/// <see cref="ConsoleWindowSystem.PreviewMouseEvent"/>: the application sees a mouse event before any
/// window or control does, and may stop it or change it.
/// </summary>
public class PreviewMouseEventTests
{
	private sealed class Fixture
	{
		public HeadlessConsoleDriver Driver { get; }
		public ConsoleWindowSystem System { get; }
		public ButtonControl Button { get; }
		public Window Window { get; }
		public int Clicks;

		public Fixture()
		{
			Driver = new HeadlessConsoleDriver(60, 20);
			System = new ConsoleWindowSystem(Driver, ConsoleWindowSystemOptions.Create() with
			{
				PipedInput = new PipedInputOptions(Enabled: false)
			});
			EventHandler<ConsoleKeyInfo> keys = (_, k) => System.InputStateService.EnqueueKey(k);
			System.Input.RegisterEventHandlers(keys);

			Button = SharpConsoleUI.Builders.Controls.Button("Press me").Build();
			Button.Click += (_, _) => Clicks++;

			Window = new WindowBuilder(System)
				.WithTitle("W")
				.WithSize(40, 10)
				.AddControl(Button)
				.BuildAndShow();

			System.WindowStateService.SetActiveWindow(Window);
			System.Render.UpdateDisplay();
			Window.FocusManager.SetFocus(Button, FocusReason.Programmatic);
		}

		public Point ButtonPoint() => new(
			Window.Left + 1 + Button.ActualX + 2,
			Window.Top + 2 + Button.ActualY);

		public void Click(Point at)
		{
			Driver.SimulateClick(at);
			System.Input.ProcessInput();
			System.Render.UpdateDisplay();
		}
	}

	[Fact]
	public void With_no_handler_a_click_reaches_the_control()
	{
		var f = new Fixture();

		f.Click(f.ButtonPoint());

		Assert.Equal(1, f.Clicks);
	}

	[Fact]
	public void The_handler_sees_every_event_in_screen_coordinates_with_its_gestures()
	{
		var f = new Fixture();
		var seen = new List<(List<MouseFlags> Flags, Point At)>();
		f.System.PreviewMouseEvent += (_, e) => seen.Add((new List<MouseFlags>(e.Flags), e.Position));
		var at = f.ButtonPoint();

		f.Click(at);

		Assert.Equal(2, seen.Count);
		Assert.All(seen, s => Assert.Equal(at, s.At));
		Assert.Contains(MouseFlags.Button1Pressed, seen[0].Flags);
		Assert.Contains(MouseFlags.Button1Released, seen[1].Flags);
		Assert.Contains(seen, s => s.Flags.Contains(MouseFlags.Button1Clicked));
		Assert.Equal(1, f.Clicks);
	}

	[Fact]
	public void A_handled_event_goes_no_further()
	{
		var f = new Fixture();
		f.System.PreviewMouseEvent += (_, e) => e.Handled = true;

		f.Click(f.ButtonPoint());

		Assert.Equal(0, f.Clicks);
	}

	[Fact]
	public void Replaced_flags_are_what_the_rest_of_dispatch_sees()
	{
		var f = new Fixture();
		// Keep the movement, drop the buttons: the press is the application's.
		f.System.PreviewMouseEvent += (_, e) =>
			e.Flags = e.Flags.Where(flag => flag == MouseFlags.ReportMousePosition).ToList();

		f.Click(f.ButtonPoint());

		Assert.Equal(0, f.Clicks);
	}

	[Fact]
	public void A_handler_that_declines_changes_nothing()
	{
		var f = new Fixture();
		var raised = 0;
		f.System.PreviewMouseEvent += (_, _) => raised++;

		f.Click(f.ButtonPoint());

		Assert.Equal(2, raised);
		Assert.Equal(1, f.Clicks);
	}

	[Fact]
	public void Handling_only_presses_elsewhere_leaves_the_control_alone()
	{
		var f = new Fixture();
		var claimed = new Point(0, 0);
		f.System.PreviewMouseEvent += (_, e) => e.Handled = e.Position == claimed;

		f.Click(claimed);
		f.Click(f.ButtonPoint());

		Assert.Equal(1, f.Clicks);
	}
}
