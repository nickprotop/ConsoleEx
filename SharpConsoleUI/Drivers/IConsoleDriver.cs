// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using Size = SharpConsoleUI.Helpers.Size;

namespace SharpConsoleUI.Drivers
{
	/// <summary>
	/// Defines the interface for console drivers that handle low-level console input/output operations.
	/// </summary>
	/// <remarks>
	/// Console drivers abstract the platform-specific console functionality, providing a unified
	/// interface for keyboard input, mouse events, screen resizing, and console output.
	/// </remarks>
	public interface IConsoleDriver
	{
		/// <summary>
		/// Represents the method that will handle mouse events.
		/// </summary>
		/// <param name="sender">The source of the event.</param>
		/// <param name="flags">A list of mouse flags indicating the type of mouse action(s).</param>
		/// <param name="point">The position where the mouse event occurred.</param>
		public delegate void MouseEventHandler(object sender, List<MouseFlags> flags, Point point);

		/// <summary>
		/// Occurs when a key is pressed on the keyboard.
		/// </summary>
		public event EventHandler<ConsoleKeyInfo> KeyPressed;

		/// <summary>Occurs when a bracketed-paste block is received (delivered atomically).</summary>
		event EventHandler<string>? Paste;

		/// <summary>
		/// Occurs when the terminal's window gains or loses the desktop's focus.
		/// </summary>
		/// <remarks>
		/// Low-level driver event: raised on the input thread. Application code should prefer
		/// <see cref="ConsoleWindowSystem.TerminalFocusChanged"/>, raised on the UI thread.
		/// <para>Defaulted to an event that never fires, so existing drivers are unaffected.</para>
		/// </remarks>
		event EventHandler<Core.TerminalFocusEventArgs>? FocusChanged { add { } remove { } }

		/// <summary>
		/// Occurs when the terminal sends a sequence the input parser cannot decode, carrying its bytes.
		/// </summary>
		/// <remarks>
		/// Low-level driver event: raised on the input thread. Until now these were dropped without a word,
		/// so a key the terminal reports in an encoding the parser does not know simply vanished. An
		/// application can decode such a sequence itself (a terminal reply it asked for, a key protocol
		/// extension), or log it. The parser's own decoding is unchanged: nothing it understood arrives here.
		/// <para>Defaulted to an event that never fires, so existing drivers are unaffected.</para>
		/// </remarks>
		event EventHandler<UnrecognizedInputEventArgs>? UnrecognizedInput { add { } remove { } }

		/// <summary>
		/// Occurs when a mouse event is detected.
		/// </summary>
		public event MouseEventHandler? MouseEvent;

		/// <summary>
		/// Occurs when the console screen is resized. Low-level driver event: fires on a background thread, before
		/// the framework repositions windows, and requires the subscriber to marshal to the UI thread and invalidate
		/// manually. Application code should prefer <see cref="SharpConsoleUI.ConsoleWindowSystem.WindowResized"/>,
		/// which fires on the UI thread after reposition and re-invalidates automatically.
		/// </summary>
		public event EventHandler<Size>? ScreenResized;

		/// <summary>
		/// Gets the current size of the console screen.
		/// </summary>
		/// <value>A <see cref="Size"/> representing the width and height of the console in characters.</value>
		public Size ScreenSize { get; }

		/// <summary>
		/// Clears the console screen or buffer.
		/// </summary>
		public void Clear();

		/// <summary>
		/// Flushes any buffered output to the console.
		/// </summary>
		/// <remarks>
		/// For buffered render modes, this triggers the actual rendering to the console.
		/// For direct render modes, this may be a no-op.
		/// </remarks>
		public void Flush();

		/// <summary>
		/// Starts the console driver, initializing input handling and enabling mouse/keyboard events.
		/// </summary>
		public void Start();

		/// <summary>
		/// Stops the console driver, disabling input handling and restoring the console to its original state.
		/// </summary>
		public void Stop();

		/// <summary>
		/// Sets the cursor position on the console screen.
		/// </summary>
		/// <param name="x">The column position (0-based).</param>
		/// <param name="y">The row position (0-based).</param>
		public void SetCursorPosition(int x, int y);

		/// <summary>
		/// Sets the visibility of the cursor.
		/// </summary>
		/// <param name="visible">True to show the cursor, false to hide it.</param>
		public void SetCursorVisible(bool visible);

		/// <summary>
		/// Sets the cursor shape/style.
		/// </summary>
		/// <param name="shape">The desired cursor shape.</param>
		public void SetCursorShape(Core.CursorShape shape);

		/// <summary>
		/// Sets the cursor shape/style together with its blink behavior.
		/// </summary>
		/// <param name="shape">The desired cursor shape.</param>
		/// <param name="blink">The desired blink behavior.</param>
		/// <remarks>
		/// The default implementation ignores <paramref name="blink"/> and delegates to
		/// <see cref="SetCursorShape(Core.CursorShape)"/> so existing drivers keep working.
		/// </remarks>
		void SetCursorShape(Core.CursorShape shape, Core.CursorBlink blink) => SetCursorShape(shape);

		/// <summary>
		/// Writes a pre-built OSC 52 clipboard escape sequence to the terminal output stream
		/// (under the driver's output lock). Default no-op for drivers without terminal output.
		/// </summary>
		/// <param name="sequence">The full escape sequence (already encoded/wrapped).</param>
		void WriteClipboardOsc52(string sequence) { }

		/// <summary>
		/// Writes a sequence to the terminal verbatim, under the driver's output lock, so it never lands
		/// in the middle of a frame.
		/// </summary>
		/// <param name="sequence">The bytes to write, already built. Nothing is checked or escaped.</param>
		/// <remarks>
		/// For terminal features this framework has no typed call for. The caller owns what it sends:
		/// a sequence that moves the cursor or changes a mode the renderer relies on will show up in the
		/// next frame. Prefer a typed call (<see cref="SetTitle"/>, <see cref="SetPointerShape"/>) where
		/// there is one.
		/// <para>Default no-op for drivers without terminal output.</para>
		/// </remarks>
		void WriteRaw(string sequence) { }

		/// <summary>
		/// Sets the terminal window's title (OSC 2), or gives back the title it had before.
		/// </summary>
		/// <param name="title">The title, or <c>null</c> to restore the terminal's own title.</param>
		/// <remarks>
		/// The terminal's title is saved on its title stack the first time this is called and restored
		/// when the driver stops, so the shell gets its title back. Control characters are removed, so a
		/// title built from untrusted text cannot end the sequence early.
		/// <para>Default no-op for drivers without terminal output.</para>
		/// </remarks>
		void SetTitle(string? title) { }

		/// <summary>
		/// Sets the mouse pointer's shape over the terminal (OSC 22), or resets it.
		/// </summary>
		/// <param name="shape">A CSS cursor name such as <c>pointer</c>, <c>text</c> or <c>ew-resize</c>,
		/// or <c>null</c> for the terminal's default.</param>
		/// <remarks>
		/// Honoured by kitty, foot and Ghostty, and ignored by terminals that do not know OSC 22. A name
		/// outside lowercase letters, digits and hyphens is refused. The pointer is reset when the driver stops.
		/// <para>Default no-op for drivers without terminal output.</para>
		/// </remarks>
		void SetPointerShape(string? shape) { }

		/// <summary>
		/// Resets the cursor to the default shape.
		/// </summary>
		public void ResetCursorShape();

		/// <summary>
		/// Initializes the driver with a reference to the window system.
		/// Called by ConsoleWindowSystem after state services are created.
		/// </summary>
		/// <param name="windowSystem">The window system instance</param>
		public void Initialize(ConsoleWindowSystem windowSystem);

		/// <summary>
		/// Sets a single cell at the specified position with the given character and colors.
		/// </summary>
		/// <param name="x">The horizontal position (column).</param>
		/// <param name="y">The vertical position (row).</param>
		/// <param name="character">The character to write.</param>
		/// <param name="fg">The foreground color.</param>
		/// <param name="bg">The background color.</param>
		public void SetNarrowCell(int x, int y, char character, Color fg, Color bg);

		/// <summary>
		/// Fills a horizontal run of cells at the specified position with the given character and colors.
		/// </summary>
		/// <param name="x">The starting horizontal position (column).</param>
		/// <param name="y">The vertical position (row).</param>
		/// <param name="width">The number of cells to fill.</param>
		/// <param name="character">The character to fill with.</param>
		/// <param name="fg">The foreground color.</param>
		/// <param name="bg">The background color.</param>
		public void FillCells(int x, int y, int width, char character, Color fg, Color bg);

		/// <summary>
		/// Gets the count of dirty characters in the rendering buffer.
		/// </summary>
		/// <returns>The number of dirty characters, or 0 if not using buffered rendering.</returns>
		public int GetDirtyCharacterCount();

		/// <summary>
		/// Forces the next flush to re-emit every cell (used by watchdog recovery to repair the
		/// screen after stray terminal output). No-op for drivers that do not diff-render.
		/// </summary>
		void InvalidateFrontBuffer() { }

		/// <summary>
		/// Whether this driver can be driven by a blocking main loop that owns its thread.
		/// </summary>
		/// <remarks>
		/// <c>true</c> for a terminal driver, which runs on a thread it may block. A driver whose host
		/// owns the event loop — a browser canvas, where WebAssembly is single-threaded and a blocking
		/// wait holds the only thread — returns <c>false</c>, and
		/// <see cref="ConsoleWindowSystem.Run"/> refuses rather than hanging. Such a host drives frames
		/// itself via <see cref="ConsoleWindowSystem.BeginHosted"/>.
		/// <para>Defaulted so existing drivers are unaffected.</para>
		/// </remarks>
		bool SupportsBlockingLoop => true;

		/// <summary>
		/// Captures the composed desktop - every window, stacked, as last presented.
		/// </summary>
		/// <returns>
		/// A snapshot of what is on screen, or <c>null</c> when this driver keeps no composed
		/// buffer to read.
		/// </returns>
		/// <remarks>
		/// <para>
		/// A diff-rendering driver already holds the composed result permanently, because it
		/// needs it to decide what to send to the terminal. Reading it therefore costs one
		/// copy per call and needs no diagnostics subsystem.
		/// </para>
		/// <para>
		/// Returns <c>null</c> from a driver that keeps no buffer and so retains no composed
		/// result. Callers should say so rather than substituting a blank image.
		/// </para>
		/// <para>Defaulted so existing drivers are unaffected.</para>
		/// </remarks>
		Diagnostics.Snapshots.ConsoleBufferSnapshot? CaptureComposed() => null;

		/// <summary>
		/// How many frames this driver has presented, or 0 when it does not count.
		/// </summary>
		/// <remarks>
		/// Monotonic. Lets a caller ask "has the screen changed since I last looked" without
		/// enabling the diagnostics subsystem - the cheap question deserves a cheap answer,
		/// and anything streaming the screen asks it many times a second.
		/// <para><see cref="long"/> so it cannot wrap: an int at 60fps overflows in about
		/// thirteen months, and a counter that went backwards would strand a client waiting
		/// for a frame number it had already passed.</para>
		/// <para>Defaulted so existing drivers are unaffected.</para>
		/// </remarks>
		long FrameNumber => 0;

		/// <summary>
		/// Whether a mouse handler is executing right now, on any thread.
		/// </summary>
		/// <remarks>
		/// A mouse event is dispatched synchronously, on whichever thread raised it,
		/// rather than being queued the way a key is. So a control can be halfway
		/// through handling a click while another thread asks whether the system has
		/// finished reacting - and every "is anything queued" question answers no,
		/// because nothing ever was.
		/// <para>This is the fifth settling condition for that reason: it is the only
		/// one that can see work which never passes through a queue.</para>
		/// <para>Defaulted so a driver that does not count is unaffected: it says
		/// false, and settling then rests on the queue-based conditions alone.</para>
		/// </remarks>
		bool IsDispatchingMouse => false;

		/// <summary>
		/// Copies a horizontal strip of cells from a <see cref="CharacterBuffer"/> directly
		/// to the console output buffer, bypassing ANSI string serialization and parsing.
		/// </summary>
		/// <param name="destX">Destination screen X position.</param>
		/// <param name="destY">Destination screen Y position.</param>
		/// <param name="source">The source CharacterBuffer.</param>
		/// <param name="srcX">Source X offset within the buffer.</param>
		/// <param name="srcY">Source Y (row) within the buffer.</param>
		/// <param name="width">Number of cells to write.</param>
		/// <param name="fallbackBg">Background color for padding when source is out of bounds.</param>
		public void WriteBufferRegion(int destX, int destY, CharacterBuffer source, int srcX, int srcY, int width, Color fallbackBg);
	}
}
