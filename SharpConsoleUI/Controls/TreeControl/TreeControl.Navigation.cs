// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Events;

namespace SharpConsoleUI.Controls
{
	public partial class TreeControl
	{
		/// <summary>
		/// Helper method to recursively collapse all nodes
		/// </summary>
		private void CollapseNodes(List<TreeNode> nodes)
		{
			foreach (var node in nodes)
			{
				node.IsExpanded = false;
				if (node.Children.Count > 0)
				{
					CollapseNodes(node.Children.ToList());
				}
			}
		}

		// Add method to ensure selected item is visible
		/// <summary>
		/// Ensures the selected node is visible in the current view by adjusting scroll offset
		/// </summary>
		private void EnsureSelectedItemVisible()
		{
			int selectedIndex = CurrentSelectedIndex;
			if (selectedIndex < 0 || _flattenedNodes.Count == 0)
				return;

			// Calculate effective max visible items considering available space
			int effectiveMaxVisibleItems = _calculatedMaxVisibleItems ?? MaxVisibleItems ?? 10;
			int scrollOffset = CurrentScrollOffset;
			int newScrollOffset = scrollOffset;

			// Adjust scroll offset if selected item is outside visible range
			if (selectedIndex < scrollOffset)
			{
				newScrollOffset = selectedIndex;
			}
			else if (selectedIndex >= scrollOffset + effectiveMaxVisibleItems)
			{
				newScrollOffset = selectedIndex - effectiveMaxVisibleItems + 1;
			}

			// Ensure scroll offset is valid
			newScrollOffset = Math.Max(0, Math.Min(newScrollOffset, _flattenedNodes.Count - effectiveMaxVisibleItems));

			if (newScrollOffset != scrollOffset)
			{
				_scrollOffset = newScrollOffset;
			}
		}

		/// <summary>
		/// Helper method to recursively expand all nodes
		/// </summary>
		private void ExpandNodes(List<TreeNode> nodes)
		{
			foreach (var node in nodes)
			{
				node.IsExpanded = true;
				if (node.Children.Count > 0)
				{
					ExpandNodes(node.Children.ToList());
				}
			}
		}

		/// <summary>
		/// Helper method for recursive tag search
		/// </summary>
		private TreeNode? FindNodeByTagRecursive(object tag, List<TreeNode> nodes)
		{
			foreach (var node in nodes)
			{
				if (tag.Equals(node.Tag))
					return node;

				if (node.Children.Count > 0)
				{
					var found = FindNodeByTagRecursive(tag, node.Children.ToList());
					if (found != null)
						return found;
				}
			}
			return null;
		}

		/// <summary>
		/// Helper method to find a node's path in the tree
		/// </summary>
		/// <param name="targetNode">The node to find</param>
		/// <param name="currentLevel">The current level of nodes to search</param>
		/// <param name="path">Stack tracking the path to the node</param>
		/// <returns>True if node was found, false otherwise</returns>
		private bool FindNodePath(TreeNode targetNode, List<TreeNode> currentLevel, Stack<TreeNode> path)
		{
			foreach (var node in currentLevel)
			{
				if (node == targetNode)
					return true;

				path.Push(node);
				if (FindNodePath(targetNode, node.Children.ToList(), path))
					return true;

				path.Pop();
			}

			return false;
		}

		/// <summary>
		/// Lists the nodes that are shown, top to bottom, recording where each one sits.
		/// </summary>
		private void FlattenNodes(IReadOnlyList<TreeNode> nodes, int depth)
		{
			for (int i = 0; i < nodes.Count; i++)
			{
				var node = nodes[i];
				node.Depth = depth;
				node.IsLastSibling = i == nodes.Count - 1;
				_flattenedNodes.Add(node);

				if (node.IsExpanded)
					FlattenNodes(node.Children, depth + 1);
			}
		}

		/// <summary>
		/// Builds an array where each element indicates whether the node at that depth level
		/// is the last child of its parent. Index 0 is the root-level ancestor, last index is
		/// the node itself. Used by BuildTreePrefix to draw correct vertical continuation lines.
		/// </summary>
		private bool[] GetAncestorIsLastArray(TreeNode node)
		{
			int depth = node.Depth;
			if (depth == 0) return Array.Empty<bool>();

			bool[] result = new bool[depth];
			TreeNode? current = node;
			for (int i = depth - 1; i >= 0 && current != null; i--)
			{
				result[i] = current.IsLastSibling;
				current = current.ParentNode;
			}
			return result;
		}

		/// <summary>
		/// Updates the flattened nodes list for easier navigation.
		/// Note: This method is always called inside _treeLock. It defers SelectedNodeChanged
		/// events via _deferredSelectionChanged to avoid deadlocks from event handlers
		/// re-entering the lock.
		/// </summary>
		private void UpdateFlattenedNodes()
		{
			_flattenedNodes.Clear();
			_textMeasurementCache.InvalidateCache(); // Clear cache when tree structure changes
			FlattenNodes(_rootNodes, 0);

			// Ensure selected index is valid
			int selectedIndex = CurrentSelectedIndex;
			if (_flattenedNodes.Count > 0)
			{
				int validIndex = Math.Max(0, Math.Min(selectedIndex, _flattenedNodes.Count - 1));
				if (validIndex != selectedIndex)
				{
					int oldIndex = _selectedIndex;
					_selectedIndex = validIndex;
					if (oldIndex != _selectedIndex)
					{
						var selectedNode = _selectedIndex >= 0 && _selectedIndex < _flattenedNodes.Count ? _flattenedNodes[_selectedIndex] : null;
						_deferredSelectionChanged = new TreeNodeEventArgs(selectedNode);
					}
				}
			}
			else if (selectedIndex != -1)
			{
				int oldIndex = _selectedIndex;
				_selectedIndex = -1;
				if (oldIndex != _selectedIndex)
				{
					_deferredSelectionChanged = new TreeNodeEventArgs(null);
				}
			}
		}
	}
}
