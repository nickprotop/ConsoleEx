// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Where a <see cref="CommandPalette"/> gets items from. The one without a prefix is there from the start; one with a
	/// prefix, like "/", takes over when the text begins with it.
	/// </summary>
	public sealed class PaletteSource
	{
		/// <summary>Creates a source of items that are always the same.</summary>
		/// <param name="items">The items.</param>
		public PaletteSource(IEnumerable<PaletteItem> items)
		{
			var list = items.ToList();
			Load = _ => Task.FromResult<IReadOnlyList<PaletteItem>>(list);
		}

		/// <summary>Creates a source that is asked again each time the palette opens.</summary>
		/// <param name="items">Gives the items, on the UI thread.</param>
		public PaletteSource(Func<IEnumerable<PaletteItem>> items) =>
			Load = _ => Task.FromResult<IReadOnlyList<PaletteItem>>(items().ToList());

		/// <summary>Creates a source that needs time. The palette shows that it is loading, and stays usable.</summary>
		/// <param name="load">
		/// Gives the items, the first time the source is shown after the palette has opened. Canceled when it closes.
		/// </param>
		public PaletteSource(Func<CancellationToken, Task<IReadOnlyList<PaletteItem>>> load) => Load = load;

		/// <summary>What the text begins with to search here, or an empty string for the main source.</summary>
		public string Prefix { get; init; } = string.Empty;

		/// <summary>What is in it, in the plural, for the line below the list: "files".</summary>
		public string Name { get; init; } = "items";

		internal Func<CancellationToken, Task<IReadOnlyList<PaletteItem>>> Load { get; }
	}

	/// <summary>What a <see cref="CommandPalette"/> lists before anything is typed.</summary>
	public enum PaletteStart
	{
		/// <summary>The items chosen last, and then all others. The default.</summary>
		RecentFirst,

		/// <summary>All items, by priority.</summary>
		All,

		/// <summary>Only the items chosen last.</summary>
		RecentOnly,

		/// <summary>None, for a source where a list of everything says nothing.</summary>
		Nothing
	}
}
