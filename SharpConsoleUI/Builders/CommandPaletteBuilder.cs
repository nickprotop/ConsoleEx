// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Builders
{
	/// <summary>Fluent builder for <see cref="CommandPalette"/>.</summary>
	public sealed class CommandPaletteBuilder
	{
		private readonly CommandPalette _palette = new();
		private readonly List<PaletteItem> _items = new();

		#region Items

		/// <summary>Adds an item.</summary>
		public CommandPaletteBuilder AddItem(PaletteItem item) { _items.Add(item); return this; }

		/// <summary>Adds items.</summary>
		public CommandPaletteBuilder AddItems(IEnumerable<PaletteItem> items) { _items.AddRange(items); return this; }

		/// <summary>Adds an item that runs something.</summary>
		/// <param name="text">What it is called.</param>
		/// <param name="run">What it does, once the palette has closed.</param>
		/// <param name="category">The group it belongs to.</param>
		/// <param name="shortcut">The keys that do the same, only shown.</param>
		/// <param name="icon">A symbol shown first.</param>
		public CommandPaletteBuilder AddItem(string text, Action run, string? category = null, string? shortcut = null, string? icon = null)
			=> AddItem(new PaletteItem(text, run) { Category = category, Shortcut = shortcut, Icon = icon });

		/// <summary>Adds an item that runs something asynchronous.</summary>
		/// <param name="text">What it is called.</param>
		/// <param name="run">What it does, once the palette has closed.</param>
		/// <param name="category">The group it belongs to.</param>
		/// <param name="shortcut">The keys that do the same, only shown.</param>
		/// <param name="icon">A symbol shown first.</param>
		public CommandPaletteBuilder AddItem(string text, Func<Task> run, string? category = null, string? shortcut = null, string? icon = null)
			=> AddItem(new PaletteItem(text, run) { Category = category, Shortcut = shortcut, Icon = icon });

		/// <summary>Adds items that are asked for each time the palette opens.</summary>
		public CommandPaletteBuilder WithItems(Func<IEnumerable<PaletteItem>> items) => AddSource(new PaletteSource(items));

		/// <summary>Adds a source.</summary>
		public CommandPaletteBuilder AddSource(PaletteSource source) { _palette.AddSource(source); return this; }

		/// <summary>Adds a source for what is typed after a prefix.</summary>
		/// <param name="prefix">What the text begins with: "/".</param>
		/// <param name="name">What is in it, in the plural: "files".</param>
		/// <param name="items">Gives the items, each time the palette opens and the source is asked for.</param>
		public CommandPaletteBuilder AddSource(string prefix, string name, Func<IEnumerable<PaletteItem>> items)
			=> AddSource(new PaletteSource(items) { Prefix = prefix, Name = name });

		/// <summary>Adds a source for what is typed after a prefix, for items that take time to get.</summary>
		/// <param name="prefix">What the text begins with: "/".</param>
		/// <param name="name">What is in it, in the plural: "files".</param>
		/// <param name="load">Gives the items. Canceled when the palette closes.</param>
		public CommandPaletteBuilder AddSource(string prefix, string name, Func<CancellationToken, Task<IReadOnlyList<PaletteItem>>> load)
			=> AddSource(new PaletteSource(load) { Prefix = prefix, Name = name });

		/// <summary>Sets what is listed before anything is typed.</summary>
		public CommandPaletteBuilder StartWith(PaletteStart start) { _palette.StartWith = start; return this; }

		/// <summary>Sets the ids of the items chosen last, the newest first.</summary>
		public CommandPaletteBuilder WithRecentItems(IReadOnlyList<string> ids) { _palette.RecentItems = ids; return this; }

		/// <summary>Sets your own way to find items: what was typed and all items, to those to list.</summary>
		public CommandPaletteBuilder WithMatcher(Func<string, IReadOnlyList<PaletteItem>, IEnumerable<PaletteItem>> matcher) { _palette.Matcher = matcher; return this; }

		#endregion

		#region Appearance

		/// <summary>Sets the text shown in the empty box.</summary>
		public CommandPaletteBuilder WithPlaceholder(string? placeholder) { _palette.Placeholder = placeholder; return this; }

		/// <summary>Sets the largest size it takes, with its border.</summary>
		public CommandPaletteBuilder WithMaxSize(int width, int height) { _palette.MaxSize = new Size(width, height); return this; }

		/// <summary>Sets where it goes in an area of a size.</summary>
		public CommandPaletteBuilder WithPlace(Func<Size, Rectangle> place) { _palette.Place = place; return this; }

		/// <summary>Sets whether the line with the count and the keys is shown.</summary>
		public CommandPaletteBuilder WithFooter(bool show = true) { _palette.ShowFooter = show; return this; }

		/// <summary>Sets whether the border has a button to close it with the mouse. It has one by default.</summary>
		public CommandPaletteBuilder WithCloseButton(bool show = true) { _palette.ShowCloseButton = show; return this; }

		/// <summary>Sets whether a click outside closes it. It does by default. Set it before it opens.</summary>
		public CommandPaletteBuilder WithDismissOnOutsideClick(bool dismiss = true) { _palette.DismissOnOutsideClick = dismiss; return this; }

		/// <summary>Sets your own look for the rows: markup for an item, and whether it is selected.</summary>
		public CommandPaletteBuilder WithItemFormatter(Func<PaletteItem, bool, string> formatter) { _palette.ItemFormatter = formatter; return this; }

		/// <summary>Sets the background and the text color. Colors that are not set come from the role or the theme.</summary>
		public CommandPaletteBuilder WithColors(Color background, Color foreground) { _palette.BackgroundColor = background; _palette.ForegroundColor = foreground; return this; }

		/// <summary>Sets the background. The text color is made to be readable on it, unless you set that too.</summary>
		public CommandPaletteBuilder WithBackgroundColor(Color color) { _palette.BackgroundColor = color; return this; }

		/// <summary>Sets the text color.</summary>
		public CommandPaletteBuilder WithForegroundColor(Color color) { _palette.ForegroundColor = color; return this; }

		/// <summary>Sets the border. It is rounded by default. With <see cref="BorderStyle.None"/> there is no close button either.</summary>
		public CommandPaletteBuilder WithBorderStyle(BorderStyle style)
		{
			_palette.BorderStyle = style == BorderStyle.None ? null : Drawing.BoxChars.FromBorderStyle(style);
			return this;
		}

		/// <summary>Sets the color of the border, and its background.</summary>
		public CommandPaletteBuilder WithBorderColor(Color color, Color? background = null) { _palette.BorderColor = color; _palette.BorderBackgroundColor = background; return this; }

		/// <summary>Sets the colors of the selected row. Without a text color it gets one that is readable.</summary>
		public CommandPaletteBuilder WithHighlightColors(Color background, Color? foreground = null) { _palette.HighlightBackgroundColor = background; _palette.HighlightForegroundColor = foreground; return this; }

		/// <summary>Sets the color of the matching letters.</summary>
		public CommandPaletteBuilder WithMatchColor(Color color) { _palette.MatchColor = color; return this; }

		/// <summary>Sets the color of the category, description, shortcut, lines and footer.</summary>
		public CommandPaletteBuilder WithDimColor(Color color) { _palette.DimColor = color; return this; }

		/// <summary>Sets the semantic colour role, for the border, the matching letters and the selected row.</summary>
		public CommandPaletteBuilder WithColorRole(ColorRole role, ThemeMode? mode = null) { _palette.ColorRole = role; _palette.ColorRoleMode = mode; return this; }

		/// <summary>Renders the role in outline style.</summary>
		public CommandPaletteBuilder Outline(bool outline = true) { _palette.Outline = outline; return this; }

		/// <summary>Sets the control name.</summary>
		public CommandPaletteBuilder WithName(string name) { _palette.Name = name; return this; }

		/// <summary>Sets the tag object.</summary>
		public CommandPaletteBuilder WithTag(object tag) { _palette.Tag = tag; return this; }

		#endregion

		#region Events

		/// <summary>Sets what happens when an item was chosen, after the palette has closed.</summary>
		public CommandPaletteBuilder OnItemChosen(EventHandler<PaletteItem> handler) { _palette.ItemChosen += handler; return this; }

		/// <summary>Sets what happens asynchronously when an item was chosen.</summary>
		public CommandPaletteBuilder OnItemChosenAsync(AsyncEventHandler<PaletteItem> handler) { _palette.ItemChosenAsync += handler; return this; }

		/// <summary>Sets what happens when another item is selected, to preview it.</summary>
		public CommandPaletteBuilder OnSelectionChanged(EventHandler<PaletteItem?> handler) { _palette.SelectionChanged += handler; return this; }

		/// <summary>Sets what happens when the palette has closed, with the item that was chosen or null.</summary>
		public CommandPaletteBuilder OnClosed(EventHandler<PaletteItem?> handler) { _palette.Closed += handler; return this; }

		#endregion

		/// <summary>Builds the palette.</summary>
		public CommandPalette Build()
		{
			_palette.Items = _items.ToList();
			return _palette;
		}
	}
}
