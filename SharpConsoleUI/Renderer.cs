// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Text;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI
{
	/// <summary>
	/// Handles rendering of windows and their content to the console display.
	/// Manages window borders, scrollbars, and content rendering with support for overlapping windows.
	/// </summary>
	/// <remarks>
	/// NOT THREAD-SAFE: the pooled window lists and the compositing scratch buffer below are shared
	/// mutable state that a render rewrites in place. Every entry point here is meant to run on the
	/// render thread, under the lock the render coordinator holds while it drives a frame, and that
	/// is an invariant by convention rather than one the type system enforces — this type is public,
	/// but the system's instance of it is reached only through an internal member, so a consumer
	/// cannot call into the live one. Keep it that way: a new call site that is not on the render
	/// thread corrupts the scratch buffer rather than failing cleanly.
	/// </remarks>
	public class Renderer
	{
		private ConsoleWindowSystem _consoleWindowSystem;

		// Pooled collections to avoid per-frame allocations on hot paths
		private readonly List<Window> _overlappingWindowsPool = new List<Window>();

		// Pooled list for alpha compositing — sorted descending by ZIndex
		private readonly List<Window> _compositingWindowsPool = new List<Window>();

		// Scratch buffer for compositing transparent window rows (reused across frames)
		private CharacterBuffer? _scratchBuffer;

		/// <summary>
		/// Initializes a new instance of the <see cref="Renderer"/> class.
		/// </summary>
		/// <param name="consoleWindowSystem">The console window system that owns this renderer.</param>
		public Renderer(ConsoleWindowSystem consoleWindowSystem)
		{
			_consoleWindowSystem = consoleWindowSystem;
		}

		/// <summary>
		/// Fills a rectangular area with a specified character and colors.
		/// </summary>
		/// <param name="left">The left coordinate of the rectangle.</param>
		/// <param name="top">The top coordinate of the rectangle.</param>
		/// <param name="width">The width of the rectangle.</param>
		/// <param name="height">The height of the rectangle.</param>
		/// <param name="character">The character to fill the rectangle with.</param>
		/// <param name="backgroundColor">The background color, or null to use the default.</param>
		/// <param name="foregroundColor">The foreground color, or null to use the default.</param>
		public void FillRect(int left, int top, int width, int height, char character, Color? backgroundColor, Color? foregroundColor)
		{
			// The part before the desktop's origin is not there to paint.
			if (left < 0) { width += left; left = 0; }
			if (top < 0) { height += top; top = 0; }

			// Guard against invalid dimensions during rapid console resize
			if (width <= 0 || height <= 0)
				return;

			// Early exit if completely off-screen
			if (left >= _consoleWindowSystem.ConsoleDriver.ScreenSize.Width)
				return;

			if (top >= _consoleWindowSystem.DesktopDimensions.Height)
				return;

			var fg = foregroundColor ?? Color.White;
			var bg = backgroundColor ?? Color.Black;

			for (var y = 0; y < height; y++)
			{
				if (top + y >= _consoleWindowSystem.DesktopDimensions.Height) break;

				// Calculate effective width, ensuring it's non-negative
				int effectiveWidth = Math.Min(width, _consoleWindowSystem.ConsoleDriver.ScreenSize.Width - left);
				if (effectiveWidth <= 0)
					continue;

				_consoleWindowSystem.ConsoleDriver.FillCells(left, top + _consoleWindowSystem.DesktopUpperLeft.Y + y, effectiveWidth, character, fg, bg);
			}
		}

		/// <summary>
		/// Clears a rectangular area with the desktop background.
		/// </summary>
		/// <param name="left">The left coordinate.</param>
		/// <param name="top">The top coordinate.</param>
		/// <param name="width">The width of the area.</param>
		/// <param name="height">The height of the area.</param>
		/// <param name="theme">The theme to use for background colors.</param>
		/// <param name="windows">The collection of windows to invalidate if they overlap.</param>
		public void ClearArea(int left, int top, int width, int height, Themes.ITheme theme, IReadOnlyDictionary<string, Window> windows)
		{
			BlitDesktopRegion(left, top, width, height, theme);

			// Invalidate any windows that overlap with this area to redraw them
			foreach (var window in windows.Values)
			{
				var windowRect = new Rectangle(window.Left, window.Top, window.Width, window.Height);
				var clearRect = new Rectangle(left, top, width, height);
				if (GeometryHelpers.DoesRectangleIntersect(windowRect, clearRect))
				{
					window.Invalidate(Invalidation.Relayout);
				}
			}
		}

		/// <summary>
		/// Fills the entire desktop area with the theme's background character and colors.
		/// Used for initializing the desktop background.
		/// </summary>
		/// <param name="theme">The theme to use for desktop colors.</param>
		/// <param name="screenWidth">The width of the screen.</param>
		/// <param name="screenHeight">The height of the screen.</param>
		public void FillDesktopBackground(Themes.ITheme theme, int screenWidth, int screenHeight)
		{
			var service = _consoleWindowSystem.DesktopBackgroundService;
			var desktopDims = _consoleWindowSystem.DesktopDimensions;
			service.Render(screenWidth, desktopDims.Height);

			if (service.HasBuffer)
			{
				var desktopY = _consoleWindowSystem.DesktopUpperLeft.Y;
				var blitHeight = Math.Min(desktopDims.Height, screenHeight);
				for (int y = 0; y < blitHeight; y++)
				{
					int effectiveWidth = Math.Min(screenWidth, _consoleWindowSystem.ConsoleDriver.ScreenSize.Width);
					if (effectiveWidth <= 0) continue;
					_consoleWindowSystem.ConsoleDriver.WriteBufferRegion(
						0, y + desktopY, service.Buffer!, 0, y, effectiveWidth,
						theme.DesktopBackgroundColor ?? theme.WindowBackgroundColor);
				}
			}
			else
			{
				FillRect(0, 0, screenWidth, screenHeight,
					theme.DesktopBackgroundChar, theme.DesktopBackgroundColor, theme.DesktopForegroundColor);
			}
		}

		/// <summary>
		/// Blits a rectangular desktop region from the cached background buffer to the console driver.
		/// Falls back to flat fill if the cached buffer is not available.
		/// Coordinates are in desktop-relative space (same as FillRect).
		/// </summary>
		/// <param name="left">Left coordinate in desktop space.</param>
		/// <param name="top">Top coordinate in desktop space.</param>
		/// <param name="width">Width of the region.</param>
		/// <param name="height">Height of the region.</param>
		/// <param name="theme">Theme for fallback colors.</param>
		public void BlitDesktopRegion(int left, int top, int width, int height, Themes.ITheme theme)
		{
			// The part before the desktop's origin is not there to paint.
			if (left < 0) { width += left; left = 0; }
			if (top < 0) { height += top; top = 0; }

			if (width <= 0 || height <= 0)
				return;

			var service = _consoleWindowSystem.DesktopBackgroundService;

			if (service.HasBuffer)
			{
				var desktopY = _consoleWindowSystem.DesktopUpperLeft.Y;
				var desktopHeight = _consoleWindowSystem.DesktopDimensions.Height;
				var screenWidth = _consoleWindowSystem.ConsoleDriver.ScreenSize.Width;

				for (int y = 0; y < height; y++)
				{
					if (top + y >= desktopHeight) break;

					int effectiveWidth = Math.Min(width, screenWidth - left);
					if (effectiveWidth <= 0) continue;

					// Clamp source coordinates to buffer bounds
					if (left >= service.Buffer!.Width || top + y >= service.Buffer.Height) continue;
					effectiveWidth = Math.Min(effectiveWidth, service.Buffer.Width - left);

					_consoleWindowSystem.ConsoleDriver.WriteBufferRegion(
						left, top + y + desktopY, service.Buffer, left, top + y, effectiveWidth,
						theme.DesktopBackgroundColor ?? theme.WindowBackgroundColor);
				}
			}
			else
			{
				FillRect(left, top, width, height,
					theme.DesktopBackgroundChar, theme.DesktopBackgroundColor, theme.DesktopForegroundColor);
			}
		}

		/// <summary>
		/// Gets the rectangular regions where two windows overlap.
		/// </summary>
		/// <param name="window1">The first window.</param>
		/// <param name="window2">The second window.</param>
		/// <returns>A list of rectangles representing the overlapping areas. Empty if windows do not overlap.</returns>
		public List<Rectangle> GetOverlappingRegions(Window window1, Window window2)
		{
			var overlappingRegions = new List<Rectangle>();

			int left = Math.Max(window1.Left, window2.Left);
			int top = Math.Max(window1.Top, window2.Top);
			int right = Math.Min(window1.Left + window1.Width, window2.Left + window2.Width);
			int bottom = Math.Min(window1.Top + window1.Height, window2.Top + window2.Height);

			if (left < right && top < bottom)
			{
				overlappingRegions.Add(new Rectangle(left, top, right - left, bottom - top));
			}

			return overlappingRegions;
		}

		/// <summary>
		/// Gets all windows that overlap with the specified window using iterative BFS.
		/// This avoids unbounded recursion and is more efficient than the recursive approach.
		/// </summary>
		/// <param name="window">The window to check for overlaps.</param>
		/// <param name="visited">Optional set of already visited windows (ignored, kept for compatibility).</param>
		/// <returns>A set of all windows that form an overlapping chain with the specified window.</returns>
		public HashSet<Window> GetOverlappingWindows(Window window, HashSet<Window>? visited = null)
		{
			var result = new HashSet<Window>();
			var queue = new Queue<Window>();
			queue.Enqueue(window);

			while (queue.Count > 0)
			{
				var current = queue.Dequeue();
				if (!result.Add(current))
					continue;

				foreach (var other in _consoleWindowSystem.Windows.Values)
				{
					// Skip minimized windows - they're invisible and don't overlap
					if (other.State == WindowState.Minimized)
						continue;

					if (result.Contains(other))
						continue;

					if (IsOverlapping(current, other))
					{
						queue.Enqueue(other);
					}
				}
			}

			return result;
		}

		/// <summary>
		/// Determines whether two windows overlap each other.
		/// </summary>
		/// <param name="window1">The first window.</param>
		/// <param name="window2">The second window.</param>
		/// <returns>True if the windows overlap; otherwise, false.</returns>
		public bool IsOverlapping(Window window1, Window window2)
		{
			return window1.Left < window2.Left + window2.Width &&
				   window1.Left + window1.Width > window2.Left &&
				   window1.Top < window2.Top + window2.Height &&
				   window1.Top + window1.Height > window2.Top;
		}

		/// <summary>
		/// Renders a specific region of a window. Used for partial window updates.
		/// </summary>
		/// <param name="window">The window to render.</param>
		/// <param name="region">The rectangular region to render.</param>
		public void RenderRegion(Window window, Rectangle region)
		{
			// Skip rendering entirely for minimized windows
			if (window.State == WindowState.Minimized)
			{
				return;
			}

			// Skip screen output if render lock is enabled, but still do internal work
			if (window.RenderLock)
			{
				// Trigger internal work if dirty (keeps CharacterBuffer up-to-date)
				if (window.PendingWork != FrameWork.None)
				{
					// Create dummy region covering entire window for internal rendering
					var fullRegion = new List<Rectangle>
				{
					new Rectangle(window.Left, window.Top, window.Width, window.Height)
				};

					// Trigger internal measure/layout/paint but don't output to screen
					window.EnsureContentReady(fullRegion);
				}

				return;  // Don't output to screen
			}

			var visibleRegions = new List<Rectangle> { region };

			// Fill the background only for the visible regions
			// Skip for transparent windows — compositing path handles each cell
			if (window.BackgroundColor.A == 255)
			{
				foreach (var visibleRegion in visibleRegions)
				{
					FillRect(visibleRegion.Left, visibleRegion.Top, visibleRegion.Width, visibleRegion.Height, ' ', window.BackgroundColor, null);
				}
			}

			// Rebuild content before drawing borders so the border scrollbar reflects the
			// current content height rather than the previous frame's (see issue #31).
			var buffer = window.EnsureContentReady(visibleRegions);

			// Draw window borders - these might be partially hidden but the drawing functions
			// will handle clipping against screen boundaries
			window.BorderRenderer?.RenderBorders(visibleRegions);

			// Composite border cells for transparent windows
			if (window.BackgroundColor.A < 255)
				CompositeBorders(window, visibleRegions);

			if (buffer != null)
			{
				RenderVisibleWindowContentFromBuffer(window, buffer, visibleRegions);
			}
		}

		/// <summary>
		/// Renders a complete window including borders, content, and scrollbars.
		/// Handles visibility calculations for overlapping windows.
		/// </summary>
		/// <param name="window">The window to render.</param>
		public void RenderWindow(Window window)
		{
			// Skip rendering entirely for minimized windows
			if (window.State == WindowState.Minimized)
			{
				return;
			}

			// Skip screen output if render lock is enabled, but still do internal work
			if (window.RenderLock)
			{
				// Trigger internal work if dirty (keeps CharacterBuffer up-to-date)
				if (window.PendingWork != FrameWork.None)
				{
					// Create dummy region covering entire window for internal rendering
					var fullRegion = new List<Rectangle>
				{
					new Rectangle(window.Left, window.Top, window.Width, window.Height)
				};

					// Trigger internal measure/layout/paint but don't output to screen
					window.EnsureContentReady(fullRegion);
				}

				return;  // Don't output to screen
			}



			Point desktopTopLeftCorner = _consoleWindowSystem.DesktopUpperLeft;
			Point desktopBottomRightCorner = _consoleWindowSystem.DesktopBottomRight;

			if (IsWindowOutOfBounds(window, desktopTopLeftCorner, desktopBottomRightCorner))
			{
				return;
			}

			// Get all windows that potentially overlap with this window
			// Exclude minimized windows - they're invisible and shouldn't block rendering
			_overlappingWindowsPool.Clear();
			foreach (var w in _consoleWindowSystem.Windows.Values)
			{
				if (w != window &&
					w.ZIndex > window.ZIndex &&
					w.State != WindowState.Minimized &&
					IsOverlapping(window, w))
				{
					_overlappingWindowsPool.Add(w);
				}
			}
			_overlappingWindowsPool.Sort((a, b) => a.ZIndex.CompareTo(b.ZIndex));

			// Calculate visible regions
			// No-copy: the result is a pooled buffer, iterated here and never retained.
			var visibleRegions = _consoleWindowSystem.VisibleRegions.CalculateVisibleRegionsNoCopy(window, _overlappingWindowsPool);

			if (visibleRegions.Count == 0)
			{
				// Window is completely covered - skip rendering but keep dirty.
				// When the covering window moves away and exposes this window,
				// InvalidateExposedRegions will trigger a re-render where visible regions will exist.
				//
				// Unless what covers it is translucent: that window composites this one's buffer, so
				// the buffer has to be current even though nothing is written to the screen from here.
				if (_overlappingWindowsPool.Exists(w => w.BackgroundColor.A < 255))
				{
					window.EnsureContentReady(new List<Rectangle>
					{
						new Rectangle(window.Left, window.Top, window.Width, window.Height)
					});
				}
				return;
			}

			// Fill the background only for the visible regions
			// Can be disabled via ClearDestinationOnWindowMove option to reduce flicker during moves
			// Skip for transparent windows — compositing path handles each cell
			if (_consoleWindowSystem.Options.ClearDestinationOnWindowMove && window.BackgroundColor.A == 255)
			{
				foreach (var region in visibleRegions)
				{
					FillRect(region.Left, region.Top, region.Width, region.Height, ' ', window.BackgroundColor, null);
				}
			}

			// Rebuild content (measure/layout/paint) BEFORE drawing borders. The border
			// scrollbar is derived from window.TotalLines (the laid-out content height); if
			// borders are drawn first, the scrollbar reflects the previous frame's content
			// size. After a resize that shrinks the content (e.g. restoring from a maximized
			// OS window), that leaves a stale scrollbar drawn until the next frame (issue #31).
			var buffer = window.EnsureContentReady(visibleRegions);

			// Draw window borders - these might be partially hidden but the drawing functions
			// will handle clipping against screen boundaries
			window.BorderRenderer?.RenderBorders(visibleRegions);

			// Composite border cells for transparent windows
			if (window.BackgroundColor.A < 255)
				CompositeBorders(window, visibleRegions);

			if (buffer != null)
			{
				RenderVisibleWindowContentFromBuffer(window, buffer, visibleRegions);
			}
		}


		private bool IsWindowOutOfBounds(Window window, Point desktopTopLeftCorner, Point desktopBottomRightCorner)
		{
			// The bottom right corner is the last cell of the desktop, not one past it.
			int top = window.Top + _consoleWindowSystem.DesktopUpperLeft.Y;
			return window.Left + window.Width <= desktopTopLeftCorner.X || top + window.Height <= desktopTopLeftCorner.Y ||
				   window.Left > desktopBottomRightCorner.X || top > desktopBottomRightCorner.Y;
		}

		/// <summary>
		/// Renders visible window content by copying cells directly from the CharacterBuffer
		/// to the console driver, bypassing ANSI string serialization and parsing.
		/// </summary>
		private void RenderVisibleWindowContentFromBuffer(Window window, CharacterBuffer buffer, List<Rectangle> visibleRegions)
		{
			var windowLeft = window.Left;
			var windowTop = window.Top;
			var windowWidth = window.Width;
			var desktopUpperLeftY = _consoleWindowSystem.DesktopUpperLeft.Y;
			var bufferHeight = buffer.Height;

			// Fast path: fully opaque window — no compositing needed
			if (window.BackgroundColor.A == 255)
			{
				RenderVisibleWindowContentOpaque(window, buffer, visibleRegions, windowLeft, windowTop, windowWidth, desktopUpperLeftY, bufferHeight);
				return;
			}

			// Compositing path: window has semi-transparent background (Mica-style)
			RenderVisibleWindowContentComposited(window, buffer, visibleRegions, windowLeft, windowTop, windowWidth, desktopUpperLeftY, bufferHeight);
		}

		/// <summary>
		/// Fast path for fully opaque windows — direct buffer-to-driver copy with no compositing.
		/// </summary>
		private void RenderVisibleWindowContentOpaque(Window window, CharacterBuffer buffer, List<Rectangle> visibleRegions,
			int windowLeft, int windowTop, int windowWidth, int desktopUpperLeftY, int bufferHeight)
		{
			for (var y = 0; y < bufferHeight; y++)
			{
				if (windowTop + window.InsetTop + y >= _consoleWindowSystem.DesktopDimensions.Height) break;

				foreach (var region in visibleRegions)
				{
					if (window.Top + y + window.InsetTop >= region.Top && window.Top + y + window.InsetTop < region.Top + region.Height)
					{
						int contentLeft = Math.Max(windowLeft + window.InsetLeft, region.Left);
						// Right edge is bounded by the ACTUAL painted content width (buffer.Width), not
						// just InsetRight. For a frameless window that reserves its last column for a
						// scrollbar, the buffer is one column narrower than ContentWidth, so this stops the
						// blit before the scrollbar column. For all other windows buffer.Width equals the
						// content width, so this is unchanged.
						int contentRightEdge = windowLeft + window.InsetLeft + buffer.Width;
						int contentRight = Math.Min(Math.Min(windowLeft + windowWidth - window.InsetRight, contentRightEdge), region.Left + region.Width);
						int contentWidth = contentRight - contentLeft;

						if (contentWidth <= 0) continue;

						int startOffset = Math.Max(0, contentLeft - (windowLeft + window.InsetLeft));

						_consoleWindowSystem.ConsoleDriver.WriteBufferRegion(
							contentLeft,
							windowTop + desktopUpperLeftY + y + window.InsetTop,
							buffer,
							startOffset,
							y,
							contentWidth,
							window.BackgroundColor);
					}
				}
			}
		}

		/// <summary>
		/// Compositing path for semi-transparent windows. Resolves each cell against
		/// the windows below and desktop background for Mica-style transparency.
		/// </summary>
		private void RenderVisibleWindowContentComposited(Window window, CharacterBuffer buffer, List<Rectangle> visibleRegions,
			int windowLeft, int windowTop, int windowWidth, int desktopUpperLeftY, int bufferHeight)
		{
			// Guard: window may have been closed between dirty-check and render
			if (windowWidth <= 0 || bufferHeight <= 0)
				return;

			// Build sorted windows list (descending Z-order) once for this window render
			_compositingWindowsPool.Clear();
			foreach (var w in _consoleWindowSystem.Windows.Values)
			{
				if (w != window && w.State != WindowState.Minimized)
					_compositingWindowsPool.Add(w);
			}
			_compositingWindowsPool.Sort((a, b) => b.ZIndex.CompareTo(a.ZIndex)); // descending

			// Ensure scratch buffer is large enough for the widest row
			int scratchWidth = Math.Max(1, windowWidth);
			if (_scratchBuffer == null || _scratchBuffer.Width < scratchWidth)
			{
				_scratchBuffer = new CharacterBuffer(scratchWidth, 1);
			}

			for (var y = 0; y < bufferHeight; y++)
			{
				if (windowTop + window.InsetTop + y >= _consoleWindowSystem.DesktopDimensions.Height) break;

				foreach (var region in visibleRegions)
				{
					if (window.Top + y + window.InsetTop >= region.Top && window.Top + y + window.InsetTop < region.Top + region.Height)
					{
						int contentLeft = Math.Max(windowLeft + window.InsetLeft, region.Left);
						// Bound the right edge by the actual painted content width (buffer.Width) so a
						// frameless window's reserved scrollbar column is not overwritten by the content
						// blit. Unchanged for other windows (buffer.Width == content width).
						int contentRightEdge = windowLeft + window.InsetLeft + buffer.Width;
						int contentRight = Math.Min(Math.Min(windowLeft + windowWidth - window.InsetRight, contentRightEdge), region.Left + region.Width);
						int contentWidth = contentRight - contentLeft;

						if (contentWidth <= 0) continue;

						int startOffset = Math.Max(0, contentLeft - (windowLeft + window.InsetLeft));

						// Resize scratch buffer if needed (width might have changed)
						if (_scratchBuffer.Width < contentWidth)
						{
							_scratchBuffer = new CharacterBuffer(contentWidth, 1);
						}

						// Composite each cell in this row segment
						bool previousFromBelow = false;
						for (int i = 0; i < contentWidth; i++)
						{
							int bufX = startOffset + i;
							var cell = buffer.GetCell(bufX, y);
							int screenX = contentLeft + i;
							int screenY = window.Top + y + window.InsetTop;

							if (cell.Background.A == 255)
							{
								// Cell is fully opaque — no compositing needed
								if (previousFromBelow &&
									ResolveCellBelow(screenX, screenY, window.ZIndex, _compositingWindowsPool, 0).IsWideContinuation)
									BlankScratchCell(i - 1);
								previousFromBelow = false;
								_scratchBuffer.SetCellDirect(i, 0, cell);
							}
							else
							{
								// Resolve the cell below at this screen position
								var cellBelow = ResolveCellBelow(screenX, screenY, window.ZIndex, _compositingWindowsPool, 0);
								var brush = window.TransparencyBrush;

								// Compute effective background from below — block chars use fg as visual bg
								var effectiveBgBelow = IsBlockCharacter(cellBelow.Character)
									? cellBelow.Foreground : cellBelow.Background;

								// PreserveTerminalTransparency: if the bottom of the stack is
								// terminal-transparent (A=0), skip compositing and pass A=0 through
								// so FormatCellAnsi emits \x1b[49m.
								if (effectiveBgBelow.A == 0 &&
									_consoleWindowSystem.Options.TerminalTransparencyMode ==
									Configuration.TerminalTransparencyMode.PreserveTerminalTransparency)
								{
									var passthrough = new Cell(cell.Character, cell.Foreground,
										Color.Transparent, cell.Decorations);
									passthrough.IsWideContinuation = cell.IsWideContinuation;
									passthrough.Combiners = cell.Combiners;
									_scratchBuffer.SetCellDirect(i, 0, passthrough);
									previousFromBelow = false;
									continue;
								}

								Cell composited;
								if (brush != null)
								{
									composited = CompositeWithBrush(cell, cellBelow, effectiveBgBelow, brush);
								}
								else
								{
									// Default: true transparency — bg at raw alpha, character bubble-up
									// with parabolic fg fade
									composited = CompositeDefault(cell, cellBelow, effectiveBgBelow);
								}

								_scratchBuffer.SetCellDirect(i, 0, composited);

								// A wide character below shows whole or not at all: one half beside a
								// letter of this window would push the row out of line.
								bool fromBelow = ShowsCharacterBelow(cell, cellBelow, brush);
								if (i > 0 && cellBelow.IsWideContinuation && fromBelow != previousFromBelow)
									BlankScratchCell(fromBelow ? i : i - 1);
								previousFromBelow = fromBelow;
							}
						}

						// Write the composited row to the driver
						_consoleWindowSystem.ConsoleDriver.WriteBufferRegion(
							contentLeft,
							windowTop + desktopUpperLeftY + y + window.InsetTop,
							_scratchBuffer,
							0,
							0,
							contentWidth,
							window.BackgroundColor);
					}
				}
			}
		}

		/// <summary>
		/// Re-renders border cells of a transparent window with composited backgrounds.
		/// Called after BorderRenderer.RenderBorders has written un-composited borders.
		/// Reads characters/foreground from the cached border buffers, computes fresh
		/// composited backgrounds, and overwrites the driver cells.
		/// </summary>
		private void CompositeBorders(Window window, List<Rectangle> visibleRegions)
		{
			var borderRenderer = window.BorderRenderer;
			if (borderRenderer == null)
				return;

			var driver = _consoleWindowSystem.ConsoleDriver;
			var desktopUpperLeftY = _consoleWindowSystem.DesktopUpperLeft.Y;
			var windowBg = window.BackgroundColor;

			// Build compositing windows pool for this window
			_compositingWindowsPool.Clear();
			foreach (var w in _consoleWindowSystem.Windows.Values)
			{
				if (w != window && w.State != WindowState.Minimized)
					_compositingWindowsPool.Add(w);
			}
			_compositingWindowsPool.Sort((a, b) => b.ZIndex.CompareTo(a.ZIndex));

			var cachedTop = borderRenderer._cachedTopBorder;
			var cachedBottom = borderRenderer._cachedBottomBorder;

			foreach (var region in visibleRegions)
			{
				if (region.Top == window.Top && cachedTop != null)
					CompositeBorderRow(window, region, cachedTop, window.Top);

				if (region.Top + region.Height == window.Top + window.Height && cachedBottom != null)
					CompositeBorderRow(window, region, cachedBottom, window.Top + window.Height - 1);
			}

			// Vertical borders (left and right columns)
			bool isActive = window.GetIsActive();
			var borderFg = isActive ? window.ActiveBorderForegroundColor : window.InactiveBorderForegroundColor;

			for (int y = 1; y < window.Height - 1; y++)
			{
				int screenY = window.Top + y;
				if (screenY + desktopUpperLeftY > _consoleWindowSystem.DesktopBottomRight.Y) break;

				foreach (var region in visibleRegions)
				{
					if (screenY >= region.Top && screenY < region.Top + region.Height)
					{
						// Left border
						if (window.Left >= region.Left && window.Left < region.Left + region.Width)
						{
							var cellBelow = ResolveCellBelow(window.Left, screenY, window.ZIndex, _compositingWindowsPool, 0);
							var resolvedBg = Color.Blend(windowBg, cellBelow.Background);
							var resolvedFg = Color.Blend(borderFg, resolvedBg);

							// Read back the character that was written (scrollbar, border char, etc.)
							// by re-reading from what BorderRenderer wrote
							// For left border, it's always the vertical border char
							var chars = SharpConsoleUI.Drawing.BoxChars.FromBorderStyle(window.BorderStyle, isActive);
							driver.SetNarrowCell(window.Left, screenY + desktopUpperLeftY,
								window.BorderStyle == BorderStyle.None ? ' ' : chars.Vertical,
								resolvedFg, resolvedBg);
						}

						// Right border
						int rightX = window.Left + window.Width - 1;
						if (rightX >= region.Left && rightX < region.Left + region.Width)
						{
							var cellBelow = ResolveCellBelow(rightX, screenY, window.ZIndex, _compositingWindowsPool, 0);
							var resolvedBg = Color.Blend(windowBg, cellBelow.Background);

							// Right border may have scrollbar — read the character from what was already rendered.
							// We can't easily determine scrollbar state here, so we read the border char.
							// BorderRenderer already wrote the correct character; we just need to re-write with composited colors.
							// Unfortunately we can't read back from the driver easily, so we replicate the char logic.
							var contentHeight = window.TotalLines;
							var visibleHeight = window.ContentHeight;
							var scrollbarVisible = window.IsScrollable && contentHeight > visibleHeight;

							char borderChar;
							Color fg;
							if (scrollbarVisible && window.Height > 2)
							{
								var scrollPosition = (float)window.ScrollOffset / Math.Max(1, contentHeight - visibleHeight);
								var scrollbarPosition = (int)(scrollPosition * (visibleHeight - 1));
								borderChar = (y - 1) == scrollbarPosition ? '█' : '░';
								fg = Color.Blend(borderFg, resolvedBg);
							}
							else
							{
								var chars = SharpConsoleUI.Drawing.BoxChars.FromBorderStyle(window.BorderStyle, isActive);
								borderChar = window.BorderStyle == BorderStyle.None ? ' ' : chars.Vertical;
								fg = Color.Blend(
									window.BorderStyle == BorderStyle.None ? window.ForegroundColor : borderFg,
									resolvedBg);
							}

							driver.SetNarrowCell(rightX, screenY + desktopUpperLeftY, borderChar, fg, resolvedBg);
						}
					}
				}
			}
		}

		/// <summary>
		/// Composites the visible part of a cached top or bottom border row. Written as whole cells, so
		/// that an emoji in the title keeps its rune and its second column.
		/// </summary>
		private void CompositeBorderRow(Window window, Rectangle region, CharacterBuffer cached, int row)
		{
			int startX = Math.Max(region.Left, window.Left);
			int width = Math.Min(Math.Min(region.Right, window.Left + window.Width), window.Left + cached.Width) - startX;
			if (width <= 0) return;

			if (_scratchBuffer == null || _scratchBuffer.Width < width)
				_scratchBuffer = new CharacterBuffer(width, 1);

			for (int i = 0; i < width; i++)
			{
				var cell = cached.GetCell(startX - window.Left + i, 0);
				var cellBelow = ResolveCellBelow(startX + i, row, window.ZIndex, _compositingWindowsPool, 0);
				cell.Background = Color.Blend(window.BackgroundColor, cellBelow.Background);
				cell.Foreground = Color.Blend(cell.Foreground, cell.Background);
				_scratchBuffer.SetCellDirect(i, 0, cell);
			}

			_consoleWindowSystem.ConsoleDriver.WriteBufferRegion(startX, row + _consoleWindowSystem.DesktopUpperLeft.Y,
				_scratchBuffer, 0, 0, width, window.BackgroundColor);
		}

		/// <summary>Leaves only the background of a cell in the scratch row.</summary>
		private void BlankScratchCell(int x)
		{
			var cell = _scratchBuffer!.GetCell(x, 0);
			_scratchBuffer.SetCellDirect(x, 0, new Cell(' ', cell.Foreground, cell.Background));
		}

		/// <summary>
		/// Whether the character of the cell below shows through an empty cell of a translucent window.
		/// The second half of a wide character is not empty, although it holds a space.
		/// </summary>
		private static bool ShowsCharacterBelow(Cell topCell, Cell cellBelow, Rendering.TransparencyBrush? brush)
		{
			bool styleShowsCharacters = brush == null
				|| brush.Style == Rendering.TransparencyStyle.Acrylic
				|| (brush.Style == Rendering.TransparencyStyle.Custom && brush.CompositeFunc == null);
			var spaceRune = new Rune(' ');
			return styleShowsCharacters &&
				topCell.Character == spaceRune && topCell.Combiners == null && !topCell.IsWideContinuation &&
				(cellBelow.Character != spaceRune || cellBelow.IsWideContinuation) &&
				!IsBlockCharacter(cellBelow.Character);
		}

		/// <summary>
		/// Default transparency compositing: bg at raw alpha, character bubble-up with parabolic fg fade.
		/// Block characters use their foreground as effective background.
		/// </summary>
		private static Cell CompositeDefault(Cell topCell, Cell cellBelow, Color effectiveBgBelow)
		{
			var resolvedBg = Color.Blend(topCell.Background, effectiveBgBelow);

			if (ShowsCharacterBelow(topCell, cellBelow, null))
			{
				// Character bubble-up with parabolic fg fade:
				// fadeAlpha = 1 - (1 - α/255)² — fg fades faster than bg
				byte overlayAlpha = topCell.Background.A;
				double t = 1.0 - overlayAlpha / 255.0;
				byte fadeAlpha = (byte)(255 * (1.0 - t * t));
				var fadeMask = new Color(resolvedBg.R, resolvedBg.G, resolvedBg.B, fadeAlpha);
				var fadedFg = Color.Blend(fadeMask, cellBelow.Foreground);
				var result = new Cell(cellBelow.Character, fadedFg, resolvedBg, cellBelow.Decorations);
				result.IsWideContinuation = cellBelow.IsWideContinuation;
				result.Combiners = cellBelow.Combiners;
				return result;
			}
			else
			{
				var resolvedFg = Color.Blend(topCell.Foreground, resolvedBg);
				var result = new Cell(topCell.Character, resolvedFg, resolvedBg, topCell.Decorations);
				result.IsWideContinuation = topCell.IsWideContinuation;
				result.Combiners = topCell.Combiners;
				return result;
			}
		}

		/// <summary>
		/// Brush-based compositing: dispatches to Acrylic, Mica, Tinted, or Custom style.
		/// </summary>
		private static Cell CompositeWithBrush(Cell topCell, Cell cellBelow, Color effectiveBgBelow, Rendering.TransparencyBrush brush)
		{
			switch (brush.Style)
			{
				case Rendering.TransparencyStyle.Acrylic:
					{
						// Gaussian bg blend (PerceivedCellColor) + character bubble-up + power fade
						var resolvedBg = Color.Blend(topCell.Background, PerceivedCellColor(cellBelow));
						if (ShowsCharacterBelow(topCell, cellBelow, brush))
						{
							byte overlayAlpha = topCell.Background.A;
							byte fadeAlpha = (byte)(255.0 * Math.Pow(overlayAlpha / 255.0, brush.FadeExponent));
							var fadeMask = new Color(resolvedBg.R, resolvedBg.G, resolvedBg.B, fadeAlpha);
							var fadedFg = Color.Blend(fadeMask, cellBelow.Foreground);
							var result = new Cell(cellBelow.Character, fadedFg, resolvedBg, cellBelow.Decorations);
							result.IsWideContinuation = cellBelow.IsWideContinuation;
							result.Combiners = cellBelow.Combiners;
							return result;
						}
						var resolvedFg = Color.Blend(topCell.Foreground, resolvedBg);
						var r = new Cell(topCell.Character, resolvedFg, resolvedBg, topCell.Decorations);
						r.IsWideContinuation = topCell.IsWideContinuation;
						r.Combiners = topCell.Combiners;
						return r;
					}

				case Rendering.TransparencyStyle.Mica:
					{
						// Gaussian bg blend, NO character bubble-up
						var resolvedBg = Color.Blend(topCell.Background, PerceivedCellColor(cellBelow));
						var resolvedFg = Color.Blend(topCell.Foreground, resolvedBg);
						var result = new Cell(topCell.Character, resolvedFg, resolvedBg, topCell.Decorations);
						result.IsWideContinuation = topCell.IsWideContinuation;
						result.Combiners = topCell.Combiners;
						return result;
					}

				case Rendering.TransparencyStyle.Tinted:
					{
						// Simple bg-only overlay — no fg influence, no bubble-up, no block guard
						var resolvedBg = Color.Blend(topCell.Background, cellBelow.Background);
						var resolvedFg = Color.Blend(topCell.Foreground, resolvedBg);
						var result = new Cell(topCell.Character, resolvedFg, resolvedBg, topCell.Decorations);
						result.IsWideContinuation = topCell.IsWideContinuation;
						result.Combiners = topCell.Combiners;
						return result;
					}

				case Rendering.TransparencyStyle.Custom when brush.CompositeFunc != null:
					return brush.CompositeFunc(topCell, cellBelow, topCell.Background.A);

				default:
					return CompositeDefault(topCell, cellBelow, effectiveBgBelow);
			}
		}

		private Cell ResolveCellBelow(int screenX, int screenY, int aboveZIndex, List<Window> sortedWindowsDesc, int depth)
		{
			if (depth > 20)
				return Cell.BlankWithBackground(_consoleWindowSystem.Theme.DesktopBackgroundColor ?? _consoleWindowSystem.Theme.WindowBackgroundColor);

			for (int i = 0; i < sortedWindowsDesc.Count; i++)
			{
				var w = sortedWindowsDesc[i];
				if (w.ZIndex >= aboveZIndex)
					continue;

				// Check if screen position falls within this window's full rectangle (including borders)
				if (screenX < w.Left || screenX >= w.Left + w.Width ||
					screenY < w.Top || screenY >= w.Top + w.Height)
					continue;

				// Determine if this is a border cell or content cell
				bool isBorderCell = w.BorderStyle != BorderStyle.Frameless &&
									(screenX == w.Left || screenX == w.Left + w.Width - 1 ||
									screenY == w.Top || screenY == w.Top + w.Height - 1);

				Cell cell;
				if (isBorderCell)
				{
					// Sample border cell from cached border buffers
					cell = SampleBorderCell(w, screenX, screenY);
				}
				else
				{
					// Content area — sample from ContentBuffer
					var contentBuffer = w.ContentBuffer;
					if (contentBuffer == null)
					{
						// Window exists here but buffer not ready — treat as opaque with its bg
						return Cell.BlankWithBackground(w.BackgroundColor.A == 255
							? w.BackgroundColor
							: Color.Blend(w.BackgroundColor, Cell.BlankWithBackground(
								_consoleWindowSystem.Theme.DesktopBackgroundColor ?? _consoleWindowSystem.Theme.WindowBackgroundColor).Background));
					}

					int bufX = screenX - (w.Left + w.InsetLeft);
					int bufY = screenY - (w.Top + w.InsetTop);

					if (bufX < 0 || bufX >= contentBuffer.Width || bufY < 0 || bufY >= contentBuffer.Height)
					{
						// Position within window rect but outside buffer — use window bg
						cell = Cell.BlankWithBackground(w.BackgroundColor);
					}
					else
					{
						cell = contentBuffer.GetCell(bufX, bufY);
					}
				}

				if (cell.Background.A == 255)
					return cell;

				// This window is also semi-transparent — recurse to composite against what's below
				var cellBelow = ResolveCellBelow(screenX, screenY, w.ZIndex, sortedWindowsDesc, depth + 1);
				var effectiveBgBelow = IsBlockCharacter(cellBelow.Character)
					? cellBelow.Foreground : cellBelow.Background;
				return CompositeDefault(cell, cellBelow, effectiveBgBelow);
			}

			// No window covers this position — sample desktop background
			var desktopService = _consoleWindowSystem.DesktopBackgroundService;
			if (desktopService.HasBuffer)
			{
				var desktopBuffer = desktopService.Buffer!;
				if (screenX >= 0 && screenX < desktopBuffer.Width &&
					screenY >= 0 && screenY < desktopBuffer.Height)
				{
					return desktopBuffer.GetCell(screenX, screenY);
				}
			}

			return Cell.BlankWithBackground(_consoleWindowSystem.Theme.DesktopBackgroundColor ?? _consoleWindowSystem.Theme.WindowBackgroundColor);
		}

		/// <summary>
		/// Returns true for block/fill characters whose foreground visually fills the entire cell,
		/// making them behave like background fills rather than text content.
		/// These should not bubble up through transparent overlays.
		/// </summary>
		private static bool IsBlockCharacter(Rune r)
		{
			int v = r.Value;
			return (v >= 0x2580 && v <= 0x259F) || v == 0x25A0;
		}

		/// <summary>
		/// Estimates what fraction of a cell a character visually covers (0–255 scale).
		/// Used to compute a "perceived cell color" by blending fg and bg, approximating
		/// a Gaussian blur of the cell's visual appearance for compositing.
		/// </summary>
		private static byte EstimateGlyphCoverage(Rune r)
		{
			int v = r.Value;

			if (v == ' ' || v == 0)
				return 0;

			if (v >= 0x2580 && v <= 0x259F)
			{
				return v switch
				{
					0x2588 => 255,
					0x2580 or 0x2584 or 0x258C or 0x2590 => 128,
					0x2591 => 64,
					0x2592 => 128,
					0x2593 => 192,
					_ => 128,
				};
			}

			if (v == 0x25A0) return 255;

			return 90; // typical text ~35% coverage
		}

		/// <summary>
		/// Computes the perceived visual color of a cell by blending its foreground into
		/// its background weighted by estimated glyph coverage. Approximates a Gaussian
		/// blur of the cell's appearance for use in transparency compositing.
		/// </summary>
		private static Color PerceivedCellColor(Cell cell)
		{
			byte coverage = EstimateGlyphCoverage(cell.Character);
			if (coverage == 0)
				return cell.Background;
			if (coverage == 255)
				return cell.Foreground;

			return Color.Blend(
				new Color(cell.Foreground.R, cell.Foreground.G, cell.Foreground.B, coverage),
				cell.Background);
		}

		/// <summary>
		/// Samples a border cell from a window's cached border buffers or reconstructs it
		/// from the window's border style and colors. Used by ResolveCellBelow to resolve
		/// border cells of windows underneath a transparent window.
		/// </summary>
		private Cell SampleBorderCell(Window w, int screenX, int screenY)
		{
			var bg = w.BackgroundColor;
			bool isActive = w.GetIsActive();
			var borderFg = isActive ? w.ActiveBorderForegroundColor : w.InactiveBorderForegroundColor;

			// Top border row
			if (screenY == w.Top)
			{
				var cachedTop = w.BorderRenderer?._cachedTopBorder;
				if (cachedTop != null)
				{
					int srcX = screenX - w.Left;
					if (srcX >= 0 && srcX < cachedTop.Width)
					{
						var cached = cachedTop.GetCell(srcX, 0);
						// Cached buffer has pre-blended colors — use raw border fg instead.
						// The character and decorations are correct, only colors need reconstruction.
						return new Cell(cached.Character, borderFg, bg, cached.Decorations);
					}
				}
				return Cell.BlankWithBackground(bg);
			}

			// Bottom border row
			if (screenY == w.Top + w.Height - 1)
			{
				var cachedBottom = w.BorderRenderer?._cachedBottomBorder;
				if (cachedBottom != null)
				{
					int srcX = screenX - w.Left;
					if (srcX >= 0 && srcX < cachedBottom.Width)
					{
						var cached = cachedBottom.GetCell(srcX, 0);
						return new Cell(cached.Character, borderFg, bg, cached.Decorations);
					}
				}
				return Cell.BlankWithBackground(bg);
			}

			// Vertical borders (left or right column)
			if (w.BorderStyle == BorderStyle.None)
				return new Cell(' ', w.ForegroundColor, bg);

			var chars = Drawing.BoxChars.FromBorderStyle(w.BorderStyle, isActive);
			return new Cell(chars.Vertical, borderFg, bg);
		}

	}
}
