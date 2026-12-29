// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// A list or a tree with many items must not measure or walk all of them again for every key and every
/// item added. These count the work rather than time it, so they say the same on every computer.
/// </summary>
public class ListAndTreeManyItemsTests
{
	private const int Many = 5_000;

	private static (Window Window, ConsoleWindowSystem System) Show(IWindowControl control)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(60, 20);
		var window = new Window(system) { Left = 0, Top = 0, Width = 60, Height = 20 };
		system.AddWindow(window);
		window.AddControl(control);
		window.FocusManager.SetFocus((IFocusableControl)control, FocusReason.Programmatic);
		Render(window);
		return (window, system);
	}

	private static string Render(Window window)
	{
		window.Invalidate(true);
		return System.Text.RegularExpressions.Regex.Replace(
			string.Join("\n", window.RenderAndGetVisibleContent()), "\x1b\\[[0-9;]*m", "");
	}

	private static void Press(ConsoleWindowSystem system, ConsoleKey key)
	{
		system.InputStateService.EnqueueKey(new ConsoleKeyInfo('\0', key, false, false, false));
		system.Input.ProcessInput();
	}

	[Fact]
	public void List_MeasuresEachItemOnce()
	{
		var list = new ListControl(Enumerable.Range(0, Many).Select(i => $"item {i}").ToArray()) { VerticalAlignment = VerticalAlignment.Fill };
		var (window, system) = Show(list);
		Assert.Equal(Many, list.MeasuredItemCountForTest);

		Press(system, ConsoleKey.End);
		Assert.Contains($"item {Many - 1}", Render(window));
		list.AddItem("one more");
		Render(window);
		list.Items[3].Text = "changed";
		Render(window);

		Assert.Equal(Many + 2, list.MeasuredItemCountForTest);
	}

	[Fact]
	public void List_IsAsWideAsItsWidestItem_WhicheverWayItChanged()
	{
		var list = new ListControl(new[] { "a", "b" }) { HorizontalAlignment = HorizontalAlignment.Left };
		var (window, _) = Show(list);
		int Expected(string widest) => MarkupParser.StripLength(widest) + 8;

		string wide = "[red]" + new string('w', 42) + "[/]";
		list.Items[1].Text = wide;
		Render(window);
		Assert.Equal(Expected(wide), list.ActualWidth);

		// The list hands out its own collection, so an item can arrive without a word.
		string wider = new string('x', 45);
		list.Items.Add(new ListItem(wider));
		Render(window);
		Assert.Equal(Expected(wider), list.ActualWidth);

		list.Items = new List<ListItem> { new("short") };
		Render(window);
		Assert.Equal(40, list.ActualWidth);
	}

	[Fact]
	public void Tree_MeasuresEachNodeOnce()
	{
		var tree = new TreeControl { VerticalAlignment = VerticalAlignment.Fill };
		for (int i = 0; i < Many; i++) tree.AddRootNode($"item {i}");
		var (window, system) = Show(tree);
		Assert.Equal(Many, tree.MeasuredNodeCountForTest);

		Press(system, ConsoleKey.End);
		Render(window);
		Assert.Equal(Many - 1, tree.SelectedIndex);
		tree.RootNodes[3].Text = "changed";
		Render(window);

		Assert.Equal(Many + 1, tree.MeasuredNodeCountForTest);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Tree_FilledInOrder_ListsEachNodeOnce(bool asChildren)
	{
		var tree = new TreeControl();
		var root = tree.AddRootNode("root");
		int before = tree.ListedNodeCountForTest;

		for (int i = 0; i < Many; i++)
		{
			if (asChildren) root.AddChild($"item {i}");
			else tree.AddRootNode($"item {i}");
		}

		Assert.InRange(tree.ListedNodeCountForTest - before, Many, Many + 10);
		tree.SelectedIndex = int.MaxValue;
		Assert.Equal($"item {Many - 1}", tree.SelectedNode!.Text);
	}

	[Theory]
	[InlineData("  ")]
	[InlineData("界")]
	[InlineData("")]
	public void Tree_IsAsWideAsItsWidestRow(string indent)
	{
		var tree = new TreeControl { Indent = indent, HorizontalAlignment = HorizontalAlignment.Left };
		var node = tree.AddRootNode("[bold]root[/]");
		for (int depth = 0; depth < 4; depth++)
			node = node.AddChild(depth == 3 ? "deepest 界 é" : "x");
		node.ParentNode!.AddChild("y");
		var (window, _) = Show(tree);

		string[] rows = Render(window).Split('\n').Take(6).Select(row => row.TrimEnd()).ToArray();

		Assert.Equal(rows.Max(row => UnicodeWidth.GetStringWidth(row)), tree.ActualWidth);
	}

	/// <summary>
	/// A node added at the end is appended to the rows shown; anything else lists them again. Whatever was
	/// done to the tree, the rows must be what listing it from the start gives.
	/// </summary>
	[Fact]
	public void Tree_ShowsTheSameRows_HoweverItWasBuilt()
	{
		var random = new Random(20261229);
		for (int round = 0; round < 40; round++)
		{
			var tree = new TreeControl();
			var all = new List<TreeNode>();
			for (int step = 0; step < 60; step++)
			{
				var some = all.Count == 0 ? null : all[random.Next(all.Count)];
				switch (random.Next(some == null ? 1 : 8))
				{
					case 0: all.Add(tree.AddRootNode($"r{step}")); break;
					case 1:
						var subtree = new TreeNode($"s{step}") { IsExpanded = random.Next(2) == 0 };
						all.Add(subtree.AddChild("inner"));
						all.Add(subtree);
						tree.AddRootNode(subtree);
						break;
					case 2: some!.IsExpanded = !some.IsExpanded; break;
					case 3 when some!.ParentNode is { } parent: parent.RemoveChild(some); all.RemoveAll(node => IsWithin(node, some)); break;
					default: all.Add((random.Next(2) == 0 ? all[^1] : some!).AddChild($"c{step}")); break;
				}

				var expected = new List<string>();
				Walk(tree.RootNodes, 0, expected);
				Assert.Equal(expected, tree.ShownRowsForTest());
			}
		}

		static bool IsWithin(TreeNode node, TreeNode top)
		{
			for (TreeNode? at = node; at != null; at = at.ParentNode)
				if (ReferenceEquals(at, top)) return true;
			return false;
		}

		static void Walk(IReadOnlyList<TreeNode> nodes, int depth, List<string> rows)
		{
			for (int i = 0; i < nodes.Count; i++)
			{
				rows.Add($"{depth} {nodes[i].Text} {i == nodes.Count - 1}");
				if (nodes[i].IsExpanded) Walk(nodes[i].Children, depth + 1, rows);
			}
		}
	}

	[Fact]
	public void MeasurementCache_ForgetsBeforeItGrowsWithoutLimit()
	{
		int measured = 0;
		var cache = new TextMeasurementCache(text => { measured++; return text.Length; });

		for (int i = 0; i < 20_000; i++) Assert.Equal($"text {i}".Length, cache.GetCachedLength($"text {i}"));
		Assert.InRange(cache.CachedCount, 1, 4096);

		Assert.Equal(20_000, measured);
		cache.GetCachedLength("text 19999");
		Assert.Equal(20_000, measured);

		cache.InvalidateCachedEntry("text 19999");
		cache.GetCachedLength("text 19999");
		Assert.Equal(20_001, measured);
		cache.InvalidateCache();
		Assert.Equal(0, cache.CachedCount);
	}
}
