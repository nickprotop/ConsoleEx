using System.Globalization;
using System.Text;
using SharpConsoleUI;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;
using Xunit;

namespace SharpConsoleUI.Tests.Parsing
{
	public class MarkupParserParseTests
	{
		private static readonly Color Fg = Color.White;
		private static readonly Color Bg = Color.Black;

		private static string CellString(List<Cell> cells)
			=> string.Concat(cells.Select(c => c.Character.ToString()));

		#region Plain Text & Empty Input

		[Fact]
		public void Parse_NullInput_ReturnsEmptyList()
		{
			var result = MarkupParser.Parse(null!, Fg, Bg);
			Assert.Empty(result);
		}

		[Fact]
		public void Parse_EmptyString_ReturnsEmptyList()
		{
			var result = MarkupParser.Parse("", Fg, Bg);
			Assert.Empty(result);
		}

		[Fact]
		public void FillWidthTag_FlagsLastCell_NoLiteralOutput()
		{
			var cells = MarkupParser.Parse("[#FFFFFF on #282828]code[/][fillwidth]", Color.White, Color.Black);
			Assert.DoesNotContain("fillwidth", string.Concat(cells.Select(c => c.Character.ToString())));
			Assert.True(cells[^1].FillToWidth);  // last cell flagged
		}

		[Fact]
		public void Parse_Whitespace_ReturnsCellsWithSpaces()
		{
			var result = MarkupParser.Parse("   ", Fg, Bg);
			Assert.Equal(3, result.Count);
			Assert.All(result, c =>
			{
				Assert.Equal(new Rune(' '), c.Character);
				Assert.Equal(Fg, c.Foreground);
				Assert.Equal(Bg, c.Background);
			});
		}

		[Fact]
		public void Parse_PlainText_CellsMatchCharactersWithDefaultColors()
		{
			var result = MarkupParser.Parse("hello", Fg, Bg);
			Assert.Equal("hello", CellString(result));
			Assert.All(result, c =>
			{
				Assert.Equal(Fg, c.Foreground);
				Assert.Equal(Bg, c.Background);
				Assert.Equal(TextDecoration.None, c.Decorations);
			});
		}

		[Fact]
		public void Parse_SingleCharacter_ReturnsOneCell()
		{
			var result = MarkupParser.Parse("x", Fg, Bg);
			Assert.Single(result);
			Assert.Equal(new Rune('x'), result[0].Character);
		}

		#endregion

		#region Escaped Brackets

		[Fact]
		public void Parse_DoubleOpenBracket_EmitsSingleOpenBracket()
		{
			var result = MarkupParser.Parse("[[", Fg, Bg);
			Assert.Single(result);
			Assert.Equal(new Rune('['), result[0].Character);
		}

		[Fact]
		public void Parse_DoubleCloseBracket_EmitsSingleCloseBracket()
		{
			var result = MarkupParser.Parse("]]", Fg, Bg);
			Assert.Single(result);
			Assert.Equal(new Rune(']'), result[0].Character);
		}

		[Fact]
		public void Parse_EscapedBracketsAroundText_LiteralBrackets()
		{
			var result = MarkupParser.Parse("[[text]]", Fg, Bg);
			Assert.Equal("[text]", CellString(result));
		}

		[Fact]
		public void Parse_EscapedEmptyBrackets_LiteralEmptyBrackets()
		{
			var result = MarkupParser.Parse("[[]]", Fg, Bg);
			Assert.Equal("[]", CellString(result));
		}

		[Fact]
		public void Parse_MultipleEscapedSequences_AllLiteral()
		{
			var result = MarkupParser.Parse("[[a]] [[b]]", Fg, Bg);
			Assert.Equal("[a] [b]", CellString(result));
		}

		[Fact]
		public void Parse_EscapedOpenThenBoldTag_LiteralBracketThenBoldText()
		{
			var result = MarkupParser.Parse("[[[bold]text[/]", Fg, Bg);
			Assert.Equal("[text", CellString(result));
			Assert.Equal(Fg, result[0].Foreground); // literal [
			Assert.Equal(TextDecoration.Bold, result[1].Decorations); // 't'
		}

		[Fact]
		public void Parse_BoldTagThenEscapedClose_BoldTextThenLiteralBracket()
		{
			var result = MarkupParser.Parse("[bold]text[/]]]", Fg, Bg);
			Assert.Equal("text]", CellString(result));
			Assert.Equal(TextDecoration.Bold, result[0].Decorations);
			Assert.Equal(TextDecoration.None, result[4].Decorations); // literal ]
		}

		#endregion

		#region Basic Tags

		[Fact]
		public void Parse_RedTag_SetsForegroundToRed()
		{
			var result = MarkupParser.Parse("[red]text[/]", Fg, Bg);
			Assert.Equal("text", CellString(result));
			Assert.All(result, c => Assert.Equal(Color.Red, c.Foreground));
			Assert.All(result, c => Assert.Equal(Bg, c.Background));
		}

		[Fact]
		public void Parse_BoldTag_SetsBoldDecoration()
		{
			var result = MarkupParser.Parse("[bold]text[/]", Fg, Bg);
			Assert.Equal("text", CellString(result));
			Assert.All(result, c => Assert.Equal(TextDecoration.Bold, c.Decorations));
		}

		[Fact]
		public void Parse_RedOnBlue_SetsFgAndBg()
		{
			var result = MarkupParser.Parse("[red on blue]text[/]", Fg, Bg);
			Assert.Equal("text", CellString(result));
			Assert.All(result, c =>
			{
				Assert.Equal(Color.Red, c.Foreground);
				Assert.Equal(Color.Blue, c.Background);
			});
		}

		[Fact]
		public void Parse_BoldRed_SetsBothDecorationAndColor()
		{
			var result = MarkupParser.Parse("[bold red]text[/]", Fg, Bg);
			Assert.Equal("text", CellString(result));
			Assert.All(result, c =>
			{
				Assert.Equal(Color.Red, c.Foreground);
				Assert.Equal(TextDecoration.Bold, c.Decorations);
			});
		}

		[Fact]
		public void Parse_BoldItalicUnderline_CombinedDecorations()
		{
			var result = MarkupParser.Parse("[bold italic underline]text[/]", Fg, Bg);
			var expected = TextDecoration.Bold | TextDecoration.Italic | TextDecoration.Underline;
			Assert.All(result, c => Assert.Equal(expected, c.Decorations));
		}

		[Fact]
		public void Parse_TagThenPlain_MixedStyles()
		{
			var result = MarkupParser.Parse("[red]R[/]plain", Fg, Bg);
			Assert.Equal("Rplain", CellString(result));
			Assert.Equal(Color.Red, result[0].Foreground);
			for (int i = 1; i < result.Count; i++)
				Assert.Equal(Fg, result[i].Foreground);
		}

		#endregion

		#region Nesting

		[Fact]
		public void Parse_NestedBoldRed_CombinesStyles()
		{
			var result = MarkupParser.Parse("[bold][red]text[/][/]", Fg, Bg);
			Assert.Equal("text", CellString(result));
			Assert.All(result, c =>
			{
				Assert.Equal(Color.Red, c.Foreground);
				Assert.Equal(TextDecoration.Bold, c.Decorations);
			});
		}

		[Fact]
		public void Parse_NestedColors_InnerOverridesOuterThenRestores()
		{
			var result = MarkupParser.Parse("[red]a[blue]b[/]c[/]", Fg, Bg);
			Assert.Equal("abc", CellString(result));
			Assert.Equal(Color.Red, result[0].Foreground);  // a
			Assert.Equal(Color.Blue, result[1].Foreground);  // b
			Assert.Equal(Color.Red, result[2].Foreground);   // c (restored)
		}

		[Fact]
		public void Parse_DeepNesting_AllProperlyResolved()
		{
			var result = MarkupParser.Parse("[bold][italic][underline][dim][red]x[/][/][/][/][/]", Fg, Bg);
			Assert.Single(result);
			var expected = TextDecoration.Bold | TextDecoration.Italic |
						   TextDecoration.Underline | TextDecoration.Dim;
			Assert.True(result[0].Decorations.HasFlag(expected));
			Assert.Equal(Color.Red, result[0].Foreground);
		}

		[Fact]
		public void Parse_CloseTagOnEmptyStack_SafeNoOp()
		{
			var result = MarkupParser.Parse("[/]text", Fg, Bg);
			Assert.Equal("text", CellString(result));
			Assert.All(result, c => Assert.Equal(Fg, c.Foreground));
		}

		#endregion

		#region Invalid/Malformed

		[Fact]
		public void Parse_OpenBracketAtEnd_EmitsLiteral()
		{
			var result = MarkupParser.Parse("text[", Fg, Bg);
			Assert.Equal("text[", CellString(result));
		}

		[Fact]
		public void Parse_EmptyTag_EmitsLiteralBrackets()
		{
			var result = MarkupParser.Parse("[]", Fg, Bg);
			Assert.Equal("[]", CellString(result));
		}

		[Fact]
		public void Parse_UnknownTag_EmittedAsLiteral()
		{
			var result = MarkupParser.Parse("[unknownthing]text[/]", Fg, Bg);
			// Unknown tag emits as literal: [unknownthing]
			// Then "text" as plain, then [/] closes nothing (empty stack)
			Assert.Contains('[', CellString(result));
			Assert.Contains("unknownthing", CellString(result));
		}

		[Fact]
		public void Parse_CloseWithNothingOpen_SilentlyIgnored()
		{
			var result = MarkupParser.Parse("a[/]b", Fg, Bg);
			Assert.Equal("ab", CellString(result));
		}

		#endregion

		#region Color Formats in Tags

		[Fact]
		public void Parse_NamedColor_Red()
		{
			var result = MarkupParser.Parse("[red]x[/]", Fg, Bg);
			Assert.Equal(Color.Red, result[0].Foreground);
		}

		[Fact]
		public void Parse_NamedColor_SteelBlue()
		{
			var result = MarkupParser.Parse("[steelblue]x[/]", Fg, Bg);
			Assert.Equal(Color.SteelBlue, result[0].Foreground);
		}

		[Fact]
		public void Parse_NamedColor_Grey50()
		{
			var result = MarkupParser.Parse("[grey50]x[/]", Fg, Bg);
			Assert.Equal(Color.Grey50, result[0].Foreground);
		}

		[Fact]
		public void Parse_HexColor_6Digit()
		{
			var result = MarkupParser.Parse("[#FF0000]x[/]", Fg, Bg);
			Assert.Equal(new Color(255, 0, 0), result[0].Foreground);
		}

		[Fact]
		public void Parse_HexColor_3Digit()
		{
			var result = MarkupParser.Parse("[#F00]x[/]", Fg, Bg);
			Assert.Equal(new Color(255, 0, 0), result[0].Foreground);
		}

		[Fact]
		public void Parse_HexColor_Lowercase()
		{
			var result = MarkupParser.Parse("[#ff00ff]x[/]", Fg, Bg);
			Assert.Equal(new Color(255, 0, 255), result[0].Foreground);
		}

		[Fact]
		public void Parse_RgbColor()
		{
			var result = MarkupParser.Parse("[rgb(255,0,0)]x[/]", Fg, Bg);
			Assert.Equal(new Color(255, 0, 0), result[0].Foreground);
		}

		[Fact]
		public void Parse_RgbaColor_FloatAlpha()
		{
			// Issue #56: rgba(...) with a 0..1 float alpha (the form Color.ToMarkup emits) must parse, not
			// render as literal text. 0.5 → byte 128 (rounded).
			var result = MarkupParser.Parse("[rgba(255,0,0,0.5)]x[/]", Fg, Bg);
			Assert.Equal(new Color(255, 0, 0, 128), result[0].Foreground);
		}

		/// <summary>
		/// The rgba round-trip must hold under a comma-decimal culture, not merely on an en-US machine.
		/// </summary>
		/// <remarks>
		/// <c>Color.ToMarkup()</c> formatted the alpha with the CURRENT culture, so on el-GR/de-DE it
		/// emitted <c>rgba(10,150,200,0,5)</c> — five comma-separated fields. The parser rejected that
		/// and the text silently fell back to the default foreground, breaking every semi-transparent
		/// colour for comma-decimal users. Found by running the suite on a Greek-locale Windows box;
		/// the existing round-trip test above cannot catch it because CI runs invariant/en-US.
		/// </remarks>
		[Theory]
		[InlineData("el-GR")]
		[InlineData("de-DE")]
		[InlineData("fr-FR")]
		[InlineData("en-US")]
		[InlineData("")]
		public void ToMarkup_RgbaRoundTrips_UnderCommaDecimalCultures(string cultureName)
		{
			var previous = CultureInfo.CurrentCulture;
			try
			{
				CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

				var original = new Color(10, 150, 200, 128);
				string markup = original.ToMarkup();

				// The wire form is culture-independent: exactly four fields, decimal point not comma.
				Assert.StartsWith("rgba(", markup);
				Assert.Equal(4, markup[5..^1].Split(',').Length);

				var parsed = MarkupParser.Parse($"[{markup}]x[/]", Fg, Bg)[0].Foreground;
				Assert.Equal(original.R, parsed.R);
				Assert.Equal(original.G, parsed.G);
				Assert.Equal(original.B, parsed.B);
				Assert.InRange(parsed.A, original.A - 1, original.A + 1);
			}
			finally
			{
				CultureInfo.CurrentCulture = previous;
			}
		}

		[Fact]
		public void Parse_RgbaColor_RoundTripsFromToMarkup()
		{
			// The exact #56 repro shape: a non-opaque color's ToMarkup() embedded in a tag must parse back to
			// (approximately) the same color. ToMarkup emits "rgba(r,g,b,a)" with a as A/255 rounded to 2dp,
			// so the alpha round-trips within 1 byte.
			var original = new Color(10, 150, 200, 128);
			var markup = $"[{original.ToMarkup()}]x[/]";
			var result = MarkupParser.Parse(markup, Fg, Bg);
			var parsed = result[0].Foreground;
			Assert.Equal(original.R, parsed.R);
			Assert.Equal(original.G, parsed.G);
			Assert.Equal(original.B, parsed.B);
			Assert.InRange(parsed.A, original.A - 1, original.A + 1);
		}

		[Fact]
		public void Parse_RgbaColor_FullyOpaqueAlpha()
		{
			var result = MarkupParser.Parse("[rgba(0,128,255,1)]x[/]", Fg, Bg);
			Assert.Equal(new Color(0, 128, 255, 255), result[0].Foreground);
		}

		[Fact]
		public void Parse_InvalidRgba_EmittedAsLiteral()
		{
			// Out-of-range channel → byte.TryParse fails → unrecognized → literal text (no throw).
			var result = MarkupParser.Parse("[rgba(999,0,0,0.5)]x[/]", Fg, Bg);
			Assert.Contains("rgba", CellString(result));
		}

		[Fact]
		public void Parse_OnKeyword_SetsBackgroundOnly()
		{
			var result = MarkupParser.Parse("[on blue]x[/]", Fg, Bg);
			Assert.Equal(Fg, result[0].Foreground);
			Assert.Equal(Color.Blue, result[0].Background);
		}

		[Fact]
		public void Parse_InvalidRgb_EmittedAsLiteral()
		{
			var result = MarkupParser.Parse("[rgb(999,0,0)]x[/]", Fg, Bg);
			// byte.TryParse fails for 999, so tag is invalid → literal
			Assert.Contains("rgb", CellString(result));
		}

		[Fact]
		public void Parse_InvalidHex_EmittedAsLiteral()
		{
			var result = MarkupParser.Parse("[#GGG]x[/]", Fg, Bg);
			Assert.Contains("#GGG", CellString(result));
		}

		#endregion

		#region Decorations

		[Theory]
		[InlineData("bold", TextDecoration.Bold)]
		[InlineData("italic", TextDecoration.Italic)]
		[InlineData("underline", TextDecoration.Underline)]
		[InlineData("dim", TextDecoration.Dim)]
		[InlineData("strikethrough", TextDecoration.Strikethrough)]
		[InlineData("strike", TextDecoration.Strikethrough)]
		[InlineData("invert", TextDecoration.Invert)]
		[InlineData("reverse", TextDecoration.Invert)]
		[InlineData("blink", TextDecoration.Blink)]
		[InlineData("slowblink", TextDecoration.Blink)]
		[InlineData("rapidblink", TextDecoration.Blink)]
		public void Parse_Decoration_MapsCorrectly(string tag, TextDecoration expected)
		{
			var result = MarkupParser.Parse($"[{tag}]x[/]", Fg, Bg);
			Assert.Equal(expected, result[0].Decorations);
		}

		[Fact]
		public void Parse_CombinedDecorations_BoldItalic()
		{
			var result = MarkupParser.Parse("[bold italic]x[/]", Fg, Bg);
			Assert.Equal(TextDecoration.Bold | TextDecoration.Italic, result[0].Decorations);
		}

		[Theory]
		[InlineData("BOLD")]
		[InlineData("Bold")]
		[InlineData("bOlD")]
		public void Parse_CaseInsensitiveDecorations(string tag)
		{
			var result = MarkupParser.Parse($"[{tag}]x[/]", Fg, Bg);
			Assert.Equal(TextDecoration.Bold, result[0].Decorations);
		}

		[Fact]
		public void Parse_DecorationWithColor_OrderInvariant()
		{
			var result1 = MarkupParser.Parse("[bold red]x[/]", Fg, Bg);
			var result2 = MarkupParser.Parse("[red bold]x[/]", Fg, Bg);
			Assert.Equal(result1[0].Foreground, result2[0].Foreground);
			Assert.Equal(result1[0].Decorations, result2[0].Decorations);
		}

		#endregion

		#region Style Stack

		[Fact]
		public void Parse_CloseTag_RestoresPreviousStyle()
		{
			var result = MarkupParser.Parse("[red]a[blue]b[/]c[/]d", Fg, Bg);
			Assert.Equal("abcd", CellString(result));
			Assert.Equal(Color.Red, result[0].Foreground);   // a
			Assert.Equal(Color.Blue, result[1].Foreground);  // b
			Assert.Equal(Color.Red, result[2].Foreground);   // c (restored to red)
			Assert.Equal(Fg, result[3].Foreground);          // d (restored to default)
		}

		[Fact]
		public void Parse_DecorationsAccumulateAcrossNesting()
		{
			var result = MarkupParser.Parse("[bold][italic]x[/][/]", Fg, Bg);
			var expected = TextDecoration.Bold | TextDecoration.Italic;
			Assert.Equal(expected, result[0].Decorations);
		}

		[Fact]
		public void Parse_BoldDimNested_BoldStillActiveAfterDimCloses()
		{
			var result = MarkupParser.Parse("[bold]a[dim]b[/]c[/]", Fg, Bg);
			Assert.Equal("abc", CellString(result));
			Assert.Equal(TextDecoration.Bold, result[0].Decorations);
			Assert.Equal(TextDecoration.Bold | TextDecoration.Dim, result[1].Decorations);
			Assert.Equal(TextDecoration.Bold, result[2].Decorations);
		}

		#endregion

		#region Unicode

		[Fact]
		public void Parse_PlainTextWithEmoji_CellsContainEmoji()
		{
			var result = MarkupParser.Parse("hi!", Fg, Bg);
			Assert.Equal(3, result.Count);
		}

		[Fact]
		public void Parse_TagsAroundUnicode_StyleApplied()
		{
			var result = MarkupParser.Parse("[red]abc[/]", Fg, Bg);
			Assert.Equal("abc", CellString(result));
			Assert.All(result, c => Assert.Equal(Color.Red, c.Foreground));
		}

		#endregion
	}
}
