// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class TabControl
	{
		#region Tab Management Methods

		/// <summary>
		/// Removes a tab at the specified index.
		/// </summary>
		/// <param name="index">The index of the tab to remove.</param>
		public void RemoveTab(int index)
		{
			TabPage tabPage;
			lock (_tabLock)
			{
				if (index < 0 || index >= _tabPages.Count)
					return;

				tabPage = _tabPages[index];
				_tabPages.RemoveAt(index);
				tabPage.Owner = null; // detached — in-place mutations no longer invalidate this control

				// Adjust active tab index
				if (_tabPages.Count == 0)
				{
					_activeTabIndex = -1;
				}
				else if (index == _activeTabIndex)
				{
					// Removing active tab
					if (_activeTabIndex >= _tabPages.Count)
					{
						// Was last tab, go to previous
						_activeTabIndex = _tabPages.Count - 1;
					}
					// else: stay at same index (next tab slides into position)
					// Active page shows via GetChildren()/layout, not Content.Visible (issue #53).
				}
				else if (index < _activeTabIndex)
				{
					// Removing tab before active, decrement index
					_activeTabIndex--;
				}
			}

			DetachContent(tabPage.Content);
			ControlRemoval.Remove(tabPage.Content);

			Core.AsyncEvent.Raise(TabRemoved, TabRemovedAsync, this, new TabEventArgs(tabPage, index), Container?.GetConsoleWindowSystem?.LogService);
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Removes a tab at the specified index.
		/// </summary>
		/// <param name="index">The index of the tab to remove.</param>
		public void RemoveTabAt(int index) => RemoveTab(index);

		/// <summary>
		/// Removes a tab at the specified index without disposing its content.
		/// Use this to reparent a tab's content to another TabControl.
		/// </summary>
		/// <param name="index">The index of the tab to extract.</param>
		/// <returns>The extracted content control, or null if index is out of range.</returns>
		public IWindowControl? ExtractTab(int index)
		{
			TabPage tabPage;
			lock (_tabLock)
			{
				if (index < 0 || index >= _tabPages.Count)
					return null;

				tabPage = _tabPages[index];
				_tabPages.RemoveAt(index);
				tabPage.Owner = null; // detached — in-place mutations no longer invalidate this control

				// Adjust active tab index (same logic as RemoveTab, without dispose)
				if (_tabPages.Count == 0)
				{
					_activeTabIndex = -1;
				}
				else if (index == _activeTabIndex)
				{
					if (_activeTabIndex >= _tabPages.Count)
						_activeTabIndex = _tabPages.Count - 1;
					// Active page shows via GetChildren()/layout, not Content.Visible (issue #53).
				}
				else if (index < _activeTabIndex)
				{
					_activeTabIndex--;
				}
			}

			DetachContent(tabPage.Content);

			Core.AsyncEvent.Raise(TabRemoved, TabRemovedAsync, this, new TabEventArgs(tabPage, index), Container?.GetConsoleWindowSystem?.LogService);
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
			return tabPage.Content;
		}

		/// <summary>
		/// Removes the first tab with the specified title.
		/// </summary>
		/// <param name="title">The title of the tab to remove.</param>
		/// <returns>True if a tab was removed, false otherwise.</returns>
		public bool RemoveTab(string title)
		{
			int index;
			lock (_tabLock) { index = _tabPages.FindIndex(t => t.Title == title); }
			if (index >= 0)
			{
				RemoveTab(index);
				return true;
			}
			return false;
		}

		/// <summary>
		/// Removes all tabs from the control.
		/// </summary>
		public void ClearTabs()
		{
			while (_tabPages.Count > 0)
			{
				RemoveTab(0);
			}
		}

		/// <summary>
		/// Finds a tab by title.
		/// </summary>
		/// <param name="title">The title to search for.</param>
		/// <returns>The tab page, or null if not found.</returns>
		public TabPage? FindTab(string title)
		{
			lock (_tabLock) { return _tabPages.FirstOrDefault(t => t.Title == title); }
		}

		/// <summary>
		/// Gets a tab by index.
		/// </summary>
		/// <param name="index">The index of the tab.</param>
		/// <returns>The tab page, or null if index is out of range.</returns>
		public TabPage? GetTab(int index)
		{
			lock (_tabLock) { return index >= 0 && index < _tabPages.Count ? _tabPages[index] : null; }
		}

		/// <summary>
		/// Checks if a tab with the specified title exists.
		/// </summary>
		/// <param name="title">The title to search for.</param>
		/// <returns>True if a tab with the title exists, false otherwise.</returns>
		public bool HasTab(string title)
		{
			lock (_tabLock) { return _tabPages.Any(t => t.Title == title); }
		}

		/// <summary>
		/// Switches to the next tab (wraps around to first tab).
		/// </summary>
		public void NextTab() => StepTab(1);

		/// <summary>
		/// Switches to the previous tab (wraps around to last tab).
		/// </summary>
		public void PreviousTab() => StepTab(-1);

		/// <summary>Lets go of a page's content: focus comes back to the tabs, and the content has no container.</summary>
		private void DetachContent(IWindowControl content)
		{
			this.ReleaseFocusFrom(content);
			content.Container = null;
		}

		/// <summary>
		/// Moves the active tab, wrapping round. The change is made outside the lock because it raises the
		/// tab events, and a handler may wait for a thread that needs the tabs.
		/// </summary>
		/// <returns>False when there are no tabs.</returns>
		private bool StepTab(int step)
		{
			int target;
			lock (_tabLock)
			{
				if (_tabPages.Count == 0) return false;
				target = (_activeTabIndex + step + _tabPages.Count) % _tabPages.Count;
			}
			ActiveTabIndex = target;
			return true;
		}


		/// <summary>
		/// Switches to a tab by title.
		/// </summary>
		/// <param name="title">The title of the tab to switch to.</param>
		/// <returns>True if the tab was found and switched to, false otherwise.</returns>
		public bool SwitchToTab(string title)
		{
			int index;
			lock (_tabLock) { index = _tabPages.FindIndex(t => t.Title == title); }
			if (index >= 0)
			{
				ActiveTabIndex = index;
				return true;
			}
			return false;
		}

		/// <summary>
		/// Sets the title of a tab at the specified index.
		/// </summary>
		/// <param name="index">The index of the tab.</param>
		/// <param name="newTitle">The new title.</param>
		public void SetTabTitle(int index, string newTitle)
		{
			lock (_tabLock)
			{
				if (index >= 0 && index < _tabPages.Count)
				{
					_tabPages[index].Title = newTitle;
				}
				else
				{
					return;
				}
			}
			Invalidate(Invalidation.Relayout);
		}

		/// <summary>
		/// Sets the content of a tab at the specified index.
		/// </summary>
		/// <param name="index">The index of the tab.</param>
		/// <param name="newContent">The new content control.</param>
		public void SetTabContent(int index, IWindowControl newContent)
		{
			IWindowControl oldContent;
			lock (_tabLock)
			{
				if (index >= 0 && index < _tabPages.Count)
				{
					oldContent = _tabPages[index].Content;
					if (ReferenceEquals(oldContent, newContent)) return;
					_tabPages[index].Content = newContent;
					newContent.Container = this;
					// NOTE: do NOT touch newContent.Visible — caller owns it. The active page
					// is selected via GetChildren()/layout by index (issue #53).
				}
				else
				{
					return;
				}
			}
			DetachContent(oldContent);
			ControlRemoval.Remove(oldContent);
			this.GetParentWindow()?.ForceRebuildLayout();
			Invalidate(Invalidation.Relayout);
		}

		#endregion
	}
}
