// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	/// <summary>Something a <see cref="CommandPalette"/> lists: a command to run, or a thing to pick.</summary>
	/// <example>
	/// <code>
	/// new PaletteItem("Build", Build) { Category = "Project", Shortcut = "F6" }
	/// </code>
	/// </example>
	public class PaletteItem
	{
		/// <summary>Creates an item that is only picked, see <see cref="CommandPalette.ItemChosen"/>.</summary>
		/// <param name="text">What it is called. Plain text, not markup.</param>
		public PaletteItem(string text) => Text = text ?? throw new ArgumentNullException(nameof(text));

		/// <summary>Creates an item that runs something when it is chosen.</summary>
		/// <param name="text">What it is called. Plain text, not markup.</param>
		/// <param name="run">What it does. Runs on the UI thread once the palette has closed.</param>
		public PaletteItem(string text, Action run) : this(text) => Run = run;

		/// <summary>Creates an item that runs something asynchronous when it is chosen.</summary>
		/// <param name="text">What it is called. Plain text, not markup.</param>
		/// <param name="run">What it does. Starts on the UI thread once the palette has closed. An exception is logged.</param>
		public PaletteItem(string text, Func<Task> run) : this(text) => RunAsync = run;

		/// <summary>What it is called. Plain text, not markup.</summary>
		public string Text { get; }

		/// <summary>What it does when it is chosen, or null.</summary>
		public Action? Run { get; }

		/// <summary>What it does when it is chosen, for something asynchronous, or null.</summary>
		public Func<Task>? RunAsync { get; }

		/// <summary>
		/// What <see cref="CommandPalette.RecentItems"/> knows it by, which should stay the same when the text is
		/// translated or reworded. The text, unless it is set.
		/// </summary>
		public string Id { get => _id ?? Text; init => _id = value; }
		private readonly string? _id;

		/// <summary>The group it belongs to, shown before the text and searched too.</summary>
		public string? Category { get; init; }

		/// <summary>The keys that do the same, shown at the right: "Ctrl+S". The palette does not listen to them.</summary>
		public string? Shortcut { get; init; }

		/// <summary>A symbol shown first.</summary>
		public string? Icon { get; init; }

		/// <summary>A few more words, shown dimmed after the text where there is room.</summary>
		public string? Description { get; init; }

		/// <summary>Words it is found by that are not shown: "quit" for "Exit".</summary>
		public string? Keywords { get; init; }

		/// <summary>Where it stands among items that match equally well: higher comes first.</summary>
		public int Priority { get; init; }

		/// <summary>Whether it can be chosen. One that cannot is shown dimmed.</summary>
		public bool IsEnabled { get; init; } = true;

		/// <summary>Why it cannot be chosen, shown below the list while it is selected.</summary>
		public string? DisabledReason { get; init; }

		/// <summary>Anything of yours to go with it.</summary>
		public object? Tag { get; init; }

		/// <inheritdoc/>
		public override string ToString() => Text;
	}
}
