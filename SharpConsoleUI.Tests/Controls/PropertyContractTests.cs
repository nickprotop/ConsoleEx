// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Reflection;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Tests.Infrastructure;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>
/// The promise every control makes: a property that is set to something new tells data binding once, and one
/// that is set to what it already is does nothing at all.
/// </summary>
public class PropertyContractTests
{
	// Not state of the control: a link to where it is, or a place for the application's own things.
	private static readonly HashSet<string> NotState = ["Container", "Name", "Tag", "SavedFocus"];

	// Setting these starts over with the same text: the cursor goes back, the undo list is emptied.
	private static readonly HashSet<string> StartsOver = ["MultilineEditControl.Content", "PromptControl.Input", "PanelControl.Content"];

	/// <summary>Every control of the library, so that a new one is checked without being added here.</summary>
	public static TheoryData<Type> Controls()
	{
		var data = new TheoryData<Type>();
		foreach (var type in typeof(BaseControl).Assembly.GetExportedTypes()
			.Where(type => type is { IsAbstract: false } && type.IsSubclassOf(typeof(BaseControl)) && !type.IsDefined(typeof(ObsoleteAttribute)))
			.OrderBy(type => type.Name))
			data.Add(type.IsGenericTypeDefinition ? type.MakeGenericType(typeof(int)) : type);
		return data;
	}

	[Theory]
	[MemberData(nameof(Controls))]
	public void APropertySaysWhenItChanges_AndOnlyThen(Type type)
	{
		if (Create(type) is null) return; // needs something a test has not got, such as a shell
		var broken = new List<string>();
		foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			if (property is not { CanRead: true, SetMethod.IsPublic: true } || property.GetIndexParameters().Length > 0) continue;
			if (NotState.Contains(property.Name)) continue;

			using var control = Create(type)!;
			var system = TestWindowSystemBuilder.CreateTestSystemWithoutDiagnostics();
			var window = new Window(system) { Width = 60, Height = 20 };
			window.AddControl(control);
			system.AddWindow(window);
			Settle(system);

			object? before = property.GetValue(control);
			if (Another(property.PropertyType, before) is not { } value) continue;

			var said = new List<string?>();
			control.PropertyChanged += (_, e) => said.Add(e.PropertyName);
			property.SetValue(control, value);
			object? after = property.GetValue(control);
			int times = said.Count(name => name == property.Name);
			if (!Equals(before, after) && times != 1) broken.Add($"{property.Name}: changed, and said so {times} times");

			if (StartsOver.Contains($"{type.Name}.{property.Name}")) continue;
			said.Clear();
			Settle(system);
			property.SetValue(control, value);
			if (said.Count > 0) broken.Add($"{property.Name}: set to the same, and said it changed");
			if (window.PendingWork != FrameWork.None) broken.Add($"{property.Name}: set to the same, and asked for a {window.PendingWork}");
		}
		Assert.True(broken.Count == 0, $"{type.Name}\n  {string.Join("\n  ", broken)}");
	}

	private static void Settle(ConsoleWindowSystem system)
	{
		system.Render.UpdateDisplay();
		system.Render.UpdateDisplay();
	}

	internal static BaseControl? Create(Type type)
	{
		if (type == typeof(LogViewerControl)) return new LogViewerControl(new LogService());
		if (type == typeof(RadioControl<int>)) return new RadioControl<int>(new RadioGroup<int>(), 1, "One");
		if (type.GetConstructor(Type.EmptyTypes) != null) return (BaseControl)Activator.CreateInstance(type)!;
		var constructor = type.GetConstructors().FirstOrDefault(c => c.GetParameters().All(p => p.HasDefaultValue));
		return (BaseControl?)constructor?.Invoke(constructor.GetParameters().Select(p => p.DefaultValue).ToArray());
	}

	/// <summary>A value the property does not have yet, or null for a type this test knows nothing about.</summary>
	private static object? Another(Type type, object? current)
	{
		type = Nullable.GetUnderlyingType(type) ?? type;
		if (type == typeof(bool)) return !(current as bool? ?? false);
		if (type == typeof(Color)) return new Color(200, 30, 90);
		if (type == typeof(int)) return current is 7 ? 8 : 7;
		if (type == typeof(double)) return current is 55.0 ? 56.0 : 55.0;
		if (type == typeof(float)) return current is 0.5f ? 0.6f : 0.5f;
		if (type == typeof(string)) return "something new";
		if (type == typeof(char)) return '#';
		if (type == typeof(Margin)) return new Margin(3, 1, 2, 1);
		if (type == typeof(Padding)) return new Padding(2, 1, 2, 1);
		if (type == typeof(TimeSpan)) return new TimeSpan(15, 45, 30);
		if (type == typeof(DateTime)) return new DateTime(2026, 5, 6);
		if (type == typeof(ColorGradient)) return ColorGradient.FromColors(Color.Red, Color.Blue);
		if (type.IsEnum) return Enum.GetValues(type).Cast<object>().FirstOrDefault(value => !value.Equals(current));
		return null;
	}
}
