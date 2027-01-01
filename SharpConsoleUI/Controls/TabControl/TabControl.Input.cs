// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Linq;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Parsing;

namespace SharpConsoleUI.Controls
{
	public partial class TabControl
	{
		private PointerShape? _headerPointerShape;

		/// <summary>Gets or sets the pointer over tab labels and close buttons. Null keeps the control's pointer.</summary>
		public PointerShape? HeaderPointerShape
		{
			get => _headerPointerShape;
			set => SetPointerProperty(ref _headerPointerShape, value);
		}

		/// <inheritdoc/>
		public override PointerShape? GetPointerShape(System.Drawing.Point position)
		{
			if (HeaderPointerShape == null) return PointerShape;
			var zone = HitTest(position.X, position.Y).Zone;
			return zone is TabHitZone.Tab or TabHitZone.CloseButton ? HeaderPointerShape : PointerShape;
		}

		#region IMouseAwareControl Implementation

		/// <inheritdoc/>
		public bool WantsMouseEvents => true;

		/// <inheritdoc/>
		public bool CanFocusWithMouse => false; // TabControl itself not focusable

#pragma warning disable CS0067 // Event never raised (interface requirement)
		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseClick;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseDoubleClick;


		/// <summary>
		/// Occurs when the control is right-clicked with the mouse.
		/// </summary>
		public event EventHandler<MouseEventArgs>? MouseRightClick;
		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseEnter;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseLeave;

		/// <inheritdoc/>
		public event EventHandler<MouseEventArgs>? MouseMove;
#pragma warning restore CS0067

		/// <summary>
		/// Returns the tab index at the given control-relative X position on the header row,
		/// or -1 if the position does not fall on any tab.
		/// </summary>
		private int GetTabIndexAtX(int clickX)
		{
			List<TabPage> snapshot;
			lock (_tabLock) { snapshot = _tabPages.ToList(); }
			return GetTabIndexAtX(clickX, snapshot);
		}

		private int GetTabIndexAtX(int clickX, List<TabPage> tabs) =>
			GetTabIndexAtX(clickX, HeaderStrip(tabs));

		private int GetTabIndexAtX(int clickX, TabStripLayout strip)
		{
			for (int drawn = 0; drawn < strip.Count; drawn++)
			{
				int start = Margin.Left + strip.Offsets[drawn];
				if (clickX >= start && clickX < start + strip.Widths[drawn])
					return strip.First + drawn;
			}
			return -1;
		}

		/// <summary>
		/// The header row as it was last painted. It has to come from the same <see cref="LayoutStrip"/>
		/// the paint uses, or a scrolled strip is hit-tested against tab positions nobody can see — the
		/// click would land on whichever tab happens to sit at that X when counting from index 0.
		/// </summary>
		private TabStripLayout HeaderStrip(IReadOnlyList<TabPage> tabs) =>
			LayoutStrip(tabs, ActiveTabIndex, ActualWidth - Margin.Left - Margin.Right);

		/// <summary>
		/// Returns what part of the control a position falls on: a tab, a tab's close button, the rest
		/// of the header, or the active page's content.
		/// </summary>
		/// <param name="x">The x position, control-relative, as <see cref="MouseEventArgs.Position"/> reports it.</param>
		/// <param name="y">The y position, control-relative.</param>
		/// <returns>The hit, or <see cref="TabHitTestResult.None"/> for a position outside the control.</returns>
		/// <remarks>
		/// Answered from the same strip layout the header is painted from, and the one a click is tested
		/// against, so it agrees with what is on screen when the strip is scrolled to keep the active tab
		/// in view. Use it to show a pointer or a tooltip over a tab, or to open a menu for the tab under
		/// a right click.
		/// </remarks>
		public TabHitTestResult HitTest(int x, int y)
		{
			List<TabPage> snapshot;
			lock (_tabLock) { snapshot = _tabPages.ToList(); }
			return HitTestIn(x, y, snapshot);
		}

		private TabHitTestResult HitTestIn(int x, int y, List<TabPage> snapshot)
		{
			// The header row is tested the way a click always was: by its own cells, whether or not a
			// layout pass has set this control's size yet. Only the content needs the arranged size.
			int headerTop = Margin.Top;
			int headerRows = TabHeaderHeight;
			if (y < headerTop || x < Margin.Left)
				return TabHitTestResult.None;
			if (y >= headerTop + headerRows)
				return y < ActualHeight - Margin.Bottom && x < ActualWidth - Margin.Right
					? new TabHitTestResult(TabHitZone.Content, ActiveTabIndex)
					: TabHitTestResult.None;
			if (y != headerTop)
				return new TabHitTestResult(TabHitZone.Header, -1);

			var strip = HeaderStrip(snapshot);
			int tabIndex = GetTabIndexAtX(x, strip);
			if (tabIndex < 0)
				return new TabHitTestResult(TabHitZone.Header, -1);

			// The close button is the cell after the title, at the far end of the tab's own cells.
			int tabStart = Margin.Left + strip.Offsets[tabIndex - strip.First];
			if (snapshot[tabIndex].IsClosable && x == tabStart + MarkupParser.StripLength(snapshot[tabIndex].Title) + 2)
				return new TabHitTestResult(TabHitZone.CloseButton, tabIndex);
			return new TabHitTestResult(TabHitZone.Tab, tabIndex);
		}

		/// <summary>A tab in the header, with its close button.</summary>
		internal override TooltipPart? TooltipPartAt(System.Drawing.Point position, IWindowControl innermost)
		{
			if (!ReferenceEquals(innermost, this)) return null; // in the page
			List<TabPage> snapshot;
			lock (_tabLock) { snapshot = _tabPages.ToList(); }
			var hit = HitTestIn(position.X, position.Y, snapshot);
			if (hit.Zone is not (TabHitZone.Tab or TabHitZone.CloseButton)) return null;
			var strip = HeaderStrip(snapshot);
			int drawn = hit.TabIndex - strip.First;
			var page = snapshot[hit.TabIndex];
			return new TooltipPart(page, new Layout.LayoutRect(Margin.Left + strip.Offsets[drawn], Margin.Top, strip.Widths[drawn], 1), Text: page.Tooltip);
		}

		/// <inheritdoc/>
		public bool ProcessMouseEvent(MouseEventArgs args)
		{
			if (!IsEnabled) return false;
			Helpers.MouseCrossing.Raise(this, args, MouseEnter, MouseLeave, MouseMove);

			List<TabPage> snapshot;
			lock (_tabLock) { snapshot = _tabPages.ToList(); }

			UpdateHover(args, snapshot);

			// Handle right-click
			if (args.HasFlag(MouseFlags.Button3Clicked))
			{
				if (_selectOnRightClick && args.Position.Y == Margin.Top)
				{
					int tabIndex = GetTabIndexAtX(args.Position.X, snapshot);
					if (tabIndex >= 0)
					{
						ActiveTabIndex = tabIndex;
					}
				}
				MouseRightClick?.Invoke(this, args);
				return true;
			}

			// Only handle clicks on tab headers
			if (args.HasFlag(MouseFlags.Button1Clicked))
			{
				var hit = HitTestIn(args.Position.X, args.Position.Y, snapshot);
				if (hit.Zone == TabHitZone.CloseButton)
				{
					TabCloseRequested?.Invoke(this, new TabEventArgs(snapshot[hit.TabIndex], hit.TabIndex));
					args.Handled = true;
					return true;
				}
				if (hit.Zone == TabHitZone.Tab)
				{
					ActiveTabIndex = hit.TabIndex;
					args.Handled = true;
					return true;
				}
			}

			// Content clicks handled by child controls automatically
			return false;
		}

		#endregion

		#region IInteractiveControl / IFocusableControl / IFocusableContainerWithHeader Implementation


		/// <inheritdoc/>
		public bool HasFocus
		{
			get => ComputeHasFocus();
		}

		/// <inheritdoc/>
		public bool IsEnabled
		{
			get => _isEnabled;
			set => SetAppearance(ref _isEnabled, value);
		}

		private bool _isEnabled = true;

		/// <inheritdoc/>
		// Left/Right change the active tab; everything else is unhandled so Tab/Shift+Tab
		// propagate to SwitchFocus and land on the active tab's content controls.
		public bool ProcessKey(ConsoleKeyInfo key)
		{
			if (!IsEnabled || !(ComputeHasFocus())) return false;

			_hover.Clear(); // the keyboard took over, until the mouse moves

			if (key.Key == ConsoleKey.LeftArrow || key.Key == ConsoleKey.RightArrow)
			{
				return StepTab(key.Key == ConsoleKey.RightArrow ? 1 : -1);
			}

			return false;
		}

		// IFocusableControl — the header row is a real Tab focus stop.
		/// <inheritdoc/>
		public bool CanReceiveFocus { get { lock (_tabLock) { return IsEnabled && _tabPages.Count > 0; } } }

		#endregion
	}
}
