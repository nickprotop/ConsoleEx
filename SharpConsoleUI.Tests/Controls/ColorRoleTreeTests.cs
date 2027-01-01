using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Themes;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

public class ColorRoleTreeTests
{
	// The tree's role accent surfaces through the selected-node foreground
	// (HighlightForegroundColor) and the resolved selection background at render time.

	[Fact]
	public void DefaultRole_HighlightForegroundMatchesLegacy()
	{
		var tree = new TreeControl();
		Assert.Equal(Color.White, tree.HighlightForegroundColor);
	}

	[Fact]
	public void DangerRole_ChangesHighlightForeground()
	{
		var tree = new TreeControl { ColorRole = ColorRole.Danger };
		var plain = new TreeControl();
		Assert.NotEqual(plain.HighlightForegroundColor, tree.HighlightForegroundColor);
	}

	[Fact]
	public void ExplicitWinsOverRole()
	{
		var tree = new TreeControl
		{
			ColorRole = ColorRole.Danger,
			HighlightForegroundColor = Color.Black
		};
		Assert.Equal(Color.Black, tree.HighlightForegroundColor);
	}

	[Fact]
	public void Builder_RoundTripsRoleAndOutline()
	{
		var tree = new TreeControlBuilder()
			.WithColorRole(ColorRole.Success)
			.Outline()
			.Build();
		Assert.Equal(ColorRole.Success, tree.ColorRole);
		Assert.True(tree.Outline);
	}

	[Fact]
	public void Builder_NoRole_LeavesTheSelectionToTheTheme_UnlessToldOtherwise()
	{
		Assert.Null(new TreeControlBuilder().Build().HighlightBackgroundColor);

		var chosen = new TreeControlBuilder().WithHighlightColors(Color.Black, Color.Aqua).Build();
		Assert.Equal((Color.Black, Color.Aqua), (chosen.HighlightForegroundColor, chosen.HighlightBackgroundColor));
	}
}
