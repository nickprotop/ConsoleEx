// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using static SharpConsoleUI.Helpers.UnicodeWidth;

namespace SharpConsoleUI.Parsing
{
	/// <summary>
	/// Parses Spectre-compatible markup strings directly into Cell sequences,
	/// bypassing the ANSI roundtrip.  Supports [bold red on blue]text[/] syntax,
	/// [rgb(r,g,b)], [#RRGGBB], and nested/closing tags.
	/// </summary>
	public static partial class MarkupParser
	{
		#region Public API

		/// <summary>
		/// Parses markup into a sequence of cells using the given default colors.
		/// Also supports the inline [spinner] / [spinner &lt;style&gt;] tag, which renders an animated spinner glyph.
		/// </summary>
		public static List<Cell> Parse(string markup, Color defaultFg, Color defaultBg)
			=> Parse(markup, defaultFg, defaultBg, out _);

		/// <summary>
		/// Parses markup into cells using a specific Markdown style for any <c>[markdown]</c> regions.
		/// </summary>
		public static List<Cell> Parse(string markup, Color defaultFg, Color defaultBg, Configuration.MarkdownStyle? markdownStyle)
			=> Parse(markup, defaultFg, defaultBg, out _, markdownStyle);

		private const string LinkTagPrefix = "link=";

		/// <summary>
		/// Parses markup into cells, additionally reporting clickable link spans recorded from
		/// <c>[link=&lt;escaped-url&gt;]…[/]</c> tags (half-open <c>[StartCol,EndCol)</c> in display columns).
		/// </summary>
		public static List<Cell> Parse(string markup, Color defaultFg, Color defaultBg, out List<LinkSpan> links, Configuration.MarkdownStyle? markdownStyle = null)
		{
			var cells = new ListCellSink();
			ParseCore(markup, defaultFg, defaultBg, ref cells, out links, markdownStyle);
			return cells.Cells;
		}

		private static void ParseCore<TSink>(string markup, Color defaultFg, Color defaultBg, ref TSink cells,
			out List<LinkSpan> links, Configuration.MarkdownStyle? markdownStyle = null, bool measureOnly = false)
			where TSink : struct, ICellSink
		{
			links = new List<LinkSpan>();

			if (string.IsNullOrEmpty(markup))
				return;

			// Expand any [markdown]…[/] regions into native markup first
			markup = PreProcessMarkdownTags(markup, markdownStyle);

			// Pre-process gradient tags before normal parsing
			markup = PreProcessGradientTags(markup, defaultFg, defaultBg, out var gradientSpans);

			var styleStack = new Stack<MarkupStyle>();
			var linkStack = new Stack<(int startCell, string url, int linkIndex)>();
			// Assigned when a link OPENS: links are recorded on their closing tag, so a nested
			// link would otherwise be numbered before the one enclosing it.
			int nextLinkIndex = 0;
			var frameIsLink = new Stack<bool>(); // one entry per pushed scope ([style tag] OR [link=…])
			bool fillToWidth = false;
			var currentFg = defaultFg;
			var currentBg = defaultBg;
			var currentDec = TextDecoration.None;

			int i = 0;
			int len = markup.Length;

			// Tracks whether the previously-emitted rune in the main text path was a ZWJ (U+200D).
			// A wide rune immediately after a ZWJ continues the current grapheme cluster and must
			// attach to the base cell as a combiner instead of starting a new cell. Reset to false on
			// any tag/bracket boundary (a cluster cannot span markup structure).
			bool prevWasZwj = false;

			while (i < len)
			{
				if (markup[i] == '[')
				{
					prevWasZwj = false;
					// Escaped bracket [[
					if (i + 1 < len && markup[i + 1] == '[')
					{
						cells.Add(new Cell('[', currentFg, currentBg, currentDec));
						// '[' is narrow, no continuation needed
						i += 2;
						continue;
					}

					// Find closing ]
					int tagEnd = markup.IndexOf(']', i + 1);
					if (tagEnd < 0)
					{
						// No closing bracket — emit as literal
						cells.Add(new Cell('[', currentFg, currentBg, currentDec));
						i++;
						continue;
					}

					string tagContent = markup.Substring(i + 1, tagEnd - i - 1);

					// Empty tag [] — emit as literal brackets
					if (string.IsNullOrEmpty(tagContent))
					{
						cells.Add(new Cell('[', currentFg, currentBg, currentDec));
						cells.Add(new Cell(']', currentFg, currentBg, currentDec));
						i = tagEnd + 1;
						continue;
					}

					i = tagEnd + 1;

					// Self-closing [fillwidth] marker: emit no cell, just flag the line so the painter
					// fills the trailing background to the row width. Does not touch the style stack.
					//
					// Flag the CURRENT line's last cell right here, rather than deferring one global
					// bool to the end of the parse. ParseLines parses the whole markup in ONE call
					// (parse-then-cut, newlines swapped for a row-break sentinel), so a multi-line
					// block emits [fillwidth] once PER LINE but only the very last cell of the whole
					// run would have been flagged — every earlier line painted an unshaded tail
					// stopping at its last character, which is the code-block shading bug.
					// Flagging at the marker's own position is line-correct by construction.
					if (tagContent == "fillwidth")
					{
						fillToWidth = true;
						MarkLineFillToWidth(ref cells);
						continue;
					}

					// Inline spinner tag: emit the current animated glyph in the active scope color.
					if (TryParseSpinnerTag(tagContent, out var spinnerStyle, out var spinnerInterval, out var spinnerWidth))
					{
						string glyph = MarkupSpinnerClock.CurrentGlyph(spinnerStyle, spinnerInterval, spinnerWidth);
						foreach (var gcell in Parse(glyph, currentFg, currentBg))
						{
							if (currentDec == TextDecoration.None)
							{
								cells.Add(gcell);
							}
							else
							{
								cells.Add(new Cell(gcell.Character, gcell.Foreground, gcell.Background, currentDec)
								{
									IsWideContinuation = gcell.IsWideContinuation,
									Combiners = gcell.Combiners
								});
							}
						}
						MarkupSpinnerClock.MarkParsed();
						MarkupSpinnerClock.ReportInterval(spinnerInterval);
						continue;
					}

					// [link=<escaped-url>] — structural: no cell, no style. Opens a link scope.
					if (tagContent.StartsWith(LinkTagPrefix, StringComparison.OrdinalIgnoreCase))
					{
						string url = LinkUrl.Unescape(tagContent.Substring(LinkTagPrefix.Length));
						linkStack.Push((cells.Count, url, nextLinkIndex++));
						frameIsLink.Push(true);
						continue;
					}

					if (tagContent == "/")
					{
						if (frameIsLink.Count > 0 && frameIsLink.Peek())
						{
							frameIsLink.Pop();
							var (start, url, linkIndex) = linkStack.Pop();
							int end = cells.Count;
							if (!measureOnly && end > start)
							{
								var sb = new System.Text.StringBuilder();
								for (int c = start; c < end; c++)
									if (!cells[c].IsWideContinuation) sb.Append(cells[c].Character.ToString());
								links.Add(new LinkSpan(start, end, url, sb.ToString(), linkIndex));
							}
						}
						else if (styleStack.Count > 0)
						{
							if (frameIsLink.Count > 0) frameIsLink.Pop(); // pops the matching 'false' marker
							styleStack.Pop();
							RebuildCurrentStyle(styleStack, defaultFg, defaultBg, out currentFg, out currentBg, out currentDec);
						}
					}
					else
					{
						// Parse the tag into a style entry
						var style = ParseTag(tagContent, currentFg, currentBg);

						// If tag produced no style effect, emit as literal text
						if (!style.Foreground.HasValue && !style.Background.HasValue && style.AddedDecorations == TextDecoration.None)
						{
							cells.Add(new Cell('[', currentFg, currentBg, currentDec));
							bool tagPrevWasZwj = false;
							foreach (var rune in tagContent.EnumerateRunes())
							{
								var sanitized = TextSanitizer.IsUnsafeRune(rune)
									? TextSanitizer.ReplacementCharacter : rune;
								int runeWidth = GetRuneWidth(sanitized);
								if (runeWidth == 0 && cells.Count > 0)
								{
									if (!TextSanitizer.IsSafeCombiner(sanitized))
									{
										tagPrevWasZwj = (sanitized.Value == 0x200D);
										continue;
									}
									var lastIdx = cells.Count - 1;
									// Skip past continuation cells to attach to the base cell
									if (cells[lastIdx].IsWideContinuation && lastIdx > 0)
										lastIdx--;
									var lastCell = cells[lastIdx];
									// VS16 widens certain emoji from 1→2 columns
									if (IsVS16(sanitized) && IsVs16Widened(lastCell.Character) && !IsWideRune(lastCell.Character))
									{
										lastCell.AppendCombiner(sanitized);
										cells[lastIdx] = lastCell;
										cells.Add(new Cell(' ', currentFg, currentBg, currentDec) { IsWideContinuation = true });
									}
									else
									{
										lastCell.AppendCombiner(sanitized);
										cells[lastIdx] = lastCell;
									}
								}
								else if (tagPrevWasZwj && TerminalCapabilities.SupportsZwjLigation && cells.Count > 0)
								{
									// A wide rune immediately after a ZWJ continues the current grapheme cluster
									// (e.g. 👨‍👩‍👧‍👦). Attach it to the base cell's combiner tail instead of starting a
									// new cell, so the whole cluster occupies one base + one continuation = 2 columns.
									AppendClusterRune(ref cells, sanitized);
								}
								else
								{
									cells.Add(new Cell(sanitized, currentFg, currentBg, currentDec));
									if (IsWideRune(sanitized))
										cells.Add(new Cell(' ', currentFg, currentBg, currentDec) { IsWideContinuation = true });
								}
								tagPrevWasZwj = (sanitized.Value == 0x200D);
							}
							cells.Add(new Cell(']', currentFg, currentBg, currentDec));
						}
						else
						{
							styleStack.Push(style);
							frameIsLink.Push(false);
							if (style.Foreground.HasValue) currentFg = style.Foreground.Value;
							if (style.Background.HasValue) currentBg = style.Background.Value;
							currentDec |= style.AddedDecorations;
						}
					}
				}
				else if (markup[i] == ']')
				{
					prevWasZwj = false;
					// Escaped bracket ]]
					if (i + 1 < len && markup[i + 1] == ']')
					{
						cells.Add(new Cell(']', currentFg, currentBg, currentDec));
						// ']' is narrow, no continuation needed
						i += 2;
						continue;
					}
					// Stray ] — emit as literal
					cells.Add(new Cell(']', currentFg, currentBg, currentDec));
					i++;
				}
				else
				{
					if (Rune.TryGetRuneAt(markup, i, out var rune))
					{
						var sanitized = TextSanitizer.IsUnsafeRune(rune)
							? TextSanitizer.ReplacementCharacter : rune;
						int runeWidth = GetRuneWidth(sanitized);
						if (runeWidth == 0)
						{
							if (cells.Count > 0 && TextSanitizer.IsSafeCombiner(sanitized))
							{
								var lastIdx = cells.Count - 1;
								// Skip past continuation cells to attach to the base cell
								if (cells[lastIdx].IsWideContinuation && lastIdx > 0)
									lastIdx--;
								var lastCell = cells[lastIdx];
								// VS16 widens certain emoji from 1→2 columns
								if (IsVS16(sanitized) && IsVs16Widened(lastCell.Character) && !IsWideRune(lastCell.Character))
								{
									lastCell.AppendCombiner(sanitized);
									cells[lastIdx] = lastCell;
									cells.Add(new Cell(' ', currentFg, currentBg, currentDec) { IsWideContinuation = true });
								}
								else
								{
									lastCell.AppendCombiner(sanitized);
									cells[lastIdx] = lastCell;
								}
							}
							// else: zero-width rune with no preceding base cell, or unsafe
							// combiner — drop it. Creating a standalone cell for a zero-width
							// rune desynchronizes cell-count from visual width and misaligns
							// every subsequent cell (e.g. the FEFF-at-start-of-line rendering
							// bug with Outlook HTML).
						}
						else if (prevWasZwj && TerminalCapabilities.SupportsZwjLigation && cells.Count > 0)
						{
							// A wide rune immediately after a ZWJ continues the current grapheme cluster
							// (e.g. 👨‍👩‍👧‍👦). Attach it to the base cell's combiner tail instead of starting a
							// new cell, so the whole cluster occupies one base + one continuation = 2 columns,
							// matching how a ligating terminal renders it. The rune is already sanitized, so we
							// append it directly (AppendCombiner would reject a wide emoji as a non-combiner).
							AppendClusterRune(ref cells, sanitized);
						}
						else
						{
							cells.Add(new Cell(sanitized, currentFg, currentBg, currentDec));
							if (IsWideRune(sanitized))
								cells.Add(new Cell(' ', currentFg, currentBg, currentDec) { IsWideContinuation = true });
						}

						// A row break ends the current logical line: clear the pending marker so it
						// describes only the line being built. Without this the flag, once set, would
						// still be live at end-of-parse and get applied to a FINAL line that never
						// asked for it (an unmarked paragraph after a code block filling its tail).
						if (sanitized.Value == RowBreakSentinelRune)
							fillToWidth = false;

						prevWasZwj = (sanitized.Value == 0x200D);
						i += rune.Utf16SequenceLength;
					}
					else
					{
						// Invalid surrogate — skip it
						prevWasZwj = false;
						i++;
					}
				}
			}

			// Apply gradient foreground colors to gradient spans
			if (!measureOnly && gradientSpans != null)
			{
				ApplyGradientSpans(ref cells, gradientSpans);
			}

			// Apply the marker to the FINAL line too. Lines that ended at a row-break sentinel were
			// already flagged when their own [fillwidth] was encountered; this covers the trailing
			// line (and the single-line Parse callers), and is idempotent for anything already set.
			if (fillToWidth)
			{
				MarkLineFillToWidth(ref cells);
			}
		}

		/// <summary>
		/// Flags the last cell of the current logical line with <see cref="Cell.FillToWidth"/>, so the
		/// painter extends that cell's background to the render width.
		/// </summary>
		/// <remarks>
		/// "Current line" means the trailing cells after the most recent row-break sentinel. During the
		/// whole-markup parse used by <c>ParseLines</c> the sentinel cells are still present in the list,
		/// so a sentinel in last position means the line is empty and there is nothing to carry the flag.
		/// The flag goes on the TRUE last cell — the painter reads <c>cellLine[^1]</c> — including a wide
		/// continuation cell, which shares its base cell's background, so the fill color is unaffected.
		/// </remarks>
		private static void MarkLineFillToWidth<TSink>(ref TSink cells) where TSink : struct, ICellSink
		{
			if (cells.Count == 0)
				return;

			var last = cells[cells.Count - 1];
			if (last.Character.Value == RowBreakSentinelRune)
				return;

			last.FillToWidth = true;
			cells[cells.Count - 1] = last;
		}

		/// <summary>
		/// Attaches a ZWJ-cluster-continuation rune to the current base cell's combiner tail so the whole
		/// grapheme cluster (e.g. 👨‍👩‍👧‍👦) occupies one base + one continuation cell. The rune is appended
		/// directly to <see cref="Cell.Combiners"/> rather than via <see cref="Cell.AppendCombiner"/>, because
		/// a cluster-continuation rune is typically a wide emoji that the safe-combiner gate would reject — the
		/// rune was already sanitized by the caller, so this is safe. Skips over a trailing wide-continuation
		/// cell to land on the base cell. No-op if there is no base cell.
		/// </summary>
		private static void AppendClusterRune<TSink>(ref TSink cells, Rune continuation) where TSink : struct, ICellSink
		{
			if (cells.Count == 0) return;
			var lastIdx = cells.Count - 1;
			if (cells[lastIdx].IsWideContinuation && lastIdx > 0)
				lastIdx--;
			var baseCell = cells[lastIdx];
			baseCell.Combiners = (baseCell.Combiners ?? string.Empty) + continuation.ToString();
			cells[lastIdx] = baseCell;
		}

		/// <summary>
		/// Returns the visible character length of a markup string (strips all tags).
		/// </summary>
		public static int StripLength(string markup)
		{
			if (string.IsNullOrEmpty(markup))
				return 0;

			// Handle multi-line: return max line length
			if (markup.Contains('\n'))
			{
				int maxLen = 0;
				foreach (var line in markup.Split(["\r\n", "\r", "\n"], StringSplitOptions.None))  // fix: handle windows newline char.
				{
					int lineLen = StripLengthSingleLine(line);
					if (lineLen > maxLen) maxLen = lineLen;
				}
				return maxLen;
			}

			return StripLengthSingleLine(markup);
		}

		/// <summary>
		/// Serializes a row of cells back into a markup string that re-parses (via <see cref="Parse(string,
		/// Color, Color)"/> with the same defaults) to equal cells. A styled run opens
		/// <c>[#RRGGBB on #RRGGBB &lt;decorations&gt;]</c> and closes with <c>[/]</c>; a run whose style equals the
		/// defaults emits no tags. Wide-continuation cells are skipped (their lead cell carries the wide rune).
		/// Used to re-emit wrapped table-cell lines without losing inline style.
		/// </summary>
		internal static string CellsToMarkup(List<Cell> cells, Color defaultFg, Color defaultBg)
		{
			var sb = new System.Text.StringBuilder();
			var writer = new MarkupRunWriter(sb, defaultFg, defaultBg, alwaysTag: false);

			foreach (var cell in cells)
			{
				writer.Append(cell.Character, cell.Foreground, cell.Background,
					cell.Decorations, cell.IsWideContinuation, cell.Combiners);
			}

			writer.Close();
			return sb.ToString();
		}

		/// <summary>
		/// Writes cells as markup, opening a tag only where the style changes.
		/// </summary>
		/// <remarks>
		/// Shared by the soft-wrap path (<see cref="CellsToMarkup"/>, which re-emits a wrapped
		/// line's inline style) and by surface export. They differ only in
		/// <c>alwaysTag</c>: a wrapped line sits inside a control that already has a default
		/// style, so a run matching it needs no tag, while an exported screenshot has no
		/// ambient default and must state every colour.
		/// </remarks>
		internal struct MarkupRunWriter
		{
			private readonly System.Text.StringBuilder _sb;
			private readonly Color _defaultFg;
			private readonly Color _defaultBg;
			private readonly bool _alwaysTag;

			private bool _open;
			private Color _curFg;
			private Color _curBg;
			private TextDecoration _curDec;

			internal MarkupRunWriter(System.Text.StringBuilder sb, Color defaultFg, Color defaultBg,
				bool alwaysTag)
			{
				_sb = sb;
				_defaultFg = defaultFg;
				_defaultBg = defaultBg;
				_alwaysTag = alwaysTag;
				_open = false;
				_curFg = defaultFg;
				_curBg = defaultBg;
				_curDec = TextDecoration.None;
			}

			/// <summary>Appends one cell, opening or closing a run as the style requires.</summary>
			internal void Append(Rune character, Color fg, Color bg, TextDecoration dec,
				bool isWideContinuation, string? combiners)
			{
				// A wide glyph is carried by its lead cell and spans both columns; emitting
				// the continuation too would double it.
				if (isWideContinuation) return;

				if (_open && (fg != _curFg || bg != _curBg || dec != _curDec))
				{
					_sb.Append("[/]");
					_open = false;
				}

				bool styled = _alwaysTag
					|| fg != _defaultFg || bg != _defaultBg || dec != TextDecoration.None;

				if (styled && !_open)
				{
					_sb.Append('[').Append('#').Append(ColorHex(fg));
					if (_alwaysTag || bg != _defaultBg)
						_sb.Append(" on #").Append(ColorHex(bg));
					AppendDecorations(_sb, dec);
					_sb.Append(']');
					_open = true;
					_curFg = fg; _curBg = bg; _curDec = dec;
				}

				// Escape a literal '[' so it is not read as a tag on re-parse.
				var text = character.ToString();
				if (text == "[") _sb.Append("[[");
				else _sb.Append(text);

				// Re-emit the combiner tail. Without this a grapheme is silently truncated to
				// its base rune - "e" loses its accent, and a ZWJ family emoji loses all but
				// its first member. The tail holds combining marks and ZWJ cluster
				// continuations, never a '[', so it needs no escaping.
				if (combiners != null) _sb.Append(combiners);
			}

			/// <summary>Closes any open run.</summary>
			internal void Close()
			{
				if (_open) _sb.Append("[/]");
				_open = false;
			}
		}

		private static string ColorHex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";

		private static void AppendDecorations(System.Text.StringBuilder sb, TextDecoration dec)
		{
			if ((dec & TextDecoration.Bold) != 0) sb.Append(" bold");
			if ((dec & TextDecoration.Italic) != 0) sb.Append(" italic");
			if ((dec & TextDecoration.Underline) != 0) sb.Append(" underline");
			if ((dec & TextDecoration.Dim) != 0) sb.Append(" dim");
			if ((dec & TextDecoration.Strikethrough) != 0) sb.Append(" strikethrough");
			if ((dec & TextDecoration.Invert) != 0) sb.Append(" reverse");
			if ((dec & TextDecoration.Blink) != 0) sb.Append(" blink");
		}

		/// <summary>
		/// Wraps a markup string to <paramref name="width"/> display columns using the UAX #14 line-break
		/// engine, returning one self-contained markup string per wrapped line. Inline style is preserved on
		/// every line (each line re-emits its run tags via <see cref="CellsToMarkup"/>). A line's visible
		/// width (tags excluded) is ≤ <paramref name="width"/>.
		/// </summary>
		internal static List<string> WrapMarkupLines(string markup, int width)
		{
			var result = new List<string>();
			if (string.IsNullOrEmpty(markup) || width <= 0)
			{
				result.Add(string.Empty);
				return result;
			}

			var rows = ParseLines(markup, width, Color.White, Color.Black, out _);
			foreach (var row in rows)
				result.Add(CellsToMarkup(row, Color.White, Color.Black));
			if (result.Count == 0) result.Add(string.Empty);
			return result;
		}

		/// <summary>
		/// Counts the number of clickable links in a markup string without building cells.
		/// Expands any <c>[markdown]…[/]</c> regions first so that Markdown-style links
		/// (converted to <c>[link=…]…[/]</c>) are included in the count.
		/// </summary>
		/// <param name="markup">The markup string to inspect. May be <c>null</c>.</param>
		/// <returns>
		/// The number of <c>[link=…]</c> opening tags found, which equals the number of
		/// clickable link spans the string would produce if fully parsed.
		/// Returns 0 for <c>null</c> or empty input.
		/// </returns>
		public static int CountLinks(string markup)
		{
			if (string.IsNullOrEmpty(markup))
				return 0;

			markup = PreProcessMarkdownTags(markup);

			int count = 0;
			int i = 0;
			int len = markup.Length;

			while (i < len)
			{
				if (markup[i] == '[')
				{
					// Escaped [[ — not a tag, skip both chars
					if (i + 1 < len && markup[i + 1] == '[')
					{
						i += 2;
						continue;
					}

					int tagEnd = markup.IndexOf(']', i + 1);
					if (tagEnd < 0)
					{
						// No closing bracket — treat [ as literal, advance past it
						i++;
						continue;
					}

					// Check whether the tag content starts with "link=" (OrdinalIgnoreCase)
					int tagContentLen = tagEnd - (i + 1);
					if (tagContentLen >= LinkTagPrefix.Length &&
						string.Compare(markup, i + 1, LinkTagPrefix, 0, LinkTagPrefix.Length, StringComparison.OrdinalIgnoreCase) == 0)
					{
						count++;
					}

					i = tagEnd + 1;
				}
				else if (markup[i] == ']' && i + 1 < len && markup[i + 1] == ']')
				{
					// Escaped ]] — skip both chars
					i += 2;
				}
				else
				{
					i++;
				}
			}

			return count;
		}

		/// <summary>
		/// Truncates a markup string to maxLength visible characters,
		/// preserving and properly closing all tags.
		/// </summary>
		public static string Truncate(string markup, int maxLength)
		{
			if (string.IsNullOrEmpty(markup) || maxLength <= 0)
				return string.Empty;

			var output = new System.Text.StringBuilder();
			var openTags = new Stack<string>();
			int visibleLen = 0;
			Rune? lastMeasuredRune = null;
			int i = 0;
			int len = markup.Length;

			while (i < len && visibleLen < maxLength)
			{
				if (markup[i] == '[')
				{
					// Escaped [[
					if (i + 1 < len && markup[i + 1] == '[')
					{
						int charWidth = GetCharWidth('[');
						if (visibleLen + charWidth > maxLength)
							break;
						output.Append("[[");
						visibleLen += charWidth;
						lastMeasuredRune = new Rune('[');
						i += 2;
						continue;
					}

					int tagEnd = markup.IndexOf(']', i + 1);
					if (tagEnd < 0)
					{
						// Broken tag — emit literal
						int charWidth = GetCharWidth('[');
						if (visibleLen + charWidth > maxLength)
							break;
						output.Append(markup[i]);
						visibleLen += charWidth;
						lastMeasuredRune = new Rune('[');
						i++;
						continue;
					}

					string tagContent = markup.Substring(i + 1, tagEnd - i - 1);

					if (tagContent == "/")
					{
						if (openTags.Count > 0) openTags.Pop();
						output.Append("[/]");
					}
					else if (TryParseSpinnerTag(tagContent, out var spinnerStyle, out _, out var spinnerWidthArg))
					{
						// Spinner tags are self-contained (no matching [/]) and expand to
						// ReservedWidth columns at render time. Count that width here and
						// emit verbatim, but do NOT push onto openTags.
						int spinnerWidth = MarkupSpinnerClock.ReservedWidth(spinnerStyle, spinnerWidthArg);
						if (visibleLen + spinnerWidth > maxLength)
							break;
						output.Append('[').Append(tagContent).Append(']');
						visibleLen += spinnerWidth;
					}
					else
					{
						openTags.Push(tagContent);
						output.Append('[').Append(tagContent).Append(']');
					}
					i = tagEnd + 1;
				}
				else if (markup[i] == ']' && i + 1 < len && markup[i + 1] == ']')
				{
					int charWidth = GetCharWidth(']');
					if (visibleLen + charWidth > maxLength)
						break;
					output.Append("]]");
					visibleLen += charWidth;
					lastMeasuredRune = new Rune(']');
					i += 2;
				}
				else
				{
					if (Rune.TryGetRuneAt(markup, i, out var rune))
					{
						int charWidth = GetRuneWidth(rune);
						// VS16 widens certain emoji from 1→2 columns
						if (IsVS16(rune) && lastMeasuredRune != null && IsVs16Widened(lastMeasuredRune.Value))
						{
							if (visibleLen + 1 > maxLength)
							{
								// Widening would exceed maxLength — remove the base char
								// Find and remove the last emitted base rune
								int baseLen = lastMeasuredRune.Value.Utf16SequenceLength;
								output.Remove(output.Length - baseLen, baseLen);
								visibleLen -= GetRuneWidth(lastMeasuredRune.Value);
								lastMeasuredRune = null;
								break;
							}
							output.Append(markup.AsSpan(i, rune.Utf16SequenceLength));
							visibleLen += 1;
							lastMeasuredRune = null;
							i += rune.Utf16SequenceLength;
							continue;
						}
						// Don't emit a wide char if it would exceed maxLength
						if (visibleLen + charWidth > maxLength)
							break;
						output.Append(markup.AsSpan(i, rune.Utf16SequenceLength));
						visibleLen += charWidth;
						if (charWidth > 0) lastMeasuredRune = rune;
						i += rune.Utf16SequenceLength;
					}
					else
					{
						if (visibleLen + 1 > maxLength)
							break;
						output.Append(markup[i]);
						visibleLen++;
						lastMeasuredRune = null;
						i++;
					}
				}
			}

			// Collect trailing zero-width characters (combining marks after last visible char)
			while (i < len && markup[i] != '[')
			{
				if (Rune.TryGetRuneAt(markup, i, out var trailingRune) && GetRuneWidth(trailingRune) == 0)
				{
					// If VS16 would widen past maxLength, stop collecting
					if (IsVS16(trailingRune) && lastMeasuredRune != null && IsVs16Widened(lastMeasuredRune.Value))
					{
						if (visibleLen + 1 > maxLength)
							break;
						visibleLen += 1;
						lastMeasuredRune = null;
					}
					output.Append(markup.AsSpan(i, trailingRune.Utf16SequenceLength));
					i += trailingRune.Utf16SequenceLength;
				}
				else
					break;
			}

			// Close remaining open tags
			while (openTags.Count > 0)
			{
				output.Append("[/]");
				openTags.Pop();
			}

			return output.ToString();
		}

		/// <summary>
		/// Escapes brackets in plain text so they won't be interpreted as markup.
		/// </summary>
		public static string Escape(string text)
		{
			if (string.IsNullOrEmpty(text))
				return text ?? string.Empty;

			return text.Replace("[", "[[").Replace("]", "]]");
		}

		/// <summary>
		/// Removes markup, stopping once <paramref name="maxVisible"/> characters survive.
		/// </summary>
		/// <param name="markup">The text to strip.</param>
		/// <param name="maxVisible">How many stripped characters the caller can use.</param>
		/// <remarks>
		/// For a caller that only looks at what fits on screen, stripping the
		/// rest of a cell that may hold a whole file allocates a second copy of
		/// it to throw away. The bound is on the OUTPUT, so a value that is
		/// mostly tags still yields as much text as asked for.
		/// </remarks>
		public static string Remove(string markup, int maxVisible)
		{
			if (string.IsNullOrEmpty(markup) || maxVisible <= 0)
				return string.Empty;

			// Already short enough that the bound cannot bite; the ordinary path
			// is simpler and this keeps the two from disagreeing on small input.
			if (markup.Length <= maxVisible)
				return Remove(markup);

			return Remove(markup[..Math.Min(markup.Length, Capped(maxVisible))]);
		}

		/// <summary>
		/// How much input to read to be sure of producing a bounded amount of output.
		/// </summary>
		/// <remarks>
		/// Markup only ever removes characters, so the output is never longer
		/// than the input: reading the bound is enough. A little slack is added
		/// so a tag sitting across the boundary does not cost the caller a
		/// character it was entitled to.
		/// </remarks>
		private static int Capped(int maxVisible) => maxVisible + TagSlack;

		/// <summary>Extra input read so a tag at the boundary does not eat a visible character.</summary>
		/// <remarks>
		/// A generous single tag. Reading a few more characters is free next to
		/// the copy this exists to avoid.
		/// </remarks>
		private const int TagSlack = 64;

		/// <summary>
		/// Removes all markup tags from a string, returning only the plain text content.
		/// Escaped brackets ([[, ]]) are converted to single brackets.
		/// </summary>
		public static string Remove(string markup)
		{
			if (string.IsNullOrEmpty(markup))
				return markup ?? string.Empty;

			var sb = new System.Text.StringBuilder(markup.Length);
			int i = 0;
			int len = markup.Length;

			while (i < len)
			{
				if (markup[i] == '[')
				{
					if (i + 1 < len && markup[i + 1] == '[')
					{
						sb.Append('[');
						i += 2;
					}
					else
					{
						// Skip until closing ]
						int close = markup.IndexOf(']', i + 1);
						if (close == -1)
						{
							sb.Append(markup[i]);
							i++;
						}
						else
						{
							i = close + 1;
						}
					}
				}
				else if (markup[i] == ']' && i + 1 < len && markup[i + 1] == ']')
				{
					sb.Append(']');
					i += 2;
				}
				else
				{
					if (Rune.TryGetRuneAt(markup, i, out var rune))
					{
						sb.Append(markup.AsSpan(i, rune.Utf16SequenceLength));
						i += rune.Utf16SequenceLength;
					}
					else
					{
						sb.Append(markup[i]);
						i++;
					}
				}
			}

			return sb.ToString();
		}

		/// <summary>
		/// Parses markup with word-wrapping into multiple lines of cells.
		/// Carries the active style stack across line breaks.
		/// </summary>
		/// <param name="markup">Markup string to parse and wrap.</param>
		/// <param name="width">Maximum width per line in visible characters.</param>
		/// <param name="defaultFg">Default foreground color.</param>
		/// <param name="defaultBg">Default background color.</param>
		/// <returns>List of cell lists, one per wrapped line.</returns>
		public static List<List<Cell>> ParseLines(string markup, int width, Color defaultFg, Color defaultBg)
			=> ParseLines(markup, width, defaultFg, defaultBg, out _);

		/// <summary>
		/// Word-wrapping parse using a specific Markdown style for any <c>[markdown]</c> regions.
		/// </summary>
		public static List<List<Cell>> ParseLines(string markup, int width, Color defaultFg, Color defaultBg, Configuration.MarkdownStyle? markdownStyle)
			=> ParseLines(markup, width, defaultFg, defaultBg, out _, markdownStyle);

		/// <summary>
		/// Word-wrapping parse that also reports per-row link spans, re-sliced so a link crossing a
		/// wrap boundary becomes one span per row (each carrying the same URL/Text).
		/// </summary>
		/// <param name="markup">Markup string to parse and wrap.</param>
		/// <param name="width">Maximum width per line in visible characters.</param>
		/// <param name="defaultFg">Default foreground color.</param>
		/// <param name="defaultBg">Default background color.</param>
		/// <param name="linksPerLine">
		/// Receives one link-span list per returned row (empty list when a row has no links). Always
		/// index-aligned with the returned cell rows.
		/// </param>
		/// <param name="markdownStyle">Style for any <c>[markdown]</c> regions; <c>null</c> uses the default.</param>
		/// <returns>List of cell lists, one per wrapped line.</returns>
		public static List<List<Cell>> ParseLines(string markup, int width, Color defaultFg, Color defaultBg, out List<List<LinkSpan>> linksPerLine, Configuration.MarkdownStyle? markdownStyle = null)
			=> ParseLines(markup, width, defaultFg, defaultBg, out linksPerLine, out _, markdownStyle);

		/// <summary>
		/// As <see cref="ParseLines(string, int, Color, Color, out List{List{LinkSpan}}, Configuration.MarkdownStyle?)"/>,
		/// but also reports, per returned row, whether that row is a word-wrap CONTINUATION of the previous
		/// row (<c>true</c>) versus the start of a new HARD line — a source newline boundary (<c>false</c>).
		/// Used by copy to place newlines only at hard breaks. <paramref name="softWrapContinuation"/> has
		/// exactly one entry per returned row.
		/// </summary>
		public static List<List<Cell>> ParseLines(string markup, int width, Color defaultFg, Color defaultBg, out List<List<LinkSpan>> linksPerLine, out List<bool> softWrapContinuation, Configuration.MarkdownStyle? markdownStyle = null)
		{
			// Markdown expansion is width-dependent (tables and rules). The cell parser and
			// wrapping can also be used with already expanded content by MarkupControl.
			if (!string.IsNullOrEmpty(markup) && width > 0)
				markup = PreProcessMarkdownTags(markup, markdownStyle, width);
			return ParseExpandedLines(markup, width, defaultFg, defaultBg, out linksPerLine, out softWrapContinuation);
		}

		internal static List<List<Cell>> ParseExpandedLines(string markup, int width, Color defaultFg, Color defaultBg,
			out List<List<LinkSpan>> linksPerLine, out List<bool> softWrapContinuation)
		{
			linksPerLine = new List<List<LinkSpan>>();
			softWrapContinuation = new List<bool>();
			if (string.IsNullOrEmpty(markup) || width <= 0)
			{
				linksPerLine.Add(new List<LinkSpan>());
				softWrapContinuation.Add(false);
				return new List<List<Cell>> { new List<Cell>() };
			}

			var result = new List<List<Cell>>();

			// PARSE-THEN-CUT: parse the WHOLE markup in ONE Parse call, then cut the flat cell list into
			// logical lines at the newline positions. Splitting BEFORE parsing (the old approach) gave each
			// line a fresh style stack, so an open tag whose [/] was on a later line (e.g. [yellow]A\nB[/])
			// lost its style on the second line. A single Parse carries the style/link state across the
			// newlines naturally. To survive the parse, each newline is first swapped for a private-use
			// ROW-BREAK sentinel (U+E000) — Parse treats it as an ordinary styled character (it is NOT
			// flagged unsafe and is not a bracket), so it preserves the style run AND marks exactly where the
			// line break was; we then split the cell list on the sentinel cells (dropping them). This leaves
			// the public Parse contract and all its other callers untouched.
			string sentinelized = SentinelizeLineBreaks(markup);

			var flatCells = Parse(sentinelized, defaultFg, defaultBg, out var flatSpans);

			// Cut the flat cells into logical lines at each sentinel cell (the sentinel cell is dropped).
			int lineStart = 0;
			for (int idx = 0; idx <= flatCells.Count; idx++)
			{
				bool isBreak = idx < flatCells.Count && flatCells[idx].Character.Value == RowBreakSentinelRune;
				if (idx < flatCells.Count && !isBreak)
					continue;

				int lineEnd = idx; // exclusive; the sentinel (if any) is excluded
				var lineCells = new CellSlice(flatCells, lineStart, lineEnd - lineStart);
				// Re-base this logical line's link spans to line-local columns.
				var lineSpans = new List<LinkSpan>();
				foreach (var s in flatSpans)
				{
					int a = Math.Max(s.StartCol, lineStart);
					int b = Math.Min(s.EndCol, lineEnd);
					if (b > a)
						lineSpans.Add(new LinkSpan(a - lineStart, b - lineStart, s.Url, s.Text, s.LinkIndex));
				}

				if (lineCells.Count <= width)
				{
					result.Add(lineCells.GetRange(0, lineCells.Count));
					linksPerLine.Add(lineSpans);
					softWrapContinuation.Add(false); // single row of a hard logical line
				}
				else
				{
					// Word-wrap this logical line — same as before, spans are already line-local.
					int beforeRows = result.Count;
					WrapCellLine(lineCells, width, result);
					SliceSpansAcrossRows(lineCells, result, beforeRows, lineSpans, linksPerLine);
					// The first wrapped row starts the hard line (false); the rest are continuations (true).
					for (int wrow = beforeRows; wrow < result.Count; wrow++)
						softWrapContinuation.Add(wrow == beforeRows ? false : true);
				}

				lineStart = idx + 1; // skip past the sentinel
			}

			if (result.Count == 0)
			{
				result.Add(new List<Cell>());
				linksPerLine.Add(new List<LinkSpan>());
				softWrapContinuation.Add(false);
			}

			return result;
		}

		/// <summary>
		/// Private-use ROW-BREAK sentinel: a single newline is swapped for this before the whole-markup
		/// parse in <c>ParseLines</c>, then the resulting cell list is cut on these cells (which are
		/// dropped). U+E000 is in the Unicode Private Use Area — it is not flagged unsafe by
		/// <c>TextSanitizer</c>, is not a markup bracket, and is vanishingly unlikely in real content; if a
		/// caller did embed a literal U+E000 it would be treated as a line break here, which is acceptable.
		/// </summary>
		private const string RowBreakSentinel = "\uE000";
		private const int RowBreakSentinelRune = 0xE000;

		#endregion

		#region Tag Parsing

		/// <summary>
		/// Recognizes a <c>[spinner]</c> / <c>[spinner &lt;style&gt;]</c> tag and its optional
		/// arguments. Grammar (all arguments optional, after the style word):
		/// <list type="bullet">
		/// <item><c>[spinner]</c> — Braille style, per-style default interval, natural width.</item>
		/// <item><c>[spinner &lt;style&gt;]</c> — styled (unknown style → Braille).</item>
		/// <item><c>[spinner &lt;style&gt; &lt;ms&gt;]</c> — legacy positional interval in milliseconds.</item>
		/// <item><c>[spinner &lt;style&gt; ms:&lt;N&gt; width:&lt;N&gt;]</c> — named, order-independent args.</item>
		/// </list>
		/// <c>width</c> is a <em>minimum</em> reserved field width: a value narrower than the style's
		/// natural glyph width is clamped up so the spinner never clips. Returns the resolved style
		/// (default Braille), interval, and width (0 = use the style's natural width).
		/// </summary>
		private const string SpinnerTagPrefix = "spinner";

		private static bool TryParseSpinnerTag(string tagContent, out SpinnerStyle style, out int intervalMs, out int width)
		{
			style = SpinnerStyle.Braille;
			intervalMs = Configuration.ControlDefaults.SpinnerDefaultIntervalMs;
			width = 0; // 0 = use the style's natural reserved width
			if (string.IsNullOrEmpty(tagContent)) return false;
			if (!tagContent.StartsWith(SpinnerTagPrefix, System.StringComparison.OrdinalIgnoreCase)) return false;
			if (tagContent.Length == SpinnerTagPrefix.Length)
			{
				intervalMs = SpinnerControl.DefaultIntervalMs(style); // braille default
				return true;
			}
			if (tagContent[SpinnerTagPrefix.Length] != ' ') return false; // avoid matching "spinnerfoo"

			// Tokens after "spinner": <styleWord> followed by any mix of named (key:value) args
			// and a legacy positional interval. The first bare (non key:value) token is the style.
			string rest = tagContent.Substring(SpinnerTagPrefix.Length + 1).Trim();
			var tokens = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);

			bool styleSet = false;
			bool intervalSet = false;
			foreach (var token in tokens)
			{
				int colon = token.IndexOf(':');
				if (colon > 0)
				{
					// Named argument: key:value (order-independent).
					string key = token.Substring(0, colon).ToLowerInvariant();
					string val = token.Substring(colon + 1);
					if ((key == "ms" || key == "interval") && int.TryParse(val, out int ms) && ms > 0)
					{
						intervalMs = ms;
						intervalSet = true;
					}
					else if ((key == "width" || key == "w") && int.TryParse(val, out int w) && w > 0)
					{
						width = w;
					}
					// Unknown key or bad value → ignored (lenient, matches the style fallback).
					continue;
				}

				if (!styleSet)
				{
					style = ParseSpinnerStyleWord(token);
					styleSet = true;
				}
				else if (!intervalSet && int.TryParse(token, out int legacyMs) && legacyMs > 0)
				{
					// Legacy positional interval: [spinner <style> <ms>]
					intervalMs = legacyMs;
					intervalSet = true;
				}
				// Extra/unrecognized bare tokens are ignored.
			}

			// When no explicit interval was supplied, use the resolved style's default.
			if (!intervalSet)
				intervalMs = SpinnerControl.DefaultIntervalMs(style);

			return true;
		}

		/// <summary>Maps a spinner style word to its <see cref="SpinnerStyle"/> (case-insensitive; unknown → Braille).</summary>
		private static SpinnerStyle ParseSpinnerStyleWord(string styleWord) => styleWord.ToLowerInvariant() switch
		{
			"circle" => SpinnerStyle.Circle,
			"dots" => SpinnerStyle.Dots,
			"line" => SpinnerStyle.Line,
			"arc" => SpinnerStyle.Arc,
			"bounce" => SpinnerStyle.Bounce,
			"braille" => SpinnerStyle.Braille,
			"star" => SpinnerStyle.Star,
			"growvertical" => SpinnerStyle.GrowVertical,
			"growhorizontal" => SpinnerStyle.GrowHorizontal,
			"toggle" => SpinnerStyle.Toggle,
			"arrow" => SpinnerStyle.Arrow,
			"bouncingbar" => SpinnerStyle.BouncingBar,
			"aestheticbar" => SpinnerStyle.AestheticBar,
			"brailledots" => SpinnerStyle.BrailleDots,
			"dotsbounce" => SpinnerStyle.DotsBounce,
			_ => SpinnerStyle.Braille,
		};

		/// <summary>Test-only wrapper over <see cref="TryParseSpinnerTag"/> (style + interval only).</summary>
		public static bool TryParseSpinnerTagForTests(string tagContent, out SpinnerStyle style, out int intervalMs)
			=> TryParseSpinnerTag(tagContent, out style, out intervalMs, out _);

		/// <summary>Test-only wrapper over <see cref="TryParseSpinnerTag"/> (style + interval + width).</summary>
		public static bool TryParseSpinnerTagForTests(string tagContent, out SpinnerStyle style, out int intervalMs, out int width)
			=> TryParseSpinnerTag(tagContent, out style, out intervalMs, out width);

		private static MarkupStyle ParseTag(string tagContent, Color currentFg, Color currentBg)
		{
			Color? fg = null;
			Color? bg = null;
			var dec = TextDecoration.None;

			// Handle "on" keyword for background: "red on blue", "bold red on blue", "on blue"
			string fgPart = tagContent;
			string? bgPart = null;
			int onIndex = tagContent.IndexOf(" on ", StringComparison.OrdinalIgnoreCase);
			if (onIndex >= 0)
			{
				fgPart = tagContent[..onIndex].Trim();
				bgPart = tagContent[(onIndex + 4)..].Trim();
			}
			else if (tagContent.StartsWith("on ", StringComparison.OrdinalIgnoreCase))
			{
				fgPart = string.Empty;
				bgPart = tagContent[3..].Trim();
			}

			// Parse foreground part (may contain decorations + color)
			if (!string.IsNullOrEmpty(fgPart))
			{
				var parts = fgPart.Split(' ', StringSplitOptions.RemoveEmptyEntries);
				foreach (var part in parts)
				{
					if (TryParseDecoration(part, out var d))
						dec |= d;
					else if (TryParseColor(part, out var c))
						fg = c;
				}
			}

			// Parse the background part. Tokenised like the foreground, because decorations
			// may trail the background colour - "[red on blue bold]" is a natural way to
			// write it, and parsing the remainder as one colour name silently dropped the
			// decoration (the whole string "blue bold" is not a colour, so nothing matched).
			if (!string.IsNullOrEmpty(bgPart))
			{
				var bgTokens = bgPart.Split(' ', StringSplitOptions.RemoveEmptyEntries);
				foreach (var token in bgTokens)
				{
					if (TryParseDecoration(token, out var d))
						dec |= d;
					else if (bg == null && TryParseColor(token, out var c))
						bg = c;
				}
			}

			return new MarkupStyle(fg, bg, dec);
		}

		private static bool TryParseDecoration(string token, out TextDecoration decoration)
		{
			decoration = TextDecoration.None;
			switch (token.ToLowerInvariant())
			{
				case "bold": decoration = TextDecoration.Bold; return true;
				case "italic": decoration = TextDecoration.Italic; return true;
				case "underline": decoration = TextDecoration.Underline; return true;
				case "dim": decoration = TextDecoration.Dim; return true;
				case "strikethrough":
				case "strike": decoration = TextDecoration.Strikethrough; return true;
				case "invert":
				case "reverse": decoration = TextDecoration.Invert; return true;
				case "blink":
				case "slowblink":
				case "rapidblink": decoration = TextDecoration.Blink; return true;
				default: return false;
			}
		}

		private static bool TryParseColor(string token, out Color color)
		{
			// Try rgba(r,g,b,a) — the form Color.ToMarkup() emits for any non-opaque colour (alpha as a
			// 0..1 float, e.g. "rgba(255,0,0,0.5)"). Without this branch a [color.ToMarkup()] tag whose colour
			// has alpha < 255 is unparseable and renders as literal text (issue #56). Alpha is accepted as a
			// 0..1 float (ToMarkup's format) OR a 0..255 byte (defensive), mirroring the HTML colour parser.
			if (token.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase) && token.EndsWith(')'))
			{
				var inner = token.Substring(5, token.Length - 6);
				var parts = inner.Split(',');
				if (parts.Length == 4 &&
					byte.TryParse(parts[0].Trim(), out byte ra) &&
					byte.TryParse(parts[1].Trim(), out byte ga) &&
					byte.TryParse(parts[2].Trim(), out byte ba) &&
					double.TryParse(parts[3].Trim(), System.Globalization.NumberStyles.Float,
						System.Globalization.CultureInfo.InvariantCulture, out double alpha))
				{
					// 0..1 float (ToMarkup) → 0..255; a value > 1 is treated as an already-byte alpha.
					byte a = alpha <= 1.0
						? (byte)System.Math.Clamp(System.Math.Round(alpha * 255.0), 0, 255)
						: (byte)System.Math.Clamp(alpha, 0, 255);
					color = new Color(ra, ga, ba, a);
					return true;
				}
			}

			// Try rgb(r,g,b)
			if (token.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && token.EndsWith(')'))
			{
				var inner = token.AsSpan()[4..^1];
				var commaIdx1 = inner.IndexOf(',');
				if (commaIdx1 > 0)
				{
					var rest = inner[(commaIdx1 + 1)..];
					var commaIdx2 = rest.IndexOf(',');
					if (commaIdx2 > 0)
					{
						if (byte.TryParse(inner[..commaIdx1].Trim(), out byte r) &&
							byte.TryParse(rest[..commaIdx2].Trim(), out byte g) &&
							byte.TryParse(rest[(commaIdx2 + 1)..].Trim(), out byte b))
						{
							color = new Color(r, g, b);
							return true;
						}
					}
				}
			}

			// Try hex (#RRGGBB or #RGB)
			if (token.StartsWith('#'))
			{
				if (Color.TryFromHex(token, out color))
					return true;
			}

			// Try named color
			if (Color.TryFromName(token, out color))
				return true;

			color = default;
			return false;
		}

		#endregion

		#region Style Stack

		private static void RebuildCurrentStyle(
			Stack<MarkupStyle> stack,
			Color defaultFg, Color defaultBg,
			out Color fg, out Color bg, out TextDecoration dec)
		{
			fg = defaultFg;
			bg = defaultBg;
			dec = TextDecoration.None;

			// Replay stack from bottom to top
			foreach (var style in stack.Reverse())
			{
				if (style.Foreground.HasValue) fg = style.Foreground.Value;
				if (style.Background.HasValue) bg = style.Background.Value;
				dec |= style.AddedDecorations;
			}
		}

		#endregion

		#region Word Wrapping

		// A logical line is a view of the flat parse. Only the final output rows own copies,
		// avoiding a second full-line allocation before wrapping long lines.
		internal readonly struct CellSlice
		{
			private readonly IReadOnlyList<Cell> _cells;
			private readonly int _offset;

			public CellSlice(IReadOnlyList<Cell> cells, int offset, int count)
			{
				_cells = cells;
				_offset = offset;
				Count = count;
			}

			public int Count { get; }
			public Cell this[int index] => _cells[_offset + index];
			public List<Cell> GetRange(int start, int count)
			{
				var result = new List<Cell>(count);
				for (int i = 0; i < count; i++) result.Add(this[start + i]);
				return result;
			}
		}

		private static volatile ILineBreakPolicy _lineBreakPolicy = UnicodeLineBreakPolicy.Default;

		/// <summary>
		/// Decides where wrapped text may break, other than at a space (always a break) or inside a
		/// wide character (never). Defaults to <see cref="UnicodeLineBreakPolicy.Default"/>, the rules
		/// wrapping has always used; <see cref="WhitespaceLineBreakPolicy"/> breaks at spaces and uses
		/// those rules only for a row with none. Setting
		/// <c>null</c> restores it. Set it at startup: controls cache wrapped rows, so a change reaches
		/// text only when it is next laid out.
		/// </summary>
		public static ILineBreakPolicy LineBreakPolicy
		{
			get => _lineBreakPolicy;
			set => _lineBreakPolicy = value ?? UnicodeLineBreakPolicy.Default;
		}

		/// <summary>True if the cell is a literal space usable as a wrap break point (not a wide-char continuation).</summary>
		private static bool IsBreakableSpace(Cell cell)
			=> cell.Character == new Rune(' ') && !cell.IsWideContinuation;

		/// <summary>
		/// Whether a line may be broken immediately before <paramref name="idx"/> (i.e. cells [start, idx)
		/// stay on the current row and cells[idx] starts the next). With the default policy, break opportunities are:
		/// after a space, and either side of a wide (CJK) character — CJK runs have no inter-word spaces,
		/// so each ideograph is its own break point, letting a long run fill the available width (#63).
		/// Never breaks inside a wide-char pair.
		/// </summary>
		private static LineBreakOpportunity BreakOpportunityBefore(CellSlice cells, int idx, int start)
		{
			if (idx <= start || idx >= cells.Count) return LineBreakOpportunity.None;
			// Never split a wide char from its continuation cell.
			if (cells[idx].IsWideContinuation) return LineBreakOpportunity.None;

			// WrapCellLine uses break-before-space semantics (it skips the space via the start-advance loop).
			// A break point AT a space character (or just after one) is always valid; handle this explicitly
			// so the UAX #14 engine's LB7 "never break before space" rule does not suppress it.
			if (IsBreakableSpace(cells[idx]) || IsBreakableSpace(cells[idx - 1])) return LineBreakOpportunity.Allowed;

			// Everything else is the policy's: by default the UAX #14 engine, classifying the base runes on
			// each side of the candidate break point. WrapCellLine still owns width fitting, trailing-space
			// trim, and the hard-break-at-width fallback for unbreakable runs.
			return LineBreakPolicy.OpportunityBefore(new LineBreakCandidate(cells, idx, start));
		}

		/// <summary>
		/// Returns the base <see cref="Rune"/> of the cell at <paramref name="idx"/>, stepping back over a
		/// wide-char continuation cell to its lead cell so classification sees the real character.
		/// </summary>
		internal static System.Text.Rune BaseRuneOf(CellSlice cells, int idx)
		{
			if (idx > 0 && cells[idx].IsWideContinuation)
				idx--;
			return cells[idx].Character;
		}

		private interface IWrappedRowSink
		{
			void Add(int start, int count, bool fillToWidth);
		}

		private readonly struct MaterializedRowSink(CellSlice cells, List<List<Cell>> output) : IWrappedRowSink
		{
			public void Add(int start, int count, bool fillToWidth)
			{
				var row = cells.GetRange(start, count);
				if (fillToWidth && row.Count > 0)
				{
					var last = row[^1];
					last.FillToWidth = true;
					row[^1] = last;
				}
				output.Add(row);
			}
		}

		private static void WrapCellLine(CellSlice cells, int width, List<List<Cell>> output)
		{
			var sink = new MaterializedRowSink(cells, output);
			WrapCellRanges(cells, width, ref sink);
		}

		private static void WrapCellRanges<TSink>(CellSlice cells, int width, ref TSink output)
			where TSink : struct, IWrappedRowSink
		{
			// [fillwidth] rides on the LINE's last cell, but the painter reads the flag from each
			// PAINTED ROW's last cell — so wrapping has to re-attach it to every row it produces, not
			// just the one that happens to inherit the original final cell.
			//
			// Two ways it was lost, both visible as a code block whose shading stops at the last
			// character instead of running to the right edge:
			//   1. GetRange gives the original last cell to the FINAL row only, so every earlier row
			//      of a wrapped line painted an unshaded tail.
			//   2. The emitter ends each code line with a PAD SPACE, and that space IS the flagged
			//      cell — trailing-space trimming below discarded it along with the flag, so even the
			//      final row lost it.
			bool fillToWidth = cells.Count > 0 && cells[^1].FillToWidth;

			int start = 0;
			while (start < cells.Count)
			{
				int remaining = cells.Count - start;
				if (remaining <= width)
				{
					output.Add(start, remaining, fillToWidth);
					break;
				}

				// Largest break point that keeps the row within width: break before start + width.
				int limit = start + width;

				// Find the last break opportunity at or before the width limit. Spaces and CJK
				// character boundaries both qualify, so a spaceless CJK run breaks per-character
				// instead of collapsing back to a distant space and wasting the line.
				// The policy may offer fallback breaks, used only when the row has no ordinary one.
				int wordBreak = -1;
				int fallbackBreak = -1;
				for (int j = limit; j > start; j--)
				{
					var opportunity = BreakOpportunityBefore(cells, j, start);
					if (opportunity == LineBreakOpportunity.Allowed)
					{
						wordBreak = j;
						break;
					}
					if (opportunity == LineBreakOpportunity.Fallback && fallbackBreak < 0)
						fallbackBreak = j;
				}
				if (wordBreak < 0)
					wordBreak = fallbackBreak;

				// No break opportunity (e.g. a long spaceless ASCII run): hard break at the width,
				// stepping off a wide-char continuation cell so a pair is never split.
				if (wordBreak < 0)
				{
					wordBreak = limit;
					if (wordBreak < cells.Count && cells[wordBreak].IsWideContinuation)
						wordBreak--;
				}

				int count = wordBreak - start;
				// Trim trailing spaces from the line (but not continuation cells)
				while (count > 0 && IsBreakableSpace(cells[start + count - 1]))
					count--;

				// Guaranteed forward progress. When width < the leading grapheme's display width (e.g.
				// width 1 and a 2-column CJK char, which happens when a column is squeezed to 1), the
				// hard-break above steps wordBreak back onto `start`, leaving count == 0 — the loop would
				// then never advance (infinite loop / UI freeze; #65). A grapheme cannot be split to fit,
				// so emit the whole leading grapheme (its lead cell plus any wide/combining continuation
				// cells) on its own row even though it overflows, and advance past it.
				if (count == 0)
				{
					count = 1;
					while (start + count < cells.Count && cells[start + count].IsWideContinuation)
						count++;
					output.Add(start, count, fillToWidth);
					start += count;
					continue;
				}

				output.Add(start, count, fillToWidth);

				// Skip leading spaces on next line
				start = wordBreak;
				while (start < cells.Count && IsBreakableSpace(cells[start]))
					start++;
			}

		}

		/// <summary>
		/// Distributes the original line's <paramref name="lineSpans"/> onto the wrapped rows
		/// (indices <paramref name="beforeRows"/>..end of <paramref name="rows"/>). Each row gets the
		/// portion of every span inside its column window; a span crossing a wrap boundary yields one
		/// clamped span per row. URL/Text are preserved. Always appends exactly one span-list per row
		/// so <c>linksPerLine</c> stays index-aligned with <c>rows</c>.
		/// </summary>
		private static void SliceSpansAcrossRows(
			CellSlice originalCells, List<List<Cell>> rows, int beforeRows,
			List<LinkSpan> lineSpans, List<List<LinkSpan>> linksPerLine)
		{
			int cursor = 0;
			for (int r = beforeRows; r < rows.Count; r++)
			{
				// Skip leading spaces between rows (WrapCellLine skips them).
				while (cursor < originalCells.Count && IsBreakableSpace(originalCells[cursor]))
					cursor++;
				int from = cursor;
				int rowLen = rows[r].Count;
				int to = Math.Min(originalCells.Count, from + rowLen);
				cursor = to;

				var rowSpans = new List<LinkSpan>();
				foreach (var s in lineSpans)
				{
					int a = Math.Max(s.StartCol, from);
					int b = Math.Min(s.EndCol, to);
					if (b > a)
						rowSpans.Add(new LinkSpan(a - from, b - from, s.Url, s.Text, s.LinkIndex));
				}
				linksPerLine.Add(rowSpans);
			}
		}

		#endregion

		#region Gradient Processing

		/// <summary>
		/// Represents a gradient span to be applied after initial parsing.
		/// </summary>
		private readonly struct GradientSpan
		{
			public readonly int CellStart;
			public readonly int CellCount;
			public readonly ColorGradient Gradient;

			public GradientSpan(int cellStart, int cellCount, ColorGradient gradient)
			{
				CellStart = cellStart;
				CellCount = cellCount;
				Gradient = gradient;
			}
		}

		/// <summary>
		/// Pre-processes gradient tags by extracting their spans and replacing them
		/// with their inner content for normal parsing. Uses two-pass approach:
		/// first measures visible text length, then records span for post-parse coloring.
		/// </summary>
		private static string PreProcessGradientTags(
			string markup,
			Color defaultFg,
			Color defaultBg,
			out List<GradientSpan>? spans)
		{
			spans = null;

			// Quick check: does the markup contain any gradient tags?
			if (!markup.Contains("gradient=", StringComparison.OrdinalIgnoreCase))
				return markup;

			var sb = new System.Text.StringBuilder(markup.Length);
			var gradientSpans = new List<GradientSpan>();
			int i = 0;
			int len = markup.Length;

			while (i < len)
			{
				if (markup[i] == '[' && i + 1 < len && markup[i + 1] != '[')
				{
					int tagEnd = markup.IndexOf(']', i + 1);
					if (tagEnd < 0)
					{
						sb.Append(markup[i]);
						i++;
						continue;
					}

					string tagContent = markup.Substring(i + 1, tagEnd - i - 1);

					if (tagContent.StartsWith("gradient=", StringComparison.OrdinalIgnoreCase))
					{
						string gradientSpec = tagContent.Substring("gradient=".Length);
						var gradient = ColorGradient.Parse(gradientSpec);

						if (gradient != null)
						{
							// Find matching [/] for this gradient tag
							int innerStart = tagEnd + 1;
							int closeTagIndex = FindMatchingCloseTag(markup, innerStart);

							if (closeTagIndex >= 0)
							{
								string innerMarkup = markup.Substring(innerStart, closeTagIndex - innerStart);

								// Measure visible length of inner content
								int innerVisibleLen = StripLengthSingleLine(innerMarkup);

								// Calculate visible char offset by measuring what we've built so far
								int currentVisibleOffset = StripLengthSingleLine(sb.ToString());

								// Record the gradient span
								gradientSpans.Add(new GradientSpan(currentVisibleOffset, innerVisibleLen, gradient));

								// Append inner markup as-is (it may contain nested style tags)
								sb.Append(innerMarkup);

								// Skip past the closing [/]
								i = closeTagIndex + 3; // past [/]
								continue;
							}
						}
					}

					// Not a gradient tag or failed to parse — pass through
					sb.Append(markup, i, tagEnd - i + 1);
					i = tagEnd + 1;
				}
				else
				{
					sb.Append(markup[i]);
					i++;
				}
			}

			if (gradientSpans.Count > 0)
				spans = gradientSpans;

			return sb.ToString();
		}

		/// <summary>
		/// Finds the matching [/] close tag, respecting nesting depth.
		/// </summary>
		internal static int FindMatchingCloseTag(string markup, int startIndex)
		{
			int depth = 1;
			int i = startIndex;
			int len = markup.Length;

			while (i < len)
			{
				if (markup[i] == '[')
				{
					if (i + 1 < len && markup[i + 1] == '[')
					{
						i += 2; // escaped
						continue;
					}

					int tagEnd = markup.IndexOf(']', i + 1);
					if (tagEnd < 0) break;

					string tag = markup.Substring(i + 1, tagEnd - i - 1);
					if (tag == "/")
					{
						depth--;
						if (depth == 0)
							return i;
					}
					else if (!string.IsNullOrEmpty(tag))
					{
						depth++;
					}
					i = tagEnd + 1;
				}
				else
				{
					i++;
				}
			}

			return -1;
		}

		/// <summary>
		/// Applies gradient colors to cells for recorded gradient spans.
		/// Each span overwrites the foreground color with interpolated gradient colors.
		/// Inner decorations and background colors are preserved.
		/// </summary>
		private static void ApplyGradientSpans<TSink>(ref TSink cells, List<GradientSpan> spans) where TSink : struct, ICellSink
		{
			foreach (var span in spans)
			{
				if (span.CellCount <= 0 || span.CellStart >= cells.Count)
					continue;

				int end = Math.Min(span.CellStart + span.CellCount, cells.Count);

				for (int j = span.CellStart; j < end; j++)
				{
					double t = span.CellCount <= 1
						? 0.0
						: (double)(j - span.CellStart) / (span.CellCount - 1);

					var gradientColor = span.Gradient.Interpolate(t);
					var cell = cells[j];
					cells[j] = new Cell(cell.Character, gradientColor, cell.Background, cell.Decorations);
				}
			}
		}

		#endregion

		#region Strip Length Helper

		private static int StripLengthSingleLine(string markup)
		{
			int visibleLen = 0;
			Rune? lastMeasuredRune = null;
			bool prevWasZwj = false;
			int i = 0;
			int len = markup.Length;

			while (i < len)
			{
				if (markup[i] == '[')
				{
					prevWasZwj = false;
					// Escaped [[
					if (i + 1 < len && markup[i + 1] == '[')
					{
						visibleLen += GetCharWidth('[');
						lastMeasuredRune = new Rune('[');
						i += 2;
						continue;
					}

					// Skip tag
					int tagEnd = markup.IndexOf(']', i + 1);
					if (tagEnd < 0)
					{
						// Broken tag — count as literal
						visibleLen += GetCharWidth('[');
						lastMeasuredRune = new Rune('[');
						i++;
						continue;
					}
					// Only allocate tagContent when the tag could be a spinner tag ('s'/'S').
					// StripLength runs in hot layout/wrap loops; keep non-spinner tags allocation-free.
					if (i + 1 < tagEnd && (markup[i + 1] == 's' || markup[i + 1] == 'S'))
					{
						string tagContent = markup.Substring(i + 1, tagEnd - (i + 1));
						if (TryParseSpinnerTag(tagContent, out var spinnerStyle, out _, out var spinnerWidthArg))
							visibleLen += MarkupSpinnerClock.ReservedWidth(spinnerStyle, spinnerWidthArg);
					}
					i = tagEnd + 1;
				}
				else if (markup[i] == ']')
				{
					prevWasZwj = false;
					// Escaped ]]
					if (i + 1 < len && markup[i + 1] == ']')
					{
						visibleLen += GetCharWidth(']');
						lastMeasuredRune = new Rune(']');
						i += 2;
						continue;
					}
					visibleLen += GetCharWidth(markup[i]);
					lastMeasuredRune = new Rune(markup[i]);
					i++;
				}
				else
				{
					if (Rune.TryGetRuneAt(markup, i, out var rune))
					{
						int rw = GetRuneWidth(rune);
						// VS16 widens certain emoji from 1→2 columns
						if (IsVS16(rune) && lastMeasuredRune != null && IsVs16Widened(lastMeasuredRune.Value))
						{
							visibleLen += 1;
							lastMeasuredRune = null;
						}
						else if (prevWasZwj && TerminalCapabilities.SupportsZwjLigation)
						{
							// A rune immediately after a ZWJ continues the current grapheme cluster
							// (e.g. 👨‍👩‍👧‍👦) and contributes 0 columns — matching Parse's cell-collapse.
						}
						else
						{
							if (rw > 0) lastMeasuredRune = rune;
							visibleLen += rw;
						}
						prevWasZwj = (rune.Value == 0x200D);
						i += rune.Utf16SequenceLength;
					}
					else
					{
						visibleLen++;
						lastMeasuredRune = null;
						prevWasZwj = false;
						i++;
					}
				}
			}

			return visibleLen;
		}

		#endregion
	}
}
