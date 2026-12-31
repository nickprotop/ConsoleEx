// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Clickable-link support for <see cref="MarkupControl"/>. Link spans recorded during markup
	/// parsing are cached per rendered row (alongside the selection layout cache, guarded by the
	/// same lock) and hit-tested on click. Raises <see cref="LinkClicked"/> when a click lands on a link.
	/// </summary>
	public partial class MarkupControl
	{
		private PointerShape? _linkPointerShape = SharpConsoleUI.PointerShape.Hand;

		/// <summary>Gets or sets the pointer over a link. Defaults to a hand. Null keeps the control's pointer.</summary>
		public PointerShape? LinkPointerShape
		{
			get => _linkPointerShape;
			set => SetPointerProperty(ref _linkPointerShape, value);
		}

		/// <inheritdoc/>
		public override PointerShape? GetPointerShape(System.Drawing.Point position) =>
			LinkPointerShape is { } shape && LinkAt(position.X, position.Y) != null ? shape : PointerShape;

		// Per-rendered-row link spans, captured in PaintDOM. Guarded by _selectionLock (shared with
		// the selection layout cache so both stay consistent under the same paint).
		private List<List<LinkSpan>> _cachedRowLinks = new();

		// Focused-link highlight colors. Like selection, these use DEFINITE colors (not an fg/bg swap),
		// because a swap is unsafe when the link cell's background is Color.Transparent (the default
		// effective bg) — swapping would make the foreground transparent and render the link invisible.
		private Color? _focusedLinkForegroundColor = null;
		private Color? _focusedLinkBackgroundColor = null;

		// Default focused-link highlight pair (high contrast, theme-independent): black on amber.
		private static readonly Color DefaultFocusedLinkForeground = Color.Black;
		private static readonly Color DefaultFocusedLinkBackground = new Color(235, 175, 60);

		/// <summary>
		/// Gets or sets the foreground color used to highlight the keyboard-focused link.
		/// Null uses a default high-contrast color. (Used only when the control has focus and a link is focused.)
		/// </summary>
		public Color? FocusedLinkForegroundColor
		{
			get => _focusedLinkForegroundColor;
			set => SetAppearance(ref _focusedLinkForegroundColor, value);
		}

		/// <summary>
		/// Gets or sets the background color used to highlight the keyboard-focused link.
		/// Null uses a default high-contrast color.
		/// </summary>
		public Color? FocusedLinkBackgroundColor
		{
			get => _focusedLinkBackgroundColor;
			set => SetAppearance(ref _focusedLinkBackgroundColor, value);
		}

		// Absolute screen Y of the first row + the last clip rectangle, captured in PaintDOM under
		// _selectionLock. Used to pick the first VISIBLE link on focus-gain (keyboard nav, R3).
		private int _cachedAbsoluteOriginY;
		private int _lastClipRectY = 0;
		private int _lastClipRectBottom = 0;
		private bool _lastClipRectValid = false;

		/// <summary>
		/// Occurs when a click lands on a rendered link. The argument carries the link
		/// <see cref="LinkClickedEventArgs.Url"/> and visible <see cref="LinkClickedEventArgs.Text"/>.
		/// </summary>
		public event EventHandler<LinkClickedEventArgs>? LinkClicked;

		/// <summary>Stores per-row link spans from the latest paint. Call inside PaintDOM with the same rows as the selection cache.</summary>
		private void UpdateLinkLayoutCache(List<List<LinkSpan>> rowLinks)
		{
			lock (_selectionLock) { _cachedRowLinks = rowLinks; }
		}

		/// <summary>
		/// Records the row origin and active clip rectangle so focus-gain can pick
		/// the first VISIBLE link (keyboard nav, R3). Call inside PaintDOM alongside the link/selection caches.
		/// </summary>
		private void UpdateLinkVisibilityCache(int startY, int clipTop, int clipBottom)
		{
			lock (_selectionLock)
			{
				_cachedAbsoluteOriginY = startY;
				_lastClipRectY = clipTop;
				_lastClipRectBottom = clipBottom;
				_lastClipRectValid = true;
			}
		}

		/// <summary>Single raise path for <see cref="LinkClicked"/>, shared by the mouse and keyboard paths.</summary>
		private void RaiseLinkClicked(string url, string text, MouseEventArgs? mouse)
		{
			LinkClicked?.Invoke(this, new LinkClickedEventArgs(url, text, mouse));
		}

		/// <summary>
		/// Sets <see cref="_focusedLinkIndex"/> to the flattened (document-order) index of the link hit by a
		/// click, so subsequent keyboard arrows continue from the clicked link.
		/// </summary>
		private void SyncFocusedIndexToHit(int hitRow, LinkSpan hitSpan)
		{
			lock (_selectionLock)
			{
				// The same stops the arrow keys walk, where a link that wraps is one stop and not one per
				// row. FlattenLinks takes the lock again, which the same thread may.
				var stops = FlattenLinks();
				_focusedLinkIndex = stops.FindIndex(stop =>
					ResolveFocusedLinkRows(stop).TryGetValue(hitRow, out var span)
					&& span.StartCol == hitSpan.StartCol && span.EndCol == hitSpan.EndCol);
			}
		}

		/// <summary>
		/// Returns the link drawn at a position, or <c>null</c> when there is none.
		/// </summary>
		/// <param name="x">The x position, control-relative, as <see cref="MouseEventArgs.Position"/> reports it.</param>
		/// <param name="y">The y position, control-relative.</param>
		/// <returns>
		/// The link under the position, with its <see cref="LinkSpan.Url"/>, its visible
		/// <see cref="LinkSpan.Text"/> and the display columns it covers on its row; <c>null</c> for a
		/// position on no link and for a control that has not been painted yet.
		/// </returns>
		/// <remarks>
		/// Answered from where the last paint put the links, the record a click is tested against, so
		/// it agrees with what is on screen: wrapping, alignment, margins and scrolling are accounted
		/// for. Use it to show a pointer, a tooltip or a hover state over a link without clicking it.
		/// </remarks>
		public LinkSpan? LinkAt(int x, int y) => FindLinkAt(x, y, out _);

		private LinkSpan? FindLinkAt(int x, int y, out int hitRow)
		{
			hitRow = -1;
			lock (_selectionLock)
			{
				// _cachedRowLinks, _cachedRows, and the paint origin are co-written in a single
				// PaintDOM pass, so they are always equal-length. The bounds checks below are
				// defensive (guarding against a hit-test before the first paint), not handling drift.
				if (_cachedRowLinks.Count == 0) return null;
				if (!TryHitTest(x, y, out int row, out _)) return null;
				if (row < 0 || row >= _cachedRowLinks.Count) return null;
				int originX = GetRowPaintX(row);
				var hit = LinkHitTester.FindAt(_cachedRowLinks[row], originX, x);
				if (hit != null) hitRow = row;
				return hit;
			}
		}

		/// <summary>
		/// Hit-tests <paramref name="args"/> against cached link spans; if a link is under the cursor
		/// and a subscriber exists, raises <see cref="LinkClicked"/> and returns true. Otherwise false
		/// (caller falls through to normal click handling).
		/// </summary>
		private bool TryRaiseLinkClick(MouseEventArgs args)
		{
			LinkSpan? hit = FindLinkAt(args.Position.X, args.Position.Y, out int hitRow);
			if (hit == null) return false;

			// Sync the keyboard-focused link to the clicked one so subsequent arrows continue from here.
			// Done even when there is no LinkClicked subscriber (focus tracking is independent of listeners).
			SyncFocusedIndexToHit(hitRow, hit.Value);

			// Preserve existing behavior: with no subscriber, return false so the caller falls through to
			// the plain MouseClick path.
			if (LinkClicked == null) return false;

			RaiseLinkClicked(hit.Value.Url, hit.Value.Text, args);
			return true;
		}
	}
}
