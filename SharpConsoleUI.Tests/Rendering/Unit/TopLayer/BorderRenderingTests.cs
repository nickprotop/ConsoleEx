// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Surfaces;
using SharpConsoleUI.Tests.Infrastructure;
using Spectre.Console;
using Xunit;

namespace SharpConsoleUI.Tests.Rendering.Unit.TopLayer;

/// <summary>
/// Tests for border rendering via the full rendering pipeline.
/// Borders are rendered at the system level, so these tests use system.Render.UpdateDisplay()
/// and validate via diagnostics snapshots.
/// </summary>
public class BorderRenderingTests
{
	[Fact]
	public void Border_DoubleLine_RendersCorrectCorners()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 30,
			Height = 10,
			Title = "Test",
			BorderStyle = BorderStyle.DoubleLine,
			IsResizable = false  // Disable resize handle to see corner character
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);
		// DoubleLine borders only show as double when window is active
		system.WindowStateService.SetActiveWindow(window);

		// Act - Full system render (includes borders)
		system.Render.UpdateDisplay();

		// Assert - Check border characters in snapshot
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Double line border corners
		Assert.Equal(new Rune('╔'), snapshot.GetBack(5, 5).Character);  // Top-left
		Assert.Equal(new Rune('╗'), snapshot.GetBack(34, 5).Character); // Top-right
		Assert.Equal(new Rune('╚'), snapshot.GetBack(5, 14).Character); // Bottom-left
		Assert.Equal(new Rune('╝'), snapshot.GetBack(34, 14).Character); // Bottom-right
	}

	[Fact]
	public void Border_Single_RendersCorrectCorners()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 10,
			Top = 10,
			Width = 25,
			Height = 8,
			BorderStyle = BorderStyle.Single,
			IsResizable = false  // Disable resize handle to see corner character
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Single line border corners
		Assert.Equal(new Rune('┌'), snapshot.GetBack(10, 10).Character);  // Top-left
		Assert.Equal(new Rune('┐'), snapshot.GetBack(34, 10).Character); // Top-right
		Assert.Equal(new Rune('└'), snapshot.GetBack(10, 17).Character); // Bottom-left
		Assert.Equal(new Rune('┘'), snapshot.GetBack(34, 17).Character); // Bottom-right
	}

	[Fact]
	public void Border_HorizontalEdges_RenderCorrectly()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 20,
			Height = 10,
			BorderStyle = BorderStyle.DoubleLine,
			IsResizable = false
		};
		window.AddControl(new MarkupControl(new List<string> { "Test" }));
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Bottom border is always pure: corner + horizontalBorder*(width-2) + corner
		// Window spans x=5 to x=24 (width 20), so bottom border from x=6 to x=23
		for (int x = 6; x < 24; x++)
		{
			Assert.Equal(new Rune('═'), snapshot.GetBack(x, 14).Character); // Bottom edge
		}

		// Top border has format: corner + padding + title + padding + buttons + corner
		// We check the corners and that some horizontal borders exist
		Assert.Equal(new Rune('╔'), snapshot.GetBack(5, 5).Character);  // Top-left corner
		Assert.Equal(new Rune('╗'), snapshot.GetBack(24, 5).Character); // Top-right corner

		// Top border contains mixture of '═' (border), '[', ']', '_', '+', 'X' (buttons)
		// Just verify it's not all spaces and has expected characters
		bool hasHorizontalBorder = false;
		bool hasButtons = false;
		for (int x = 6; x < 24; x++)
		{
			var c = snapshot.GetBack(x, 5).Character;
			if (c == new Rune('═')) hasHorizontalBorder = true;
			if (c == new Rune('[') || c == new Rune(']') || c == new Rune('_') || c == new Rune('+') || c == new Rune('X')) hasButtons = true;
		}
		Assert.True(hasHorizontalBorder, "Top border should contain horizontal border characters");
		Assert.True(hasButtons, "Top border should contain control buttons");
	}

	[Fact]
	public void Border_VerticalEdges_RenderCorrectly()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 20,
			Height = 10,
			BorderStyle = BorderStyle.DoubleLine,
			IsResizable = false
		};
		window.AddControl(new MarkupControl(new List<string> { "Test" }));
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Check vertical border characters (excluding corners)
		for (int y = 6; y < 14; y++)
		{
			Assert.Equal(new Rune('║'), snapshot.GetBack(5, y).Character);  // Left edge
			Assert.Equal(new Rune('║'), snapshot.GetBack(24, y).Character); // Right edge
		}
	}

	[Fact]
	public void Border_WithTitle_IncludesTitleInBorder()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 40,
			Height = 15,
			Title = "My Window",
			BorderStyle = BorderStyle.DoubleLine
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Title should appear in the top border area
		// Check for title characters (they appear after the left corner and border prefix)
		bool foundTitle = false;
		for (int x = 6; x < 44; x++)
		{
			var cell = snapshot.GetBack(x, 5);
			if (cell.Character == new Rune('M') || cell.Character == new Rune('y') || cell.Character == new Rune('W'))
			{
				foundTitle = true;
				break;
			}
		}
		Assert.True(foundTitle, "Title should be present in border");
	}

	[Fact]
	public void Border_ActiveWindow_UsesActiveBorderColors()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 30,
			Height = 10,
			BorderStyle = BorderStyle.Single
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Border should be present (active border color is theme-dependent)
		var topLeft = snapshot.GetBack(5, 5);
		Assert.Equal(new Rune('┌'), topLeft.Character);
		// Color will be the active border color from theme (encoded in ANSI)
		Assert.NotEmpty(topLeft.AnsiEscape);
	}

	[Fact]
	public void Border_InactiveWindow_UsesInactiveBorderColors()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window1 = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 30,
			Height = 10,
			BorderStyle = BorderStyle.Single
		};
		var window2 = new Window(system)
		{
			Left = 40,
			Top = 5,
			Width = 30,
			Height = 10,
			BorderStyle = BorderStyle.Single
		};
		window1.AddControl(new MarkupControl(new List<string> { "Window 1" }));
		window2.AddControl(new MarkupControl(new List<string> { "Window 2" }));
		system.WindowStateService.AddWindow(window1);
		system.WindowStateService.AddWindow(window2);

		// Activate window2, making window1 inactive
		system.WindowStateService.SetActiveWindow(window2);

		// Act
		system.Render.UpdateDisplay();

		// Assert - Check that window1 border is rendered
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		var window1TopLeft = snapshot.GetBack(5, 5);
		Assert.Equal(new Rune('┌'), window1TopLeft.Character);
		// Inactive window should still have a border (with ANSI color)
		Assert.NotEmpty(window1TopLeft.AnsiEscape);
	}

	[Fact]
	public void Border_Rounded_RendersRoundedCorners()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 25,
			Height = 10,
			BorderStyle = BorderStyle.Rounded,
			IsResizable = false
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Rounded corners
		Assert.Equal(new Rune('╭'), snapshot.GetBack(5, 5).Character);  // Top-left
		Assert.Equal(new Rune('╮'), snapshot.GetBack(29, 5).Character); // Top-right
		Assert.Equal(new Rune('╰'), snapshot.GetBack(5, 14).Character); // Bottom-left
		Assert.Equal(new Rune('╯'), snapshot.GetBack(29, 14).Character); // Bottom-right
	}

	[Fact]
	public void Border_MultipleWindows_EachHasOwnBorderStyle()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window1 = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 20,
			Height = 10,
			Title = "Single Border",
			BorderStyle = BorderStyle.Single,
			IsResizable = false
		};
		var window2 = new Window(system)
		{
			Left = 30,
			Top = 5,
			Width = 20,
			Height = 10,
			Title = "Double Border",
			BorderStyle = BorderStyle.DoubleLine,
			IsResizable = false
		};
		var window3 = new Window(system)
		{
			Left = 55,
			Top = 5,
			Width = 20,
			Height = 10,
			Title = "Rounded Border",
			BorderStyle = BorderStyle.Rounded,
			IsResizable = false
		};
		window1.AddControl(new MarkupControl(new List<string> { "Window 1" }));
		window2.AddControl(new MarkupControl(new List<string> { "Window 2" }));
		window3.AddControl(new MarkupControl(new List<string> { "Window 3" }));
		system.WindowStateService.AddWindow(window1);
		system.WindowStateService.AddWindow(window2);
		system.WindowStateService.AddWindow(window3);
		// Activate window2 to see its double-line border
		system.WindowStateService.SetActiveWindow(window2);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Window 1 should have single line border
		Assert.Equal(new Rune('┌'), snapshot.GetBack(5, 5).Character);

		// Window 2 should have double line border
		Assert.Equal(new Rune('╔'), snapshot.GetBack(30, 5).Character);

		// Window 3 should have rounded border
		Assert.Equal(new Rune('╭'), snapshot.GetBack(55, 5).Character);
	}

	[Fact]
	public void Border_WindowWithControlButtons_RendersButtonsInBorder()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 40,
			Height = 15,
			Title = "Window",
			BorderStyle = BorderStyle.DoubleLine
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Control buttons ([_][+][X]) should be in the top border area
		// Check for the presence of these characters near the top-right
		bool foundButtons = false;
		for (int x = 35; x < 44; x++)
		{
			var cell = snapshot.GetBack(x, 5);
			if (cell.Character == new Rune('[') || cell.Character == new Rune('_') ||
				cell.Character == new Rune('+') || cell.Character == new Rune('X') || cell.Character == new Rune(']'))
			{
				foundButtons = true;
				break;
			}
		}
		Assert.True(foundButtons, "Control buttons should be present in border");
	}

	/// <summary>Checks that changing the border style alone never selects compact buttons.</summary>
	/// <remarks>Leave the new option unset to exercise existing applications on upgrade.</remarks>
	/// <param name="style">The visible frame whose default buttons should remain bracketed.</param>
	[Theory]
	[InlineData(BorderStyle.Single)]
	[InlineData(BorderStyle.DoubleLine)]
	[InlineData(BorderStyle.Rounded)]
	public void Border_ControlButtons_KeepDefaultAppearance(BorderStyle style)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system) { Width = 40, Height = 8, BorderStyle = style };
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);

		Assert.False(window.UseCompactCaptionButtons);
		var buttons = RenderCaption(system, window, "[_][+][X]");
		Assert.Equal(Color.Yellow, buttons.Minimize);
		Assert.Equal(Color.Yellow, buttons.Maximize);
		Assert.Equal(Color.Red, buttons.Close);
		window.State = WindowState.Maximized;
		RenderCaption(system, window, "[_][-][X]");
	}

	/// <summary>Checks the active, inactive and maximized states of an opted-in rounded window.</summary>
	/// <remarks>Change focus and window state on the same instance to exercise cached borders.</remarks>
	[Fact]
	public void Border_CompactButtons_FollowFocusAndWindowState()
	{
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new WindowBuilder(system)
			.WithSize(40, 8)
			.AtPosition(0, 0)
			.WithBorderStyle(BorderStyle.Rounded)
			.WithCompactCaptionButtons()
			.BuildAndShow();
		window.ActiveTitleForegroundColor = new Color(65, 160, 200);
		system.WindowStateService.SetActiveWindow(window);

		var active = RenderCaption(system, window, " −  □  × ");
		Assert.Equal(window.ActiveTitleForegroundColor, active.Minimize);
		Assert.Equal(window.ActiveTitleForegroundColor, active.Maximize);
		Assert.Equal(PaletteColors.EnsureContrastRatio(system.Theme.DangerColor!.Value, window.BackgroundColor), active.Close);

		var other = new Window(system) { Top = 10, Width = 30, Height = 6 };
		system.WindowStateService.AddWindow(other);
		system.WindowStateService.SetActiveWindow(other);
		var inactive = RenderCaption(system, window, " −  □  × ");
		var dim = window.InactiveBorderForegroundColor;
		Assert.Equal((dim, dim, dim), inactive);

		system.WindowStateService.SetActiveWindow(window);
		window.State = WindowState.Maximized;
		Assert.Equal(active, RenderCaption(system, window, " −  ▣  × "));
		window.State = WindowState.Normal;
		Assert.Equal(active, RenderCaption(system, window, " −  □  × "));
	}

	/// <summary>Checks that a live opt-in repaints the caption, survives a new border, and can be reversed.</summary>
	/// <remarks>Keep the size and focus fixed so only the option or border can invalidate the cache.</remarks>
	[Theory]
	[InlineData(BorderStyle.DoubleLine)]
	[InlineData(BorderStyle.Single)]
	[InlineData(BorderStyle.Rounded)]
	public void Border_CompactButtons_NeedOnlyTheOptIn(BorderStyle style)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system) { Width = 40, Height = 8, BorderStyle = style };
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);
		var defaults = RenderCaption(system, window, "[_][+][X]");
		window.UseCompactCaptionButtons = true;
		var compact = RenderCaption(system, window, " −  □  × ");
		window.BorderStyle = BorderStyle.Rounded;
		Assert.Equal(compact, RenderCaption(system, window, " −  □  × "));
		window.BorderStyle = style;
		RenderCaption(system, window, " −  □  × ");
		window.UseCompactCaptionButtons = false;
		Assert.Equal(defaults, RenderCaption(system, window, "[_][+][X]"));
	}

	/// <summary>Checks the restore symbol when maximizing does not resize the window.</summary>
	/// <remarks>Start with the exact desktop bounds so the resize path cannot refresh the caption.</remarks>
	[Fact]
	public void Border_CompactButtons_RefreshRestoreSymbolWithoutResize()
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(40, 8);
		var window = new Window(system)
		{
			Left = 0, Top = 0, Width = 40, Height = 8,
			BorderStyle = BorderStyle.Rounded,
			UseCompactCaptionButtons = true
		};
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);
		RenderCaption(system, window, " −  □  × ");
		window.State = WindowState.Maximized;
		RenderCaption(system, window, " −  ▣  × ");
		window.State = WindowState.Normal;
		RenderCaption(system, window, " −  □  × ");
	}

	/// <summary>Checks that compact buttons keep the terminal foreground in a colour-free frame.</summary>
	/// <remarks>Compare the symbol cells themselves because padding can have a different foreground.</remarks>
	[Fact]
	public void Border_CompactButtons_PreserveTerminalTransparency()
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(options => options with
		{
			TerminalTransparencyMode = TerminalTransparencyMode.PreserveTerminalTransparency
		});
		var window = new Window(system) { Width = 40, Height = 8, BorderStyle = BorderStyle.Rounded };
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);
		var defaults = RenderCaption(system, window, "[_][+][X]");
		window.UseCompactCaptionButtons = true;
		Assert.Equal(defaults, RenderCaption(system, window, " −  □  × "));
	}

	/// <summary>Checks that the close symbol can be seen in every theme, and keeps the theme's color where it already can.</summary>
	[Fact]
	public void Border_CompactCloseButton_IsVisibleInEveryTheme()
	{
		var names = TestWindowSystemBuilder.CreateTestSystem().ThemeRegistryService.GetAvailableThemeNames();
		Assert.NotEmpty(names);
		foreach (var name in names)
		{
			var system = TestWindowSystemBuilder.CreateTestSystem();
			Assert.True(system.ThemeStateService.SwitchTheme(name));
			var window = new Window(system)
			{
				Width = 40, Height = 8, BorderStyle = BorderStyle.Rounded, UseCompactCaptionButtons = true
			};
			system.WindowStateService.AddWindow(window);
			system.WindowStateService.SetActiveWindow(window);

			var close = RenderCaption(system, window, " −  □  × ").Close;
			var danger = system.Theme.DangerColor;
			var surface = window.BackgroundColor;

			Assert.True(PaletteColors.ContrastRatio(close, surface) >= PaletteColors.GraphicContrast,
				$"{name}: the close symbol {close} can't be seen on {surface}");
			if (danger is { } color && PaletteColors.ContrastRatio(color, surface) >= PaletteColors.GraphicContrast)
				Assert.Equal(color, close);
		}
	}

	private static (Color Minimize, Color Maximize, Color Close) RenderCaption(
		ConsoleWindowSystem system, Window window, string expected)
	{
		system.Render.UpdateDisplay();
		var frame = system.ComposedSurface();
		int start = window.Left + window.Width - 1 - expected.Length;
		int y = window.Top;
		for (int i = 0; i < expected.Length; i++)
			Assert.Equal(new Rune(expected[i]), frame[start + i, y].Character);
		return (frame[start + 1, y].Foreground, frame[start + 4, y].Foreground, frame[start + 7, y].Foreground);
	}

	[Fact]
	public void Border_OverlappingWindows_TopWindowBorderOccludesBottom()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();

		// Window 1: 10,10 -> 29,19 (background window with single border)
		var window1 = new Window(system)
		{
			Left = 10,
			Top = 10,
			Width = 20,
			Height = 10,
			BorderStyle = BorderStyle.Single
		};
		window1.AddControl(new MarkupControl(new List<string> { "Back" }));

		// Window 2: 15,12 -> 34,21 (overlaps window1, double border)
		var window2 = new Window(system)
		{
			Left = 15,
			Top = 12,
			Width = 20,
			Height = 10,
			BorderStyle = BorderStyle.DoubleLine
		};
		window2.AddControl(new MarkupControl(new List<string> { "Front" }));

		system.WindowStateService.AddWindow(window1);
		system.WindowStateService.AddWindow(window2);
		system.WindowStateService.SetActiveWindow(window2); // Make window2 active for double-line border

		// Act - window2 should be on top
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Check window2's LEFT BORDER at x=15 (overlaps with window1 content area)
		// This is a reliable position - window2's border always renders here
		var window2LeftBorder = snapshot.GetBack(15, 15); // Left border of window2

		// Window2 has double-line border (active), so left border should be '║'
		Assert.Equal(new Rune('║'), window2LeftBorder.Character);

		// Check window1's right border at x=29 (should be visible where window2 doesn't cover)
		// This position is NOT covered by window2
		var window1RightBorder = snapshot.GetBack(29, 11);
		Assert.Equal(new Rune('│'), window1RightBorder.Character); // Window1's single-line right border
	}

	[Fact]
	public void Border_BringToFront_ChangesZOrderAndBorderOcclusion()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();

		var window1 = new Window(system)
		{
			Left = 10,
			Top = 10,
			Width = 20,
			Height = 10,
			BorderStyle = BorderStyle.Single
		};
		window1.AddControl(new MarkupControl(new List<string> { "Win1" }));

		var window2 = new Window(system)
		{
			Left = 15,
			Top = 12,
			Width = 20,
			Height = 10,
			BorderStyle = BorderStyle.DoubleLine
		};
		window2.AddControl(new MarkupControl(new List<string> { "Win2" }));

		system.WindowStateService.AddWindow(window1);
		system.WindowStateService.AddWindow(window2);
		system.WindowStateService.SetActiveWindow(window2); // Make window2 active for double-line

		// Initially window2 is on top
		system.Render.UpdateDisplay();
		var snapshot1 = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot1);

		// Check window2's LEFT border at x=15, y=15 (overlaps window1)
		var beforeChar = snapshot1.GetBack(15, 15).Character;
		Assert.Equal(new Rune('║'), beforeChar); // Window2's double-line left border

		// Act - Bring window1 to front
		system.WindowStateService.BringToFront(window1);
		system.Render.UpdateDisplay();

		// Assert
		var snapshot2 = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot2);

		// Now position (15, 15) should show window1's content or right border
		// Window1's right border is at x=29, so x=15 is in window1's content area
		var afterChar = snapshot2.GetBack(15, 15).Character;

		// Should NOT be window2's double border anymore
		Assert.NotEqual(new Rune('║'), afterChar);
		Assert.NotEqual(new Rune('═'), afterChar);
	}

	[Fact]
	public void Border_SendToBack_ChangesZOrderAndBorderOcclusion()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();

		var window1 = new Window(system)
		{
			Left = 10,
			Top = 10,
			Width = 25,
			Height = 12,
			Title = "Window 1",
			BorderStyle = BorderStyle.Rounded
		};
		window1.AddControl(new MarkupControl(new List<string> { "Content 1" }));

		var window2 = new Window(system)
		{
			Left = 20,
			Top = 15,
			Width = 25,
			Height = 12,
			Title = "Window 2",
			BorderStyle = BorderStyle.Single
		};
		window2.AddControl(new MarkupControl(new List<string> { "Content 2" }));

		// Add window1 first, then window2 (window2 on top initially)
		system.WindowStateService.AddWindow(window1);
		system.WindowStateService.AddWindow(window2);

		// Act - Send window2 to back (window1 should now be on top)
		system.WindowStateService.SendToBack(window2);
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Check overlap region (25, 18) - should now show window1's rounded border
		var cell = snapshot.GetBack(25, 18);
		bool isRoundedBorder = cell.Character == new Rune('│') || cell.Character == new Rune('─') ||
							   cell.Character == new Rune('╭') || cell.Character == new Rune('╮') ||
							   cell.Character == new Rune('╰') || cell.Character == new Rune('╯');

		// Should see window1's border or content (not window2's single border)
		bool notSingleCorner = cell.Character != new Rune('┌') && cell.Character != new Rune('┐') &&
							   cell.Character != new Rune('└') && cell.Character != new Rune('┘');
		Assert.True(notSingleCorner, $"Expected window1 (rounded) on top, but got single border char: {cell.Character}");
	}

	[Fact]
	public void Border_MultipleZOrderChanges_BordersUpdateCorrectly()
	{
		// Arrange - Three overlapping windows at different positions
		var system = TestWindowSystemBuilder.CreateTestSystem();

		var window1 = new Window(system)
		{
			Left = 10,
			Top = 10,
			Width = 15,
			Height = 8,
			BorderStyle = BorderStyle.Single
		};
		window1.AddControl(new MarkupControl(new List<string> { "W1" }));

		var window2 = new Window(system)
		{
			Left = 15,
			Top = 12,
			Width = 15,
			Height = 8,
			BorderStyle = BorderStyle.DoubleLine
		};
		window2.AddControl(new MarkupControl(new List<string> { "W2" }));

		var window3 = new Window(system)
		{
			Left = 20,
			Top = 14,
			Width = 15,
			Height = 8,
			BorderStyle = BorderStyle.Rounded
		};
		window3.AddControl(new MarkupControl(new List<string> { "W3" }));

		system.WindowStateService.AddWindow(window1);
		system.WindowStateService.AddWindow(window2);
		system.WindowStateService.AddWindow(window3);

		// Check position (20, 16) which is:
		// - Window1: NO (ends at x=24)
		// - Window2: YES (x:15-29, y:12-19) - left border at x=15, so x=20 is content
		// - Window3: YES (x:20-34, y:14-21) - left border at x=20

		// Initially: window3 on top
		system.WindowStateService.SetActiveWindow(window3);
		system.Render.UpdateDisplay();
		var char1 = system.RenderingDiagnostics?.LastConsoleSnapshot?.GetBack(20, 16).Character;

		// Act 1: Bring window2 to front (and make it active for double-line)
		system.WindowStateService.BringToFront(window2);
		system.WindowStateService.SetActiveWindow(window2);
		system.Render.UpdateDisplay();
		var char2 = system.RenderingDiagnostics?.LastConsoleSnapshot?.GetBack(20, 16).Character;

		// Act 2: Bring window1 to front
		system.WindowStateService.BringToFront(window1);
		system.Render.UpdateDisplay();
		var char3 = system.RenderingDiagnostics?.LastConsoleSnapshot?.GetBack(20, 16).Character;

		// Act 3: Send window1 to back (window2 should be visible again)
		system.WindowStateService.SendToBack(window1);
		system.Render.UpdateDisplay();
		var char4 = system.RenderingDiagnostics?.LastConsoleSnapshot?.GetBack(20, 16).Character;

		// Assert - Z-order changes should cause visible changes
		// char1 should be window3's left border '│' (rounded uses same vertical as single)
		// char2 should be window2's content or borders
		// char3 should be window1's content (x=20 is past window1's right edge at x=24)
		// Actually, window1 ends at x=24, so x=20 is still covered by window2/3

		// At minimum, we should see different border styles appearing
		var chars = new[] { char1, char2, char3, char4 };
		var distinctChars = chars.Where(c => c.HasValue).Select(c => c!.Value).Distinct().Count();

		Assert.True(distinctChars >= 2, $"Z-order changes should show at least 2 different characters at overlap point, got {distinctChars}: {string.Join(", ", chars.Select(c => c?.ToString() ?? "null"))}");
	}

	[Fact]
	public void Border_OverlappingWindows_CorrectOcclusionAtAllOverlapPoints()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();

		var window1 = new Window(system)
		{
			Left = 10,
			Top = 10,
			Width = 30,
			Height = 15,
			Title = "Background",
			BorderStyle = BorderStyle.Single
		};
		window1.AddControl(new MarkupControl(new List<string> { "Background Content" }));

		var window2 = new Window(system)
		{
			Left = 20,
			Top = 15,
			Width = 30,
			Height = 15,
			Title = "Foreground",
			BorderStyle = BorderStyle.DoubleLine
		};
		window2.AddControl(new MarkupControl(new List<string> { "Foreground Content" }));

		system.WindowStateService.AddWindow(window1);
		system.WindowStateService.AddWindow(window2);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Check multiple points in the overlap region (20-40, 15-25)
		// All should show window2's double border or content
		var testPoints = new[] {
			(20, 15), (25, 18), (30, 20), (35, 22), (38, 24)
		};

		foreach (var (x, y) in testPoints)
		{
			var cell = snapshot.GetBack(x, y);

			// Should NOT be window1's single border characters
			bool notSingleBorder = cell.Character != new Rune('┌') && cell.Character != new Rune('┐') &&
								   cell.Character != new Rune('└') && cell.Character != new Rune('┘') &&
								   cell.Character != new Rune('│') && cell.Character != new Rune('─');

			Assert.True(notSingleBorder ||
					   cell.Character == new Rune('║') || cell.Character == new Rune('═') ||
					   cell.Character == new Rune('╔') || cell.Character == new Rune('╗') ||
					   cell.Character == new Rune('╚') || cell.Character == new Rune('╝'),
					   $"At ({x},{y}): Expected window2 (double border) on top, got: {cell.Character}");
		}
	}

	[Fact]
	public void Border_ResizableWindow_ShowsResizeHandleInBottomRightCorner()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 30,
			Height = 10,
			BorderStyle = BorderStyle.DoubleLine,
			IsResizable = true  // Enable resize handle
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);
		system.WindowStateService.SetActiveWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Bottom-right should show resize handle '◢' instead of corner character
		var bottomRight = snapshot.GetBack(34, 14);
		Assert.Equal(new Rune('◢'), bottomRight.Character);

		// Other corners should still be normal border characters
		Assert.Equal(new Rune('╔'), snapshot.GetBack(5, 5).Character);   // Top-left
		Assert.Equal(new Rune('╗'), snapshot.GetBack(34, 5).Character);  // Top-right
		Assert.Equal(new Rune('╚'), snapshot.GetBack(5, 14).Character);  // Bottom-left
	}

	[Fact]
	public void Border_NonResizableWindow_ShowsNormalCornerInBottomRight()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var window = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 30,
			Height = 10,
			BorderStyle = BorderStyle.Single,
			IsResizable = false  // Disable resize handle
		};
		window.AddControl(new MarkupControl(new List<string> { "Content" }));
		system.WindowStateService.AddWindow(window);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// All corners should be normal border characters (no resize handle)
		Assert.Equal(new Rune('┌'), snapshot.GetBack(5, 5).Character);   // Top-left
		Assert.Equal(new Rune('┐'), snapshot.GetBack(34, 5).Character);  // Top-right
		Assert.Equal(new Rune('└'), snapshot.GetBack(5, 14).Character);  // Bottom-left
		Assert.Equal(new Rune('┘'), snapshot.GetBack(34, 14).Character); // Bottom-right (NOT '◢')
	}

	[Fact]
	public void Border_ResizableVsNonResizable_MultipleWindows()
	{
		// Arrange
		var system = TestWindowSystemBuilder.CreateTestSystem();
		var resizableWindow = new Window(system)
		{
			Left = 5,
			Top = 5,
			Width = 25,
			Height = 10,
			Title = "Resizable",
			BorderStyle = BorderStyle.Single,
			IsResizable = true
		};
		var nonResizableWindow = new Window(system)
		{
			Left = 35,
			Top = 5,
			Width = 25,
			Height = 10,
			Title = "Non-Resizable",
			BorderStyle = BorderStyle.Single,
			IsResizable = false
		};
		resizableWindow.AddControl(new MarkupControl(new List<string> { "Can resize" }));
		nonResizableWindow.AddControl(new MarkupControl(new List<string> { "Cannot resize" }));
		system.WindowStateService.AddWindow(resizableWindow);
		system.WindowStateService.AddWindow(nonResizableWindow);

		// Act
		system.Render.UpdateDisplay();

		// Assert
		var snapshot = system.RenderingDiagnostics?.LastConsoleSnapshot;
		Assert.NotNull(snapshot);

		// Resizable window should have resize handle in bottom-right
		var resizableBottomRight = snapshot.GetBack(29, 14);
		Assert.Equal(new Rune('◢'), resizableBottomRight.Character);

		// Non-resizable window should have normal corner in bottom-right
		var nonResizableBottomRight = snapshot.GetBack(59, 14);
		Assert.Equal(new Rune('┘'), nonResizableBottomRight.Character);
	}
}
