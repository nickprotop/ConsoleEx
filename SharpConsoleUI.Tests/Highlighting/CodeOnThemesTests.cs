// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Highlighting;
using SharpConsoleUI.Highlighting.TextMate;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Surfaces;
using SharpConsoleUI.Themes;
using Xunit;

namespace SharpConsoleUI.Tests.Highlighting;

/// <summary>Code in an editor and in Markdown is readable on every theme, read from the screen.</summary>
[Collection(nameof(CodeColors))]
public class CodeOnThemesTests
{
	private const string Code = "/// <summary>One.</summary>\npublic record Order(int Id, decimal Total)\n"
		+ "{ public bool Is => Total >= 900m; // big\n  string s = $\"#{Id}: {Total:N2}\"; return null; }";

	private sealed class Screen
	{
		public readonly ConsoleWindowSystem System = new(new HeadlessConsoleDriver(100, 30), new ConsoleWindowSystemOptions(
			PipedInput: new PipedInputOptions(Enabled: false), ShowTopPanel: false, ShowBottomPanel: false));

		public Screen(IWindowControl control, bool focused = false)
		{
			control.HorizontalAlignment = HorizontalAlignment.Stretch;
			control.VerticalAlignment = VerticalAlignment.Fill;
			var window = new Window(System) { Left = 0, Top = 0, Width = 80, Height = 14 };
			window.AddControl(control);
			System.AddWindow(window);
			window.FocusManager.SetFocus(focused ? control as IFocusableControl : null, FocusReason.Programmatic);
			Render();
		}

		public void Theme(string name)
		{
			System.ThemeStateService.SwitchTheme(name);
			Render();
		}

		public void Render()
		{
			System.ProcessOnce();
			System.Render.UpdateDisplay();
		}

		/// <summary>The letters of the code with their colors, from inside the frame of the window.</summary>
		public List<(string Letter, Color Text, Color Background)> Letters()
		{
			var surface = System.ComposedSurface();
			return (from y in Enumerable.Range(1, 12)
					from x in Enumerable.Range(1, 77)
					let cell = surface[x, y]
					where cell.Character.Value is > ' ' and < 127
					select (cell.Character.ToString(), cell.Foreground, cell.Background)).ToList();
		}

		public Color ColorOf(string word)
		{
			var letters = Letters();
			int at = string.Concat(letters.Select(l => l.Letter)).IndexOf(word, StringComparison.Ordinal);
			Assert.True(at >= 0, word);
			return letters[at].Text;
		}
	}

	private static MultilineEditControl Editor(ISyntaxHighlighter? highlighter = null) => new()
	{
		Content = Code,
		SyntaxHighlighter = highlighter ?? SyntaxHighlighters.For("cs")
	};

	private static void AssertReadable(Screen screen, string where)
	{
		var letters = screen.Letters();
		Assert.True(letters.Count > 100, where);
		Assert.True(letters.Select(l => l.Text).Distinct().Count() >= 5, $"{where}: too few colors");
		foreach (var (letter, text, background) in letters)
			Assert.True(PaletteColors.ContrastRatio(text, background) >= 4.45, // a rounding step below 4.5
				$"{where}: '{letter}' {text} on {background} is {PaletteColors.ContrastRatio(text, background):0.0}");
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AnEditor_IsReadable_OnEveryTheme(bool focused)
	{
		var screen = new Screen(Editor(), focused);
		foreach (var theme in screen.System.ThemeRegistryService.GetAvailableThemeNames())
		{
			screen.Theme(theme);
			AssertReadable(screen, theme);
		}
	}

	[Fact]
	public void TheCurrentLine_IsAShadeOfTheEditor_OnEveryTheme()
	{
		var editor = Editor();
		editor.HighlightCurrentLine = true;
		var screen = new Screen(editor, focused: true);
		editor.IsEditing = true;
		foreach (var theme in screen.System.ThemeRegistryService.GetAvailableThemeNames())
		{
			screen.Theme(theme);
			AssertReadable(screen, theme);
			var surface = screen.System.ComposedSurface();
			Color current = surface[70, 1].Background, other = surface[70, 2].Background;
			Assert.NotEqual(other, current);
			Assert.True(PaletteColors.ContrastRatio(current, other) < 1.6, $"{theme}: {current} on {other}");
			Assert.Equal(current, editor.CurrentLineHighlightColor);
		}
		editor.CurrentLineHighlightColor = Color.Grey15;
		screen.Render();
		Assert.Equal(Color.Grey15, screen.System.ComposedSurface()[70, 1].Background);
	}

	[Fact]
	public void AMarkdownBlock_IsReadable_OnEveryTheme()
	{
		var screen = new Screen(new MarkupControl([$"[markdown]```cs\n{Code}\n```[/]"]));
		foreach (var theme in screen.System.ThemeRegistryService.GetAvailableThemeNames())
		{
			screen.Theme(theme);
			AssertReadable(screen, theme);
		}
	}

	[Fact]
	public void AnEditorWithItsOwnBackground_IsReadable()
	{
		var editor = Editor();
		editor.BackgroundColor = Color.White;
		var screen = new Screen(editor); // a dark theme
		AssertReadable(screen, "white editor on a dark theme");
	}

	[Fact]
	public void TwoWindowSystems_EachHaveTheirOwnColors()
	{
		var dark = new Screen(Editor());
		var light = new Screen(Editor());
		dark.Theme("Slate");
		light.Theme("Daylight");
		var before = dark.ColorOf("record");
		dark.Render();
		light.Render();
		AssertReadable(dark, "dark");
		AssertReadable(light, "light");
		Assert.Equal(before, dark.ColorOf("record"));
		Assert.NotEqual(before, light.ColorOf("record"));
	}

	private sealed class OwnTheme : ThemeBase
	{
		public override string Name => "Own";
		public override string Description => "Names one color";
		public override Color WindowBackgroundColor => Color.Black;
		public override Color WindowForegroundColor => Color.White;
		public override SyntaxPalette? SyntaxColors { get; set; } = new() { Keyword = Color.Yellow };
	}

	[Fact]
	public void TheColorsOfATheme_AreUsed_AndTheMissingOnesDerived()
	{
		var screen = new Screen(Editor());
		screen.System.ThemeStateService.SetTheme(new OwnTheme());
		screen.Render();
		Assert.Equal(Color.Yellow, screen.ColorOf("record"));
		AssertReadable(screen, "own theme");
	}

	[Fact]
	public void ColorsTheApplicationChose_StayUnderEveryTheme()
	{
		try
		{
			TextMateHighlighting.UseTheme(new SyntaxPalette { Default = Color.White, Keyword = Color.Fuchsia }, Color.Black);
			var screen = new Screen(Editor());
			var chosen = screen.ColorOf("record");
			screen.Theme("Daylight");
			Assert.Equal(chosen, screen.ColorOf("record"));
		}
		finally
		{
			TextMateHighlighting.FollowTheme();
		}
	}

	/// <summary>A highlighter of an application: around one of ours, or with colors of its own.</summary>
	private sealed class Own(ISyntaxHighlighter? inner) : ISyntaxHighlighter
	{
		public (IReadOnlyList<SyntaxToken> Tokens, SyntaxLineState EndState) Tokenize(string line, int lineIndex, SyntaxLineState startState) =>
			inner?.Tokenize(line, lineIndex, startState) ?? ([new SyntaxToken(0, line.Length, Color.Yellow)], startState);
	}

	[Fact]
	public void AWrapperAroundAHighlighter_FollowsTheThemeToo()
	{
		var screen = new Screen(Editor(new Own(SyntaxHighlighters.For("cs"))));
		screen.Theme("Daylight");
		AssertReadable(screen, "wrapped");
	}

	[Fact]
	public void TheColorsOfAnOwnHighlighter_AreLeftAlone()
	{
		var screen = new Screen(Editor(new Own(null)));
		screen.Theme("Daylight");
		Assert.Equal(Color.Yellow, screen.ColorOf("record"));
	}
}

/// <summary>The tests that choose code colors for the whole program do not run beside those that look at them.</summary>
[CollectionDefinition(nameof(CodeColors), DisableParallelization = true)]
public class CodeColors;
