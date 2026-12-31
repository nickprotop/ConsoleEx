// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using System.Text;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Parsing;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	// What is listed, and how it looks.
	public partial class CommandPalette
	{
		/// <summary>An item and where it matches, kept with its row.</summary>
		private sealed record Row(PaletteItem Item, PaletteMatcher.Match Match);

		private const string KeyHints = "Enter run|↑↓ move|Esc close";

		private Color _textColor, _dimmedColor, _accentColor, _selectedTextColor, _selectedDimColor, _selectedAccentColor;
		private int _iconWidth, _categoryWidth;
		private int _found;

		#region Finding

		private IReadOnlyList<PaletteItem> MainItems()
		{
			var more = _sources.Where(s => s.Prefix.Length == 0 && _loaded.ContainsKey(s)).ToList();
			return more.Count == 0 ? _items : _items.Concat(more.SelectMany(s => _loaded[s])).ToList();
		}

		/// <summary>The source the text asks for: the one with the longest prefix it begins with, or null for the main one.</summary>
		private PaletteSource? PrefixedSource(string text) => _sources
			.Where(s => s.Prefix.Length > 0 && text.StartsWith(s.Prefix, StringComparison.OrdinalIgnoreCase))
			.MaxBy(s => s.Prefix.Length);

		/// <summary>Lists what the box asks for now, with the best match selected.</summary>
		private void Refresh()
		{
			if (!IsOpen) return;

			string text = _box.Input;
			var source = PrefixedSource(text);
			if (source != null) LoadSource(source);
			string query = (source == null ? text : text[source.Prefix.Length..]).Trim();
			var items = source == null ? MainItems() : _loaded.GetValueOrDefault(source) ?? Array.Empty<PaletteItem>();

			var rows = Find(query, items, isMain: source == null);
			_found = rows.Count;
			if (rows.Count > ControlDefaults.PaletteMaxResults) rows.RemoveRange(ControlDefaults.PaletteMaxResults, rows.Count - ControlDefaults.PaletteMaxResults);

			_iconWidth = rows.Count == 0 ? 0 : rows.Max(r => UnicodeWidth.GetStringWidth(r.Item.Icon ?? string.Empty));
			_categoryWidth = rows.Count == 0 ? 0 : Math.Min(ControlDefaults.PaletteMaxCategoryWidth,
				rows.Max(r => UnicodeWidth.GetStringWidth(r.Item.Category ?? string.Empty)));

			_list.SelectedIndex = -1;
			_list.Items = rows.Select(row => new ListItem(MarkupParser.Escape(row.Item.Text)) { Tag = row }).ToList();
			if (rows.Count > 0) _list.SelectedIndex = 0;
			OnSelected();
		}

		private List<Row> Find(string query, IReadOnlyList<PaletteItem> items, bool isMain)
		{
			if (_matcher != null && query.Length > 0)
				return _matcher(query, items).Select(item => new Row(item, PaletteMatcher.Find(item, PaletteMatcher.Words(query)) ?? PaletteMatcher.Everything)).ToList();

			var words = PaletteMatcher.Words(query);
			if (words.Length == 0 && isMain)
				items = _start switch
				{
					PaletteStart.Nothing => Array.Empty<PaletteItem>(),
					PaletteStart.RecentOnly => items.Where(i => _recent.Contains(i.Id)).ToList(),
					_ => items
				};
			bool listsRecent = _start is PaletteStart.RecentFirst or PaletteStart.RecentOnly;

			var found = new List<(Row Row, int Recent, int At)>();
			for (int i = 0; i < items.Count; i++)
			{
				if (PaletteMatcher.Find(items[i], words) is not { } match) continue;
				int recent = listsRecent ? _recent.IndexOf(items[i].Id) : -1;
				found.Add((new Row(items[i], match), recent < 0 ? int.MaxValue : recent, i));
			}

			return found.OrderByDescending(f => f.Row.Match.Score).ThenBy(f => f.Recent)
				.ThenByDescending(f => f.Row.Item.Priority).ThenBy(f => f.At).Select(f => f.Row).ToList();
		}

		/// <summary>Starts to load a source, once each time the palette is open.</summary>
		private void LoadSource(PaletteSource source)
		{
			if (_loaded.ContainsKey(source) || _loads is not { } loads || !_loading.Add(source)) return;

			Task<IReadOnlyList<PaletteItem>> load;
			try { load = source.Load(loads.Token); }
			catch (Exception ex) { load = Task.FromException<IReadOnlyList<PaletteItem>>(ex); }

			if (load.IsCompleted) OnLoaded(source, load);
			else load.ContinueWith(done => _system?.EnqueueOnUIThread(() =>
			{
				if (!ReferenceEquals(_loads, loads)) return; // closed since
				OnLoaded(source, done);
				Refresh();
			}, "commandPalette.load"), TaskScheduler.Default);
		}

		private void OnLoaded(PaletteSource source, Task<IReadOnlyList<PaletteItem>> load)
		{
			_loading.Remove(source);
			_loaded[source] = load.IsCompletedSuccessfully ? load.Result : Array.Empty<PaletteItem>();
			if (load.Exception?.GetBaseException() is not { } problem) return;
			_problems[source] = problem.Message;
			_system?.LogService.LogError($"A palette source failed: {problem.Message}", problem, "AsyncEvent");
		}

		private void OnSelected()
		{
			if (!IsOpen) return;
			UpdateFooter();
			if (_list.SelectedIndex < 0 && _list.Items.Count > 0) return; // between two lists
			if (ReferenceEquals(SelectedItem, _selected)) return;
			_selected = SelectedItem;
			SelectionChanged?.Invoke(this, _selected);
		}

		#endregion

		#region Colors

		private void OnThemeChanged(object? sender, ThemeChangedEventArgs e) =>
			_system?.EnqueueOnUIThread(ApplyColors, "commandPalette.theme");

		/// <summary>
		/// Gives each part its color: the one that is set, or the one of the <see cref="ColorRole"/>, or the theme's. What
		/// is not set is made to be readable on what is.
		/// </summary>
		private void ApplyColors()
		{
			if (!IsOpen || _system == null) return;
			var theme = _system.Theme;

			Color surface = ColorResolver.ResolveStartMenuBackground(_backgroundColor, theme);
			_textColor = _foregroundColor ?? Readable(ColorResolver.ResolveStartMenuForeground(null, theme), surface, _backgroundColor.HasValue);
			_dimmedColor = DimColor ?? _textColor.Mix(surface, ControlDefaults.PaletteDimAmount);

			Color? role = ColorResolver.ColorRoleBackground(_role, Container, _outline, mode: _colorRoleMode);
			Color selected = ColorResolver.ResolveStartMenuHighlightBackground(_highlightBackgroundColor ?? role, theme);
			_selectedTextColor = _highlightForegroundColor
				?? Readable(ColorResolver.ResolveStartMenuHighlightForeground(null, theme), selected, _highlightBackgroundColor.HasValue || role.HasValue);
			_selectedDimColor = _selectedTextColor.Mix(selected, ControlDefaults.PaletteDimAmount / 2);

			_accentColor = _matchColor ?? Accent(surface);
			_selectedAccentColor = PaletteColors.ContrastRatio(_accentColor, selected) >= ControlDefaults.PaletteAccentContrast ? _accentColor : _selectedTextColor;

			base.BackgroundColor = surface;
			base.ForegroundColor = _textColor;
			base.BorderBackgroundColor = _borderBackgroundColor ?? surface;
			base.BorderColor = BorderFor(theme);
			_upperRule.Color = _lowerRule.Color = _dimmedColor;

			_box.InputBackgroundColor = _box.InputFocusedBackgroundColor = surface;
			_box.InputForegroundColor = _box.InputFocusedForegroundColor = _textColor;
			_list.BackgroundColor = _list.FocusedBackgroundColor = surface;
			_list.ForegroundColor = _list.FocusedForegroundColor = _textColor;
			_list.HighlightBackgroundColor = selected;
			_list.HighlightForegroundColor = _selectedTextColor;
			_footer.ForegroundColor = _dimmedColor;

			UpdateFooter();
			Invalidate(Invalidation.Relayout);
		}

		private Color BorderFor(ITheme theme)
		{
			if (_borderColor is { } color) return color;
			return ColorResolver.ColorRoleForeground(_role, Container, outline: true, mode: _colorRoleMode) ?? theme.ActiveBorderForegroundColor ?? _dimmedColor;
		}

		/// <summary>
		/// The color for the matching letters. Where it is not readable, or is another gray and so would fade the letters
		/// it should bring out, the text color has to do, with the underline.
		/// </summary>
		private Color Accent(Color surface)
		{
			var role = _role == ColorRole.Default ? ColorRole.Info : _role;
			return ColorResolver.ColorRoleForeground(role, Container, outline: true, mode: _colorRoleMode) is { } accent
				&& Colorfulness(accent) >= ControlDefaults.PaletteLeastColorful
				&& PaletteColors.ContrastRatio(accent, surface) >= ControlDefaults.PaletteAccentContrast ? accent : _textColor;
		}

		/// <summary>The theme's text color, or on a surface that is not the theme's one that is readable there.</summary>
		private static Color Readable(Color color, Color surface, bool isOtherSurface) =>
			isOtherSurface && PaletteColors.ContrastRatio(color, surface) < PaletteColors.TextContrast ? PaletteColors.ReadableOnMeasured(surface) : color;

		private static int Colorfulness(Color color) =>
			Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B));

		#endregion

		#region Rows

		/// <summary>
		/// Icon, category, text and description from the left, the shortcut at the right. Asked by the list for the rows on
		/// screen, so it knows their width.
		/// </summary>
		private string FormatRow(ListItem listItem, bool isSelected, bool hasFocus)
		{
			if (listItem.Tag is not Row { Item: var item } row) return listItem.Text;

			Color text = isSelected ? _selectedTextColor : _textColor, dim = isSelected ? _selectedDimColor : _dimmedColor;
			if (!item.IsEnabled) text = dim;
			string accent = !item.IsEnabled ? $"{dim.ToMarkup()} underline"
				: $"{(isSelected ? _selectedAccentColor : _accentColor).ToMarkup()} bold underline";

			bool scrolls = _list.Items.Count > _list.ActualHeight;
			int width = Math.Max(0, _list.ActualWidth - 2 - (scrolls ? 1 : 0)); // the list keeps a column free at each side
			string shortcut = item.Shortcut ?? string.Empty;
			int shortcutWidth = UnicodeWidth.GetStringWidth(shortcut);
			if (shortcutWidth > width / 2) (shortcut, shortcutWidth) = (string.Empty, 0);

			var left = new StringBuilder(" "); // below the prompt
			if (_iconWidth > 0) left.Append(Pad(Markup(item.Icon ?? string.Empty, text), item.Icon, _iconWidth)).Append("  ");
			if (_itemFormatter != null)
				left.Append(_itemFormatter(item, isSelected));
			else
			{
				if (_categoryWidth > 0)
					left.Append(TextTruncationHelper.Truncate(Pad(Highlight(item.Category ?? string.Empty, row.Match.Category, dim, accent), item.Category, _categoryWidth), _categoryWidth, "…")).Append("  ");
				left.Append(Highlight(item.Text, row.Match.Text, text, accent));
				if (item.Description != null) left.Append("  ").Append(Markup(item.Description, dim));
			}

			int room = width - (shortcutWidth > 0 ? shortcutWidth + 2 : 0);
			string shown = TextTruncationHelper.Truncate(left.ToString(), room, "…");
			int gap = Math.Max(0, width - MarkupParser.StripLength(shown) - shortcutWidth);
			return shown + new string(' ', gap) + Markup(shortcut, dim);
		}

		private static string Markup(string text, Color color) => text.Length == 0 ? text : $"[{color.ToMarkup()}]{MarkupParser.Escape(text)}[/]";

		private static string Pad(string markup, string? text, int width) =>
			markup + new string(' ', Math.Max(0, width - UnicodeWidth.GetStringWidth(text ?? string.Empty)));

		/// <summary>The text with the matching letters in the accent, in as few runs as possible.</summary>
		private static string Highlight(string text, IReadOnlySet<int> places, Color color, string accent)
		{
			if (places.Count == 0) return Markup(text, color);

			var result = new StringBuilder();
			for (int start = 0; start < text.Length;)
			{
				bool matches = places.Contains(start);
				int end = start + 1;
				while (end < text.Length && places.Contains(end) == matches) end++;
				result.Append('[').Append(matches ? accent : color.ToMarkup()).Append(']').Append(MarkupParser.Escape(text[start..end])).Append("[/]");
				start = end;
			}
			return result.ToString();
		}

		/// <summary>How many there are at the left, or why the selected one cannot be chosen; at the right the keys.</summary>
		private void UpdateFooter()
		{
			if (!IsOpen || !_showFooter) return;

			var source = PrefixedSource(_box.Input);
			string status;
			if (_loading.Any(s => source == null ? s.Prefix.Length == 0 : s == source)) status = "[spinner] Loading";
			else if (_problems.FirstOrDefault(p => source == null ? p.Key.Prefix.Length == 0 : p.Key == source).Value is { } problem) status = MarkupParser.Escape(problem);
			else if (SelectedItem is { IsEnabled: false } disabled) status = MarkupParser.Escape(disabled.DisabledReason ?? "Not available now");
			else
			{
				int all = source == null ? MainItems().Count : _loaded.GetValueOrDefault(source)?.Count ?? 0;
				string name = source?.Name ?? "items";
				status = _found == all ? all == 1 ? "1" : $"{all} {name}" : $"{_found} of {all} {name}";
			}

			int width = Math.Max(0, PortalBounds.Width - 2 - (BorderStyle.HasValue ? 2 : 0)); // a free column at each side
			status = TextTruncationHelper.Truncate(status, width, "…");
			int left = width - MarkupParser.StripLength(status) - 2;

			// As many of the keys as there is room for, the prefixes of the other sources first
			string keys = string.Empty;
			foreach (string hint in _sources.Where(s => s.Prefix.Length > 0 && s != source).Select(s => $"{s.Prefix} {s.Name}").Concat(KeyHints.Split('|')))
			{
				string more = keys.Length == 0 ? hint : $"{keys}   {hint}";
				if (UnicodeWidth.GetStringWidth(more) > left) break;
				keys = more;
			}

			int gap = Math.Max(0, width - MarkupParser.StripLength(status) - UnicodeWidth.GetStringWidth(keys));
			_footer.SetContent(new List<string> { status + new string(' ', gap) + MarkupParser.Escape(keys) });
		}

		#endregion
	}
}
