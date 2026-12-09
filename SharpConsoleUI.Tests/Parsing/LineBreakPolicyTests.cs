// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using SharpConsoleUI;
using SharpConsoleUI.Parsing;
using Xunit;

namespace SharpConsoleUI.Tests.Parsing;

/// <summary>
/// <see cref="MarkupParser.LineBreakPolicy"/> is process-wide, so a test that installs one must not run
/// beside another that wraps text.
/// </summary>
[CollectionDefinition("LineBreakPolicy", DisableParallelization = true)]
public class LineBreakPolicyCollection { }

[Collection("LineBreakPolicy")]
public class LineBreakPolicyTests
{
	private const string Line = "=<Exploration Club>= Shinobu Murasame says, \"Mayhaps you will finally be on time.\"";

	private static List<string> Wrap(string s, int width)
	{
		var rows = MarkupParser.ParseLines(s, width, Color.White, Color.Black, out _);
		return rows.Select(r => string.Concat(
			r.Where(c => !c.IsWideContinuation).Select(c => c.Character.ToString()))).ToList();
	}

	private static List<string> WrapWith(ILineBreakPolicy? policy, string s, int width)
	{
		var before = MarkupParser.LineBreakPolicy;
		MarkupParser.LineBreakPolicy = policy!;
		try { return Wrap(s, width); }
		finally { MarkupParser.LineBreakPolicy = before; }
	}

	[Fact]
	public void TheDefaultIsTheRulesWrappingHasAlwaysUsed()
	{
		Assert.Same(UnicodeLineBreakPolicy.Default, MarkupParser.LineBreakPolicy);
		// Unchanged by default, including the break between a period and a closing quote.
		Assert.Equal("\"", Wrap(Line, 81)[^1]);
	}

	[Fact]
	public void SettingNullRestoresTheDefault()
	{
		Assert.Equal("\"", WrapWith(null, Line, 81)[^1]);
	}

	[Fact]
	public void TheWhitespacePolicyMovesAWholeWord()
	{
		var rows = WrapWith(WhitespaceLineBreakPolicy.Default, Line, 81);
		Assert.Equal(2, rows.Count);
		Assert.Equal("time.\"", rows[1]);
	}

	[Fact]
	public void TheWhitespacePolicyPrefersSpacesToTheDefaultsOtherBreaks()
	{
		const string s = "a well-known phrase";
		Assert.Equal(new[] { "a well-", "known", "phrase" }, Wrap(s, 10));
		Assert.Equal(new[] { "a", "well-known", "phrase" }, WrapWith(WhitespaceLineBreakPolicy.Default, s, 10));
	}

	[Fact]
	public void AWordWiderThanTheRowBreaksAtTheFallbacksBreaks()
	{
		Assert.Equal(new[] { "see", "http://x.", "example/a/b/c", "now" },
			WrapWith(WhitespaceLineBreakPolicy.Default, "see http://x.example/a/b/c now", 14));
	}

	[Fact]
	public void ARowWithNoSpaceTakesTheFallbacksBreaks()
	{
		// No space anywhere: the default's break after the hyphen, not a cut at the width.
		Assert.Equal(new[] { "state-of-", "the-art" },
			WrapWith(WhitespaceLineBreakPolicy.Default, "state-of-the-art", 10));
		// A CJK run still breaks between characters.
		Assert.Equal(new[] { "基本基本", "基本" },
			WrapWith(WhitespaceLineBreakPolicy.Default, "基本基本基本", 8));
	}

	[Fact]
	public void WithNoFallbackARowWithNoSpaceIsCutAtTheWidth()
	{
		Assert.Equal(new[] { "state-of-t", "he-art" },
			WrapWith(new WhitespaceLineBreakPolicy(null), "state-of-the-art", 10));
	}

	[Fact]
	public void AnInjectedPolicyDecidesEveryBreakButSpaces()
	{
		var seen = new List<(char before, char after)>();
		var policy = new RecordingPolicy(seen, allow: c => c.Before.Value == '-');

		var rows = WrapWith(policy, "well-known x.y", 8);

		Assert.Equal(new[] { "well-", "known", "x.y" }, rows);
		Assert.Contains(('-', 'k'), seen);
		Assert.DoesNotContain(seen, p => p.before == ' ' || p.after == ' ');
	}

	[Fact]
	public void APolicyCanDeriveFromTheDefaultAndChangeOneRule()
	{
		// Never break after a hyphen; everything else as the default says.
		var rows = WrapWith(new NoHyphenBreaks(), "a state-of-the-art plan", 12);
		Assert.Equal(new[] { "a", "state-of-the", "-art plan" }, rows);
	}

	[Fact]
	public void TheCandidateReadsAroundTheBreak()
	{
		string? context = null;
		var policy = new RecordingPolicy(new(), allow: c =>
		{
			if (c.After.Value == '"')
				context = $"{c.RuneAt(-2)}{c.Before}|{c.After}{c.RuneAt(1)?.ToString() ?? "<end>"} @{c.Index}/{c.Length} row {c.RowStart}";
			return false;
		});

		WrapWith(policy, "on time.\"", 8);

		Assert.Equal("e.|\"<end> @8/9 row 0", context);
	}

	private sealed class RecordingPolicy : ILineBreakPolicy
	{
		private readonly List<(char, char)> _seen;
		private readonly Func<LineBreakCandidate, bool> _allow;

		public RecordingPolicy(List<(char, char)> seen, Func<LineBreakCandidate, bool> allow)
		{
			_seen = seen;
			_allow = allow;
		}

		public LineBreakOpportunity OpportunityBefore(in LineBreakCandidate candidate)
		{
			_seen.Add(((char)candidate.Before.Value, (char)candidate.After.Value));
			return _allow(candidate) ? LineBreakOpportunity.Allowed : LineBreakOpportunity.None;
		}
	}

	private sealed class NoHyphenBreaks : UnicodeLineBreakPolicy
	{
		public override LineBreakOpportunity OpportunityBefore(in LineBreakCandidate candidate)
			=> candidate.Before.Value == '-' ? LineBreakOpportunity.None : base.OpportunityBefore(candidate);
	}
}
