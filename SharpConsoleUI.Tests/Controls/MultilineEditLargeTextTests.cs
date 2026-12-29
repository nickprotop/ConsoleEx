// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// An edit must do the work of the lines it changes, not of the whole text, and what the editor keeps
/// between edits must always be what the text says. The work is counted, not timed.
/// </summary>
public class MultilineEditLargeTextTests
{
	private const int Many = 20_000;

	private static string Lines(int count) => string.Join('\n', Enumerable.Range(0, count).Select(i => $"line {i}"));

	private static (Window Window, ConsoleWindowSystem System) Show(MultilineEditControl editor)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(60, 20);
		var window = new Window(system) { Left = 0, Top = 0, Width = 60, Height = 20 };
		system.AddWindow(window);
		editor.VerticalAlignment = VerticalAlignment.Fill;
		editor.IsEditing = true;
		window.AddControl(editor);
		window.FocusManager.SetFocus(editor, FocusReason.Programmatic);
		Render(window);
		return (window, system);
	}

	private static string Render(Window window)
	{
		window.Invalidate(true);
		return System.Text.RegularExpressions.Regex.Replace(
			string.Join("\n", window.RenderAndGetVisibleContent()), "\x1b\\[[0-9;]*m", "");
	}

	private static void Press(MultilineEditControl editor, ConsoleKey key, char c = '\0', ConsoleModifiers modifiers = 0) =>
		editor.ProcessKey(new ConsoleKeyInfo(c, key, modifiers.HasFlag(ConsoleModifiers.Shift),
			modifiers.HasFlag(ConsoleModifiers.Alt), modifiers.HasFlag(ConsoleModifiers.Control)));

	private static void Type(MultilineEditControl editor, string text)
	{
		foreach (char c in text)
			Press(editor, c == '\n' ? ConsoleKey.Enter : ConsoleKey.A, c == '\n' ? '\r' : c);
	}

	private static void Undo(MultilineEditControl editor) => Press(editor, ConsoleKey.Z, modifiers: ConsoleModifiers.Control);
	private static void Redo(MultilineEditControl editor) => Press(editor, ConsoleKey.Y, modifiers: ConsoleModifiers.Control);

	[Theory]
	[InlineData(WrapMode.NoWrap)]
	[InlineData(WrapMode.Wrap)]
	[InlineData(WrapMode.WrapWords)]
	public void OneLetter_WrapsAndMeasuresOneLine(WrapMode mode)
	{
		var editor = new MultilineEditControl(Lines(Many)) { WrapMode = mode };
		var (window, _) = Show(editor);
		Press(editor, ConsoleKey.End, modifiers: ConsoleModifiers.Control);
		Render(window);

		int before = editor.ProcessedLineCountForTest;
		Type(editor, "x");
		Assert.Contains($"line {Many - 1}x", Render(window));
		Press(editor, ConsoleKey.UpArrow);
		Render(window);

		Assert.InRange(editor.ProcessedLineCountForTest - before, 0, 4);
	}

	private sealed class CountingHighlighter : ISyntaxHighlighter
	{
		private sealed record Depth(int Open) : SyntaxLineState;
		public int Lines { get; set; }

		public (IReadOnlyList<SyntaxToken> Tokens, SyntaxLineState EndState) Tokenize(string line, int lineIndex, SyntaxLineState startState)
		{
			Lines++;
			int open = (startState as Depth)?.Open ?? 0;
			var color = open > 0 ? Color.Red : Color.Green;
			open += line.Count(c => c == '{') - line.Count(c => c == '}');
			return ([new SyntaxToken(0, line.Length, color)], new Depth(open));
		}
	}

	[Fact]
	public void OneLetter_IsColoredFromTheLineItChanged()
	{
		var highlighter = new CountingHighlighter();
		var editor = new MultilineEditControl(Lines(Many)) { SyntaxHighlighter = highlighter };
		var (window, _) = Show(editor);
		Press(editor, ConsoleKey.End, modifiers: ConsoleModifiers.Control);
		editor.TokensForTest(Many - 1); // the colors have arrived
		Render(window);

		highlighter.Lines = 0;
		Type(editor, "x");
		Render(window);
		Assert.InRange(highlighter.Lines, 1, 3);

		// Far above, a brace colors everything under it.
		editor.GoToLine(5);
		highlighter.Lines = 0;
		Type(editor, "{");
		Render(window);
		Assert.InRange(highlighter.Lines, 1, 40);
		Assert.Contains(window.RenderAndGetVisibleContent(), row => row.Contains("38;2;255;0;0"));
	}

	[Fact]
	public void AJumpToTheEnd_ShowsAGuessAtOnce_AndTheRightColorsWhenTheyArrive()
	{
		// An open brace in the first line colors all the others, which a guess from near the end cannot know.
		var highlighter = new CountingHighlighter();
		var editor = new MultilineEditControl("{\n" + Lines(Many)) { SyntaxHighlighter = highlighter };
		var (window, system) = Show(editor);
		const string red = "38;2;255;0;0", green = "38;2;0;128;0";

		highlighter.Lines = 0;
		Press(editor, ConsoleKey.End, modifiers: ConsoleModifiers.Control);
		window.Invalidate(true);
		string guessed = string.Join('\n', window.RenderAndGetVisibleContent());
		Assert.InRange(highlighter.Lines, 1, 200);
		Assert.Contains(green, guessed);
		Assert.DoesNotContain(red, guessed);

		for (int i = 0; i < 1_000 && !Shown().Contains(red); i++)
		{
			Thread.Sleep(5);
			system.ProcessOnce();
		}
		Assert.Contains(red, Shown());
		Assert.DoesNotContain(green, Shown());

		// Known now: the next letter, and one far above that leaves the state as it was, color a line or two.
		highlighter.Lines = 0;
		Type(editor, "x");
		Render(window);
		editor.GoToLine(3);
		Type(editor, "y");
		Render(window);
		Press(editor, ConsoleKey.End, modifiers: ConsoleModifiers.Control);
		Render(window);
		Assert.InRange(highlighter.Lines, 1, 6);

		string Shown() => string.Join('\n', window.RenderAndGetVisibleContent());
	}

	[Fact]
	public void LeavingTheEnd_StopsTheColoringNobodyNeeds()
	{
		var highlighter = new CountingHighlighter();
		var editor = new MultilineEditControl(Lines(Many)) { SyntaxHighlighter = highlighter };
		var (window, system) = Show(editor);
		Press(editor, ConsoleKey.End, modifiers: ConsoleModifiers.Control);
		Render(window);
		Press(editor, ConsoleKey.Home, modifiers: ConsoleModifiers.Control);
		Render(window);

		highlighter.Lines = 0;
		for (int i = 0; i < 20; i++)
		{
			Thread.Sleep(5);
			system.ProcessOnce();
		}
		Assert.Equal(0, highlighter.Lines);
	}

	[Fact]
	public void Typing_KeepsTheChangedLines_NotTheWholeText()
	{
		var editor = new MultilineEditControl(Lines(Many)) { IsEditing = true };
		for (int i = 0; i < 50; i++) Type(editor, "x");
		Assert.InRange(editor.UndoneCharactersForTest, 1, 5_000);
	}

	[Fact]
	public void TheText_IsNotPutTogether_WhenNobodyListens()
	{
		var editor = new MultilineEditControl(Lines(Many)) { IsEditing = true };
		Type(editor, "warm up");
		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int i = 0; i < 20; i++) Type(editor, "x");
		Assert.InRange((GC.GetAllocatedBytesForCurrentThread() - before) / 20, 0, 20_000);

		string? heard = null;
		editor.ContentChanged += (_, text) => heard = text;
		Type(editor, "y");
		Assert.Equal(editor.Content, heard);
	}

	[Fact]
	public void APaste_IsUndoneByItself()
	{
		var editor = new MultilineEditControl("start") { IsEditing = true };
		Type(editor, "a");
		editor.Paste("one\ntwo");
		string pasted = editor.Content;

		Undo(editor);
		Assert.Equal("astart", editor.Content);
		Undo(editor);
		Assert.Equal("start", editor.Content);
		Redo(editor);
		Redo(editor);
		Assert.Equal(pasted, editor.Content);
	}

	[Fact]
	public void IsModified_FollowsTheSavedText_ThroughUndoAndRedo()
	{
		var editor = new MultilineEditControl("start") { IsEditing = true };
		Type(editor, "a");
		editor.MarkAsSaved();
		Assert.False(editor.IsModified);
		Type(editor, "b");
		Assert.True(editor.IsModified);
		Undo(editor);
		Assert.False(editor.IsModified);
		Undo(editor);
		Assert.True(editor.IsModified);
		Redo(editor);
		Assert.False(editor.IsModified);
	}

	[Fact]
	public void AMatchIsLit_AndOnlyTheMatch()
	{
		var editor = new MultilineEditControl("aXbXX\nnone\nX") { WrapMode = WrapMode.NoWrap };
		editor.Find("X");
		string lit = string.Concat(Enumerable.Range(0, 5).Select(i => editor.GetSearchMatchState(0, i).isMatch ? '1' : '0'));
		Assert.Equal("01011", lit);
		Assert.False(editor.GetSearchMatchState(1, 0).isMatch);
		Assert.True(editor.GetSearchMatchState(2, 0).isMatch);

		editor.SetContent("aaaa");
		editor.Find("aaa"); // overlapping matches at 0 and 1
		Assert.All(Enumerable.Range(0, 4), i => Assert.True(editor.GetSearchMatchState(0, i).isMatch));
	}

	/// <summary>
	/// Random edits of every kind, with text that arrives outside undo mixed in. After each one, undo and
	/// redo must give back the exact texts there were, and everything the editor remembers about its lines
	/// must be what an editor given the same text from the start says.
	/// </summary>
	[Theory]
	[InlineData(WrapMode.Wrap, 1)]
	[InlineData(WrapMode.WrapWords, 2)]
	[InlineData(WrapMode.NoWrap, 3)]
	[InlineData(WrapMode.Wrap, 4)]
	public void WhateverIsEdited_UndoRowsWidthsAndColorsStayTrue(WrapMode mode, int seed)
	{
		const int width = 12;
		var random = new Random(seed);
		for (int round = 0; round < 12; round++)
		{
			var editor = new MultilineEditControl("first line of the text\n\nthird {\nlast") { WrapMode = mode, IsEditing = true, SyntaxHighlighter = new CountingHighlighter() };
			var undo = new Stack<(string Before, string After)>();
			var redo = new Stack<(string Before, string After)>();

			for (int step = 0; step < 70; step++)
			{
				string before = editor.Content;
				bool undoable = true;
				switch (random.Next(18))
				{
					case 0: Type(editor, "ab 界c"[random.Next(5)].ToString()); break;
					case 1: Type(editor, random.Next(2) == 0 ? "{" : "}"); break;
					case 2: Type(editor, "\n"); break;
					case 3: Press(editor, ConsoleKey.Backspace, '\b'); break;
					case 4: Press(editor, ConsoleKey.Delete); break;
					case 5: editor.Paste(random.Next(2) == 0 ? "pasted" : "p1\np2 which is a longer line\np3"); break;
					case 6: Press(editor, ConsoleKey.D, modifiers: ConsoleModifiers.Control); break;
					case 7: Press(editor, ConsoleKey.DownArrow, modifiers: ConsoleModifiers.Alt); break;
					case 8: Press(editor, ConsoleKey.UpArrow, modifiers: ConsoleModifiers.Alt); break;
					case 9: Press(editor, ConsoleKey.Tab, '\t'); break;
					case 10:
						editor.Find("line");
						editor.ReplaceAll("row\nrow");
						editor.ClearFind();
						break;
					case 11: undoable = false; editor.AppendContent(random.Next(2) == 0 ? "tail\n" : "tail"); break;
					case 12: undoable = false; editor.InsertText(random.Next(2) == 0 ? "in" : "in\nserted"); break;
					case 13: undoable = false; editor.DeleteCharsBefore(2); break;
					case 14:
						undoable = false;
						Undo(editor);
						if (undo.Count > 0) { Assert.Equal(undo.Peek().Before, editor.Content); redo.Push(undo.Pop()); }
						else Assert.Equal(before, editor.Content);
						break;
					case 15:
						undoable = false;
						Redo(editor);
						if (redo.Count > 0) { Assert.Equal(redo.Peek().After, editor.Content); undo.Push(redo.Pop()); }
						else Assert.Equal(before, editor.Content);
						break;
					default:
						undoable = false;
						var move = new[] { ConsoleKey.UpArrow, ConsoleKey.DownArrow, ConsoleKey.LeftArrow, ConsoleKey.RightArrow, ConsoleKey.End }[random.Next(5)];
						Press(editor, move, modifiers: random.Next(3) == 0 ? ConsoleModifiers.Shift : 0);
						break;
				}

				if (undoable && editor.Content != before)
				{
					undo.Push((before, editor.Content));
					redo.Clear();
				}

				var fresh = new MultilineEditControl(editor.Content) { WrapMode = mode, SyntaxHighlighter = new CountingHighlighter() };
				Assert.Equal(fresh.GetWrappedSegmentsForTest(width), editor.GetWrappedSegmentsForTest(width));
				Assert.Equal(fresh.GetMaxLineLengthForTest(), editor.GetMaxLineLengthForTest());
				int line = random.Next(editor.LineCount);
				Assert.Equal(fresh.TokensForTest(line), editor.TokensForTest(line));
			}
		}
	}
}
