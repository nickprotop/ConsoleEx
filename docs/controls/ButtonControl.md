# ButtonControl

Interactive button control with click events and keyboard/mouse support.

<!-- gallery -->

![ButtonControl](../images/controls/ButtonControl.png)


## Overview

ButtonControl is a clickable button that responds to keyboard (Space/Enter) and mouse clicks. It supports custom text, width, colors, and click event handlers.

## Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Text` | `string` | `"Button"` | Button text displayed |
| `Width` | `int?` | `null` | Fixed width (auto-sized if null) |
| `IsEnabled` | `bool` | `true` | Enable/disable button |
| `HoverEnabled` | `bool` | `true` | Highlight the button on mouse hover |
| `PointerShape` | `PointerShape?` | `null` | Inherit the parent pointer or choose one for the button face |
| `BackgroundColor` | `Color?` | `null` | Background color (uses theme if null) |
| `ForegroundColor` | `Color?` | `null` | Text color (uses theme if null) |
| `HoverBackgroundColor` | `Color?` | `null` | Background color under the mouse (automatic if null) |
| `HoverForegroundColor` | `Color?` | `null` | Text color under the mouse (automatic if null) |
| `HasFocus` | `bool` | `false` | Whether button has keyboard focus |
| `CanReceiveFocus` | `bool` | `true` | Whether button can receive focus |

## Events

| Event | Arguments | Description |
|-------|-----------|-------------|
| `OnClick` | `EventHandler` | Fired when button is clicked |
| `GotFocus` | `EventHandler` | Fired when button receives focus |
| `LostFocus` | `EventHandler` | Fired when button loses focus |

## Creating Buttons

### Using Builder (Recommended)

```csharp
var button = Controls.Button("Click Me")
    .WithWidth(20)
    .WithAlignment(HorizontalAlignment.Center)
    .OnClick((sender, e, window) =>
    {
        // Handle click - window parameter available
        windowSystem.NotificationStateService.ShowNotification(
            "Button Clicked",
            "You clicked the button!",
            NotificationSeverity.Info
        );
    })
    .Build();

window.AddControl(button);
```

### Using Constructor

```csharp
var button = new ButtonControl
{
    Text = "Submit",
    Width = 15,
    IsEnabled = true
};

button.Click += (sender, e) =>
{
    // Handle click
};

window.AddControl(button);
```

## Keyboard Support

| Key | Action |
|-----|--------|
| **Space** | Click button |
| **Enter** | Click button |
| **Tab** | Move focus to next control |
| **Shift+Tab** | Move focus to previous control |

By default, Enter and Space click the button immediately. To wait for key release on
terminals that support it, enable tracking on the window that contains the button.

```csharp
window.FocusManager.TrackKeyRelease = true;
```

The focused button reverses its colours while you hold Enter or Space. Releasing the
key fires one click, even when the key repeats. Moving focus, disabling the button or
turning tracking off cancels the press. Terminals without release reports keep the
immediate behaviour. Mouse clicks work the same way with or without tracking.

Run `dotnet run --project Examples/NavigationViewDemo` from the repository root.
Select **Buttons & Inputs** and press **Tab** to focus **Primary Action**. Watch
the click counters as you hold and release a key. Try pressing **Tab** while holding
the key to move to **Secondary** without clicking either button.

## Mouse Support

| Action | Result |
|--------|--------|
| **Hover** | Highlight the button without moving keyboard focus |
| **Press and hold** | Focus the button and reverse its colours while the pointer is over it |
| **Release at the press position** | Fire one click and return to the hover colour |
| **Drag outside and release** | Clear the highlight without firing a click |

Hover requires a terminal that reports mouse movement. Set `button.HoverEnabled = false`
to turn off the highlight. Press feedback, focus and click events still work.

One button can have its own hover colours, which win over the theme and the colour role:

```csharp
var button = Controls.Button("Delete")
    .WithHoverColors(Color.White, Color.DarkRed)
    .Build();
```

With only a background set, the text is adjusted to stay readable on it.

Themes can set `ButtonHoverBackgroundColor` and `ButtonHoverForegroundColor`
independently. Both default to `null`. With no fill override, the button mixes its
background 22% toward its text colour. A transparent button uses the container
background for this mix and returns to transparency when the mouse leaves.
With no text override, the button adjusts the label for contrast against the
hover fill. Buttons with a non-default `ColorRole` don't use the
theme's hover colours.

Set `button.PointerShape = PointerShape.Hand` to show a hand over the button face
in terminals that support [mouse pointer shapes](../DRIVERS.md#mouse-pointer-shapes).
Margins retain the parent pointer. This works independently of `HoverEnabled`.

If a click starts and ends between frames, the button briefly shows the pressed
colours without delaying the click handler. Mouse feedback works independently of
keyboard release tracking.

## Visual States

Buttons have different appearances based on state:

- **Normal**: Default appearance
- **Focused**: Highlighted when has keyboard focus
- **Disabled**: Dimmed appearance when `IsEnabled = false`
- **Hovered**: Highlighted background under the pointer
- **Pressed**: Reversed colours while holding the left mouse button or a tracked Enter or Space

## Examples

### Simple Button

```csharp
window.AddControl(
    Controls.Button("OK")
        .OnClick((s, e, w) => w.Close())
        .Build()
);
```

### Button with Custom Width and Alignment

```csharp
window.AddControl(
    Controls.Button("Submit")
        .WithWidth(30)
        .WithAlignment(HorizontalAlignment.Center)
        .OnClick((s, e, w) =>
        {
            // Handle submission
        })
        .Build()
);
```

### Button that Interacts with Other Controls

```csharp
window.AddControl(
    Controls.Prompt("Enter name:")
        .WithName("nameInput")
        .Build()
);

window.AddControl(
    Controls.Button("Greet")
        .OnClick((sender, e, window) =>
        {
            var input = window.FindControl<PromptControl>("nameInput");
            var name = input?.Input ?? "stranger";

            windowSystem.NotificationStateService.ShowNotification(
                "Greeting",
                $"Hello, {name}!",
                NotificationSeverity.Success
            );
        })
        .Build()
);
```

### Disabled Button

```csharp
var submitButton = Controls.Button("Submit")
    .WithName("submitBtn")
    .OnClick((s, e, w) => { /* ... */ })
    .Build();

submitButton.IsEnabled = false;  // Disable initially
window.AddControl(submitButton);

// Enable when validation passes
window.AddControl(
    Controls.Prompt("Required field:")
        .OnInputChanged((sender, text, window) =>
        {
            var btn = window.FindControl<ButtonControl>("submitBtn");
            if (btn != null)
            {
                btn.IsEnabled = !string.IsNullOrWhiteSpace(text);
            }
        })
        .Build()
);
```

### Button Grid

```csharp
window.AddControl(
    Controls.HorizontalGrid()
        .Column(col => col.Add(
            Controls.Button("Save")
                .OnClick((s, e, w) => SaveData())
                .Build()
        ))
        .Column(col => col.Add(
            Controls.Button("Cancel")
                .OnClick((s, e, w) => w.Close())
                .Build()
        ))
        .Column(col => col.Add(
            Controls.Button("Reset")
                .OnClick((s, e, w) => ResetForm())
                .Build()
        ))
        .Build()
);
```

### Button with Colors

```csharp
var button = new ButtonControl
{
    Text = "Delete",
    Width = 15,
    BackgroundColor = Color.Red,
    ForegroundColor = Color.White
};

button.Click += (sender, e) =>
{
    // Show confirmation dialog
};

window.AddControl(button);
```

## Best Practices

1. **Use descriptive text**: Button text should clearly indicate the action ("Save", "Delete", not "OK")
2. **Consistent width**: Use fixed width for buttons in the same group
3. **Center important buttons**: Use alignment for visual emphasis
4. **Disable when invalid**: Disable buttons when actions can't be performed
5. **Provide feedback**: Show notifications or update UI after button clicks
6. **Use window parameter**: In OnClick handlers, use the window parameter to access other controls

## Common Patterns

### Confirm/Cancel Pair

```csharp
window.AddControl(
    Controls.HorizontalGrid()
        .Column(col => col.Add(
            Controls.Button("Confirm")
                .OnClick((s, e, w) =>
                {
                    // Perform action
                    w.Close();
                })
                .Build()
        ))
        .Column(col => col.Add(
            Controls.Button("Cancel")
                .OnClick((s, e, w) => w.Close())
                .Build()
        ))
        .Build()
);
```

### Submit Button with Validation

```csharp
// Add input
window.AddControl(
    Controls.Prompt("Email:")
        .WithName("email")
        .Build()
);

// Add submit button
window.AddControl(
    Controls.Button("Submit")
        .WithName("submitBtn")
        .OnClick((sender, e, window) =>
        {
            var email = window.FindControl<PromptControl>("email")?.Input;

            if (string.IsNullOrWhiteSpace(email) || !email.Contains("@"))
            {
                windowSystem.NotificationStateService.ShowNotification(
                    "Validation Error",
                    "Please enter a valid email address",
                    NotificationSeverity.Warning
                );
                return;
            }

            // Process valid email
            windowSystem.NotificationStateService.ShowNotification(
                "Success",
                "Form submitted successfully!",
                NotificationSeverity.Success
            );
        })
        .Build()
);
```

### Action Button

```csharp
window.AddControl(
    Controls.Button("Refresh Data")
        .OnClick(async (sender, e, window) =>
        {
            var button = sender as ButtonControl;
            if (button != null)
            {
                button.IsEnabled = false;
                button.Text = "Loading...";
            }

            try
            {
                await LoadDataAsync();

                windowSystem.NotificationStateService.ShowNotification(
                    "Success",
                    "Data refreshed",
                    NotificationSeverity.Success
                );
            }
            finally
            {
                if (button != null)
                {
                    button.IsEnabled = true;
                    button.Text = "Refresh Data";
                }
            }
        })
        .Build()
);
```

## See Also

- [CheckboxControl](CheckboxControl.md) - For toggle/boolean input
- [PromptControl](PromptControl.md) - For text input
- [ToolbarControl](ToolbarControl.md) - For button toolbars

---

[Back to Controls](../CONTROLS.md) | [Back to Main Documentation](https://nickprotop.github.io/ConsoleEx/)
