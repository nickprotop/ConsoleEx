// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using BenchmarkDotNet.Attributes;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Parsing;

namespace SharpConsoleUI.Benchmarks;

/// <summary>
/// The width cache that the table, the tree and the list measure through, against measuring directly.
/// </summary>
/// <remarks>
/// A cache has to earn its place on both sides: a text it knows must be far cheaper than measuring, and a
/// new one must cost little more. Until 2.16.3 a new text cost many times what measuring it did.
/// </remarks>
[MemoryDiagnoser]
public class TextMeasurementCacheBenchmarks
{
	private const int Texts = 50_000;

	private readonly string[] _texts = Enumerable.Range(0, Texts).Select(i => $"[green]item {i}[/]").ToArray();
	private readonly TextMeasurementCache _cache = new(MarkupParser.StripLength);
	private int _next;

	/// <summary>No cache at all.</summary>
	[Benchmark(Baseline = true)]
	public int MeasureDirectly() => MarkupParser.StripLength(Next(Texts));

	/// <summary>More texts than the cache holds, so each one is new to it.</summary>
	[Benchmark]
	public int NewText() => _cache.GetCachedLength(Next(Texts));

	/// <summary>A screenful asked for again and again.</summary>
	[Benchmark]
	public int KnownText() => _cache.GetCachedLength(Next(40));

	private string Next(int among)
	{
		_next = _next + 1 >= among ? 0 : _next + 1;
		return _texts[_next];
	}
}
