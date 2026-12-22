// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Diagnostics;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// The bytes the console buffer emits, replayed on a small terminal. The buffer's own snapshot says what
/// it meant to show; only the replay says what a terminal ends up showing.
/// </summary>
public class ConsoleBufferTerminalTests
{
	private const string Reset = "\x1b[0m";
	private const int Width = 24;
	private const int Height = 3;

	public static TheoryData<DirtyTrackingMode> Modes => new() { DirtyTrackingMode.Cell, DirtyTrackingMode.Line, DirtyTrackingMode.Smart };

	/// <summary>
	/// Cursor moves, colours and text: all the buffer emits. With <paramref name="ghosts"/> it is one of
	/// the terminals that do not clear the second column when a wide character is drawn over it.
	/// </summary>
	private sealed class Terminal(bool ghosts)
	{
		public readonly string[,] Glyph = Blank(" ");
		public readonly string[,] Style = Blank("");
		private int _x, _y;
		private string _style = "";

		private static string[,] Blank(string value)
		{
			var cells = new string[Width, Height];
			for (int y = 0; y < Height; y++)
				for (int x = 0; x < Width; x++) cells[x, y] = value;
			return cells;
		}

		public void Feed(string output)
		{
			for (int i = 0; i < output.Length;)
			{
				if (output[i] == '\x1b')
				{
					int end = i + 2;
					while (!char.IsLetter(output[end])) end++;
					Control(output[(i + 2)..end], output[end], output[i..(end + 1)]);
					i = end + 1;
					continue;
				}
				var rune = Rune.GetRuneAt(output, i);
				i += rune.Utf16SequenceLength;
				Put(rune);
			}
		}

		private void Control(string args, char command, string whole)
		{
			switch (command)
			{
				case 'H':
					var at = args.Split(';');
					_y = int.Parse(at[0]) - 1;
					_x = int.Parse(at[1]) - 1;
					break;
				case 'C': _x += int.Parse(args); break;
				case 'm': _style = whole == Reset ? "" : whole; break; // every style starts from a reset
			}
		}

		private void Put(Rune rune)
		{
			int width = UnicodeWidth.GetRuneWidth(rune);
			BreakPair(_x);
			Glyph[_x, _y] = rune.ToString();
			Style[_x, _y] = _style;
			if (width == 2)
			{
				BreakPair(_x + 1);
				if (!ghosts || Glyph[_x + 1, _y] == " ")
				{
					Glyph[_x + 1, _y] = "";
					Style[_x + 1, _y] = _style;
				}
			}
			_x += width;
		}

		/// <summary>Drawing over one half of a wide character blanks the other half.</summary>
		private void BreakPair(int x)
		{
			if (Glyph[x, _y] == "") Glyph[x - 1, _y] = " ";
			if (x + 1 < Width && Glyph[x + 1, _y] == "") Glyph[x + 1, _y] = " ";
		}
	}

	private sealed class Screen
	{
		private readonly RenderingDiagnostics _diagnostics;
		public readonly ConsoleBuffer Buffer;
		public readonly Terminal Terminal;

		public Screen(DirtyTrackingMode mode, bool ghosts)
		{
			var options = new ConsoleWindowSystemOptions() with { DirtyTrackingMode = mode, EnableDiagnostics = true };
			_diagnostics = new RenderingDiagnostics(options) { IsEnabled = true };
			Buffer = new ConsoleBuffer(Width, Height, options) { SuppressConsoleOutput = true, Diagnostics = _diagnostics };
			Terminal = new Terminal(ghosts);
		}

		public string Render()
		{
			_diagnostics.BeginFrame();
			Buffer.Render();
			string output = _diagnostics.LastOutputSnapshot!.FullOutput;
			Terminal.Feed(output);
			return output;
		}

		public void Write(int x, int y, string text, Color fg, Color bg)
		{
			var cells = MarkupParser.Parse(text, fg, bg);
			var source = new CharacterBuffer(cells.Count, 1);
			for (int i = 0; i < cells.Count; i++) source.SetCell(i, 0, cells[i]);
			Buffer.SetCellsFromBuffer(x, y, source, 0, 0, cells.Count, bg);
		}

		/// <summary>Where the terminal shows something other than what the buffer holds.</summary>
		public List<string> Differences()
		{
			var wrong = new List<string>();
			var held = Buffer.CaptureComposed();
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					var cell = held.GetFront(x, y);
					string glyph = cell.IsWideContinuation ? "" : cell.Character.ToString();
					if (Terminal.Glyph[x, y] != glyph)
						wrong.Add($"({x},{y}) shows '{Terminal.Glyph[x, y]}', not '{glyph}'");
					else if (glyph != "" && Terminal.Style[x, y] != cell.AnsiEscape)
						wrong.Add($"({x},{y}) '{glyph}' has style {Terminal.Style[x, y]}, not {cell.AnsiEscape}".Replace("\x1b", "ESC"));
				}
			}
			return wrong;
		}
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public void AWideCharacter_LeavesNothingOfWhatWasUnderItsSecondColumn(DirtyTrackingMode mode)
	{
		var screen = new Screen(mode, ghosts: true);
		screen.Write(0, 0, "ab│cd", Color.White, Color.Black);
		screen.Render();

		screen.Write(1, 0, "漢", Color.White, Color.Black);
		screen.Render();

		Assert.Empty(screen.Differences());
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public void AClearedCell_DoesNotTakeTheColoursOfTheOneBeforeIt(DirtyTrackingMode mode)
	{
		var screen = new Screen(mode, ghosts: false);
		screen.Write(0, 0, "aaaaaaaa", Color.White, Color.Blue);
		screen.Render();

		screen.Buffer.Clear();
		screen.Write(0, 0, "bbb", Color.Yellow, Color.Red);
		screen.Render();

		Assert.Empty(screen.Differences());
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public void WhateverIsDrawn_TheTerminalShowsWhatTheBufferHolds(DirtyTrackingMode mode)
	{
		string[] texts = { "a", "xyz", "漢", "漢字", "a漢b", "│漢│", "📦 box", "────────" };
		Color[] colours = { Color.White, Color.Red, Color.Blue, Color.Transparent };
		const int seeds = 20, frames = 100;

		foreach (bool ghosts in new[] { false, true })
		{
			for (int seed = 0; seed < seeds; seed++)
			{
				var random = new Random(seed);
				var screen = new Screen(mode, ghosts);
				Color Any() => colours[random.Next(colours.Length)];

				for (int frame = 0; frame < frames; frame++)
				{
					if (random.Next(8) == 0) screen.Buffer.Clear();
					for (int i = random.Next(1, 5); i > 0; i--)
					{
						int x = random.Next(Width), y = random.Next(Height);
						switch (random.Next(4))
						{
							case 0: screen.Buffer.SetNarrowCell(x, y, '#', Any(), Any()); break;
							case 1: screen.Buffer.FillCells(x, y, random.Next(1, 6), ' ', Any(), Any()); break;
							default: screen.Write(x, y, texts[random.Next(texts.Length)], Any(), Any()); break;
						}
					}
					string output = screen.Render();
					var wrong = screen.Differences();
					Assert.True(wrong.Count == 0, $"ghosts {ghosts}, seed {seed}, frame {frame}: {string.Join("; ", wrong.Take(4))}\n{output.Replace("\x1b", "ESC")}");
				}
			}
		}
	}
}
