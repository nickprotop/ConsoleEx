# SharpConsoleUI Templates

Project templates for terminal applications with [SharpConsoleUI](https://github.com/nickprotop/ConsoleEx).

```bash
dotnet new install SharpConsoleUI.Templates
dotnet new tui-workbench -n MyTool
cd MyTool
dotnet run
```

| Template | Short name | What you get |
|----------|------------|--------------|
| Starter app | `tui-app` | One full-screen window: an input, a list and a button that loads in the background |
| Dashboard | `tui-dashboard` | Full screen: a live zoomable chart, gauges, a sortable table and resizable panels |
| Multi-window app | `tui-multiwindow` | Two windows that work together: a list, and the details of what is selected |
| Workbench | `tui-workbench` | Full screen: menu, file tree, code editor, a table over 100,000 rows, charts and a log |

Press **Ctrl+Q** to quit any of them.

Each project has an `AGENTS.md`, so an AI assistant knows the rules and can look at the screen: every template
also starts without a terminal, with `--headless`.

The projects target .NET 10. Pass `--Framework net9.0` or `--Framework net8.0` for another version.

Guide: [Project templates](https://nickprotop.github.io/ConsoleEx/docs/TEMPLATES.html)

To remove the templates: `dotnet new uninstall SharpConsoleUI.Templates`
