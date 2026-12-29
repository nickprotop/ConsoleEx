// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Represents a tree node in the TreeControl. Implements
	/// <see cref="INotifyPropertyChanged"/> so node properties (expansion, text, color, tag)
	/// can participate in data binding. Interactive expand/collapse in <c>TreeControl</c>
	/// assigns through <see cref="IsExpanded"/>, so those changes raise notifications too.
	/// </summary>
	public class TreeNode : INotifyPropertyChanged
	{
		private List<TreeNode> _children = new();
		private bool _isExpanded = true;
		private object? _tag;
		private string _text;
		private Color? _textColor;

		/// <inheritdoc/>
		public event PropertyChangedEventHandler? PropertyChanged;

		private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
		{
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
			// Route the change to the owning control so it can self-invalidate without the
			// consumer having to call tree.Invalidate() manually. Uses the Owner back-ref
			// (set when the node is attached) rather than per-node event subscriptions,
			// mirroring ParentNode.
			Owner?.OnNodePropertyChanged(propertyName);
		}

		/// <summary>
		/// Creates a new tree node with specified text.
		/// </summary>
		/// <param name="text">The text label for the node.</param>
		public TreeNode(string text)
		{
			_text = text;
		}

		/// <summary>
		/// Gets the children of this node.
		/// </summary>
		public ReadOnlyCollection<TreeNode> Children => _children.AsReadOnly();

		/// <summary>The child nodes themselves, for the control, which walks all of them in every layout.</summary>
		internal List<TreeNode> ChildList => _children;

		/// <summary>The width of <see cref="Text"/>, measured by the tree that shows it.</summary>
		internal Helpers.MeasuredWidth TextWidth;

		/// <summary>
		/// Gets or sets whether this node is expanded.
		/// </summary>
		public bool IsExpanded
		{
			get => _isExpanded;
			set
			{
				if (_isExpanded == value) return;
				_isExpanded = value;
				OnPropertyChanged();
			}
		}

		/// <summary>
		/// Gets or sets a custom object associated with this node.
		/// </summary>
		public object? Tag
		{
			get => _tag;
			set
			{
				if (Equals(_tag, value)) return;
				_tag = value;
				OnPropertyChanged();
			}
		}

		/// <summary>
		/// Gets or sets the text label of this node.
		/// </summary>
		public string Text
		{
			get => _text;
			set
			{
				if (_text == value) return;
				_text = value;
				OnPropertyChanged();
			}
		}

		/// <summary>
		/// Gets or sets the optional color for this node's text.
		/// </summary>
		public Color? TextColor
		{
			get => _textColor;
			set
			{
				if (Nullable.Equals(_textColor, value)) return;
				_textColor = value;
				OnPropertyChanged();
			}
		}

		/// <summary>The node this one is a child of, or null for a root or a detached node.</summary>
		internal TreeNode? ParentNode { get; set; }

		/// <summary>How deep the node is shown, 0 for a root. Set each time the owning tree is flattened.</summary>
		internal int Depth { get; set; }

		/// <summary>Whether no sibling follows the node. Set each time the owning tree is flattened.</summary>
		internal bool IsLastSibling { get; set; }

		/// <summary>
		/// Back-reference to the <see cref="TreeControl"/> that owns this node's tree, or null
		/// if the node is detached. Propagated down a subtree when it is attached (via
		/// <see cref="TreeControl.AddRootNode(TreeNode)"/> or <see cref="AddChild(TreeNode)"/>)
		/// and cleared when detached (<see cref="RemoveChild(TreeNode)"/>/<see cref="ClearChildren()"/>).
		/// Lets the node notify its owner of mutations so the control can self-invalidate.
		/// </summary>
		internal TreeControl? Owner { get; set; }

		/// <summary>
		/// Sets <see cref="Owner"/> on this node and recursively on its entire subtree.
		/// Called when a subtree is attached to (or detached from, by passing null) a
		/// <see cref="TreeControl"/>.
		/// </summary>
		/// <param name="owner">The owning control, or null to detach the subtree.</param>
		internal void SetOwnerRecursive(TreeControl? owner)
		{
			Owner = owner;
			foreach (var child in _children)
			{
				child.SetOwnerRecursive(owner);
			}
		}

		/// <summary>
		/// Adds a child node to this node.
		/// </summary>
		/// <param name="node">The child node to add.</param>
		/// <returns>The added child node.</returns>
		public TreeNode AddChild(TreeNode node)
		{
			// Propagate this node's owner onto the newly attached subtree, then notify the
			// owner so it can rebuild its flattened cache and invalidate. The notice goes out
			// after the lock: under it, the owner takes the change for one of its own.
			lock (ChildrenLock)
			{
				_children.Add(node);
				node.ParentNode = this;
				node.SetOwnerRecursive(Owner);
			}
			Owner?.OnNodeStructureChanged(addedTo: this);
			return node;
		}

		/// <summary>
		/// Adds a child node with specified text.
		/// </summary>
		/// <param name="text">The text label for the child node.</param>
		/// <returns>The newly created and added child node.</returns>
		public TreeNode AddChild(string text)
		{
			return AddChild(new TreeNode(text));
		}

		/// <summary>What guards the children: the owning control's lock, or this node while it has none.</summary>
		private object ChildrenLock => Owner?.SyncRoot ?? this;

		/// <summary>
		/// Clears all child nodes.
		/// </summary>
		public void ClearChildren()
		{
			if (_children.Count == 0)
				return;

			// Detach the removed subtrees (clear their owner), then notify the owner.
			var owner = Owner;
			lock (ChildrenLock)
			{
				foreach (var child in _children)
				{
					child.ParentNode = null;
					child.SetOwnerRecursive(null);
				}
				_children.Clear();
			}
			owner?.OnNodeStructureChanged();
		}

		/// <summary>
		/// Removes a child node.
		/// </summary>
		/// <param name="node">The node to remove.</param>
		/// <returns>True if the node was found and removed, false otherwise.</returns>
		public bool RemoveChild(TreeNode node)
		{
			bool removed;
			lock (ChildrenLock)
			{
				removed = _children.Remove(node);
				// Detach the removed subtree (clear its owner), then notify the owner.
				if (removed)
				{
					node.ParentNode = null;
					node.SetOwnerRecursive(null);
				}
			}
			if (removed)
			{
				Owner?.OnNodeStructureChanged();
			}
			return removed;
		}
	}
}
