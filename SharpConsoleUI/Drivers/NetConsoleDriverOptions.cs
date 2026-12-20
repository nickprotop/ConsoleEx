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
		/// Asks the terminal for the kitty keyboard protocol's first level ("disambiguate escape codes",
		/// <c>CSI &gt; 1 u</c>) while the driver runs, and pops it (<c>CSI &lt; u</c>) when it stops. Off by default.
		/// </summary>
		/// <remarks>
		/// <para>
		/// With it, a terminal that implements the protocol (kitty, WezTerm, Ghostty, foot, Alacritty,
		/// iTerm2) reports keys that the legacy encoding cannot tell apart: Ctrl+Enter and Shift+Enter
		/// from Enter, Ctrl+I from Tab, Ctrl+H from Backspace, Ctrl+digit, Alt+Shift chords. They arrive
		/// as <c>CSI code ; modifiers u</c>, which the parser already decodes. A terminal that does not
		/// implement it ignores the request and keeps sending what it sent before.
		/// </para>
		/// <para>
		/// Off by default because it changes what some keys look like: Ctrl+A arrives as <c>'a'</c> with
		/// Control rather than as the control character <c>'\u0001'</c>, and Escape as
		/// <see cref="ConsoleKey.Escape"/> with no delay. An application that reads
		/// <see cref="ConsoleKeyInfo.KeyChar"/> for control keys should check before turning it on.
		/// </para>
		/// <para>Honoured by the Unix raw-mode reader only.</para>
		/// </remarks>
		public bool KittyKeyboard { get; set; }

		/// <summary>
		/// Terminal capabilities the application already knows, supplied instead of measured at
		/// startup. <c>null</c>, the default, probes for all of them.
		/// </summary>
		/// <remarks>
		/// Probing writes a test glyph and a cursor-position query for each capability and waits
		/// up to 150ms for the reply. Supplying a capability here suppresses its probe, so a
		/// caller whose output is compared byte for byte, or who cannot afford the wait, can have
		/// a silent startup. Each capability is independent: supplying one does not silence the
		/// others. See <see cref="TerminalCapabilityOverrides"/> for why the values are carried
		/// rather than merely switched off.
		/// <para>Honoured by the Unix raw-mode reader only; the Windows path does not probe.</para>
		/// </remarks>
		public TerminalCapabilityOverrides? Capabilities { get; set; }

		/// <summary>The sequence written at start for these options, or <c>null</c> for none.</summary>
		internal string? KeyboardEnableSequence => KittyKeyboard ? "\x1b[>1u" : null;

		/// <summary>The sequence written at stop for these options, or <c>null</c> for none.</summary>
		internal string? KeyboardDisableSequence => KittyKeyboard ? "\x1b[<u" : null;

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
