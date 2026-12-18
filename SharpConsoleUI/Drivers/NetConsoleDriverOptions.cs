// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Drivers
{
	/// <summary>
	/// Configuration options for NetConsoleDriver.
	/// </summary>
	public class NetConsoleDriverOptions
	{
		/// <summary>
		/// Gets or sets the rendering mode for console output.
		/// </summary>
		public RenderMode RenderMode { get; set; } = RenderMode.Buffer;

		/// <summary>
		/// Gets or sets the buffer size for buffered rendering (in characters).
		/// Future use - currently not implemented but ready for enhancement.
		/// </summary>
		public int BufferSize { get; set; } = 8192;

		/// <summary>
		/// Gets or sets the cursor blink rate in milliseconds.
		/// Future use - currently not implemented but ready for enhancement.
		/// </summary>
		public int CursorBlinkRate { get; set; } = 500;

		/// <summary>
		/// Hardware cursor blink behavior, used as the system-wide default. Individual controls
		/// can override this per-cursor via <see cref="Core.ICursorBlinkProvider"/>.
		/// Default Blinking preserves conventional behavior.
		/// </summary>
		public Core.CursorBlink CursorBlink { get; set; } = Core.CursorBlink.Blinking;

		/// <summary>
		/// Wraps each frame in a synchronized update (DEC private mode 2026), so the terminal shows the
		/// frame whole rather than as it arrives. Off by default.
		/// </summary>
		/// <remarks>
		/// A terminal that does not know mode 2026 ignores the two sequences, so turning it on is safe;
		/// it is off by default only because it changes the bytes every frame writes.
		/// </remarks>
		public bool SynchronizedOutput { get; set; }

		/// <summary>
		/// Creates a default options instance with RenderMode.Buffer.
		/// </summary>
		public static NetConsoleDriverOptions Default => new()
		{
			RenderMode = RenderMode.Buffer
		};
	}
}
