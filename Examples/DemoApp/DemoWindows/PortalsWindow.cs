using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Drawing.Size;

namespace DemoApp.DemoWindows;

/// <summary>Popups in a window and on the desktop, which keys they take, and what closes them.</summary>
public static class PortalsWindow
{
	private const int WindowWidth = 84;
	private const int WindowHeight = 26;
	private const int PopupWidth = 46;
	private const int PopupHeight = 9;
	private const int ListWidth = 24;
	private const int LogLines = 8;

	private static readonly string[] Words =
		{ "background", "border", "button", "canvas", "caption", "color", "column", "container", "control", "cursor", "desktop", "dialog", "portal", "prompt" };

	public static Window Create(ConsoleWindowSystem ws)
	{
		Window window = null!;
		var log = Controls.Markup("[dim]Keys the window gets, and what closes, appear here.[/]").WithMargin(1, 0, 1, 0).Build();
		var lines = new List<string>();
		void Say(string text)
		{
			lines.Insert(0, text);
			if (lines.Count > LogLines) lines.RemoveAt(LogLines);
			log.SetContent(lines);
		}

		// The same popup for each button: only what it may do differs
		void Show(bool onDesktop, PortalKeyMode keys, bool closesOutside, params string[] text)
		{
			OpenPortal open = null!;
			var popup = new PortalContentContainer
			{
				KeyMode = keys,
				DismissOnOutsideClick = closesOutside,
				ShowCloseButton = true,
				BorderStyle = SharpConsoleUI.Drawing.BoxChars.Rounded
			};
			popup.AddChild(Controls.Markup().AddLines(text).WithMargin(1, 0, 1, 1).Build());
			popup.AddChild(Controls.Prompt("Type here: ").WithMargin(1, 0, 1, 1).Build());
			popup.AddChild(Controls.Button("Close").WithMargin(1, 0, 0, 0).OnClick((_, _) => open.Close()).Build());
			popup.SetFocusOnFirstChild();

			// Asked again when the window, or the desktop, has another size
			Rectangle InTheCorner(Size area) => new(Math.Max(0, area.Width - PopupWidth - 1), Math.Max(0, area.Height - PopupHeight - 1),
				Math.Min(PopupWidth, area.Width), Math.Min(PopupHeight, area.Height));

			open = onDesktop ? ws.OpenPortal(popup, InTheCorner) : window.OpenPortal(popup, InTheCorner);
			open.Closed += (_, _) => Say("[dim]The popup has closed[/]");
		}

		var where = Controls.Toolbar().WithSpacing(1)
			.AddButton("In the window", (_, _) => Show(false, PortalKeyMode.All, true, "Part of the window: it moves with it,", "and keeps its corner when you resize it."))
			.AddButton("On the desktop", (_, _) => Show(true, PortalKeyMode.All, true, "Above all windows, in the corner", "of the desktop."))
			.AddButton("Stays open", (_, _) => Show(false, PortalKeyMode.All, false, "A click outside does nothing.", "Escape, the button or the × closes it."))
			.WithMargin(1, 0, 1, 1).Build();

		var keys = Controls.Toolbar().WithSpacing(1)
			.AddButton("None", (_, _) => Show(false, PortalKeyMode.None, true, "Takes no keys: the window gets them all.", "A click outside closes it."))
			.AddButton("First", (_, _) => Show(false, PortalKeyMode.First, true, "Letters are for the prompt. What it does", "not use, F5 for example, goes on."))
			.AddButton("All", (_, _) => Show(false, PortalKeyMode.All, true, "Every key stays here. The window", "gets none, not even F5."))
			.WithMargin(1, 0, 1, 1).Build();

		var word = Controls.Prompt("Word: ").WithMargin(1, 0, 1, 1).Build();
		CompleteWords(word, () => window);

		window = new WindowBuilder(ws)
			.WithTitle("Portals")
			.WithSize(WindowWidth, WindowHeight)
			.Centered()
			.AddControl(Controls.Markup("[bold]Where it is, and what closes it[/]").WithMargin(1, 1, 1, 0).Build())
			.AddControl(where)
			.AddControl(Controls.Markup("[bold]Which keys it takes[/]  [dim]KeyMode[/]").WithMargin(1, 0, 1, 0).Build())
			.AddControl(keys)
			.AddControl(Controls.Markup("[bold]A list under a prompt[/]  [dim]type c or po, then the arrows and Enter[/]").WithMargin(1, 0, 1, 0).Build())
			.AddControl(word)
			.AddControl(Controls.RuleBuilder().WithTitle("Log").Build())
			.AddControl(log)
			.Build();

		window.PreviewKeyPressed += (_, e) =>
			Say($"The window got [bold]{MarkupParser.Escape(e.KeyInfo.Key.ToString())}[/]");
		window.KeyPressed += (_, e) =>
		{
			if (e.KeyInfo.Key != ConsoleKey.Escape) return;
			ws.CloseWindow(window);
			e.Handled = true;
		};
		ws.AddWindow(window);
		return window;
	}

	/// <summary>Shows the words that begin with what is typed, while the prompt keeps the typing.</summary>
	private static void CompleteWords(PromptControl prompt, Func<Window> window)
	{
		OpenPortal? open = null;
		bool isCompleting = false;

		prompt.InputChanged += (_, text) =>
		{
			open?.Close();
			var matches = Words.Where(w => text.Length > 0 && w != text && w.StartsWith(text, StringComparison.OrdinalIgnoreCase)).ToList();
			if (matches.Count == 0 || isCompleting) return;

			var list = new CompletionList(matches);
			list.Chosen += (_, chosen) =>
			{
				open?.Close();
				isCompleting = true;
				prompt.SetInput(chosen);
				isCompleting = false;
			};
			open = window().OpenPortal(list, _ => new Rectangle(prompt.ActualX + prompt.Margin.Left, prompt.ActualY + 1, ListWidth, matches.Count + 2), prompt);
		};
	}

	/// <summary>Takes the arrows, Enter and Escape. Every other key goes on to the prompt behind it.</summary>
	private sealed class CompletionList : PortalContentContainer
	{
		private readonly ListControl _list;

		public event EventHandler<string>? Chosen;

		public CompletionList(IEnumerable<string> words)
		{
			KeyMode = PortalKeyMode.First;
			DismissOnOutsideClick = true;
			BorderStyle = SharpConsoleUI.Drawing.BoxChars.Rounded;
			_list = Controls.List().AddItems(words.ToArray()).WithAlignment(HorizontalAlignment.Stretch).WithVerticalAlignment(VerticalAlignment.Fill).Build();
			_list.ActivateOnSingleClick = true;
			_list.SelectedIndex = 0;
			_list.ItemActivated += (_, item) => Chosen?.Invoke(this, item.Text);
			AddChild(_list);
			SetFocusOnFirstChild();
		}

		public override bool ProcessKey(ConsoleKeyInfo key) =>
			key.Key is ConsoleKey.UpArrow or ConsoleKey.DownArrow or ConsoleKey.Enter && base.ProcessKey(key);
	}
}
