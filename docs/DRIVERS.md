# Drivers and render modes

Everything the library draws ends up at a **console driver**: the layer that turns cells into
bytes a terminal understands, and terminal bytes back into keys and mouse events. There is one
driver for real terminals, one stand-in for when there is no terminal at all, and one interface
if you want to write your own.

```
          your app
             │
   ConsoleWindowSystem
             │
      IConsoleDriver
       ╱           ╲
NetConsoleDriver   HeadlessConsoleDriver
  (a terminal)      (no terminal)
       │
  RenderMode:
  Buffer │ Direct
```

---

## NetConsoleDriver

The real one. Talks to the terminal you are sitting in front of.

```csharp
// The usual way — the constructor builds a NetConsoleDriver for you.
var windowSystem = new ConsoleWindowSystem(RenderMode.Buffer);
```

It handles raw mode, the alternate screen, bracketed paste, mouse reporting, and cursor shape.
On Unix it bypasses .NET's `ConsolePal` entirely and writes ANSI itself, because `ConsolePal`
on the hot path is slow and gets in the way of raw input; if raw mode cannot be entered it
falls back to `ConsolePal` and logs that it did.

It also implements `IGraphicsProtocol`, which is how inline images reach terminals that
support the Kitty graphics protocol.

### Terminal focus

Set `ReportFocus` and the terminal says when its own window gains or loses the desktop's
focus (DEC mode 1004):

```csharp
var driver = new NetConsoleDriver(new NetConsoleDriverOptions { ReportFocus = true });
var windowSystem = new ConsoleWindowSystem(driver);

windowSystem.TerminalFocusChanged += (_, e) => status.Text = e.Focused ? "" : "away";
```

`TerminalFocusChanged` is raised on the UI thread. A terminal without mode 1004 never raises
it, so treat silence as "unknown". With `ReportFocus` off (the default) a bare `ESC [ I` is
read as Tab, as it always was. Focus is decoded by the Unix reader only.

### Keys the legacy encoding merges

A terminal's legacy key encoding cannot tell Ctrl+Enter or Shift+Enter from Enter, Ctrl+I from
Tab, or Ctrl+H from Backspace. Terminals that implement the kitty keyboard protocol (kitty, WezTerm,
Ghostty, foot, Alacritty, iTerm2) report them apart when asked:

```csharp
var driver = new NetConsoleDriver(new NetConsoleDriverOptions { KittyKeyboard = true });
var windowSystem = new ConsoleWindowSystem(driver);
```

The driver pushes level 1 (`CSI > 1 u`) at start and pops it at stop; the keys arrive as
`CSI code ; modifiers u`, which the parser decodes. Off by default, because Ctrl+letter then
arrives as the letter with Control rather than as a control character. Unix only.

### Activating a control on key release

Set `window.FocusManager.TrackKeyRelease = true` on each window that needs it.
The default is off. [ButtonControl](controls/ButtonControl.md#keyboard-support) already
opts in through `IInteractiveControl.WantsKeyRelease`. Enabling tracking on the window
is enough for native buttons, including those inside a navigation page. Global shortcuts
and `PreviewKeyPressed` still get first refusal.

Run `dotnet run --project Examples/KeyRelease` from the repository root to try the
[KeyRelease example](../Examples/KeyRelease/README.md). Hold Enter or Space and watch
the counter advance once when you release the key.

For a custom control, defer activation only when the focus manager has armed this
specific press. The example below shows how to replace the native button's pressed
appearance with your own feedback.

```csharp
sealed class ReleaseButton(Window window) : ButtonControl, IInteractiveControl
{
    bool IInteractiveControl.WantsKeyRelease => true;

    /// <inheritdoc/>
    bool IInteractiveControl.ProcessKey(ConsoleKeyInfo key)
    {
        if (key.Key is ConsoleKey.Enter or ConsoleKey.Spacebar &&
            ReferenceEquals(window.FocusManager.PressedControl, this))
        {
            // Show custom feedback for the held key here.
            return true;
        }

        return base.ProcessKey(key);
    }

    /// <inheritdoc/>
    void IInteractiveControl.ProcessKeyRelease(ConsoleKeyInfo key, bool cancelled)
    {
        // Clear custom feedback even if the press was cancelled.
        if (!cancelled) base.ProcessKey(key);
    }
}
```

Return `true` to accept the press. The manager clears `PressedControl` before calling
`ProcessKeyRelease` with the original key and modifiers. Moving focus, opening a
keyboard-capturing portal or disabling tracking cancels the gesture. Clear any visual
pressed state on cancellation too. A release never moves to the next control.

The Unix raw driver asks for the current keyboard flags (`CSI ? u`) once when needed.
Only a valid reply enables release reporting. The driver restores the previous flags
when the focused control no longer needs reports. Meanwhile typed text arrives as the
keyboard's layout produces it, with capitals, accents and AltGr characters. This works
independently of the `KittyKeyboard` option. On Windows, on a silent terminal and for synthetic presses,
`ProcessKey` handles activation immediately.

### Sequences the parser does not decode

`UnrecognizedInput` carries the bytes of any sequence the parser could not decode — a terminal
reply the app asked for, a focus report, a key protocol extension — instead of dropping it. It is
raised on the input thread.

```csharp
driver.UnrecognizedInput += (_, e) => log.Debug($"terminal sent {e.Text.Replace("\x1b", "ESC")}");
```

### Title, pointer and other terminal writes

The driver writes a few things on request, each under the same lock as the frames, so none
lands in the middle of one:

```csharp
driver.SetTitle($"{document.Name} - Editor");  // OSC 2; the old title comes back on exit
driver.SetPointerShape("pointer");             // OSC 22 (kitty, foot, Ghostty); null resets
driver.WriteRaw("\x1b]9;Build finished\x1b\\"); // anything else, verbatim
```

- `SetTitle` saves the terminal's own title the first time and gives it back when the driver
  stops. Control characters in the title are dropped, so a title built from untrusted text
  cannot end the sequence early.
- `SetPointerShape` takes a CSS cursor name (`pointer`, `text`, `ew-resize`, ...) and refuses
  anything else. The pointer is reset when the driver stops.
- `WriteRaw` checks nothing. Prefer a typed call where there is one.

### Mouse pointer shapes

Set `PointerShape` on a control to request a mouse cursor in terminals that support
OSC 22. The window sends the CSS name to the driver only when the shape changes.
The terminal still decides how to draw the cursor. This setting does not affect the
text caret, keyboard focus, clicks or hover colours.

```csharp
panel.PointerShape = PointerShape.Text;
button.PointerShape = PointerShape.Hand;
button.PointerShape = PointerShape.Default; // Force the normal arrow inside the panel.
button.PointerShape = null;                 // Inherit the panel's text cursor again.
```

Controls inherit the nearest configured ancestor's pointer. Markup and HTML
links request a hand by default. Set `LinkPointerShape = null` to keep the
surrounding pointer over links too. Changing a pointer property updates the
cursor even while the mouse is stationary.

During a drag, the pointer chosen on press stays in effect until release.
The window then checks the release position, even if the mouse stays still.
Hiding, disabling or removing a control, or deactivating its window, releases
its pointer. A control can request a shape over just part of its surface.

| Target | Example setting |
|---|---|
| Markup and HTML links | `LinkPointerShape = PointerShape.Hand` (default) |
| Grid column and row dividers | `ColumnSplitterPointerShape = PointerShape.ColumnResize`, `RowSplitterPointerShape = PointerShape.RowResize` |
| Draggable column edges in a table header | `ColumnResizePointerShape = PointerShape.ColumnResize` |
| Tab labels and close buttons | `HeaderPointerShape = PointerShape.Hand` |
| Enabled menu and dropdown items | `ItemPointerShape = PointerShape.Hand` |
| Window title buttons | `TitleButtonPointerShape = PointerShape.Hand` |
| Window edges and corners | `ResizePointersEnabled = true` |

For a custom control, override `GetPointerShape(Point position)`
and use the same control-relative coordinates as mouse input. Return the base
result outside your interactive region. The window handles all driver writes.

Run `dotnet run --project Examples/PointerDemo` to compare the cursor with the
OSC 22 request. On **Links & lists**, press **F2** over a link without moving
the mouse. On **Resize**, drag a column divider into a data row and release.

### Synchronized output

Set `SynchronizedOutput` and each frame is wrapped in a synchronized update (DEC mode 2026),
so a terminal that supports it shows the frame whole, never half drawn:

```csharp
var driver = new NetConsoleDriver(new NetConsoleDriverOptions { SynchronizedOutput = true });
```

A terminal that does not know mode 2026 ignores the two sequences. It is off by default only
because it changes the bytes every frame writes.

### Capabilities the application already knows

At startup the Unix driver measures what the terminal really does with a few awkward
characters. It writes a test glyph, asks where the cursor ended up with `ESC[6n`, and reads the
reply. There is no other way to learn this, and getting it wrong misplaces every wide glyph on
the screen.

It is also four short bursts of bytes the application never asked to print, and up to 150ms of
waiting each on a terminal that stays quiet. An application that already knows its terminal can
say so instead:

```csharp
var driver = new NetConsoleDriver(new NetConsoleDriverOptions
{
    Capabilities = new TerminalCapabilityOverrides(
        VS16Widening: true,
        ZwjLigation: true,
        Unicode16Widths: false,
        KittyGraphics: false)
});
```

Supply all four and the driver writes nothing at startup and waits for nothing. Supply one and
only that probe is skipped:

```csharp
// Keep the other three; skip the one that writes a family emoji.
Capabilities = new TerminalCapabilityOverrides(ZwjLigation: true)
```

| Capability | What its probe writes | Assumed when unprobed |
|---|---|---|
| `VS16Widening` | `✌️` + `ESC[6n` | `true` |
| `ZwjLigation` | `👨‍👩‍👧‍👦` + `ESC[6n` | `true` |
| `Unicode16Widths` | `☰` + `ESC[6n` | `false` |
| `KittyGraphics` | a graphics query, no glyph | `false` |

The values are carried rather than merely switched off because those fall-backs are
assumptions, not facts. A caller who knows better states what is true; a caller who knows
nothing should leave the probe alone, because a wrong value here is a layout bug with no
symptom until a wide glyph appears.

Each value is process-wide, like the capability it stands in for. The Windows path does not
probe at all, so this changes nothing there.

### Rendering

The driver allocates a `ConsoleBuffer` at startup. Writes accumulate into it, and `Flush()`
paints by diffing against the previous frame, so only cells that actually changed are sent to
the terminal. This is what makes a full-screen redraw cheap and flicker-free.

```csharp
new ConsoleWindowSystem(RenderMode.Buffer)
```

Because the buffer is retained, the composed desktop is always readable:
`CaptureComposed()` hands back the frame the diff engine is already holding, which is what
screenshots, golden-image tests and the diagnostics socket all read.

---

## HeadlessConsoleDriver

A driver with no terminal behind it. It accepts every call a real driver does and records the
output instead of emitting it.

```csharp
var driver = new HeadlessConsoleDriver(width: 120, height: 40);
var windowSystem = new ConsoleWindowSystem(driver, options);
```

This is what makes the test suite possible, and what makes the diagnostics socket interesting:
an application can run completely headless, be driven through the socket, and be asserted on —
with no terminal, no pty, and no screen-scraping.

What it adds over the interface:

| Member | What it gives you |
|---|---|
| `OutputHistory`, `FullOutput` | Everything the app tried to write |
| `WriteCallCount`, `TotalBytesWritten` | Write volume, for regression checks |
| `CursorPosition`, `CursorVisible`, `LastCursorBlink` | Cursor state without a terminal |
| `SimulateKeyPress(...)` | Inject a keystroke |
| `SimulateMouseEvent(...)` | Inject a click, move or wheel |
| `SimulateScreenResize(w, h)` | **Resize** — impossible on a real driver |
| `SimulateFocusChange(focused)` | Terminal window gained or lost the desktop's focus |
| `SimulateUnrecognizedInput(seq)` | An escape sequence the parser does not decode |
| `ClearHistory()` | Reset between phases |

`SimulateScreenResize` is the one with no real-terminal equivalent. `NetConsoleDriver.ScreenSize`
is owned by the terminal and read-only, so resize behavior — where a great many layout bugs
live — is otherwise only reachable by hand. Headless, it is a method call, which is why the
diagnostics socket's `size` verb can resize a headless app and returns an explicit error against
a real one rather than silently doing nothing.

The driver rebuilds its console buffer **before** raising `ScreenResized`. That ordering is a
contract, not an implementation detail: `ConsoleWindowSystem.HandleScreenResize` relies on it,
and a driver that raises the event first reports the new size while frames still go to the old
buffer.

### Driving it

Three ways to start a system, differing only in **who owns the loop** and **who owns the
thread**:

| | Owns the loop | Blocks the caller | For |
|---|---|---|---|
| `Run()` | the system | **yes** | A normal application. The process exists to be this UI. |
| `RunInBackground()` | the system | no | A host: a web server, a test, an agent. Something else needs the main thread. |
| `BeginHosted()` | **the caller** | n/a | A host with its own frame loop, or a test stepping frame by frame. |

All three share the same startup, so none is a lower-level back door — they wire the key,
paste and resize handlers identically.

#### `RunInBackground()` — the usual choice when headless

```csharp
var ws = new ConsoleWindowSystem(new HeadlessConsoleDriver(120, 40), options);
BuildUI(ws);

using var session = ws.RunInBackground();
// The app is up AND has painted: capture it, drive it over the socket, assert on it.
```

It returns after the **first frame**, not merely after the thread starts — a caller that
connects to the diagnostics socket or grabs a screenshot immediately afterwards would
otherwise race the application into existence.

A failure during startup is **thrown from `RunInBackground()`**, where you cannot miss it. A
failure afterwards lands in `session.Fault`, because nobody is awaiting that thread and the
only other symptom would be a screen that quietly stopped changing. Disposing stops the loop
and waits briefly; a loop wedged in application code will not hang your teardown.

#### `BeginHosted()` — when you already have a loop

```csharp
using var session = windowSystem.BeginHosted();
while (session.Tick())
{
    // Your own work here — a test step, a socket poll, a frame budget.
}
```

`Tick()` must be called on the thread that called `BeginHosted()`, which is captured as the
UI thread. Use this when something else already owns a frame loop — a browser's animation
callback, a game loop, a GUI message pump — or when a test needs to step one frame at a time
and assert in between, which a running loop makes impossible.

Set `BlockWhenIdle = false` if your host must not block inside `Tick()`, and pace the calls
yourself. On a single-threaded host (WebAssembly) this is the **only** option: there is no
second thread for the other two to use, and both refuse rather than deadlocking.

> `MockConsoleDriver` in the test project subclasses `HeadlessConsoleDriver`. It is test
> infrastructure, not part of the shipped package.

### Worked example: a terminal UI in a browser

[`Examples/WebHost`](../Examples/WebHost/README.md) runs **DemoApp, unmodified**, on this
driver and serves it to a browser: each frame rendered to PNG, clicks and keystrokes fed
back as real input.

```bash
dotnet run --project Examples/WebHost   # then http://127.0.0.1:5088
```

It is the clearest demonstration of what the driver abstraction buys. The application is the
same code that runs in a terminal - the host calls the same two methods `DemoApp.Main` does,
and only the driver and the loop differ. Window management, focus, hit-testing and the
taskbar all behave as they would in a terminal, because they are the same code reaching the
same decisions; only the final surface changed.

The web layer reaches the application solely through its diagnostics socket, so it would
work unchanged against an app in another process. See [Debugging](DEBUGGING.md) for the
verbs it uses.

---

## IConsoleDriver

The contract, if you are writing your own driver — a different terminal backend, a GUI surface
hosting a console, a WebAssembly canvas.

What you must provide:

| Group | Members |
|---|---|
| Lifecycle | `Initialize(windowSystem)`, `Start()`, `Stop()` |
| Screen | `ScreenSize`, `Clear()`, `Flush()` |
| Writing | `SetNarrowCell(...)`, `FillCells(...)`, `WriteBufferRegion(...)` |
| Cursor | `SetCursorPosition`, `SetCursorVisible`, `SetCursorShape`, `ResetCursorShape` |
| Events | `KeyPressed`, `Paste`, `MouseEvent`, `ScreenResized` (and optionally `UnrecognizedInput`, defaulted to never fire) |

Things that are easy to get wrong:

- **`ScreenResized` fires on a background thread**, before the framework repositions windows.
  A subscriber has to marshal to the UI thread itself. Application code should listen to
  `ConsoleWindowSystem.WindowResized` instead, which fires on the UI thread after reposition
  and re-invalidates automatically.
- **Rebuild your buffer before raising `ScreenResized`**, as described above.
- **Report mouse facts, not gestures.** A driver raises what the terminal said: a press,
  a release, motion, a wheel turn. `Button1Clicked`, `Button1DoubleClicked` and
  `Button1TripleClicked` are derived downstream by `MouseGestureRecognizer`, which also
  discards a release whose press it never saw — so a duplicate release needs no guard
  here either.
- **`Paste` must be delivered atomically** — a pasted block arrives as one event, not as a
  storm of synthetic keystrokes, so an editor can tell typing from pasting.
- **`WriteBufferRegion` must preserve cell flags.** `IsWideContinuation`, combining marks and
  decorations all travel with the cell; dropping them corrupts wide characters and CJK text.
- **`InvalidateFrontBuffer()` has a default no-op implementation**, so a driver with no front
  buffer need not implement it.
- **`FocusChanged` defaults to an event that never fires**, so a driver that cannot tell
  need not implement it.

- **`WriteRaw`, `SetTitle` and `SetPointerShape` default to doing nothing**, so a driver with
  no terminal behind it need not implement them.
- **`CaptureComposed()` defaults to returning `null`**, likewise. Implement it if your driver
  keeps a composed buffer — it is what lets a caller read the whole desktop
  ([Screen export](EXPORT.md)) without turning on diagnostics. Copy under whatever lock guards
  your render path, so a capture never mixes two frames.

Optionally implement `IGraphicsProtocol` for inline images.

---

## Choosing

| Situation | Use |
|---|---|
| An application | `NetConsoleDriver` with `RenderMode.Buffer` |
| Tests, CI, golden images, remote-driven sessions | `HeadlessConsoleDriver` |
| A new backend (GUI surface, WASM canvas, other terminal) | Implement `IConsoleDriver` |

---

## See also

- [Rendering pipeline](RENDERING_PIPELINE.md) — what happens before the driver sees a cell
- [Debugging](DEBUGGING.md) — the diagnostics socket, including driving a headless app
- [Screen export](EXPORT.md) — exporting a window or the desktop as an image or text
- [Threading & async](THREADING_AND_ASYNC.md) — which thread may touch what
- [Image rendering](IMAGE_RENDERING.md) — `IGraphicsProtocol` and Kitty graphics
