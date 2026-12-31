// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Events;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Helpers.Scrollbar;
using SharpConsoleUI.Html;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Turning HTML into laid-out lines, and the link bookkeeping that depends on that layout.
	/// </summary>
	/// <remarks>
	/// The link cache lives here rather than with the keyboard or mouse code that reads it,
	/// because what invalidates it is a re-layout: link positions are a product of layout, so
	/// every path that re-runs layout has to drop them, and keeping the two together is what
	/// makes that hard to forget.
	/// </remarks>
	public partial class HtmlControl
	{
		#region Layout and links


		private const int DefaultLayoutWidth = 80;

		/// <summary>The width the page was last measured for, which is known before there is a page.</summary>
		private int _offeredLayoutWidth;

		/// <summary>Whether the control has been on screen.</summary>
		private bool _painted;

		/// <summary>The best guess at the width a new page will have.</summary>
		private int KnownLayoutWidth =>
			_offeredLayoutWidth > 0 ? _offeredLayoutWidth
			: _lastLayoutWidth > 0 ? _lastLayoutWidth
			: DefaultLayoutWidth;

		private void RunLayoutWithoutImages(int width)
		{
			if (width <= 0) width = 80;
			if (string.IsNullOrEmpty(_rawHtml))
			{
				CommitLayout(new LayoutResult(Array.Empty<LayoutLine>(), 0));
				_lastLayoutWidth = width;
				return;
			}

			var fg = ForegroundColor;
			var bg = BackgroundColor; // theme-resolved (was Container?.BackgroundColor ?? Color.Black)
			_lastLayoutFg = fg; _lastLayoutBg = bg; _lastLayoutLinkColor = LinkColor;

			try
			{
				CommitLayout(_layoutEngine.Layout(
					_rawHtml, width, fg, bg, _blockSpacing,
					LinkColor, VisitedLinkColor, _baseUrl,
					showImages: false,
					usePageBackground: _usePageBackground));
			}
			catch (Exception ex)
			{
				var errorHtml = $"""
					<h1 style="color: red">Rendering Error</h1>
					<p><b>Error:</b> {System.Net.WebUtility.HtmlEncode(ex.Message)}</p>
					""";
				try { CommitLayout(_layoutEngine.Layout(errorHtml, width, fg, bg, _blockSpacing, showImages: false)); }
				catch { CommitLayout(new LayoutResult(Array.Empty<LayoutLine>(), 0)); }
			}

			_lastLayoutWidth = width;
		}

		/// <summary>
		/// Re-runs layout with images enabled, for a page whose images need no download.
		/// </summary>
		/// <remarks>
		/// A URL load paints first with images off so text appears immediately, and
		/// the background image phase normally turns them on once downloads finish.
		/// A page whose images are all local or inline has nothing to download, so
		/// that phase would otherwise have no reason to run and the first,
		/// deliberately image-less paint would be the final one.
		/// </remarks>
		private void RelayoutWithImages()
		{
			lock (_contentLock)
			{
				_imageCache ??= new Dictionary<string, Imaging.PixelBuffer?>();
				RunLayout(KnownLayoutWidth);
			}
		}

		/// <summary>
		/// Re-runs layout after a property that changes how the page is painted.
		/// </summary>
		/// <remarks>
		/// The cached layout is keyed on width, so a style change at the same
		/// width would otherwise paint the old result. Clearing the key is what
		/// makes such a property take effect on a page already on screen, which
		/// is the point of its being a property rather than a constructor
		/// argument.
		/// </remarks>
		private void RelayoutForStyleChange()
		{
			lock (_contentLock)
			{
				int width = KnownLayoutWidth;
				_lastLayoutWidth = -1;
				RunLayout(width);
			}

			Invalidate(Invalidation.Relayout);
		}

		private void RunLayout(int width)
		{
			if (width <= 0) width = 80;
			if (string.IsNullOrEmpty(_rawHtml))
			{
				CommitLayout(new LayoutResult(Array.Empty<LayoutLine>(), 0));
				_lastLayoutWidth = width;
				return;
			}

			var fg = ForegroundColor;
			var bg = BackgroundColor; // theme-resolved (was Container?.BackgroundColor ?? Color.Black)
			_lastLayoutFg = fg; _lastLayoutBg = bg; _lastLayoutLinkColor = LinkColor;

			try
			{
				var gp = Container?.GetConsoleWindowSystem?.ConsoleDriver as Drivers.IGraphicsProtocol;
				CommitLayout(_layoutEngine.Layout(
					_rawHtml,
					width,
					fg,
					bg,
					_blockSpacing,
					LinkColor,
					VisitedLinkColor,
					_baseUrl,
					_showImages,
					// For a URL load, the images downloaded so far — never re-download them
					// synchronously on a resize, theme switch or CSS reload.
					imageCache: _imageCache,
					graphicsProtocol: gp,
					usePageBackground: _usePageBackground));
			}
			catch (Exception ex)
			{
				// Render the error as visible HTML so the user sees it instead of a blank page
				var errorHtml = $"""
					<h1 style="color: red">Rendering Error</h1>
					<p><b>Error:</b> {System.Net.WebUtility.HtmlEncode(ex.Message)}</p>
					<hr>
					<p style="color: gray">The page was loaded but could not be rendered.</p>
					""";
				try
				{
					// Layout the error page (without images to avoid recursion)
					CommitLayout(_layoutEngine.Layout(errorHtml, width, fg, bg, _blockSpacing, showImages: false));
				}
				catch
				{
					// Last resort — truly can't render anything
					CommitLayout(new LayoutResult(Array.Empty<LayoutLine>(), 0));
				}
			}

			_lastLayoutWidth = width;
		}

		private int GetViewportHeight()
		{
			int h = Height ?? ActualHeight;
			return Math.Max(1, h - Margin.Top - Margin.Bottom);
		}

		/// <summary>
		/// Computes the width at which the document should be laid out, given the current
		/// control content width. Reserves one column for the scrollbar whenever scrollbar
		/// visibility is not <see cref="ScrollbarVisibility.Never"/> so that cell content
		/// (notably HTML table right borders) never collides with the scrollbar column.
		/// This must be deterministic and consistent between <c>MeasureDOM</c> and
		/// <c>PaintDOM</c> to avoid relayout ping-pong on large documents.
		/// </summary>
		private int ComputeLayoutWidth(int contentWidth)
		{
			if (contentWidth <= 1)
				return Math.Max(1, contentWidth);
			if (_scrollbarVisibility == ScrollbarVisibility.Never)
				return contentWidth;
			return contentWidth - 1;
		}

		/// <summary>One layout of the page, with the list of its links. Never changed once made.</summary>
		private sealed class LaidOutPage
		{
			public static readonly LaidOutPage Empty = new(new LayoutResult(Array.Empty<LayoutLine>(), 0));

			public LaidOutPage(LayoutResult layout)
			{
				Layout = layout;
				Links = CollectLinks(layout);
			}

			public LayoutResult Layout { get; }

			/// <summary>One entry per link, at its first segment.</summary>
			public List<(int lineIndex, int linkIndex, LinkRegion link, int lineY)> Links { get; }

			private static List<(int, int, LinkRegion, int)> CollectLinks(LayoutResult layout)
			{
				var links = new List<(int, int, LinkRegion, int)>();
				var seen = new HashSet<int>();
				var lines = layout.Lines ?? Array.Empty<LayoutLine>();
				for (int i = 0; i < lines.Length; i++)
				{
					var regions = lines[i].Links;
					if (regions == null) continue;
					for (int j = 0; j < regions.Length; j++)
						if (seen.Add(regions[j].LinkId))
							links.Add((i, j, regions[j], lines[i].Y));
				}
				return links;
			}
		}

		/// <summary>
		/// Puts a new layout in place of the old one: the only way the page changes.
		/// </summary>
		/// <remarks>
		/// What is addressed by line has to follow. The focused link is found again by its identity,
		/// and a selection stays only when the same lines and columns still hold the same text, which
		/// is so after a change of colour and not after a change of width.
		/// </remarks>
		private void CommitLayout(LayoutResult layout)
		{
			int focusedLinkId = GetFocusedLinkId();
			string? selected = HasSelection ? GetSelectedText() : null;

			var page = new LaidOutPage(layout);
			_page = page;

			if (_focusedLinkIndex >= 0)
			{
				_focusedLinkIndex = focusedLinkId >= 0
					? page.Links.FindIndex(l => l.link.LinkId == focusedLinkId)
					: page.Links.Count > 0 ? Math.Min(_focusedLinkIndex, page.Links.Count - 1) : -1;
			}

			if (selected != null && GetSelectedText() != selected)
				InvalidateSelectionForNewLayout();
		}

		/// <summary>
		/// Returns the page's links, one entry per LinkId at its first segment. Used for Tab
		/// navigation: a link that spans lines is a single Tab stop.
		/// </summary>
		internal List<(int lineIndex, int linkIndex, LinkRegion link, int lineY)> GetAllLinks() => _page.Links;

		/// <summary>
		/// Returns the LinkId of the currently focused link, or -1 if none.
		/// </summary>
		internal int GetFocusedLinkId()
		{
			if (_focusedLinkIndex < 0) return -1;
			var links = GetAllLinks();
			if (_focusedLinkIndex >= links.Count) return -1;
			return links[_focusedLinkIndex].link.LinkId;
		}

		/// <summary>
		/// Scrolls the viewport to ensure the given line Y position is visible.
		/// </summary>
		private void EnsureLinkVisible(int lineY)
		{
			var viewportHeight = GetViewportHeight();
			if (lineY < _scrollOffset)
				ScrollOffset = lineY;
			else if (lineY >= _scrollOffset + viewportHeight)
				ScrollOffset = lineY - viewportHeight + 1;
		}

		/// <summary>
		/// Gets or sets the currently focused link index (-1 = none).
		/// Setting this scrolls the viewport to make the link visible.
		/// </summary>
		internal int FocusedLinkIndex
		{
			get => _focusedLinkIndex;
			set
			{
				var links = GetAllLinks();
				if (links.Count == 0)
				{
					_focusedLinkIndex = -1;
					return;
				}

				_focusedLinkIndex = value;
				if (_focusedLinkIndex >= 0 && _focusedLinkIndex < links.Count)
				{
					EnsureLinkVisible(links[_focusedLinkIndex].lineY);
				}
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <inheritdoc/>
		protected override void OnDisposing()
		{
			lock (_loadLock)
				_loadsEnded = true;
			RestartLoad(CancellationToken.None); // cancels what is running and starts nothing
			_resizeDebounceTimer?.Stop();
			_resizeDebounceTimer?.Dispose();
			_resizeDebounceTimer = null;
		}

		#endregion
	}
}
