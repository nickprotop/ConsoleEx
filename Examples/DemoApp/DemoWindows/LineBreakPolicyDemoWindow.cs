using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Parsing;

namespace DemoApp.DemoWindows;

/// <summary>
/// The same paragraphs wrapped under each line-break policy, side by side.
/// </summary>
/// <remarks>
/// The case this exists for is the one that motivated the policy: the Unicode algorithm
/// permits a break between a period and a closing quote, so a quoted sentence can leave
/// its closing quote alone on the next row. Reading about that is less convincing than
/// seeing both wraps of the same sentence at the same width.
/// </remarks>
public static class LineBreakPolicyDemoWindow
{
	private const int WindowWidth = 100;
	private const int WindowHeight = 30;

	public static Window Create(ConsoleWindowSystem ws)
	{
		var header = Controls.Markup(
				"[dim]The same text under each policy, at the width where they disagree | Esc: Close[/]")
			.StickyTop()
			.Build();

		// All three side by side rather than one pane and a toggle key: the comparison IS the
		// demo, and showing it needs no interaction to discover.
		var grid = Controls.HorizontalGrid()
			.Column(c => c.Flex(1).Add(
				Controls.Markup()
					.AddLines(Pane("Default", "UnicodeLineBreakPolicy", UnicodeLineBreakPolicy.Default))
					.Build()))
			.Column(c => c.Flex(1).Add(
				Controls.Markup()
					.AddLines(Pane("Spaces", "with fallback", WhitespaceLineBreakPolicy.Default))
					.Build()))
			.Column(c => c.Flex(1).Add(
				Controls.Markup()
					.AddLines(Pane("Spaces", "no fallback", new WhitespaceLineBreakPolicy(null)))
					.Build()))
			.Build();

		var statusBar = Controls.Markup(
				"[dim]Set MarkupParser.LineBreakPolicy once at startup; controls cache wrapped rows.[/]")
			.StickyBottom()
			.Build();

		return new WindowBuilder(ws)
			.WithTitle("Line Break Policies")
			.WithSize(WindowWidth, WindowHeight)
			.Centered()
			.Resizable()
			.AddControls(header, grid, statusBar)
			.BuildAndShow();
	}

	/// <summary>Every sample wrapped under one policy, as markup rows for a pane.</summary>
	private static string[] Pane(string title, string typeName, ILineBreakPolicy policy)
	{
		var lines = new List<string> { $"[bold]{title}[/]", $"[dim]{typeName}[/]", string.Empty };

		foreach (var (label, text, width) in Samples)
		{
			lines.Add($"[dim]{label} (width {width})[/]");
			foreach (string row in WrapUnder(policy, text, width))
				lines.Add($"[grey]|[/]{MarkupParser.Escape(row)}");
			lines.Add(string.Empty);
		}

		return lines.ToArray();
	}

	/// <summary>
	/// The rows <paramref name="text"/> wraps to at <paramref name="width"/> under
	/// <paramref name="policy"/>.
	/// </summary>
	/// <remarks>
	/// The policy is process-wide, so it is installed only for the duration of this wrap and
	/// restored in a finally: leaving it set would change every other control in the demo app.
	/// A real application sets it once at startup instead.
	/// </remarks>
	private static List<string> WrapUnder(ILineBreakPolicy policy, string text, int width)
	{
		var previous = MarkupParser.LineBreakPolicy;
		MarkupParser.LineBreakPolicy = policy;
		try
		{
			var rows = MarkupParser.ParseLines(text, width, Color.White, Color.Black);
			var output = new List<string>(rows.Count);

			foreach (var row in rows)
			{
				var sb = new System.Text.StringBuilder(row.Count);
				foreach (var cell in row)
				{
					// A wide character occupies two cells; its continuation carries no
					// character of its own, so emitting it would duplicate the glyph.
					if (!cell.IsWideContinuation)
						sb.Append(cell.Character.ToString());
				}

				output.Add(sb.ToString());
			}

			return output;
		}
		finally
		{
			MarkupParser.LineBreakPolicy = previous;
		}
	}

	/// <summary>
	/// The samples, each at the width that exposes what its policy does differently.
	/// </summary>
	/// <remarks>
	/// The width is per sample on purpose. A difference between two policies shows up only at
	/// the widths where their chosen break positions disagree: the stranded quote below needs
	/// the row to end exactly between the period and the quote, which for this 61-character
	/// sentence happens at 60 and nowhere else. One shared width would have left the headline
	/// case looking identical in both panes.
	/// </remarks>
	private static readonly (string Label, string Text, int Width)[] Samples =
	{
		// The case the policy was built for: at this width the default breaks between '.' and
		// '"' (UAX #14 permits IS -> QU) and strands the closing quote on its own row.
		("A quoted sentence",
			"She says, \"Be on time.\"", 22),

		// The default breaks after the hyphen; breaking only at spaces moves the word whole.
		("A hyphenated word",
			"a well-known phrase", 10),

		// No space anywhere, which is what the fallback exists for: with one the row breaks
		// where the default would, without one it is cut at the width.
		("A long URL, no spaces",
			"https://example.com/a/b/c?q=1", 22),

		// CJK has no inter-word spaces, so every character is a break point. Identical under
		// all three policies, which is the point: breaking at spaces does not break CJK.
		("CJK, no spaces",
			"基本基本基本基本基本基本", 22),
	};
}
