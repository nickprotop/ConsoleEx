// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// A portal gets the mouse as one control and hands it to its children. It passed on clicks but no
/// movement, so a button never lit up under the mouse, and after a click it never went out.
/// </summary>
public class PortalHoverTests : ControlAuditBase
{
	private readonly ButtonControl _yes = Item("Yes");
	private readonly ButtonControl _no = Item("No!");
	private readonly ButtonControl _under = Item("Under");
	private DesktopPortal? _portal;

	private static ButtonControl Item(string text) =>
		new() { Text = text, HoverBackgroundColor = Color.Red, HorizontalAlignment = HorizontalAlignment.Left };

	/// <summary>Two buttons in a portal at 10,3, and one in the window in the first row.</summary>
	private void ShowPortal(bool onDesktop, bool capturesInput = true)
	{
		Show(_under);
		var content = new PortalContentContainer { PortalBounds = new Rectangle(10, 3, 20, 4) };
		content.AddChild(_yes);
		content.AddChild(_no);
		if (onDesktop)
			_portal = System.DesktopPortalService.CreatePortal(new DesktopPortalOptions(content, content.PortalBounds,
				DismissOnClickOutside: false, CapturesInput: capturesInput));
		else
			Window.CreatePortal(_under, content);
		Screen();
	}

	private void Move(Point at) => Mouse(at.X, at.Y, MouseFlags.ReportMousePosition);

	private Point At(string label)
	{
		var lines = Driver.CaptureComposed()!.ToLines().ToList();
		int y = lines.FindIndex(line => line.Contains(label));
		return new Point(lines[y].IndexOf(label, StringComparison.Ordinal), y);
	}

	/// <summary>The labels that are lit, rendered without forcing a layout.</summary>
	private string Lit()
	{
		Render();
		return string.Join(" ", new[] { "Under", "Yes", "No!" }.Where(label =>
		{
			var at = At(label);
			return System.ComposedSurface()[at.X, at.Y].Background == Color.Red;
		}));
	}

	private void LetTheClickFlashEnd()
	{
		for (int i = 0; i < 40; i++) System.Animations.Update(TimeSpan.FromMilliseconds(33));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void MovingOverTheButtons_LightsOneAtATime(bool onDesktop)
	{
		ShowPortal(onDesktop);
		Move(At("Yes"));
		Assert.Equal("Yes", Lit());
		Move(At("No!"));
		Assert.Equal("No!", Lit());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void MovingBesideAButtonInItsRow_PutsItOut(bool onDesktop)
	{
		ShowPortal(onDesktop);
		var yes = At("Yes");
		Move(yes);
		Move(yes with { X = yes.X + 14 });
		Assert.Equal("", Lit());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void LeavingThePortal_PutsTheButtonOut(bool onDesktop)
	{
		ShowPortal(onDesktop);
		Move(At("Yes"));
		Move(new Point(38, 11));
		Assert.Equal("", Lit());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AClickedButton_GoesOutWhenTheMouseLeaves(bool onDesktop)
	{
		ShowPortal(onDesktop);
		var yes = At("Yes");
		int clicks = 0;
		_yes.Click += (_, _) => clicks++;
		Move(yes);
		Click(yes.X, yes.Y);
		LetTheClickFlashEnd();
		Assert.Equal(1, clicks);
		Assert.Equal("Yes", Lit());
		Move(new Point(38, 11));
		Assert.Equal("", Lit());
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(true, false)]
	public void MovingFromTheWindowOntoAPortal_PutsTheWindowsButtonOut(bool onDesktop, bool capturesInput)
	{
		ShowPortal(onDesktop, capturesInput);
		if (!onDesktop || !capturesInput)
		{
			Move(At("Under"));
			Assert.Equal("Under", Lit());
		}
		Move(At("Yes"));
		Assert.Equal("Yes", Lit());
	}

	/// <summary>The portal opens while the mouse rests on a button of the window, as a menu does.</summary>
	[Fact]
	public void APortalThatOpensOverTheDesktop_PutsTheWindowsButtonOutWithTheNextMove()
	{
		Show(_under);
		Screen();
		Move(At("Under"));
		var content = new PortalContentContainer { PortalBounds = new Rectangle(10, 3, 20, 4) };
		content.AddChild(_yes);
		content.AddChild(_no);
		System.DesktopPortalService.CreatePortal(new DesktopPortalOptions(content, content.PortalBounds, CapturesInput: true));
		Screen();
		Move(At("No!"));
		Assert.Equal("No!", Lit());
	}

	[Fact]
	public void AButtonCoveredByAPassivePortal_DoesNotLightUp()
	{
		Show(_under);
		Screen();
		var under = At("Under");
		var content = new PortalContentContainer { PortalBounds = new Rectangle(under.X, under.Y, 3, 1) };
		content.AddChild(new MarkupControl(["Hi"]));
		System.DesktopPortalService.CreatePortal(new DesktopPortalOptions(content, content.PortalBounds, CapturesInput: false));
		Move(under with { X = under.X + 4 });
		Assert.Equal(Color.Red, Fill(under.X + 4));
		Move(under);
		Assert.NotEqual(Color.Red, Fill(under.X + 4));
	}

	private Color Fill(int x)
	{
		Render();
		return System.ComposedSurface()[x, 0].Background;
	}

	private static IWindowControl Box(string kind, IWindowControl first, IWindowControl second)
	{
		switch (kind)
		{
			case "panel":
				var panel = new ScrollablePanelControl();
				panel.AddControl(first);
				panel.AddControl(second);
				return panel;
			case "collapsible":
				var collapsible = new CollapsiblePanel();
				collapsible.AddControl(first);
				collapsible.AddControl(second);
				return collapsible;
			case "toolbar in a column":
				var bar = new ToolbarControl();
				bar.AddItem(first);
				bar.AddItem(second);
				return SharpConsoleUI.Builders.Controls.HorizontalGrid().Column(c => c.Width(20).Add(bar)).Build();
			case "tab":
				var tabs = new TabControl();
				tabs.AddTab("Tab", Box("panel", first, second));
				return tabs;
			default:
				return SharpConsoleUI.Builders.Controls.HorizontalGrid()
					.Column(c => c.Width(10).Add(first)).Column(c => c.Width(10).Add(second)).Build();
		}
	}

	/// <summary>Buttons rarely stand in a portal by themselves: they are in a panel or a grid inside it.</summary>
	[Theory]
	[InlineData("panel")]
	[InlineData("collapsible")]
	[InlineData("columns")]
	[InlineData("toolbar in a column")]
	[InlineData("tab")]
	public void ButtonsDeepInsideAPortal_LightUpAndGoOut(string kind)
	{
		Show(_under);
		var content = new PortalContentContainer { PortalBounds = new Rectangle(10, 3, 22, 7) };
		content.AddChild(Box(kind, _yes, _no));
		Window.CreatePortal(_under, content);
		Screen();
		Move(At("Yes"));
		Assert.Equal("Yes", Lit());
		Move(At("No!"));
		Assert.Equal("No!", Lit());
		var no = At("No!");
		Click(no.X, no.Y);
		LetTheClickFlashEnd();
		Move(new Point(38, 11));
		Assert.Equal("", Lit());
	}

	[Fact]
	public void AButtonThatWasRemoved_IsNotToldAnything()
	{
		ShowPortal(onDesktop: false);
		Move(At("Yes"));
		int heard = 0;
		_yes.MouseLeave += (_, _) => heard++;
		((PortalContentContainer)_yes.Container!).RemoveChild(_yes);
		Screen();
		Move(new Point(38, 11));
		Assert.Equal(0, heard);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EveryButtonHearsOneEnterAndOneLeave(bool onDesktop)
	{
		ShowPortal(onDesktop);
		var heard = new List<string>();
		_yes.MouseEnter += (_, _) => heard.Add("yes in");
		_yes.MouseLeave += (_, _) => heard.Add("yes out");
		_no.MouseEnter += (_, _) => heard.Add("no in");
		_no.MouseLeave += (_, _) => heard.Add("no out");
		var yes = At("Yes");
		var no = At("No!");
		Move(yes);
		Move(yes with { X = yes.X + 1 });
		Move(no);
		Move(new Point(38, 11));
		Move(new Point(37, 11));
		Assert.Equal(["yes in", "yes out", "no in", "no out"], heard);
	}
}
