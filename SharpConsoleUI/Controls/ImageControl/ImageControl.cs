// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Imaging;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Displays a PixelBuffer as a half-block image in a console window.
	/// Each character cell represents 2 vertical pixels.
	/// </summary>
	/// <remarks>
	/// This control does not implement <see cref="IColorRoleableControl"/>, so it has no semantic role and does
	/// not honour them: it has no single themed colour surface (it renders external image pixel data).
	/// </remarks>
	public class ImageControl : BaseControl
	{
		private PixelBuffer? _source;
		private ImageScaleMode _scaleMode = ImagingDefaults.DefaultScaleMode;
		private int _minimumWidth;
		private int _minimumHeight;

		private IImageRenderer? _renderer;
		private IImageRenderer? _customRenderer;

		/// <summary>
		/// The renderer that draws the image, or <c>null</c> (the default) to let the control choose:
		/// the Kitty graphics protocol where the driver supports it, half blocks elsewhere.
		/// </summary>
		/// <remarks>
		/// A renderer set here is used as it is and is never disposed by the control; the application
		/// owns it. Setting it releases the renderer the control had chosen for itself.
		/// </remarks>
		public IImageRenderer? Renderer
		{
			get => _customRenderer;
			set
			{
				if (ReferenceEquals(_customRenderer, value)) return;
				_customRenderer = value;
				_renderer?.Dispose();
				_renderer = null;
				_customRenderer?.OnSourceChanged();
				OnPropertyChanged();
				Invalidate(Invalidation.Repaint);
			}
		}

		/// <summary>The pixel buffer to render as an image.</summary>
		public PixelBuffer? Source
		{
			get => _source;
			set
			{
				_source = value;
				(_customRenderer ?? _renderer)?.OnSourceChanged();
				OnPropertyChanged();
				InvalidateRenderCache();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>How the image scales to fit available space.</summary>
		public ImageScaleMode ScaleMode
		{
			get => _scaleMode;
			set
			{
				if (_scaleMode == value) return;
				_scaleMode = value;
				OnPropertyChanged();
				InvalidateRenderCache();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Minimum measured width (in cells) for the control's layout box, including margins.
		/// Does not enlarge the drawn image — only pads the measured box. Default: 0.
		/// </summary>
		public int MinimumWidth
		{
			get => _minimumWidth;
			set
			{
				if (_minimumWidth == value) return;
				_minimumWidth = value;
				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <summary>
		/// Minimum measured height (in cells) for the control's layout box, including margins.
		/// Does not enlarge the drawn image — only pads the measured box. Default: 0.
		/// </summary>
		public int MinimumHeight
		{
			get => _minimumHeight;
			set
			{
				if (_minimumHeight == value) return;
				_minimumHeight = value;
				OnPropertyChanged();
				Invalidate(Invalidation.Relayout);
			}
		}

		/// <inheritdoc />
		/// <remarks>
		/// For <see cref="ImageScaleMode.None"/> returns the natural pixel-buffer width plus margins,
		/// so a host like ScrollablePanel can size its extent to the full image. For Fit / Fill / Stretch
		/// returns <c>null</c> because the displayed width is layout-determined.
		/// </remarks>
		public override int? ContentWidth
		{
			get
			{
				if (_source == null) return 0;
				if (_scaleMode == ImageScaleMode.None)
					return _source.Width + Margin.Left + Margin.Right;
				return null;
			}
		}

		/// <inheritdoc />
		/// <remarks>
		/// For <see cref="ImageScaleMode.None"/> returns the natural cell dimensions of the source image plus margins.
		/// For Fit / Fill / Stretch returns only the margin contribution, because the image footprint is
		/// determined by the layout pass and reporting a logical size would cause hosts (e.g. scroll
		/// containers) to over-allocate extent for an auto-scaling image.
		/// </remarks>
		public override System.Drawing.Size GetLogicalContentSize()
		{
			if (_source == null)
				return new System.Drawing.Size(Margin.Left + Margin.Right, Margin.Top + Margin.Bottom);

			if (_scaleMode != ImageScaleMode.None)
				return new System.Drawing.Size(Margin.Left + Margin.Right, Margin.Top + Margin.Bottom);

			int cellHeight = CellRowsFor(_source.Height);
			return new System.Drawing.Size(
				_source.Width + Margin.Left + Margin.Right,
				cellHeight + Margin.Top + Margin.Bottom);
		}

		/// <inheritdoc />
		public override IContainer? Container
		{
			get => base.Container;
			set
			{
				if (!ReferenceEquals(base.Container, value))
				{
					InvalidateRenderCache();
					_renderer?.Dispose();
					_renderer = null;
				}
				base.Container = value;
			}
		}

		/// <inheritdoc />
		public override LayoutSize MeasureDOM(LayoutConstraints constraints)
		{
			if (_source == null)
			{
				int emptyW = Math.Max(Margin.Left + Margin.Right, _minimumWidth);
				int emptyH = Math.Max(Margin.Top + Margin.Bottom, _minimumHeight);
				return new LayoutSize(
					Math.Clamp(emptyW, constraints.MinWidth, constraints.MaxWidth),
					Math.Clamp(emptyH, constraints.MinHeight, constraints.MaxHeight));
			}

			int naturalCellWidth = _source.Width;
			int naturalCellHeight = CellRowsFor(_source.Height);

			int constraintWidth = constraints.MaxWidth - Margin.Left - Margin.Right;
			int constraintHeight = constraints.MaxHeight - Margin.Top - Margin.Bottom;

			// Resolve bounded available space for Fit/Fill/Stretch; None uses natural.
			int availW = GetBoundedAvail(constraintWidth, naturalCellWidth,
				HorizontalAlignment == Layout.HorizontalAlignment.Stretch ||
				_scaleMode == ImageScaleMode.Fill || _scaleMode == ImageScaleMode.Stretch);
			int availH = GetBoundedAvail(constraintHeight, naturalCellHeight,
				VerticalAlignment == Layout.VerticalAlignment.Fill ||
				_scaleMode == ImageScaleMode.Fill || _scaleMode == ImageScaleMode.Stretch);

			var geom = ComputeRenderGeometry(availW, availH, naturalCellWidth, naturalCellHeight);

			int width = geom.cols + Margin.Left + Margin.Right;
			int height = geom.rows + Margin.Top + Margin.Bottom;

			width = Math.Max(width, _minimumWidth);
			height = Math.Max(height, _minimumHeight);

			return new LayoutSize(
				Math.Clamp(width, constraints.MinWidth, constraints.MaxWidth),
				Math.Clamp(height, constraints.MinHeight, constraints.MaxHeight));
		}

		/// <inheritdoc />
		public override void PaintDOM(CharacterBuffer buffer, LayoutRect bounds, LayoutRect clipRect,
			Color defaultForeground, Color defaultBackground)
		{
			SetActualBounds(bounds);

			Color bgColor = Container?.BackgroundColor ?? defaultBackground;
			Color fgColor = Container?.ForegroundColor ?? defaultForeground;

			// Intentional: margins render transparent so the window background (and any
			// Porter-Duff compositing layers beneath this control) show through. Using
			// bgColor here would opaquely paint the margin area and defeat compositing.
			var effectiveBg = Color.Transparent;

			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;

			ControlRenderingHelpers.FillTopMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);

			if (_source == null)
			{
				ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);
				return;
			}

			int availWidth = bounds.Width - Margin.Left - Margin.Right;
			int availHeight = bounds.Height - Margin.Top - Margin.Bottom;

			if (availWidth <= 0 || availHeight <= 0)
			{
				ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);
				return;
			}

			int srcCols = _source.Width;
			int srcRows = CellRowsFor(_source.Height);

			if (srcCols <= 0 || srcRows <= 0)
			{
				ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, startY, fgColor, effectiveBg);
				return;
			}

			var geom = ComputeRenderGeometry(availWidth, availHeight, srcCols, srcRows);
			int renderCols = geom.cols;
			int renderRows = geom.rows;
			int cropOffsetX = geom.cropX;
			int cropOffsetY = geom.cropY;

			var renderer = ResolveRenderer();
			int displayWidth = Math.Min(renderCols - cropOffsetX, availWidth);
			int displayHeight = Math.Min(renderRows - cropOffsetY, availHeight);
			var imageDestRect = new LayoutRect(startX, startY, displayWidth, displayHeight);

			renderer.Paint(buffer, imageDestRect, clipRect, _source, _scaleMode,
				cropOffsetX, cropOffsetY, renderCols, renderRows, bgColor);

			// Fill side margins and padding around the rendered image
			for (int cy = 0; cy < displayHeight && startY + cy < bounds.Bottom; cy++)
			{
				int y = startY + cy;
				if (y < clipRect.Y || y >= clipRect.Bottom) continue;

				if (Margin.Left > 0)
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(bounds.X, y, Margin.Left, 1), fgColor, effectiveBg);

				int contentEndX = startX + displayWidth;
				int rightPadWidth = bounds.Right - contentEndX;
				if (rightPadWidth > 0)
					ControlRenderingHelpers.FillRect(buffer, new LayoutRect(contentEndX, y, rightPadWidth, 1), fgColor, effectiveBg);
			}

			int contentEndY = startY + displayHeight;
			ControlRenderingHelpers.FillBottomMargin(buffer, bounds, clipRect, contentEndY, fgColor, effectiveBg);
		}

		/// <summary>
		/// Computes the render rectangle (inside <paramref name="bounds"/>, after margins) and
		/// crop offsets for the current source and scale mode, without painting. Intended for use
		/// by future graphics-protocol back-ends (e.g. Kitty/Sixel) that need to know the exposed
		/// pixel region of the image.
		/// </summary>
		/// <param name="bounds">The outer layout bounds assigned to this control.</param>
		/// <returns>
		/// A tuple of the render rectangle (inside margins) and the crop offsets into the rendered
		/// cell buffer. Returns an empty rect with zero offsets when the source is null or the
		/// available area is non-positive.
		/// </returns>
		protected internal (LayoutRect renderRect, int cropX, int cropY) GetRenderGeometry(LayoutRect bounds)
		{
			int startX = bounds.X + Margin.Left;
			int startY = bounds.Y + Margin.Top;
			int availWidth = bounds.Width - Margin.Left - Margin.Right;
			int availHeight = bounds.Height - Margin.Top - Margin.Bottom;

			if (_source == null || availWidth <= 0 || availHeight <= 0)
				return (new LayoutRect(startX, startY, 0, 0), 0, 0);

			int srcCols = _source.Width;
			int srcRows = CellRowsFor(_source.Height);
			if (srcCols <= 0 || srcRows <= 0)
				return (new LayoutRect(startX, startY, 0, 0), 0, 0);

			var geom = ComputeRenderGeometry(availWidth, availHeight, srcCols, srcRows);
			int displayWidth = Math.Min(geom.cols - geom.cropX, availWidth);
			int displayHeight = Math.Min(geom.rows - geom.cropY, availHeight);
			return (new LayoutRect(startX, startY, Math.Max(0, displayWidth), Math.Max(0, displayHeight)),
				geom.cropX, geom.cropY);
		}

		/// <summary>
		/// Single source of truth for scale-mode geometry. Returns rendered cell dimensions and
		/// (for Fill mode) the center-crop offsets into the rendered buffer. Called from both
		/// <see cref="MeasureDOM"/> and <see cref="PaintDOM"/>.
		/// </summary>
		private (int cols, int rows, int cropX, int cropY) ComputeRenderGeometry(
			int availWidth, int availHeight, int srcCols, int srcRows)
		{
			switch (_scaleMode)
			{
				case ImageScaleMode.None:
					return (srcCols, srcRows, 0, 0);

				case ImageScaleMode.Fit:
					{
						double scale = Math.Min((double)availWidth / srcCols, (double)availHeight / srcRows);
						int cols = Math.Max(1, (int)(srcCols * scale));
						int rows = Math.Max(1, (int)(srcRows * scale));
						return (cols, rows, 0, 0);
					}

				case ImageScaleMode.Fill:
					{
						double scale = Math.Max((double)availWidth / srcCols, (double)availHeight / srcRows);
						int cols = Math.Max(1, (int)Math.Ceiling(srcCols * scale));
						int rows = Math.Max(1, (int)Math.Ceiling(srcRows * scale));
						int cropX = Math.Max(0, (cols - availWidth) / 2);
						int cropY = Math.Max(0, (rows - availHeight) / 2);
						return (cols, rows, cropX, cropY);
					}

				case ImageScaleMode.Stretch:
				default:
					{
						int cols = Math.Max(1, availWidth);
						int rows = Math.Max(1, availHeight);
						return (cols, rows, 0, 0);
					}
			}
		}

		/// <summary>
		/// Converts a pixel height to the number of half-block rows required to display it.
		/// </summary>
		private static int CellRowsFor(int pixelHeight)
			=> (pixelHeight + ImagingDefaults.PixelsPerCell - 1) / ImagingDefaults.PixelsPerCell;

		/// <summary>
		/// Returns a bounded available dimension for layout. When the constraint is unbounded
		/// (e.g. ScrollablePanel passes int.MaxValue), falls back to natural size.
		/// </summary>
		private static int GetBoundedAvail(int constraint, int naturalSize, bool wantsExpand)
		{
			if (constraint <= ImagingDefaults.MaxImageDimension)
				return wantsExpand ? constraint : Math.Min(naturalSize, constraint);

			// Unbounded — use natural size (expanding into infinity makes no sense)
			return naturalSize;
		}

		/// <summary>
		/// Invalidates the renderer's internal cache. The next <see cref="PaintDOM"/> will
		/// re-render the image from the source pixel buffer. Callers that change external state
		/// which affects rendering (for example, swapping the theme that drives the container
		/// background) should invoke this to guarantee the cache is rebuilt.
		/// </summary>
		public void InvalidateImageCache()
		{
			(_customRenderer ?? _renderer)?.OnSourceChanged();
		}

		// Private alias kept so existing internal call sites need not change.
		private void InvalidateRenderCache() => InvalidateImageCache();

		/// <summary>
		/// Resolves the image renderer on first paint: <see cref="Renderer"/> if one was given, else
		/// KittyImageRenderer if the driver supports the Kitty graphics protocol, otherwise HalfBlockImageRenderer.
		/// </summary>
		private IImageRenderer ResolveRenderer()
		{
			if (_customRenderer != null)
				return _customRenderer;

			if (_renderer != null)
				return _renderer;

			var driver = Container?.GetConsoleWindowSystem?.ConsoleDriver;
			if (driver is IGraphicsProtocol gp && gp.SupportsKittyGraphics)
			{
				var kittyRenderer = new KittyImageRenderer(gp);
				kittyRenderer.SetContainer(Container);
				_renderer = kittyRenderer;
			}
			else
			{
				_renderer = new HalfBlockImageRenderer();
			}

			return _renderer;
		}

		/// <inheritdoc/>
		public override void DescribeState(IStateWriter w)
		{
			ArgumentNullException.ThrowIfNull(w);
			base.DescribeState(w);

			// Whether there is an image at all, and how big: an image control that
			// renders blank has usually been given nothing rather than drawn wrongly.
			w.Write("hasSource", Source != null);
			w.Write("sourceWidth", Source?.Width ?? 0);
			w.Write("sourceHeight", Source?.Height ?? 0);
			w.Write("scaleMode", ScaleMode.ToString());
		}

	}
}
