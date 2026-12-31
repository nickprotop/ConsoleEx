// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Core;
using SharpConsoleUI.Events;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// A box to find a command and run it: a line to type in above a list that shows the best matches first. It opens
	/// above everything with <see cref="Open(ConsoleWindowSystem)"/>, or within one window with <see cref="Open(Window)"/>.
	/// </summary>
	/// <remarks>
	/// One palette can be opened as often as needed, and remembers what was chosen. Typing always goes to the box and the
	/// arrow keys always to the list, so there is no focus to move.
	/// </remarks>
	/// <example>
	/// <code>
	/// var palette = Controls.CommandPalette()
	///     .AddItem("Build", Build, "Project", "F6")
	///     .AddItem("Exit", Exit, "File", "Ctrl+Q")
	///     .Build();
	///
	/// windowSystem.RegisterGlobalShortcut(ConsoleModifiers.Control, ConsoleKey.P, () => palette.Toggle(windowSystem));
	/// </code>
	/// </example>
	public partial class CommandPalette : PortalContentContainer, IColorRoleableControl
	{
		#region Fields

		private readonly PromptControl _box;
		private readonly RuleControl _upperRule = new();
		private readonly RuleControl _lowerRule = new();
		private readonly ListControl _list;
		private readonly MarkupControl _footer;

		private readonly List<PaletteSource> _sources = new();
		private readonly Dictionary<PaletteSource, IReadOnlyList<PaletteItem>> _loaded = new();
		private readonly HashSet<PaletteSource> _loading = new();
		private readonly Dictionary<PaletteSource, string> _problems = new();
		private readonly List<string> _recent = new();
		private IReadOnlyList<PaletteItem> _items = Array.Empty<PaletteItem>();

		private ConsoleWindowSystem? _system;
		private OpenPortal? _open;
		private CancellationTokenSource? _loads;
		private PaletteItem? _chosen;
		private PaletteItem? _selected;

		private ColorRole _role = ColorRole.Default;
		private ThemeMode? _colorRoleMode;
		private bool _outline;
		private string? _placeholder = ControlDefaults.PalettePlaceholder;
		private Size _maxSize = new(ControlDefaults.PaletteMaxWidth, ControlDefaults.PaletteMaxHeight);
		private PaletteStart _start = PaletteStart.RecentFirst;
		private bool _showFooter = true;

		#endregion

		#region Constructors

		/// <summary>Creates a palette without items.</summary>
		public CommandPalette()
		{
			KeyMode = PortalKeyMode.All;
			DismissOnOutsideClick = true;
			ShowCloseButton = true;
			BorderStyle = Drawing.BoxChars.Rounded;

			_box = new PromptControl
			{
				Prompt = "> ",
				Placeholder = _placeholder,
				UnfocusOnEnter = false,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				Margin = new Margin(1, 0, 1, 0)
			};
			_list = new ListControl
			{
				HorizontalAlignment = HorizontalAlignment.Stretch,
				VerticalAlignment = VerticalAlignment.Fill,
				ShowsFocus = true,
				ActivateOnSingleClick = true,
				ItemFormatter = FormatRow
			};
			_footer = new MarkupControl(new List<string> { string.Empty }) { Wrap = false, Margin = new Margin(1, 0, 1, 0) };

			AddChild(_box);
			AddChild(_upperRule);
			AddChild(_list);
			AddChild(_lowerRule);
			AddChild(_footer);

			PropertyChanged += (_, e) => { if (e.PropertyName == nameof(BorderStyle)) PlaceAgain(); };
			_box.InputChanged += (_, _) => Refresh();
			_list.SelectedIndexChanged += (_, _) => OnSelected();
			_list.ItemActivated += (_, _) => Choose();
		}

		#endregion

		#region Properties - Content

		/// <summary>Gets or sets the items of the main source. For items that change, use <see cref="AddSource"/>.</summary>
		public IReadOnlyList<PaletteItem> Items
		{
			get => _items;
			set
			{
				_items = value ?? Array.Empty<PaletteItem>();
				OnPropertyChanged();
				Refresh();
			}
		}

		/// <summary>The other sources, in the order they were added.</summary>
		public IReadOnlyList<PaletteSource> Sources => _sources;

		/// <summary>
		/// Gets or sets the ids of the items chosen last, the newest first, up to
		/// <see cref="ControlDefaults.PaletteMaxRecent"/>. Save it and set it again to remember them the next time the
		/// application runs. Set it to an empty list to forget them.
		/// </summary>
		public IReadOnlyList<string> RecentItems
		{
			get => _recent.ToList();
			set
			{
				var ids = value.Distinct().Take(ControlDefaults.PaletteMaxRecent).ToList();
				_recent.Clear();
				_recent.AddRange(ids);
				OnPropertyChanged();
				Refresh();
			}
		}

		/// <summary>Gets or sets what is listed before anything is typed.</summary>
		public PaletteStart StartWith { get => _start; set { if (Set(ref _start, value)) Refresh(); } }

		/// <summary>
		/// Gets or sets your own way to find items: it gets what was typed and all items, and returns those to list, the
		/// best first. Null, the default, ranks them by how well each word typed matches.
		/// </summary>
		public Func<string, IReadOnlyList<PaletteItem>, IEnumerable<PaletteItem>>? Matcher { get => _matcher; set { if (Set(ref _matcher, value)) Refresh(); } }
		private Func<string, IReadOnlyList<PaletteItem>, IEnumerable<PaletteItem>>? _matcher;

		/// <summary>What is typed in the box.</summary>
		public string SearchText { get => _box.Input; set => _box.SetInput(value); }

		/// <summary>The item the keys are on, or null when the list is empty.</summary>
		public PaletteItem? SelectedItem => (_list.SelectedItem?.Tag as Row)?.Item;

		/// <summary>Whether it is open.</summary>
		public bool IsOpen => _open?.IsOpen == true;

		#endregion

		#region Properties - Appearance

		/// <summary>Gets or sets the text shown in the empty box.</summary>
		public string? Placeholder { get => _placeholder; set { if (Set(ref _placeholder, value)) _box.Placeholder = value; } }

		/// <summary>Gets or sets the largest size it takes, with its border. It is smaller where there is less room.</summary>
		public Size MaxSize { get => _maxSize; set { if (Set(ref _maxSize, value)) PlaceAgain(); } }

		/// <summary>
		/// Gets or sets where it goes on a desktop, or in a window's content, of a size. Null, the default, puts it in the
		/// middle near the top.
		/// </summary>
		public Func<Size, Rectangle>? Place { get => _place; set { if (Set(ref _place, value)) PlaceAgain(); } }
		private Func<Size, Rectangle>? _place;

		/// <summary>Gets or sets whether the line with the count and the keys is shown.</summary>
		public bool ShowFooter
		{
			get => _showFooter;
			set
			{
				if (!Set(ref _showFooter, value)) return;
				_footer.Visible = _lowerRule.Visible = value;
			}
		}

		/// <summary>
		/// Gets or sets your own look for the rows: markup for an item, and whether it is selected. The icon and the
		/// shortcut stay where they are. Null, the default, shows the category, the text and the description.
		/// </summary>
		public Func<PaletteItem, bool, string>? ItemFormatter { get => _itemFormatter; set { if (Set(ref _itemFormatter, value)) Invalidate(Invalidation.Repaint); } }
		private Func<PaletteItem, bool, string>? _itemFormatter;

		/// <summary>Gets or sets the background. Null, the default, takes the one of the theme's menus.</summary>
		public new Color? BackgroundColor { get => _backgroundColor; set { if (Set(ref _backgroundColor, value)) ApplyColors(); } }
		private Color? _backgroundColor;

		/// <summary>Gets or sets the text color. Null takes the one of the theme's menus, or one that is readable on your <see cref="BackgroundColor"/>.</summary>
		public new Color? ForegroundColor { get => _foregroundColor; set { if (Set(ref _foregroundColor, value)) ApplyColors(); } }
		private Color? _foregroundColor;

		/// <summary>Gets or sets the color of the border. Null takes the <see cref="ColorRole"/>, or the active window border of the theme.</summary>
		public new Color? BorderColor { get => _borderColor; set { if (Set(ref _borderColor, value)) ApplyColors(); } }
		private Color? _borderColor;

		/// <summary>Gets or sets the background of the border. Null takes the background.</summary>
		public new Color? BorderBackgroundColor { get => _borderBackgroundColor; set { if (Set(ref _borderBackgroundColor, value)) ApplyColors(); } }
		private Color? _borderBackgroundColor;

		/// <summary>Gets or sets the background of the selected row. Null takes the <see cref="ColorRole"/>, or the one of the theme's menus.</summary>
		public Color? HighlightBackgroundColor { get => _highlightBackgroundColor; set { if (Set(ref _highlightBackgroundColor, value)) ApplyColors(); } }
		private Color? _highlightBackgroundColor;

		/// <summary>Gets or sets the text color of the selected row. Null takes one that fits its background.</summary>
		public Color? HighlightForegroundColor { get => _highlightForegroundColor; set { if (Set(ref _highlightForegroundColor, value)) ApplyColors(); } }
		private Color? _highlightForegroundColor;

		/// <summary>Gets or sets the color of the matching letters. Null takes the <see cref="ColorRole"/>, or the info color of the theme, where it is readable.</summary>
		public Color? MatchColor { get => _matchColor; set { if (Set(ref _matchColor, value)) ApplyColors(); } }
		private Color? _matchColor;

		/// <summary>Gets or sets the color of the category, description, shortcut, lines and footer. Null takes the text color, dimmed.</summary>
		public Color? DimColor { get => _dimColor; set { if (Set(ref _dimColor, value)) ApplyColors(); } }
		private Color? _dimColor;

		/// <inheritdoc/>
		public ColorRole ColorRole { get => _role; set { if (Set(ref _role, value)) ApplyColors(); } }

		/// <inheritdoc/>
		public ThemeMode? ColorRoleMode { get => _colorRoleMode; set { if (Set(ref _colorRoleMode, value)) ApplyColors(); } }

		/// <inheritdoc/>
		public bool Outline { get => _outline; set { if (Set(ref _outline, value)) ApplyColors(); } }

		private bool Set<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
		{
			if (EqualityComparer<T>.Default.Equals(field, value)) return false;
			field = value;
			OnPropertyChanged(name);
			return true;
		}

		#endregion

		#region Events

		/// <summary>Occurs when an item was chosen, after the palette has closed and before the item runs.</summary>
		public event EventHandler<PaletteItem>? ItemChosen;

		/// <summary>Async counterpart of <see cref="ItemChosen"/>.</summary>
		public event AsyncEventHandler<PaletteItem>? ItemChosenAsync;

		/// <summary>
		/// Occurs when the keys or the mouse move to another item, or typing brings one to the top: to preview it, for
		/// example a theme. Null when nothing is listed.
		/// </summary>
		public event EventHandler<PaletteItem?>? SelectionChanged;

		/// <summary>Occurs when it has closed, with the item that was chosen or null: the moment to undo a preview.</summary>
		public event EventHandler<PaletteItem?>? Closed;

		#endregion

		#region Public Methods

		/// <summary>Adds a source: one with a prefix for things that are not commands, or items that change.</summary>
		/// <param name="source">The source. One without a prefix adds its items to <see cref="Items"/>.</param>
		public void AddSource(PaletteSource source)
		{
			ArgumentNullException.ThrowIfNull(source);
			_sources.Add(source);
			Refresh();
		}

		/// <summary>Opens it above all windows. Does nothing when it is open.</summary>
		/// <param name="windowSystem">The window system.</param>
		public void Open(ConsoleWindowSystem windowSystem)
		{
			ArgumentNullException.ThrowIfNull(windowSystem);
			OpenWith(windowSystem, () => windowSystem.OpenPortal(this, PlaceIn));
		}

		/// <summary>Opens it within a window: it moves with the window, and is no larger than it. Does nothing when it is open.</summary>
		/// <param name="window">The window.</param>
		public void Open(Window window)
		{
			ArgumentNullException.ThrowIfNull(window);
			OpenWith(window.GetConsoleWindowSystem ?? throw new InvalidOperationException("The window has no window system."),
				() => window.OpenPortal(this, PlaceIn));
		}

		/// <summary>Opens it above all windows, or closes it when it is open: for the key that opens it.</summary>
		/// <param name="windowSystem">The window system.</param>
		public void Toggle(ConsoleWindowSystem windowSystem)
		{
			if (IsOpen) Close();
			else Open(windowSystem);
		}

		/// <summary>Closes it without choosing anything.</summary>
		public void Close() => _open?.Close();

		/// <summary>Opens it above all windows and waits for a choice. An item that runs something runs too.</summary>
		/// <param name="windowSystem">The window system.</param>
		/// <returns>The item that was chosen, or null when it was closed without one.</returns>
		public Task<PaletteItem?> PickAsync(ConsoleWindowSystem windowSystem) => Pick(() => Open(windowSystem));

		/// <summary>Opens it within a window and waits for a choice. An item that runs something runs too.</summary>
		/// <param name="window">The window.</param>
		/// <returns>The item that was chosen, or null when it was closed without one.</returns>
		public Task<PaletteItem?> PickAsync(Window window) => Pick(() => Open(window));

		private Task<PaletteItem?> Pick(Action open)
		{
			var picked = new TaskCompletionSource<PaletteItem?>(TaskCreationOptions.RunContinuationsAsynchronously);
			void OnClosed(object? sender, PaletteItem? item)
			{
				Closed -= OnClosed;
				picked.TrySetResult(item);
			}

			open();
			Closed += OnClosed;
			return picked.Task;
		}

		#endregion

		#region Opening and closing

		private void OpenWith(ConsoleWindowSystem system, Func<OpenPortal> open)
		{
			if (IsOpen) return;

			_system = system;
			_chosen = _selected = null;
			_loads = new CancellationTokenSource();
			_loaded.Clear();
			_loading.Clear();
			_problems.Clear();
			_box.SetInput(string.Empty);
			PortalFocusedControl = _box;
			foreach (var source in _sources)
				if (source.Prefix.Length == 0) LoadSource(source); // known before it is placed, for its height

			_open = open();
			_open.Closed += OnPortalClosed;
			system.ThemeStateService.ThemeChanged += OnThemeChanged;
			ApplyColors();
			Refresh();
		}

		private void OnPortalClosed(object? sender, EventArgs e)
		{
			_open = null;
			_loads?.Cancel();
			_loads = null;
			if (_system != null) _system.ThemeStateService.ThemeChanged -= OnThemeChanged;
			Closed?.Invoke(this, _chosen);
		}

		private void Choose()
		{
			if (SelectedItem is not { } item) return;
			if (!item.IsEnabled)
			{
				UpdateFooter();
				return;
			}

			_recent.Remove(item.Id);
			_recent.Insert(0, item.Id);
			if (_recent.Count > ControlDefaults.PaletteMaxRecent) _recent.RemoveAt(_recent.Count - 1);

			_chosen = item;
			Close();

			var log = _system?.LogService;
			AsyncEvent.Raise(ItemChosen, ItemChosenAsync, this, item, log);
			item.Run?.Invoke();
			if (item.RunAsync is { } run) _ = RunSafely(run, log);
		}

		private static async Task RunSafely(Func<Task> run, ILogService? log)
		{
			try { await run(); }
			catch (Exception ex) { log?.LogError($"A palette item failed: {ex.Message}", ex, "AsyncEvent"); }
		}

		/// <summary>The box in the middle near the top, as tall as its items need, or where the application wants it.</summary>
		private Rectangle PlaceIn(Size area)
		{
			if (_place != null) return _place(area);

			int width = Math.Min(_maxSize.Width, area.Width - 2 * ControlDefaults.PaletteSideGap);
			if (width < ControlDefaults.PaletteMaxWidth / 2) width = Math.Min(_maxSize.Width, area.Width); // too narrow for gaps

			int around = (BorderStyle.HasValue ? 2 : 0) + 2 + (_showFooter ? 2 : 0); // the border, the box and a rule, the footer and a rule
			int rows = Math.Max(ControlDefaults.PaletteMinRows, _loading.Count > 0 || _sources.Any(s => s.Prefix.Length > 0)
				? _maxSize.Height : MainItems().Count);
			int top = Math.Min(ControlDefaults.PaletteTop, Math.Max(0, area.Height - around - 1));
			int height = Math.Min(Math.Min(rows + around, _maxSize.Height), area.Height - top);
			return new Rectangle(Math.Max(0, (area.Width - width) / 2), top, Math.Max(1, width), Math.Max(1, height));
		}

		private void PlaceAgain() => _open?.PlaceAgain();

		/// <inheritdoc/>
		internal override void MoveTo(Rectangle bounds)
		{
			base.MoveTo(bounds);
			UpdateFooter();
		}

		#endregion

		#region Input

		/// <inheritdoc/>
		public override bool ProcessKey(ConsoleKeyInfo key)
		{
			bool control = (key.Modifiers & ConsoleModifiers.Control) != 0;
			int page = Math.Max(1, _list.ActualHeight - 1);
			switch (key.Key)
			{
				case ConsoleKey.Enter: Choose(); return true;
				case ConsoleKey.DownArrow: Move(1, wrap: true); return true;
				case ConsoleKey.UpArrow: Move(-1, wrap: true); return true;
				case ConsoleKey.PageDown: Move(page); return true;
				case ConsoleKey.PageUp: Move(-page); return true;
				case ConsoleKey.Home when control: Move(int.MinValue / 2); return true;
				case ConsoleKey.End when control: Move(int.MaxValue / 2); return true;
				case ConsoleKey.Tab: return true; // there is only the box to be in
				default: return base.ProcessKey(key);
			}
		}

		/// <inheritdoc/>
		public override bool ProcessMouseEvent(MouseEventArgs args)
		{
			bool handled = base.ProcessMouseEvent(args);
			if (IsOpen) PortalFocusedControl = _box; // a click never takes the box its typing
			return handled;
		}

		private void Move(int by, bool wrap = false)
		{
			int count = _list.Items.Count;
			if (count == 0) return;
			int to = _list.SelectedIndex + by;
			_list.SelectedIndex = wrap ? (to + count) % count : Math.Clamp(to, 0, count - 1);
		}

		#endregion
	}
}
