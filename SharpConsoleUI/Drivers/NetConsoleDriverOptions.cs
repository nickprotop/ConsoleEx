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
		/// Asks the terminal to report when its window gains or loses focus (DEC private mode 1004),
		/// and raises <see cref="IConsoleDriver.FocusChanged"/> when it does. Off by default.
		/// </summary>
		/// <remarks>
		/// Off by default because a focus report arrives as <c>ESC [ I</c> / <c>ESC [ O</c>, and with
		/// reporting off the parser has always read a bare <c>ESC [ I</c> as Tab. Turning it on changes
		/// that one sequence into a focus-in, so existing apps see no difference unless they ask.
		/// <para>Honoured by the Unix raw-mode reader only. The Windows console path does not decode
		/// the reports, so the mode is not requested there.</para>
		/// </remarks>
		public bool ReportFocus { get; set; }

		/// <summary>
		/// Creates a default options instance with RenderMode.Buffer.
		/// </summary>
		public static NetConsoleDriverOptions Default => new()
		{
			RenderMode = RenderMode.Buffer
		};
	}
}
