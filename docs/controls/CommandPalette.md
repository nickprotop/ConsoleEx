# CommandPalette

A box to find a command and run it: a line to type in above a list that shows the best matches first.

<!-- gallery -->

![CommandPalette](../images/controls/CommandPalette.png)


## Overview

A `CommandPalette` is not added to a window. You build one, keep it, and open it: above all windows with `Open(windowSystem)`, or within one window with `Open(window)`. It takes all keys while it is open, closes by itself, and gives the focus back.

Typing always goes to the box and the arrow keys always to the list, so there is no focus to move. It takes its colors from the theme, also when the theme changes while it is open.

See also: [Portals](../PORTAL_SYSTEM.md), which it is made of.

## Quick Start

```csharp
var palette = Controls.CommandPalette()
    .AddItem("Build project", Build, category: "Project", shortcut: "F6")
    .AddItem("Run tests", RunTestsAsync, category: "Project", shortcut: "F7")
    .AddItem("Exit", () => windowSystem.Shutdown(0), category: "File", shortcut: "Ctrl+Q")
    .Build();

windowSystem.RegisterGlobalShortcut(ConsoleModifiers.Control, ConsoleKey.P, () => palette.Toggle(windowSystem));
```

The item runs once the palette has closed, so it can open a window or a dialog of its own. When an asynchronous one fails, the error goes to the log.

## Items

```csharp
new PaletteItem("Merge", Merge)
{
    Category = "Git",
    Icon = "◆",
    Shortcut = "Ctrl+M",
    Description = "Joins two branches",
    Keywords = "combine",
    IsEnabled = HasNoChanges,
    DisabledReason = "Commit your changes first"
}
```

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Text` | `string` | | What it is called |
| `Id` | `string` | `Text` | How it is remembered as chosen. Set it when the text can change |
| `Category` | `string?` | `null` | The group, in a column before the text. Typing finds it too |
| `Shortcut` | `string?` | `null` | The keys that do the same, at the right. Only shown: the palette does not bind them |
| `Icon` | `string?` | `null` | A symbol before the category |
| `Description` | `string?` | `null` | Dimmed after the text |
| `Keywords` | `string?` | `null` | More words that find it, not shown |
| `Priority` | `int` | `0` | Which comes first among equal matches |
| `IsEnabled` | `bool` | `true` | A disabled one is dimmed and cannot be chosen |
| `DisabledReason` | `string?` | `null` | Shown in the footer while a disabled one is selected |
| `Tag` | `object?` | `null` | Yours |

An item without anything to run is for picking: use `ItemChosen` or `PickAsync`.

## Sources

`Items` are fixed until you set them again. A source is asked each time the palette opens:

```csharp
Controls.CommandPalette()
    .WithItems(() => CommandsFor(currentDocument))                       // with the main items
    .AddSource("/", "files", token => FindFilesAsync(token))             // after typing "/"
    .AddSource("@", "symbols", () => document.Symbols.Select(ToItem))    // after typing "@"
```

- What is typed after the prefix searches only that source. The footer shows the prefixes.
- A source with a prefix is asked when its prefix is typed, and once for each time the palette is open.
- While a source loads, the footer shows it, and typing goes on. Closing the palette cancels the token.
- When a source fails, the footer shows the message and the log has the error.
- To open the palette at a source, set `SearchText` after opening: `palette.Open(windowSystem); palette.SearchText = "/";`

## How it finds

Each word typed has to be found, in any order. A word is looked for in the text, then in the category, then in keywords, shortcut and description. `gi co` finds "Commit" of the category "Git". The start of the text counts most, then the start of a word, then the inside of one, then its letters with others between them: `cob` finds "Check out branch". Accents and case do not matter.

What was chosen last comes first among equal matches, then `Priority`, then the order you gave.

For your own way, set `Matcher`. It gets what was typed and all items of the source, and returns those to list. It is not asked while nothing is typed.

```csharp
.WithMatcher((typed, items) => items.Where(i => i.Text.StartsWith(typed)))
```

## Before anything is typed

| `PaletteStart` | Lists |
|----------------|-------|
| `RecentFirst` (default) | everything, with what was chosen last on top |
| `All` | everything, in your order |
| `RecentOnly` | only what was chosen before |
| `Nothing` | nothing |

`RecentItems` has the ids of what was chosen last. Save it when the application ends and set it again at the start to remember them.

## Waiting for a choice

```csharp
var branch = await new CommandPalette
{
    Items = branches.Select(b => new PaletteItem(b)).ToList(),
    Placeholder = "Switch to branch"
}.PickAsync(windowSystem);

if (branch != null)
    Switch(branch.Text);
```

`PickAsync` takes a window too. After the `await` you may be on another thread: change controls with `EnqueueOnUIThread`, unless the application installs the synchronization context.

## Preview

`SelectionChanged` tells which item the keys are on. Undo the preview in `Closed` when nothing was chosen:

```csharp
string before = windowSystem.Theme.Name;

Controls.CommandPalette()
    .AddItems(themes.Select(name => new PaletteItem(name)))
    .OnSelectionChanged((_, item) => { if (item != null) windowSystem.ThemeStateService.SwitchTheme(item.Text); })
    .OnClosed((_, item) => { if (item == null) windowSystem.ThemeStateService.SwitchTheme(before); })
```

## Properties

They can change while it is open, except where noted.

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Items` | `IReadOnlyList<PaletteItem>` | empty | The items of the main source |
| `Sources` | `IReadOnlyList<PaletteSource>` | empty | The others, added with `AddSource` |
| `RecentItems` | `IReadOnlyList<string>` | empty | The ids of what was chosen last, the newest first, up to 10 |
| `StartWith` | `PaletteStart` | `RecentFirst` | What is listed before anything is typed |
| `Matcher` | `Func<string, IReadOnlyList<PaletteItem>, IEnumerable<PaletteItem>>?` | `null` | Your own way to find |
| `SearchText` | `string` | `""` | What is typed |
| `SelectedItem` | `PaletteItem?` | | The item the keys are on |
| `IsOpen` | `bool` | | Whether it is open |
| `Placeholder` | `string?` | `"Type to search"` | Shown in the empty box |
| `MaxSize` | `Size` | 85 x 22 | The largest size, with the border. Smaller where there is less room |
| `Place` | `Func<Size, Rectangle>?` | `null` | Where it goes in an area of a size. `null` is the middle near the top |
| `ShowFooter` | `bool` | `true` | The line with the count and the keys |
| `BorderStyle` | `BoxChars?` | `Rounded` | The border. `null` is none |
| `ShowCloseButton` | `bool` | `true` | The × in the border, to close it with the mouse. Without a border there is none |
| `DismissOnOutsideClick` | `bool` | `true` | Whether a click outside closes it. Set it before it opens |
| `ItemFormatter` | `Func<PaletteItem, bool, string>?` | `null` | Your own markup for a row, and whether it is selected |
| `ColorRole` | `ColorRole` | `Default` | A [role](../THEMES.md#control-roles) for the border, the matching letters and the selected row |
| `ColorRoleMode` | `ThemeMode?` | `null` | The light or dark shades of the role |
| `Outline` | `bool` | `false` | The outline style of the role |

## Colors

Each color is `null` by default, and then comes from the `ColorRole` or the theme. One that you set wins over both, and what you leave out is made to fit it: with only a `BackgroundColor`, the text is readable on it.

| Property | Colors | When `null` |
|----------|--------|-------------|
| `BackgroundColor` | the background | the theme's menu background |
| `ForegroundColor` | the text | the theme's menu text |
| `BorderColor` | the border | the role, or the theme's active window border |
| `BorderBackgroundColor` | behind the border | the background |
| `HighlightBackgroundColor` | the selected row | the role, or the theme's menu highlight |
| `HighlightForegroundColor` | the text of the selected row | the theme's menu highlight text, or one readable on the row |
| `MatchColor` | the matching letters | the role, or the theme's info color. The text color where that is gray or hard to read |
| `DimColor` | category, description, shortcut, lines, footer | the text color, dimmed |

The matching letters are always bold and underlined too. On the selected row, a `MatchColor` that is hard to read there gives way to the row's text color.

```csharp
Controls.CommandPalette()
    .WithBackgroundColor(Color.Grey11)
    .WithHighlightColors(Color.Purple)
    .WithMatchColor(Color.Gold1)
```

## Methods

| Method | Description |
|--------|-------------|
| `Open(ConsoleWindowSystem)` | Opens it above all windows |
| `Open(Window)` | Opens it within a window |
| `Toggle(ConsoleWindowSystem)` | Opens or closes it, for a shortcut |
| `Close()` | Closes it without a choice |
| `PickAsync(ConsoleWindowSystem)`, `PickAsync(Window)` | Opens it and waits for the choice, or `null` |
| `AddSource(PaletteSource)` | Adds a source |

## Events

| Event | Arguments | Description |
|-------|-----------|-------------|
| `ItemChosen`, `ItemChosenAsync` | `PaletteItem` | An item was chosen. The palette has closed, the item runs next |
| `SelectionChanged` | `PaletteItem?` | Another item is selected, or `null` when none is listed |
| `Closed` | `PaletteItem?` | It has closed, with the choice or `null` |

## Builder

`Controls.CommandPalette()` gives a `CommandPaletteBuilder`:

```csharp
.AddItem(text, run, category, shortcut, icon)   // run: Action or Func<Task>
.AddItem(PaletteItem) / .AddItems(items)
.WithItems(() => items)                         // asked at each opening
.AddSource(prefix, name, items) / .AddSource(PaletteSource)
.StartWith(PaletteStart) / .WithRecentItems(ids)
.WithMatcher(matcher)
.WithPlaceholder(text) / .WithMaxSize(width, height) / .WithPlace(place) / .WithFooter(show) / .WithCloseButton(show) / .WithDismissOnOutsideClick(dismiss)
.WithItemFormatter(formatter)
.WithColorRole(role, mode) / .Outline()
.WithColors(background, foreground) / .WithBackgroundColor(color) / .WithForegroundColor(color)
.WithBorderStyle(style) / .WithBorderColor(color, background) / .WithHighlightColors(background, foreground)
.WithMatchColor(color) / .WithDimColor(color)
.WithName(name) / .WithTag(tag)
.OnItemChosen(handler) / .OnItemChosenAsync(handler) / .OnSelectionChanged(handler) / .OnClosed(handler)
.Build()
```

## Keys and mouse

| Input | Action |
|-------|--------|
| Typing | Finds |
| Up, Down | Moves in the list, around its ends |
| Page Up, Page Down | Moves by a page |
| Ctrl+Home, Ctrl+End | The first, the last |
| Enter, a click on a row | Chooses |
| Escape, a click outside, the × in the border | Closes without a choice |

Global shortcuts still work while it is open, so the one that opens it can close it.

## See Also

- [MenuControl](MenuControl.md) - For commands to browse
- [ListControl](ListControl.md) - For a list within a window
- [Portals](../PORTAL_SYSTEM.md) - For popups of your own

---

[Back to Controls](../CONTROLS.md) | [Back to Main Documentation](https://nickprotop.github.io/ConsoleEx/)
