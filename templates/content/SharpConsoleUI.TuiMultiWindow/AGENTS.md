# TuiMultiWindow

A terminal application in C#, built with [SharpConsoleUI](https://github.com/nickprotop/ConsoleEx).
Press Ctrl+Q to quit it.

## Rules

- Never write to the console (`Console.Write`, a console logger): the application owns the screen, and any
  other output corrupts it. Use `system.LogService`, or log to a file.
- Never block the UI thread with `.Result`, `.Wait()` or `Thread.Sleep`. Use `await`: the code after it runs on
  the UI thread again, so it can change controls.
- From another thread, change controls only inside `system.EnqueueOnUIThread(() => ...)`.
- Text in controls is markup. Pass text you did not write, such as file contents or user input, through
  `MarkupParser.Escape(...)`, or its square brackets are read as tags.
- Setting a property redraws the control. There is nothing to refresh by hand.

## See the screen

`dotnet run` needs a real terminal. Without one, start the program with `--headless` and read its screen with
`cxdbg` (`dotnet tool install -g cxdbg`):

```bash
dotnet build
export SOCK=/tmp/TuiMultiWindow.sock; rm -f "$SOCK"
SHARPCONSOLEUI_DIAGNOSTICS_SOCKET="$SOCK" ./bin/Debug/net10.0/TuiMultiWindow --headless < /dev/null > /dev/null 2>&1 &
for i in $(seq 40); do [ -S "$SOCK" ] && break; sleep 0.25; done

cxdbg snapshot -s "$SOCK"              # the screen, as text
cxdbg send key Tab -s "$SOCK"          # also Enter, Down, F5, C-q
cxdbg send key '"hello"' -s "$SOCK"    # type text
cxdbg show tree -s "$SOCK"             # every control, its size and its state
cxdbg send resize 60 20 -s "$SOCK"     # a small terminal
cxdbg send key C-q -s "$SOCK"          # quit
```

After changing the interface, look at a snapshot before you say it works.

## Find out more

- Every control and guide, one line each: https://nickprotop.github.io/ConsoleEx/llms.txt
- An assistant skill for this library: https://github.com/nickprotop/ConsoleEx/tree/master/skills/sharpconsoleui
