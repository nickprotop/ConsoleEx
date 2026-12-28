// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using System.Text.RegularExpressions;

namespace SharpConsoleUI.SiteBuild;

/// <summary>
/// Writes <c>llms.txt</c>: the documentation as a list an AI assistant can read whole, and pick pages from.
/// </summary>
/// <remarks>
/// The format is https://llmstxt.org. It comes from <see cref="Nav"/>, like the site's own menu, so the two cannot
/// disagree. The links go to the markdown rather than to the rendered pages, which cost an assistant several times
/// as much to read.
/// </remarks>
internal static class Llms
{
	private const string Raw = "https://raw.githubusercontent.com/nickprotop/ConsoleEx/master/";

	internal static string Render(string root)
	{
		var text = new StringBuilder();

		text.Append("""
			# SharpConsoleUI

			> A .NET library (NuGet package `SharpConsoleUI`, .NET 8 or later) for terminal applications: full-screen or with overlapping windows, with data grids, trees, forms, charts, an editor and an embedded terminal. An application can also run without a terminal, be driven by a script and have its screen read, so an assistant can check its own work.

			To write code, start with the skill: it has the rules, working examples and how to see the running application. For a new project, `dotnet new install SharpConsoleUI.Templates` and `dotnet new tui-app`.


			""".ReplaceLineEndings("\n"));

		text.Append("## Skill\n\n");
		Line("skills/sharpconsoleui/SKILL.md", "Skill", "Start here: rules, workflow and a first application.");

		foreach (string file in Files("skills/sharpconsoleui/references"))
			Line(file, Heading(file), null);

		foreach (var group in Nav.Groups)
		{
			text.Append($"\n## {group.Name}\n\n");

			foreach (var page in group.Pages)
				Line(page.Source ?? $"docs/{page.File}", page.Title, page.Blurb);
		}

		text.Append("\n## Each control\n\n");

		foreach (string file in Files("docs/controls"))
			Line(file, Heading(file), null);

		return text.ToString();

		void Line(string file, string title, string? about) =>
			text.Append($"- [{title}]({Raw}{file}){(about == null ? "" : ": " + about)}\n");

		IEnumerable<string> Files(string folder) => Directory
			.EnumerateFiles(Path.Combine(root, folder), "*.md")
			.Select(path => $"{folder}/{Path.GetFileName(path)}")
			.Order(StringComparer.Ordinal);

		string Heading(string file) =>
			Regex.Match(File.ReadAllText(Path.Combine(root, file)), @"^# (.+)$", RegexOptions.Multiline).Groups[1].Value.Trim();
	}
}
