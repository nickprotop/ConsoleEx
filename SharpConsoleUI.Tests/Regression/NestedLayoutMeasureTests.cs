// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Charlie
// Email: linux-charlie@ogmaintelligence.ai
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using Xunit;
using HAlign = SharpConsoleUI.Layout.HorizontalAlignment;
using VAlign = SharpConsoleUI.Layout.VerticalAlignment;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>How often a frame measures controls that are nested in each other.</summary>
/// <remarks>
/// In a collection that runs alone, because every measure in the process adds to
/// <see cref="LayoutNode.MeasureInvocationCount"/>.
/// </remarks>
[Collection("PaintOnlyInvalidation")]
public class NestedLayoutMeasureTests : ControlAuditBase
{
	private static IWindowControl InScrollPanel(IWindowControl child)
	{
		var panel = new ScrollablePanelControl { HorizontalAlignment = HAlign.Stretch, VerticalAlignment = VAlign.Fill };
		panel.AddControl(child);
		return panel;
	}

	private static IWindowControl InGrid(IWindowControl child)
	{
		var grid = new GridControl { HorizontalAlignment = HAlign.Stretch, VerticalAlignment = VAlign.Fill };
		grid.ColumnDefinitions.Add(GridLength.Star());
		grid.RowDefinitions.Add(GridLength.Star());
		grid.Place(child, 0, 0);
		return grid;
	}

	private void Frame(Invalidation work)
	{
		Window.Invalidate(work);
		Render();
	}

	[Fact]
	public void NestingScrollPanelsDoesNotMultiplyTheWork()
	{
		long Measures(int depth, Func<IWindowControl, IWindowControl> wrap, Invalidation work)
		{
			IWindowControl content = new MarkupControl(new List<string> { "x" });
			for (int i = 0; i < depth; i++) content = wrap(content);
			Show(content, 60, 30);
			Frame(Invalidation.Relayout);
			long before = LayoutNode.MeasureInvocationCount;
			Frame(work);
			return LayoutNode.MeasureInvocationCount - before;
		}

		Assert.InRange(Measures(6, InScrollPanel, Invalidation.Relayout), 0, 200);
		Assert.InRange(Measures(6, InScrollPanel, Invalidation.Repaint), 0, 100);
		Assert.InRange(Measures(6, InGrid, Invalidation.Relayout), 0, 200);
	}
}
