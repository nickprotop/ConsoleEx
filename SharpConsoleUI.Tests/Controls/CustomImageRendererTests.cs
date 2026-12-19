// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Imaging;
using SharpConsoleUI.Layout;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

public class CustomImageRendererTests
{
	private sealed class StampRenderer : IImageRenderer
	{
		public int Paints;
		public int SourceChanges;
		public bool Disposed;

		public void Paint(CharacterBuffer buffer, LayoutRect destRect, LayoutRect clipRect, PixelBuffer source,
			ImageScaleMode scaleMode, int cropOffsetX, int cropOffsetY, int renderCols, int renderRows,
			Color windowBackground)
		{
			Paints++;
			buffer.SetNarrowCell(destRect.X, destRect.Y, new Rune('#'), Color.White, Color.Black);
		}

		public void OnSourceChanged() => SourceChanges++;

		public void Dispose() => Disposed = true;
	}

	private static PixelBuffer Pixels()
	{
		var pixels = new PixelBuffer(2, 2);
		pixels.SetPixel(0, 0, new ImagePixel(255, 0, 0));
		return pixels;
	}

	private static CharacterBuffer Paint(ImageControl control)
	{
		var buffer = new CharacterBuffer(80, 25);
		var bounds = new LayoutRect(0, 0, 40, 10);
		control.PaintDOM(buffer, bounds, bounds, Color.White, Color.Black);
		return buffer;
	}

	[Fact]
	public void AGivenRendererDrawsTheImage()
	{
		var renderer = new StampRenderer();
		var control = new ImageControl { Source = Pixels(), ScaleMode = ImageScaleMode.None, Renderer = renderer };

		var buffer = Paint(control);

		Assert.Equal(1, renderer.Paints);
		Assert.Equal(new Rune('#'), buffer.GetCell(0, 0).Character);
	}

	[Fact]
	public void WithNoRendererTheControlStillDrawsHalfBlocks()
	{
		var control = new ImageControl { Source = Pixels(), ScaleMode = ImageScaleMode.None };

		Assert.Null(control.Renderer);
		Assert.Equal(new Rune(ImagingDefaults.HalfBlockChar), Paint(control).GetCell(0, 0).Character);
	}

	[Fact]
	public void ClearingTheRendererGoesBackToHalfBlocks()
	{
		var renderer = new StampRenderer();
		var control = new ImageControl { Source = Pixels(), ScaleMode = ImageScaleMode.None, Renderer = renderer };
		Paint(control);

		control.Renderer = null;

		Assert.Equal(new Rune(ImagingDefaults.HalfBlockChar), Paint(control).GetCell(0, 0).Character);
		Assert.False(renderer.Disposed);
	}

	[Fact]
	public void AChangedSourceIsToldToTheGivenRenderer()
	{
		var renderer = new StampRenderer();
		var control = new ImageControl { Renderer = renderer };
		var before = renderer.SourceChanges;

		control.Source = Pixels();
		var afterSource = renderer.SourceChanges;
		control.InvalidateImageCache();

		Assert.True(afterSource > before);
		Assert.True(renderer.SourceChanges > afterSource);
	}

	[Fact]
	public void TheControlNeverDisposesARendererItWasGiven()
	{
		var renderer = new StampRenderer();
		var control = new ImageControl { Source = Pixels(), Renderer = renderer };
		Paint(control);

		control.Container = null;
		control.Renderer = new StampRenderer();
		control.Dispose();

		Assert.False(renderer.Disposed);
	}

	[Fact]
	public void TheBuilderSetsTheRenderer()
	{
		var renderer = new StampRenderer();

		var control = SharpConsoleUI.Builders.Controls.Image().WithSource(Pixels()).WithRenderer(renderer).Build();

		Assert.Same(renderer, control.Renderer);
	}
}
