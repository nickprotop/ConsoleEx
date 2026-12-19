// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Text;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Diagnostics.Snapshots;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls
{
	/// <summary>
	/// A <see cref="SyntaxToken"/> can carry decorations and a background as well as a foreground,
	/// and the editor draws them.
	/// </summary>
	public class SyntaxTokenDecorationTests
	{
		private static readonly Color Ink = new(200, 80, 80);
		private static readonly Color Wash = new(60, 20, 20);

		/// <summary>Marks every occurrence of one word.</summary>
		private sealed class WordMarker(string word, SyntaxToken template) : ISyntaxHighlighter
		{
			public (IReadOnlyList<SyntaxToken> Tokens, SyntaxLineState EndState)
				Tokenize(string line, int lineIndex, SyntaxLineState startState)
			{
				var tokens = new List<SyntaxToken>();
				for (int i = line.IndexOf(word, StringComparison.Ordinal); i >= 0; i = line.IndexOf(word, i + word.Length, StringComparison.Ordinal))
					tokens.Add(template with { StartIndex = i, Length = word.Length });
				return (tokens, startState);
			}
		}

		private static (ConsoleWindowSystem System, MultilineEditControl Editor) Build(string text, ISyntaxHighlighter highlighter)
		{
			var system = TestWindowSystemBuilder.CreateTestSystem(40, 8);
			var window = new Window(system) { Left = 0, Top = 0, Width = 40, Height = 8 };
			var editor = new MultilineEditControl(text, 3)
			{
				HorizontalAlignment = HorizontalAlignment.Stretch,
				SyntaxHighlighter = highlighter,
			};
			window.AddControl(editor);
			system.AddWindow(window);
			return (system, editor);
		}

		private static CharacterBufferSnapshot Draw(ConsoleWindowSystem system)
		{
			system.Render.UpdateDisplay();
			system.Render.UpdateDisplay();
			return system.RenderingDiagnostics!.LastBufferSnapshot!;
		}

		/// <summary>The cells holding <paramref name="word"/>, found on the painted frame.</summary>
		private static List<Cell> CellsOf(CharacterBufferSnapshot snap, string word)
		{
			for (int y = 0; y < snap.Height; y++)
			{
				var row = new StringBuilder();
				for (int x = 0; x < snap.Width; x++)
					row.Append(snap.GetCell(x, y).Character.ToString());
				int at = row.ToString().IndexOf(word, StringComparison.Ordinal);
				if (at < 0) continue;
				var cells = new List<Cell>();
				for (int x = at; x < at + word.Length; x++)
					cells.Add(snap.GetCell(x, y));
				return cells;
			}
			throw new InvalidOperationException($"'{word}' is not on the frame");
		}

		[Fact]
		public void A_token_without_decorations_draws_as_before()
		{
			var (system, _) = Build("the teh cat", new WordMarker("teh", new SyntaxToken(0, 0, Ink)));

			var snap = Draw(system);

			Assert.All(CellsOf(snap, "teh"), c =>
			{
				Assert.Equal(Ink, c.Foreground);
				Assert.Equal(TextDecoration.None, c.Decorations);
			});
			Assert.All(CellsOf(snap, "cat"), c => Assert.Equal(TextDecoration.None, c.Decorations));
		}

		[Fact]
		public void A_tokens_decorations_are_drawn_on_its_cells_only()
		{
			var (system, _) = Build("the teh cat",
				new WordMarker("teh", new SyntaxToken(0, 0, Ink) { Decorations = TextDecoration.Underline }));

			var snap = Draw(system);

			Assert.All(CellsOf(snap, "teh"), c =>
			{
				Assert.Equal(Ink, c.Foreground);
				Assert.Equal(TextDecoration.Underline, c.Decorations);
			});
			Assert.All(CellsOf(snap, "the "), c => Assert.Equal(TextDecoration.None, c.Decorations));
			Assert.All(CellsOf(snap, " cat"), c => Assert.Equal(TextDecoration.None, c.Decorations));
		}

		[Fact]
		public void A_tokens_background_is_drawn_behind_it()
		{
			var (system, _) = Build("the teh cat",
				new WordMarker("teh", new SyntaxToken(0, 0, Ink) { BackgroundColor = Wash }));

			var snap = Draw(system);

			Assert.All(CellsOf(snap, "teh"), c => Assert.Equal(Wash, c.Background));
			Assert.All(CellsOf(snap, "cat"), c => Assert.NotEqual(Wash, c.Background));
		}

		[Fact]
		public void A_selected_token_keeps_its_decoration_under_the_selection_colours()
		{
			var (system, editor) = Build("the teh cat",
				new WordMarker("teh", new SyntaxToken(0, 0, Ink) { Decorations = TextDecoration.Underline, BackgroundColor = Wash }));
			editor.SelectRange(0, 4, 0, 7);

			var snap = Draw(system);

			Assert.All(CellsOf(snap, "teh"), c =>
			{
				Assert.Equal(TextDecoration.Underline, c.Decorations);
				Assert.NotEqual(Wash, c.Background);
				Assert.NotEqual(Ink, c.Foreground);
			});
		}

		[Fact]
		public void Decorations_and_background_default_to_none()
		{
			var token = new SyntaxToken(1, 2, Ink);

			Assert.Equal(TextDecoration.None, token.Decorations);
			Assert.Null(token.BackgroundColor);
		}
	}
}
