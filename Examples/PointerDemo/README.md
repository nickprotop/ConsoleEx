# Pointer demo

Run from the ConsoleEx repository root with the .NET 10 SDK. Start with a
terminal of at least 80 columns by 24 rows. Konsole supports the OSC 22
pointer requests used here.

```sh
dotnet run --project Examples/PointerDemo
```

Compare the visible cursor with the **OSC 22** line at the bottom. It shows
the last request sent to the driver. A terminal may draw two shapes alike
or ignore a request. A reset lets the terminal choose its normal cursor.

| Where to move the mouse | What to look for |
|---|---|
| **Buttons** | The panel requests text. **Hand** requests a hand, **Inherit** keeps the panel's text cursor and **Arrow** explicitly requests the default arrow. |
| **Actions** | Toggle the Hand button. A disabled button, the unavailable menu item and the separator should never request a hand. |
| **Links & lists** | Both markup and HTML links request a hand by default. Keep the mouse still over a link and press **F2** to inherit the text cursor. Press **F2** again to restore the hand. |
| **Colour** | Open the list and compare the enabled items with **Unavailable**. Use **Popup host** to repeat the test with window and desktop popups. |
| **Tab headers** | Compare a tab label with the unused part of the strip. |
| **Resize** | Drag both grid splitters and a table column edge. Hold the button while moving down from the header into a data row. The resize cursor stays until you release the button. |
| **Window frame** | Compare a title button, a side, the bottom edge and a corner. Move outside the window to reset the cursor. |

Press and hold **Hand**, drag outside the button and release. A cancelled
click leaves its counter unchanged. Press **Esc** to close an open menu or
list, or to quit when there is no popup.
