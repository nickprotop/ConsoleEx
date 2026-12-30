# Key release

Run this example from the repository root with the .NET 10 SDK.

```sh
dotnet run --project Examples/KeyRelease
```

1. Hold **Enter** until the keyboard starts repeating. **Confirm** stays amber and the counter stays at zero.
2. Release **Enter**. The button turns blue and the counter advances to one.
3. Hold and release **Space**. The counter advances to two.
4. Press **Esc** to exit.

To see the held state, use a terminal that reports key releases, such as Konsole on Linux.
On Windows or when the terminal does not report releases, the button responds to each press and may repeat.

[Program.cs](Program.cs) enables `FocusManager.TrackKeyRelease` on the window and
`IInteractiveControl.WantsKeyRelease` on the button. The button waits for release only
when the focus manager is tracking the press. Cancelling a press restores the button
without raising a click.

See [Activating a control on key release](../../docs/DRIVERS.md#activating-a-control-on-key-release) for the input sequence.
