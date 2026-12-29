// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SharpConsoleUI.SiteBuild;

/// <summary>What search engines read: addresses, the sitemap, descriptions and structured data.</summary>
internal static class Seo
{
	/// <summary>Where the site lives.</summary>
	internal const string BaseUrl = "https://nickprotop.github.io/ConsoleEx";

	private const string Repository = "https://github.com/nickprotop/ConsoleEx";
	private const string VideoId = "DXEQlOmgL84";

	/// <summary>Shows Google that the site is ours. Search Console looks for it again from time to time, so it stays.</summary>
	internal const string GoogleVerification =
		"<meta name=\"google-site-verification\" content=\"6rFc-94ydYXZKN02tN1q6qLD5Jfyv_6xCjeFU5UL7jQ\">";

	/// <summary>Search results show about this many characters of a description.</summary>
	private const int MaxDescription = 160;

	/// <summary>A lead-in such as "What you'll build:" is no longer than this.</summary>
	private const int MaxLeadIn = 32;

	/// <summary>The one address of a page. A folder's index.html is the folder.</summary>
	internal static string Address(string path) =>
		BaseUrl + "/" + (path == "index.html" || path.EndsWith("/index.html", StringComparison.Ordinal)
			? path[..^"index.html".Length]
			: path);

	#region Sitemap

	/// <summary>Every page, with the day its source last changed.</summary>
	/// <param name="pages">The path of each page, and the file it was made from when there is one.</param>
	/// <param name="root">The repository.</param>
	internal static string Sitemap(IEnumerable<(string Path, string? Source)> pages, string root)
	{
		var changed = LastChanges(root);
		var sb = new StringBuilder();
		sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
		sb.AppendLine("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
		foreach (var (path, source) in pages.OrderBy(p => p.Path, StringComparer.Ordinal))
		{
			sb.Append("  <url><loc>").Append(Shell.Esc(Address(path))).Append("</loc>");
			if (source != null && changed.TryGetValue(source, out string? day))
				sb.Append("<lastmod>").Append(day).Append("</lastmod>");
			sb.AppendLine("</url>");
		}
		sb.AppendLine("</urlset>");
		return sb.ToString();
	}

	/// <summary>
	/// The day of the last commit of each file. Empty without the full history, because a shallow clone
	/// answers with the day of its only commit for every file, and a wrong date is worse than none.
	/// </summary>
	private static Dictionary<string, string> LastChanges(string root)
	{
		var changed = new Dictionary<string, string>(StringComparer.Ordinal);
		if (Git(root, "rev-parse --is-shallow-repository").Trim() != "false")
		{
			Console.WriteLine("  note: no full git history - the sitemap has no dates.");
			return changed;
		}

		string day = "";
		foreach (string line in Git(root, "-c core.quotePath=false log --format=@%cs --name-only -- docs tools site").Split('\n'))
		{
			if (line.StartsWith('@')) day = line[1..];
			else if (line.Length > 0) changed.TryAdd(line, day); // the newest commit comes first
		}
		return changed;
	}

	private static string Git(string root, string arguments)
	{
		try
		{
			using var git = Process.Start(new ProcessStartInfo("git", arguments)
			{
				WorkingDirectory = root,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			})!;
			git.ErrorDataReceived += (_, _) => { };
			git.BeginErrorReadLine();
			string output = git.StandardOutput.ReadToEnd();
			git.WaitForExit();
			return git.ExitCode == 0 ? output : "";
		}
		catch (System.ComponentModel.Win32Exception)
		{
			return ""; // no git here
		}
	}

	#endregion

	#region Descriptions

	/// <summary>The first paragraph of a page, cut to what a search result shows.</summary>
	internal static string Description(string markdown, string title)
	{
		var paragraph = new List<string>();
		bool code = false;
		foreach (string line in markdown.Split('\n'))
		{
			string text = line.Trim();
			if (text.StartsWith("```", StringComparison.Ordinal)) code = !code;
			bool prose = !code && text.Length > 0 && !"#![|>-<`".Contains(text[0]);
			// A paragraph may go on with a line that starts with a link or with code.
			if (prose || (!code && paragraph.Count > 0 && text.Length > 0 && !"#|>-".Contains(text[0])
				&& !text.StartsWith("```", StringComparison.Ordinal)))
				paragraph.Add(text);
			else if (paragraph.Count > 0)
				break;
		}

		if (paragraph.Count == 0) return $"{title}: a guide of SharpConsoleUI, the terminal UI framework for .NET.";

		string whole = string.Join(' ', paragraph);
		whole = Regex.Replace(whole, @"\[([^\]]+)\]\([^)]+\)", "$1");
		whole = whole.Replace("`", "").Replace("**", "").Replace("*", "");
		return Cut(whole);
	}

	/// <summary>Cuts at the end of a sentence, or else of a word.</summary>
	private static string Cut(string text)
	{
		string t = Regex.Replace(text, @"\s+", " ").Trim();

		// A lead-in labels what follows, so what follows is the description.
		int lead = t.IndexOf(": ", StringComparison.Ordinal);
		if (lead > 0 && lead < MaxLeadIn && lead + 2 < t.Length)
			t = char.ToUpperInvariant(t[lead + 2]) + t[(lead + 3)..];

		// "... two categories:" introduces a list that is not shown.
		if (t.EndsWith(':')) t = t[..^1] + ".";

		if (t.Length <= MaxDescription) return t;

		var ends = Regex.Matches(t[..MaxDescription], @"[.!?](?= )");
		if (ends.Count > 0 && ends[^1].Index > MaxDescription / 3) return t[..(ends[^1].Index + 1)];

		int space = t.LastIndexOf(' ', MaxDescription - 3);
		return t[..space].TrimEnd(',', ';', ':', '-', '\u2014', ' ') + "...";
	}

	#endregion

	#region Structured data

	/// <summary>The library and its video, for the front page.</summary>
	internal static string Home(string description) => Script(new Dictionary<string, object>
	{
		["@context"] = "https://schema.org",
		["@graph"] = new object[]
		{
			new Dictionary<string, object>
			{
				["@type"] = "WebSite",
				["name"] = "SharpConsoleUI",
				["alternateName"] = "ConsoleEx",
				["url"] = BaseUrl + "/"
			},
			new Dictionary<string, object>
			{
				["@type"] = "SoftwareSourceCode",
				["name"] = "SharpConsoleUI",
				["description"] = description,
				["url"] = BaseUrl + "/",
				["image"] = BaseUrl + "/images/social.png",
				["codeRepository"] = Repository,
				["programmingLanguage"] = "C#",
				["runtimePlatform"] = ".NET 8 or later, on Linux, macOS and Windows",
				["license"] = "https://opensource.org/license/mit",
				["sameAs"] = new[] { Repository, "https://www.nuget.org/packages/SharpConsoleUI" }
			},
			new Dictionary<string, object>
			{
				["@type"] = "VideoObject",
				["name"] = "SharpConsoleUI: applications in a terminal",
				["description"] = "Books, games, files, coding agents and a desktop, all in a terminal and all built with one .NET library.",
				["thumbnailUrl"] = $"https://i.ytimg.com/vi/{VideoId}/maxresdefault.jpg",
				["uploadDate"] = "2026-12-28T15:15:53-08:00",
				["duration"] = "PT1M4S",
				["embedUrl"] = $"https://www.youtube.com/embed/{VideoId}",
				["url"] = $"https://www.youtube.com/watch?v={VideoId}"
			}
		}
	});

	/// <summary>Where a page is, so a search result can show "Documentation > TableControl".</summary>
	internal static string Breadcrumbs(params (string Name, string Path)[] steps) => Script(new Dictionary<string, object>
	{
		["@context"] = "https://schema.org",
		["@type"] = "BreadcrumbList",
		["itemListElement"] = steps.Select((step, i) => new Dictionary<string, object>
		{
			["@type"] = "ListItem",
			["position"] = i + 1,
			["name"] = step.Name,
			["item"] = Address(step.Path)
		}).ToArray()
	});

	// The serializer writes "<" as an escape, so no text can end the script.
	private static string Script(object data) =>
		"<script type=\"application/ld+json\">" + JsonSerializer.Serialize(data) + "</script>";

	#endregion
}
