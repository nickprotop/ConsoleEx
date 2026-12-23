// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>
/// Controls that kept the wrong data, lost text, or pointed at the wrong character.
/// </summary>
public class ControlDataTests : ControlAuditBase
{
	private MultilineEditControl Editor(string text, WrapMode wrap = WrapMode.NoWrap, int width = 40)
	{
		var editor = new MultilineEditControl { Content = text, WrapMode = wrap, VerticalAlignment = VerticalAlignment.Fill };
		Show(editor, width);
		editor.IsEditing = true;
		Render();
		return editor;
	}

	private PromptControl Prompt(string text)
	{
		var prompt = new PromptControl { Prompt = "", Input = text };
		Show(prompt);
		Key(ConsoleKey.End);
		return prompt;
	}

	/// <summary>Paints a control on its own, so its cells can be read.</summary>
	private static CharacterBuffer Paint(BaseControl control, int width = 40, int height = 12)
	{
		var buffer = new CharacterBuffer(width, height);
		var area = new LayoutRect(0, 0, width, height);
		control.PaintDOM(buffer, area, area, Color.White, Color.Black);
		return buffer;
	}

	private static string Highlighted(CharacterBuffer buffer, int row, Func<Cell, bool> isHighlighted) =>
		string.Concat(Enumerable.Range(0, buffer.Width).Select(x => buffer.GetCell(x, row))
			.Where(cell => isHighlighted(cell) && !cell.IsWideContinuation).Select(cell => cell.Character.ToString()));

	private static void AssertWholeGlyphs(CharacterBuffer buffer)
	{
		for (int y = 0; y < buffer.Height; y++)
			for (int x = 0; x < buffer.Width; x++)
			{
				var cell = buffer.GetCell(x, y);
				if (cell.IsWideContinuation)
					Assert.True(x > 0 && UnicodeWidth.IsWideRune(buffer.GetCell(x - 1, y).Character), $"half a glyph at {x},{y}");
				else if (UnicodeWidth.IsWideRune(cell.Character))
					Assert.True(x + 1 < buffer.Width && buffer.GetCell(x + 1, y).IsWideContinuation, $"cut glyph at {x},{y}");
			}
	}

	#region Editor

	[Fact]
	public void Editor_PastTheUndoLimit_StillUndoesTheNewestEditFirst()
	{
		var editor = Editor("");
		editor.UndoLimit = 3;
		Type("abcd");

		Key(ConsoleKey.Z, control: true);
		Assert.Equal("abc", editor.Content);
		Key(ConsoleKey.Z, control: true);
		Assert.Equal("ab", editor.Content);
	}

	[Fact]
	public void Editor_DuplicateLine_IsShownReportedAndUndone()
	{
		var editor = Editor("one", WrapMode.Wrap);
		int changes = 0;
		editor.ContentChanged += (_, _) => changes++;

		Key(ConsoleKey.D, control: true);

		Assert.Equal(2, editor.LineCount);
		Assert.Equal(2, Screen().Count(line => line.Contains("one")));
		Assert.Equal(1, changes);
		Key(ConsoleKey.Z, control: true);
		Assert.Equal("one", editor.Content);
	}

	[Fact]
	public void Editor_ReplaceAll_LeavesTheCaretInTheText()
	{
		var editor = Editor("hello world");
		editor.Find("hello world");
		Key(ConsoleKey.End);
		editor.ReplaceAll("");

		Type("x");

		Assert.Equal("x", editor.Content);
	}

	[Fact]
	public void Editor_ReplaceAll_KeepsTheCaretOnItsCharacter()
	{
		var editor = Editor("aa bb");
		editor.Find("a");
		Key(ConsoleKey.End);
		editor.ReplaceAll("xyz");

		Type("!");

		Assert.Equal("xyzxyz bb!", editor.Content);
	}

	[Fact]
	public void Editor_ReplaceAll_OverlappingMatches_ReplacesTheFirstOfThem()
	{
		var editor = Editor("aaa");
		editor.Find("aa");

		Assert.Equal(1, editor.ReplaceAll("b"));
		Assert.Equal("ba", editor.Content);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Editor_ReplacingWithALineBreak_SplitsTheLine(bool all)
	{
		var editor = Editor("1,2");
		editor.Find(",");

		if (all) editor.ReplaceAll("\n");
		else editor.Replace("\n");

		Assert.Equal(2, editor.LineCount);
		Assert.Equal(new[] { "1", "2" }, Screen().Take(2));
	}

	[Fact]
	public void Editor_ScrolledWideText_PutsTheCaretWhereItIsDrawn()
	{
		var editor = Editor(string.Concat(Enumerable.Repeat("漢", 19)) + "字", width: 11);
		Key(ConsoleKey.End);
		Render();

		int last = Enumerable.Range(0, 11).Last(x => Paint(editor, 11).GetCell(x, 0).IsWideContinuation);
		Assert.Equal(last + 1, editor.GetLogicalCursorPosition()!.Value.X);

		Click(last, 0);
		Type("x");
		Assert.EndsWith("漢x字", editor.Content);
	}

	[Fact]
	public void Editor_MarkAfterAWideCharacter_KeepsTheCharacter()
	{
		var buffer = Paint(Editor("か\u3099x"));

		Assert.Equal("か", buffer.GetCell(0, 0).Character.ToString());
		AssertWholeGlyphs(buffer);
	}

	[Fact]
	public void Editor_Emoji_IsOneCharacterToTheKeyboard()
	{
		var editor = Editor("a😀b");
		Key(ConsoleKey.End);
		Key(ConsoleKey.LeftArrow);
		Key(ConsoleKey.Backspace);
		Assert.Equal("ab", editor.Content);

		editor.Content = "a😀b";
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.RightArrow);
		Type("x");
		Assert.Equal("a😀xb", editor.Content);

		editor.Content = "a😀b";
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.Delete);
		Assert.Equal("ab", editor.Content);

		editor.Content = "😀b";
		editor.OverwriteMode = true;
		Type("x");
		Assert.Equal("xb", editor.Content);

		editor.Content = "ab";
		Type("😀");
		Assert.Equal("😀b", editor.Content);
	}

	#endregion

	#region Prompt

	[Fact]
	public void Prompt_Emoji_IsOneCharacterToTheKeyboard()
	{
		var prompt = Prompt("a😀b");
		Key(ConsoleKey.LeftArrow);
		Key(ConsoleKey.Backspace);
		Assert.Equal("ab", prompt.Input);

		prompt.Input = "a😀b";
		Key(ConsoleKey.Home);
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.Delete);
		Assert.Equal("ab", prompt.Input);

		prompt.Input = "😀b";
		Key(ConsoleKey.Home);
		Key(ConsoleKey.RightArrow);
		Type("x");
		Assert.Equal("😀xb", prompt.Input);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Prompt_SelectionOverWideText_IsDrawnOnTheSelectedText(bool multiline)
	{
		var prompt = new PromptControl { Prompt = "", Multiline = multiline, Input = "漢字abc" };
		Show(prompt);
		Key(ConsoleKey.End);
		for (int i = 0; i < 3; i++) Key(ConsoleKey.LeftArrow, shift: true);

		var buffer = Paint(prompt);
		var plain = buffer.GetCell(0, 0).Background;

		Assert.Equal("abc", Highlighted(buffer, 0, cell => cell.Background != plain && cell.Character.Value != ' '));
	}

	#endregion

	#region Table

	private static TableControl WrappingTable(params string[] rows)
	{
		var table = new TableControl { VerticalAlignment = VerticalAlignment.Fill };
		table.AddColumn(new TableColumn("Text", TextJustification.Left, 10) { Wrap = true });
		foreach (string row in rows) table.AddRow(row);
		return table;
	}

	private const string FourLines = "aaaaaaaa bbbbbbbb cccccccc dddddddd";

	[Fact]
	public void Table_RowHeights_FollowTheRows()
	{
		var table = WrappingTable(FourLines, "short", "end");
		Show(table);
		Assert.Equal(4, table.GetRowHeight(0));

		table.RemoveRow(0);
		Assert.Equal(1, table.GetRowHeight(0));

		table.InsertRow(0, new TableRow(FourLines));
		Assert.Equal(4, table.GetRowHeight(0));

		table.SetData(new[] { new TableRow("short") });
		Assert.Equal(1, table.GetRowHeight(0));
	}

	[Fact]
	public void Table_TallRowsAtTheEnd_CanBeReached()
	{
		var rows = Enumerable.Range(0, 5).Select(i => "row" + i)
			.Concat(Enumerable.Range(5, 5).Select(i => $"row{i} bbbbbbbb cccccccc dddddddd")).ToArray();
		var table = WrappingTable(rows);
		Show(table);

		Key(ConsoleKey.End);
		Assert.Contains(Screen(), line => line.Contains("row9"));

		Key(ConsoleKey.Home);
		table.ScrollOffset = int.MaxValue;
		Assert.Contains(Screen(), line => line.Contains("row9"));

		table.ScrollOffset = 0;
		for (int i = 0; i < 10; i++) Mouse(3, 4, MouseFlags.WheeledDown);
		Assert.Contains(Screen(), line => line.Contains("row9"));
	}

	private TableControl WideTextTable(string text)
	{
		var table = new TableControl { ReadOnly = false, FilteringEnabled = true, VerticalAlignment = VerticalAlignment.Fill };
		table.AddColumn(new TableColumn("H", TextJustification.Left, 20));
		table.AddRow(text);
		Show(table);
		return table;
	}

	[Fact]
	public void Table_FilterMatchAfterWideText_IsHighlighted()
	{
		var table = WideTextTable("日本語 test");
		Key(ConsoleKey.Oem2, '/');
		Type("test");
		Render();

		Assert.Equal("test", Highlighted(Paint(table), 3, cell => cell.Background == Color.DarkYellow));
	}

	[Fact]
	public void Table_FilterCursor_FollowsWideText()
	{
		var table = WideTextTable("x");
		Key(ConsoleKey.Oem2, '/');
		Type("日本");
		Render();

		var buffer = Paint(table);
		int row = Enumerable.Range(0, buffer.Height).First(y => Enumerable.Range(0, buffer.Width).Any(x => buffer.GetCell(x, y).Character.ToString() == "本"));
		int last = Enumerable.Range(0, buffer.Width).First(x => buffer.GetCell(x, row).Character.ToString() == "本");

		Assert.NotEqual(Color.White, buffer.GetCell(last, row).Background);
		Assert.Equal(Color.White, buffer.GetCell(last + 2, row).Background);
	}

	[Fact]
	public void Table_FilterBar_NeverCutsAWideCharacter()
	{
		var table = WideTextTable("x");
		Key(ConsoleKey.Oem2, '/');
		for (int i = 0; i < 24; i++)
		{
			Type("日");
			Render();
			AssertWholeGlyphs(Paint(table));
		}
	}

	[Fact]
	public void Table_EditCursor_FollowsWideText()
	{
		var table = WideTextTable("x");
		table.InlineEditingEnabled = true;
		table.CellNavigationEnabled = true;
		table.SelectedRowIndex = 0;
		Key(ConsoleKey.RightArrow);
		Key(ConsoleKey.F2);
		Assert.True(table.IsEditing);
		Key(ConsoleKey.Backspace);
		Type("日本");
		Render();

		var buffer = Paint(table);
		Assert.Equal(new[] { 5 }, Enumerable.Range(1, 20).Where(x => buffer.GetCell(x, 3).Background == Color.Black && buffer.GetCell(x, 3).Foreground == Color.White));

		Key(ConsoleKey.LeftArrow);
		Type("😀");
		Key(ConsoleKey.Backspace);
		Key(ConsoleKey.Enter);
		Assert.Equal("日本", table.GetRow(0).Cells[0]);
	}

	[Fact]
	public void Table_ScrolledSideways_NeverShowsHalfACharacter()
	{
		var table = new TableControl { VerticalAlignment = VerticalAlignment.Fill };
		for (int i = 0; i < 20; i++) table.AddColumn(new TableColumn("漢字", TextJustification.Left, 6));
		table.AddRow(Enumerable.Repeat("漢字漢", 20).ToArray());
		Show(table);

		for (int offset = 0; offset < 12; offset++)
		{
			table.HorizontalScrollOffset = offset;
			AssertWholeGlyphs(Paint(table));
		}
	}

	private TableControl MultiTable(bool checkboxes)
	{
		var table = new TableControl { ReadOnly = false, MultiSelectEnabled = true, CheckboxMode = checkboxes, RightClickExtendsSelection = true };
		table.AddColumn("H");
		for (int i = 0; i < 6; i++) table.AddRow("r" + i);
		Show(table);
		return table;
	}

	[Fact]
	public void Table_ExtendingFromNoSelection_SelectsOnlyRealRows()
	{
		var table = MultiTable(false);
		table.SelectedRowIndex = -1;
		table.ClearSelection();
		Key(ConsoleKey.DownArrow, shift: true);
		Assert.Equal(new[] { 0 }, table.GetSelectedIndices());

		table = MultiTable(false);
		table.SelectedRowIndex = -1;
		table.ClearSelection();
		Mouse(2, 5, MouseFlags.Button3Clicked);
		Assert.Equal(new[] { 2 }, table.GetSelectedIndices());

		table.ToggleRowSelection(99);
		table.ToggleRowSelection(-1);
		Assert.Equal(new[] { 2 }, table.GetSelectedIndices());
	}

	[Fact]
	public void Table_ShrinkingASelection_UnchecksTheRowsItLeaves()
	{
		var table = MultiTable(true);
		table.SelectedRowIndex = 0;
		for (int i = 0; i < 3; i++) Key(ConsoleKey.DownArrow, shift: true);
		Assert.Equal(4, table.GetCheckedRows().Count);

		Key(ConsoleKey.UpArrow, shift: true);
		Key(ConsoleKey.UpArrow, shift: true);

		Assert.Equal(new[] { 0, 1 }, table.GetSelectedIndices());
		Assert.Equal(new[] { "r0", "r1" }, table.GetCheckedRows().Select(row => row.Cells[0]));
	}

	[Fact]
	public void TreeTable_PlainRow_CanBeCheckedAndIsReported()
	{
		var table = new TreeTableControl { CheckboxMode = true };
		table.AddColumn("H");
		var plain = new TableRow("Root");
		table.AddRow(plain);
		Show(table);
		table.SelectedRowIndex = 0;

		Key(ConsoleKey.Spacebar, ' ');
		Assert.Equal(new[] { plain }, table.GetCheckedRows());
		Assert.Equal(new[] { plain }, table.GetCheckedLeaves());

		table.SetCheckState(plain, false);
		Assert.Empty(table.GetCheckedRows());
		plain.IsChecked = true;
		Assert.Equal(TableCheckState.Checked, table.GetCheckState(plain));
	}

	#endregion

	#region List and tree

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void List_ReplacedWhileScrolled_ShowsTheNewItems(bool strings)
	{
		var list = new ListControl { MaxVisibleItems = 5 };
		for (int i = 0; i < 50; i++) list.AddItem("old" + i);
		Show(list);
		for (int i = 0; i < 10; i++) Mouse(2, 4, MouseFlags.WheeledDown);

		var fresh = Enumerable.Range(0, 5).Select(i => "new" + i).ToList();
		if (strings) list.StringItems = fresh;
		else list.Items = fresh.Select(text => new ListItem(text)).ToList();

		string[] screen = Screen();
		int row = Array.FindIndex(screen, line => line.Contains("new2"));
		Assert.Contains(screen, line => line.Contains("new0"));
		Click(3, row);
		Assert.Equal(2, list.SelectedIndex);
	}

	[Fact]
	public void List_AsyncEvents_AreRaisedByTheUser()
	{
		var list = new ListControl();
		list.AddItem("one");
		int activated = 0, toggled = 0;
		list.ItemActivatedAsync += (_, _) => { activated++; return Task.CompletedTask; };
		list.CheckedItemsChangedAsync += (_, _) => { toggled++; return Task.CompletedTask; };
		Show(list);
		list.SelectedIndex = 0;
		int row = Array.FindIndex(Screen(), line => line.Contains("one"));

		Key(ConsoleKey.Enter);
		Assert.Equal(1, activated);
		Click(3, row);
		Click(3, row);
		Assert.Equal(2, activated);

		list.CheckboxMode = true;
		Screen();
		Key(ConsoleKey.Spacebar, ' ');
		Click(1, row);
		Assert.Equal(2, toggled);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(4)]
	public void Tree_ThatFitsExactly_AsksForEveryRow(int nodes)
	{
		var tree = new TreeControl();
		for (int i = 0; i < 4; i++) tree.AddRootNode("node" + i);
		Show(tree);

		Assert.Equal(nodes, tree.MeasureDOM(new LayoutConstraints(0, 20, 0, nodes)).Height);
	}

	#endregion
}
