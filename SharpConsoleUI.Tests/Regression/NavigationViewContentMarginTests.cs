// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>The space around the header and the content of a <see cref="NavigationView"/>.</summary>
public class NavigationViewContentMarginTests : ControlAuditBase
{
	private readonly ButtonControl _go = new() { Text = "Go", HorizontalAlignment = HorizontalAlignment.Left };

	private NavigationView ShowNavigation(Margin? margin)
	{
		var builder = SharpConsoleUI.Builders.Controls.NavigationView()
			.WithNavWidth(16)
			.WithContentBorder(BorderStyle.Rounded)
			.AddItem("First", subtitle: "Below", content: panel => panel.AddControl(_go))
			.WithAlignment(HorizontalAlignment.Stretch)
			.Fill();
		if (margin is { } m) builder.WithContentMargin(m.Left, m.Top, m.Right, m.Bottom);
		var navigation = builder.Build();
		navigation.PaneDisplayMode = NavigationViewDisplayMode.Expanded;
		Show(navigation, 60, 16);
		return navigation;
	}

	private Point At(string text)
	{
		var screen = Screen();
		int y = Array.FindIndex(screen, line => line.Contains(text));
		return new Point(screen[y].LastIndexOf(text, StringComparison.Ordinal), y);
	}

	private (Point Title, Point Subtitle, Point Box, Point Corner) Places()
	{
		var title = Screen().Select((line, y) => new Point(line.PadRight(60).IndexOf("First", 16, StringComparison.Ordinal), y))
			.First(at => at.X >= 0);
		return (title, At("Below"), At("╭"), At("╯"));
	}

	[Fact]
	public void TheMarginMovesTheHeaderAndTheContentTogether()
	{
		ShowNavigation(null);
		var before = Places();
		ShowNavigation(new Margin(2, 1, 3, 1));
		var after = Places();
		var offset = new Size(2, 1);
		Assert.Equal((before.Title + offset, before.Subtitle + offset, before.Box + offset),
			(after.Title, after.Subtitle, after.Box));
		Assert.Equal(before.Corner - new Size(3, 1), after.Corner);
	}

	[Fact]
	public void WithoutAMargin_NothingMoves()
	{
		var navigation = ShowNavigation(null);
		Assert.Equal(new Margin(0, 0, 0, 0), navigation.ContentMargin);
		var before = Places();
		ShowNavigation(new Margin(0, 0, 0, 0));
		Assert.Equal(before, Places());
	}

	[Fact]
	public void ChangingItLater_LaysOutAgain_AndTellsBindingsOnce()
	{
		var navigation = ShowNavigation(null);
		var before = Places();
		int told = 0;
		navigation.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(NavigationView.ContentMargin)) told++; };
		navigation.ContentMargin = new Margin(1, 0, 0, 0);
		navigation.ContentMargin = new Margin(1, 0, 0, 0);
		Render();
		Assert.Equal(before.Title.X + 1, Places().Title.X);
		Assert.Equal(1, told);
	}

	[Fact]
	public void AButtonInTheContent_IsClickedWhereItIsDrawn()
	{
		ShowNavigation(new Margin(2, 1, 0, 0));
		int clicks = 0;
		_go.Click += (_, _) => clicks++;
		var go = At("Go");
		Click(go.X, go.Y);
		Assert.Equal(1, clicks);
	}
}
