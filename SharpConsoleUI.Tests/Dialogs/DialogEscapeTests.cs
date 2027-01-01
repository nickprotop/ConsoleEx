// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Flows;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;
using DialogsApi = SharpConsoleUI.Dialogs.Dialogs;

namespace SharpConsoleUI.Tests.Dialogs;

/// <summary>
/// Esc dismisses the dialogs that own their window, the same as the close button in their title: the
/// application never sees that window, so it cannot handle the key itself.
/// </summary>
public class DialogEscapeTests
{
	private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

	private static ConsoleWindowSystem SystemWithMain(out Window main)
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(120, 40);
		main = new WindowBuilder(system).WithTitle("Main").WithSize(80, 30).AddControl(SharpConsoleUI.Builders.Controls.Button("behind").Build()).BuildAndShow();
		system.Render.UpdateDisplay();
		return system;
	}

	private static void Press(ConsoleWindowSystem system, ConsoleKey key, char c = '\0')
	{
		system.InputStateService.EnqueueKey(new ConsoleKeyInfo(c, key, false, false, false));
		system.Input.ProcessInput();
		system.Render.UpdateDisplay();
	}

	private static void PressEscape(ConsoleWindowSystem system) => Press(system, ConsoleKey.Escape, '\u001b');

	/// <summary>Runs the UI queue until the answer is there and only the main window is left.</summary>
	private static async Task<T> Answer<T>(ConsoleWindowSystem system, Task<T> dialog)
	{
		var until = DateTime.UtcNow + Limit;
		while ((!dialog.IsCompleted || system.Windows.Count > 1) && DateTime.UtcNow < until)
		{
			system.Render.UpdateDisplay();
			system.Input.ProcessInput();
			system.ProcessOnce();
			await Task.Delay(5);
		}
		Assert.True(dialog.IsCompleted, "The dialog still waits for an answer.");
		Assert.Single(system.Windows);
		return await dialog;
	}

	[Fact]
	public async Task Confirm_answers_no()
	{
		var system = SystemWithMain(out var main);
		var dialog = DialogsApi.ConfirmAsync(system, "Delete", "Delete it?", parent: main);
		system.Render.UpdateDisplay();
		PressEscape(system);
		Assert.False(await Answer(system, dialog));
	}

	[Fact]
	public async Task Prompt_answers_null_also_with_text_in_the_field()
	{
		var system = SystemWithMain(out _);
		var dialog = DialogsApi.PromptAsync(system, "Name", "Your name", initial: "Ada");
		system.Render.UpdateDisplay();
		Press(system, ConsoleKey.X, 'x');
		PressEscape(system);
		Assert.Null(await Answer(system, dialog));
	}

	[Fact]
	public async Task Show_answers_none_which_is_none_of_its_buttons()
	{
		var system = SystemWithMain(out _);
		var dialog = DialogsApi.ShowAsync(system, "Save", "Save first?", FlowButtonSets.For(FlowButtons.YesNo));
		system.Render.UpdateDisplay();
		Press(system, ConsoleKey.Tab, '\t');
		PressEscape(system);
		Assert.Equal(FlowVerdict.None, await Answer(system, dialog));
	}

	[Fact]
	public async Task Message_closes()
	{
		var system = SystemWithMain(out _);
		var dialog = Done(DialogsApi.MessageAsync(system, "Note", "Done."));
		system.Render.UpdateDisplay();
		PressEscape(system);
		Assert.True(await Answer(system, dialog));

		static async Task<bool> Done(Task task)
		{
			await task;
			return true;
		}
	}

	[Fact]
	public async Task Progress_stops_the_work()
	{
		var system = SystemWithMain(out _);
		var stopped = new TaskCompletionSource<bool>();
		var dialog = DialogsApi.RunWithProgressAsync<string>(system, "Copy", "Copying", async (CancellationToken stop, IProgress<string> _) =>
		{
			using var registration = stop.Register(() => stopped.TrySetResult(true));
			await Task.Delay(Timeout.Infinite, stop);
			return "copied";
		});
		system.Render.UpdateDisplay();
		PressEscape(system);
		Assert.Null(await Answer(system, dialog));
		Assert.True(await stopped.Task.WaitAsync(Limit));
	}

	[Fact]
	public async Task Another_key_leaves_the_dialog_open()
	{
		var system = SystemWithMain(out _);
		var dialog = DialogsApi.ConfirmAsync(system, "Delete", "Delete it?");
		system.Render.UpdateDisplay();
		Press(system, ConsoleKey.Tab, '\t');
		Press(system, ConsoleKey.A, 'a');
		Assert.False(dialog.IsCompleted);
		Assert.Equal(2, system.Windows.Count);
		PressEscape(system);
		Assert.False(await Answer(system, dialog));
	}

	private sealed class CustomStep(IWindowControl control) : IFlowStepContent<string>
	{
		private readonly TaskCompletionSource<string?> _done = new();
		public IWindowControl BuildContent(FlowChrome chrome) => control;
		public Task<string?> Completion => _done.Task;
		public event Action? StateChanged { add { } remove { } }
	}

	private static Task<FlowStepOutcome<string>> Present(ConsoleWindowSystem system, IWindowControl control)
	{
		var step = new ModalWindowHost(system, null).PresentAsync(new CustomStep(control), new FlowChrome("Step", widthHint: 60, heightHint: 20), CancellationToken.None);
		system.Render.UpdateDisplay();
		system.Windows.Values.Single(window => window.Title.Contains("Step")).FocusManager.SetFocus((IFocusableControl)control, FocusReason.Programmatic);
		return step;
	}

	[Fact]
	public async Task In_a_flow_an_open_dropdown_closes_first()
	{
		var system = SystemWithMain(out _);
		var dropdown = SharpConsoleUI.Builders.Controls.Dropdown("Size").AddItems("small", "large").SelectedIndex(0).Build();
		var step = Present(system, dropdown);
		Press(system, ConsoleKey.Enter, '\r');
		Assert.True(dropdown.IsDropdownOpen);

		PressEscape(system);
		Assert.False(dropdown.IsDropdownOpen);
		Assert.False(step.IsCompleted);

		PressEscape(system);
		Assert.Equal(FlowVerdict.Cancel, (await Answer(system, step)).Verdict);
	}

	[Fact]
	public async Task In_a_flow_an_editor_stops_editing_first()
	{
		var system = SystemWithMain(out _);
		var editor = new MultilineEditControl(viewportHeight: 4);
		var step = Present(system, editor);
		editor.IsEditing = true;

		PressEscape(system);
		Assert.False(editor.IsEditing);
		Assert.False(step.IsCompleted);

		PressEscape(system);
		Assert.Equal(FlowVerdict.Cancel, (await Answer(system, step)).Verdict);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task A_flow_is_cancelled(bool oneWindow)
	{
		var system = SystemWithMain(out _);
		var host = oneWindow ? new SwapContentHost(system, null) : null;
		var flow = Flow.Run<string>(system, null, async context => await context.Prompt("Name", "Your name") ?? throw new OperationCanceledException(), host);
		system.Render.UpdateDisplay();
		PressEscape(system);
		Assert.True((await Answer(system, flow)).Cancelled);
	}
}
