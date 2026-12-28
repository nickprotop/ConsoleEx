// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using System.Drawing;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Controls.Forms;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;
using ControlsFactory = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// The third checkbox state: what each change reports, and that a checkbox that never uses it
/// behaves as before.
/// </summary>
public class CheckboxTriStateTests
{
	private static readonly ConsoleKeyInfo Space = new(' ', ConsoleKey.Spacebar, false, false, false);

	#region State and events

	[Theory]
	[InlineData(CheckState.Unchecked, false)]
	[InlineData(CheckState.Checked, true)]
	[InlineData(CheckState.Mixed, false)]
	public void Checked_IsAViewOfCheckState(CheckState state, bool isChecked)
	{
		var cb = new CheckboxControl("L") { CheckState = state };
		Assert.Equal(isChecked, cb.Checked);
	}

	[Theory]
	[InlineData(true, CheckState.Checked)]
	[InlineData(false, CheckState.Unchecked)]
	public void SettingChecked_SetsCheckState(bool value, CheckState expected)
	{
		var cb = new CheckboxControl("L") { CheckState = CheckState.Mixed };
		cb.Checked = value;
		Assert.Equal(expected, cb.CheckState);
	}

	[Theory]
	[InlineData(CheckState.Unchecked, CheckState.Checked, true)]
	[InlineData(CheckState.Checked, CheckState.Unchecked, false)]
	[InlineData(CheckState.Checked, CheckState.Mixed, false)]
	[InlineData(CheckState.Mixed, CheckState.Checked, true)]
	[InlineData(CheckState.Mixed, CheckState.Unchecked, null)]
	[InlineData(CheckState.Unchecked, CheckState.Mixed, null)]
	public void EachChange_ReportsOnceToTheRightEvents(CheckState from, CheckState to, bool? checkedChanged)
	{
		var cb = new CheckboxControl("L") { CheckState = from };
		var bools = new List<bool>();
		var states = new List<CheckState>();
		var asyncStates = new List<CheckState>();
		var properties = new List<string?>();
		cb.CheckedChanged += (_, v) => bools.Add(v);
		cb.CheckStateChanged += (_, s) => states.Add(s);
		cb.CheckStateChangedAsync += (_, s) => { asyncStates.Add(s); return Task.CompletedTask; };
		((INotifyPropertyChanged)cb).PropertyChanged += (_, e) => properties.Add(e.PropertyName);

		cb.CheckState = to;

		Assert.Equal(checkedChanged is bool b ? new[] { b } : Array.Empty<bool>(), bools);
		Assert.Equal(new[] { to }, states);
		Assert.Equal(new[] { to }, asyncStates);
		Assert.Single(properties, nameof(CheckboxControl.CheckState));
		Assert.Equal(checkedChanged.HasValue ? 1 : 0, properties.Count(p => p == nameof(CheckboxControl.Checked)));
	}

	[Theory]
	[InlineData(CheckState.Unchecked)]
	[InlineData(CheckState.Checked)]
	[InlineData(CheckState.Mixed)]
	public void SettingTheSameState_ReportsNothing(CheckState state)
	{
		var cb = new CheckboxControl("L") { CheckState = state };
		int raised = 0;
		cb.CheckedChanged += (_, _) => raised++;
		cb.CheckStateChanged += (_, _) => raised++;
		((INotifyPropertyChanged)cb).PropertyChanged += (_, _) => raised++;

		cb.CheckState = state;

		Assert.Equal(0, raised);
	}

	[Fact]
	public void BothEvents_SeeTheNewStateOnTheControl()
	{
		var cb = new CheckboxControl("L", true);
		var seen = new List<CheckState>();
		cb.CheckedChanged += (_, _) => seen.Add(cb.CheckState);
		cb.CheckStateChanged += (_, _) => seen.Add(cb.CheckState);

		cb.CheckState = CheckState.Mixed;

		Assert.Equal(new[] { CheckState.Mixed, CheckState.Mixed }, seen);
	}

	#endregion

	#region IsThreeState

	[Theory]
	[InlineData(false, CheckState.Unchecked, CheckState.Checked)]
	[InlineData(false, CheckState.Checked, CheckState.Unchecked)]
	[InlineData(false, CheckState.Mixed, CheckState.Checked)]
	[InlineData(true, CheckState.Unchecked, CheckState.Checked)]
	[InlineData(true, CheckState.Checked, CheckState.Mixed)]
	[InlineData(true, CheckState.Mixed, CheckState.Unchecked)]
	public void SpaceEnterClickAndToggle_TakeTheSameStep(bool threeState, CheckState from, CheckState to)
	{
		var driver = new HeadlessConsoleDriver(40, 10);
		var system = new ConsoleWindowSystem(driver, ConsoleWindowSystemOptions.Create() with { ShowTopPanel = false, ShowBottomPanel = false });
		system.Input.RegisterEventHandlers((_, key) => system.InputStateService.EnqueueKey(key));   // Run() does this in an app
		var cb = ControlsFactory.Checkbox("Read only").ThreeState(threeState).Build();
		var window = new WindowBuilder(system).WithSize(30, 6).AddControl(cb).Build();
		system.AddWindow(window);
		system.SetActiveWindow(window);
		window.FocusManager.SetFocus(cb, FocusReason.Programmatic);
		system.Render.UpdateDisplay();

		void Key(ConsoleKey key, char c)
		{
			system.InputStateService.EnqueueKey(new ConsoleKeyInfo(c, key, false, false, false));
			system.Input.ProcessInput();
		}

		var actions = new Action[]
		{
			() => Key(ConsoleKey.Spacebar, ' '),
			() => Key(ConsoleKey.Enter, '\r'),
			() =>
			{
				driver.SimulateClick(new Point(window.Left + 3 + cb.ActualX, window.Top + 1 + cb.ActualY));
				system.Input.ProcessInput();
			},
			cb.Toggle,
		};
		var reached = new List<CheckState>();
		foreach (var act in actions)
		{
			cb.CheckState = from;
			act();
			system.Render.UpdateDisplay();
			reached.Add(cb.CheckState);
		}

		Assert.Equal(Enumerable.Repeat(to, actions.Length), reached);
	}

	[Fact]
	public void IsThreeState_IsOffByDefault_AndChangingItKeepsTheState()
	{
		var cb = new CheckboxControl("L") { CheckState = CheckState.Mixed };
		int raised = 0;
		cb.CheckStateChanged += (_, _) => raised++;
		Assert.False(cb.IsThreeState);

		cb.IsThreeState = true;
		cb.IsThreeState = false;

		Assert.Equal(CheckState.Mixed, cb.CheckState);
		Assert.Equal(0, raised);
	}

	[Fact]
	public void AThreeStateFormField_StartsWhereAsked_AndTheUserReachesEveryValue()
	{
		var form = new FormControl().AddCheckbox("ro", "Read only", CheckState.Mixed, hint: "[-] leaves it as it is");
		var cb = (CheckboxControl)form.GetEditor("ro");
		var values = new List<string?> { form.GetValues()["ro"] };
		for (int i = 0; i < 3; i++)
		{
			cb.Toggle();
			values.Add(form.GetValues()["ro"]);
		}
		Assert.Equal(new[] { "mixed", "false", "true", "mixed" }, values);

		var built = ControlsFactory.Form().AddCheckbox("ro", "Read only", CheckState.Checked).Build();
		Assert.True(((CheckboxControl)built.GetEditor("ro")).IsThreeState);
		Assert.Equal("true", built.GetValues()["ro"]);
	}

	[Theory]
	[InlineData("threeState='true' initial='mixed'", true, "mixed")]
	[InlineData("threeState='true' initial='Mixed'", true, "mixed")]
	[InlineData("threeState='true' initial='true'", true, "true")]
	[InlineData("threeState='true'", true, "false")]
	[InlineData("initial='true'", false, "true")]
	[InlineData("", false, "false")]
	public void FormXml_ReadsThreeState(string attributes, bool threeState, string value)
	{
		var form = FormXml.FromXml($"<form><checkbox name='ro' label='Read only' {attributes}/></form>");
		Assert.Equal(threeState, ((CheckboxControl)form.GetEditor("ro")).IsThreeState);
		Assert.Equal(value, form.GetValues()["ro"]);
	}

	[Fact]
	public void FormXml_InitialMixedWithoutThreeState_IsRefused()
	{
		var error = Assert.Throws<FormXmlException>(() =>
			FormXml.FromXml("<form><checkbox name='ro' label='Read only' initial='mixed'/></form>"));
		Assert.Contains("threeState", error.Message);
	}

	#endregion

	#region Look

	[Fact]
	public void DefaultMixedCharacter_IsOneColumnWide()
	{
		var cb = new CheckboxControl("L");
		Assert.Equal("-", cb.MixedCharacter);
		Assert.Equal(1, UnicodeWidth.GetStringWidth(cb.MixedCharacter));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void MixedCharacter_NullOrEmpty_FallsBackToDefault(string? value)
	{
		var cb = new CheckboxControl("L") { MixedCharacter = "~" };
		cb.MixedCharacter = value!;
		Assert.Equal("-", cb.MixedCharacter);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Mixed_IsPainted_EnabledAndDisabled(bool enabled)
	{
		var (_, window) = ContainerTestHelpers.CreateTestEnvironment();
		var cb = ControlsFactory.Checkbox("All").WithMixedCharacter("~").WithCheckState(CheckState.Mixed).Build();
		cb.IsEnabled = enabled;
		window.AddControl(cb);

		Assert.Contains("[~] All", ContainerTestHelpers.StripAnsiCodes(window.RenderAndGetVisibleContent()));
	}

	#endregion

	#region Builder

	[Fact]
	public void Builder_LastOfCheckedAndWithCheckState_Wins()
	{
		Assert.Equal(CheckState.Mixed, ControlsFactory.Checkbox("L").Checked().WithCheckState(CheckState.Mixed).Build().CheckState);
		Assert.Equal(CheckState.Checked, ControlsFactory.Checkbox("L").WithCheckState(CheckState.Mixed).Checked().Build().CheckState);
	}

	[Fact]
	public void Builder_AttachesHandlers_AndTheInitialStateRaisesNothing()
	{
		var (_, window) = ContainerTestHelpers.CreateTestEnvironment();
		var states = new List<CheckState>();
		var windows = new List<Window>();
		var cb = ControlsFactory.Checkbox("L")
			.WithCheckState(CheckState.Mixed)
			.OnCheckStateChanged((_, s) => states.Add(s))
			.OnCheckStateChanged((_, _, w) => windows.Add(w))
			.Build();
		window.AddControl(cb);
		Assert.Empty(states);

		cb.CheckState = CheckState.Unchecked;

		Assert.Equal(new[] { CheckState.Unchecked }, states);
		Assert.Equal(new[] { window }, windows);
	}

	#endregion

	#region Binding, forms and the debugger

	private sealed class Model : INotifyPropertyChanged
	{
		private bool _on = true;
		public event PropertyChangedEventHandler? PropertyChanged;
		public bool On
		{
			get => _on;
			set { if (_on == value) return; _on = value; PropertyChanged?.Invoke(this, new(nameof(On))); }
		}
	}

	[Fact]
	public void ABindingOnChecked_StillFollowsBothWays()
	{
		var model = new Model();
		var cb = new CheckboxControl("L");
		cb.BindTwoWay(model, m => m.On, c => c.Checked);
		Assert.Equal(CheckState.Checked, cb.CheckState);

		// Mixed writes false to the model; the model must not write back and turn Mixed off.
		cb.CheckState = CheckState.Mixed;
		Assert.False(model.On);
		Assert.Equal(CheckState.Mixed, cb.CheckState);

		cb.CheckState = CheckState.Checked;
		Assert.True(model.On);
	}

	[Fact]
	public void AForm_ReportsMixed_AndValidatesOnEveryChange()
	{
		var form = new FormControl().AddCheckbox("all", "All");
		var cb = (CheckboxControl)form.GetEditor("all");
		var validated = new List<CheckState>();
		var live = new CheckboxControl("Live");
		form.AddField("live", string.Empty, live, () => null, _ => { validated.Add(live.CheckState); return null; });
		form.ValidateOnChange = true;

		Assert.Equal("false", form.GetValues()["all"]);
		cb.CheckState = CheckState.Checked;
		Assert.Equal("true", form.GetValues()["all"]);
		cb.CheckState = CheckState.Mixed;
		Assert.Equal("mixed", form.GetValues()["all"]);

		var steps = new[] { CheckState.Checked, CheckState.Mixed, CheckState.Unchecked, CheckState.Mixed };
		foreach (var step in steps)
			live.CheckState = step;
		Assert.Equal(steps, validated);
	}

	#endregion

	#region The real path

	[Fact]
	public void SelectAll_DrivenByKeysInsideAScrolledGridCell_KeepsItsStateAcrossFrames()
	{
		var system = TestWindowSystemBuilder.CreateTestSystem(40, 12);
		var all = ControlsFactory.Checkbox("All").Build();
		var items = Enumerable.Range(1, 9).Select(i => ControlsFactory.Checkbox($"Item {i}").Build()).ToList();
		bool syncing = false;

		void Summarize(object? sender, bool value)
		{
			if (syncing) return;
			int on = items.Count(i => i.Checked);
			syncing = true;
			all.CheckState = on == 0 ? CheckState.Unchecked : on == items.Count ? CheckState.Checked : CheckState.Mixed;
			syncing = false;
		}

		all.CheckedChanged += (_, value) =>
		{
			if (syncing) return;
			syncing = true;
			items.ForEach(i => i.Checked = value);
			syncing = false;
		};

		var panel = ControlsFactory.ScrollablePanel().WithVerticalAlignment(VerticalAlignment.Fill).Build();
		panel.AddControl(all);
		foreach (var item in items)
		{
			item.CheckedChanged += Summarize;
			panel.AddControl(item);
		}

		var grid = ControlsFactory.Grid().Columns(GridLength.Star(1)).Rows(GridLength.Star(1)).Place(panel, 0, 0)
			.WithVerticalAlignment(VerticalAlignment.Fill).Build();
		var window = new WindowBuilder(system).WithSize(24, 8).AddControl(grid).Build();
		system.AddWindow(window);
		system.SetActiveWindow(window);
		system.Render.UpdateDisplay();

		string Press(CheckboxControl on)
		{
			window.FocusManager.SetFocus(on, FocusReason.Programmatic);
			system.InputStateService.EnqueueKey(Space);
			system.Input.ProcessInput();
			system.Render.UpdateDisplay();
			system.Render.UpdateDisplay();
			return ContainerTestHelpers.StripAnsiCodes(window.RenderAndGetVisibleContent());
		}

		Assert.Contains("[X] Item 1", Press(items[0]));
		Assert.Equal(CheckState.Mixed, all.CheckState);

		// The user resolves Mixed: Space goes to Checked, and takes every item with it.
		Assert.Contains("[X] All", Press(all));
		Assert.Equal(CheckState.Checked, all.CheckState);
		Assert.All(items, i => Assert.True(i.Checked));

		// The last item is below the fold; the summary at the top still shows it.
		Assert.Contains("[ ] Item 9", Press(items[^1]));
		window.FocusManager.SetFocus(all, FocusReason.Programmatic);
		panel.ScrollToTop();
		system.Render.UpdateDisplay();
		Assert.Contains("[-] All", ContainerTestHelpers.StripAnsiCodes(window.RenderAndGetVisibleContent()));

		// And back: Mixed to Checked, Checked to Unchecked. Never Mixed by key.
		Press(all);
		Assert.Contains("[ ] All", Press(all));
		Assert.Equal(CheckState.Unchecked, all.CheckState);
		Assert.All(items, i => Assert.False(i.Checked));
	}

	#endregion
}
