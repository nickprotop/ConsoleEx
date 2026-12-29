// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Text;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using SharpConsoleUI.SiteBuild;

// Builds the website into _site/. Run from the repository root, or pass it:
//
//     dotnet run --project site/build -- [repo-root] [output]
//
// The markdown under docs/ is INPUT and is never written to: it stays readable
// on GitHub, and every link that works there keeps working here.

string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
string outDir = args.Length > 1 ? args[1] : Path.Combine(root, "_site");

if (!Directory.Exists(Path.Combine(root, "docs")))
{
	Console.Error.WriteLine($"no docs/ under '{root}'. Run from the repository root.");
	return 1;
}

var pipeline = new MarkdownPipelineBuilder()
	// The same names GitHub gives headings, so a link to one works in both places.
	// Before the advanced extensions, which otherwise add their own naming.
	.UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
	.UseAdvancedExtensions()
	.UsePipeTables()
	.UseAutoLinks()
	.Build();

if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
Directory.CreateDirectory(outDir);

int pages = 0;
var sitemap = new List<(string Path, string? Source)>();

// ── Assets ───────────────────────────────────────────────────────────────

Copy(Path.Combine(root, "site", "styles"), Path.Combine(outDir, "styles"));
Copy(Path.Combine(root, "docs", "images"), Path.Combine(outDir, "images"));

// The API reference keeps its own template and its own URL. DocFX builds it
// before this runs; when it has not, the site is still complete apart from
// the API links, which is the right failure for a local preview.
string docfx = Path.Combine(root, "docs", "docfx", "_site");

if (Directory.Exists(docfx))
{
	Copy(docfx, Path.Combine(outDir, "api"));
}
else
{
	Console.WriteLine("  note: docs/docfx/_site not found - API reference not included.");
}

// ── Rendered documentation ───────────────────────────────────────────────

var placed = Nav.Placed();
var rendered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

foreach (var group in Nav.Groups)
{
	foreach (var page in group.Pages)
	{
		RenderDoc(page.File, page.Title, page.Source);
		rendered.Add(page.File);
	}
}

// Everything else under docs/, so a guide is never invisible because nobody
// placed it. Control pages and tutorials come along the same way.
foreach (string md in Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories))
{
	string rel = Path.GetRelativePath(Path.Combine(root, "docs"), md).Replace('\\', '/');

	// Internal working notes are gitignored, but a local build would still
	// find them. They are not part of the site.
	if (rel.StartsWith("superpowers/", StringComparison.OrdinalIgnoreCase)) continue;

	// DocFX's own source. It builds this into _site/api/ itself, with its own
	// template and its own relative links; rendering it a second time here
	// produced a duplicate page whose api/*.html links resolved against the
	// wrong directory - every broken link on the site came from this one file.
	if (rel.StartsWith("docfx/", StringComparison.OrdinalIgnoreCase)) continue;
	if (rendered.Contains(rel)) continue;

	RenderDoc(rel, TitleFrom(md, rel));
	rendered.Add(rel);
}

// ── Hand-written pages ───────────────────────────────────────────────────

const string HomeDescription = "Cross-platform terminal applications (TUI) in C#, for Linux, macOS and Windows: 47 controls, mouse, "
	+ "animation, and windows that overlap. Also over SSH.";

Write("index.html", Shell.Render(
	"SharpConsoleUI: terminal UI framework for .NET and C#",
	HomeDescription,
	Pages.Home(root), active: null, depth: 0, "index.html",
	Seo.GoogleVerification + "\n" + Seo.Home(HomeDescription)), "site/build/Pages.cs");

Write("controls.html", Shell.Render(
	"47 terminal UI controls for .NET",
	"Tables, trees, forms, charts, a code editor, menus, a pixel canvas, video and an embedded terminal: all the "
	+ "controls of SharpConsoleUI, with a page each.",
	Pages.Controls(root), active: "controls", depth: 0, "controls.html"), "docs/CONTROLS.md");

Write("showcase.html", Shell.Render(
	"Terminal applications built in C#",
	"Real applications that run in a terminal: a .NET IDE, a file manager, an email client, system and GPU monitors, "
	+ "a desktop, and an AI coding agent.",
	Pages.Showcase(root), active: "showcase", depth: 0, "showcase.html"), "docs/EXAMPLES.md");

// Shown for an address that does not exist.
File.WriteAllText(Path.Combine(outDir, "404.html"), Shell.Render(
	"Page not found",
	"This page does not exist.",
	"<div class=\"container page\"><div class=\"page-head\"><span class=\"eyebrow\">404</span>"
	+ "<h1>There is nothing here</h1><p>The page may have moved. Try the <a href=\"docs/index.html\">documentation</a>, "
	+ "the <a href=\"controls.html\">controls</a> or the <a href=\"index.html\">front page</a>.</p></div></div>",
	active: null, depth: 0, path: null));

// The index gets the same sidebar as the pages it lists. Without it, the one
// page whose whole job is to show the shape of the documentation was also the
// one page that did not show it, and arriving here lost the map.
Write("docs/index.html", Shell.Render(
	"Documentation",
	"Guides, references and tutorials for SharpConsoleUI: windows, layout, controls, themes, threading, testing without "
	+ "a terminal, and the debugger.",
	"<div class=\"container page\"><div class=\"doc-layout\">"
	+ Pages.Sidebar("index.md", 1, root)
	+ "<article class=\"prose\">" + Pages.DocsIndex(root, placed, rendered) + "</article>"
	+ "</div></div>",
	active: "docs", depth: 1, "docs/index.html", Seo.Breadcrumbs(("Home", "index.html"), ("Documentation", "docs/index.html"))),
	"site/build/Nav.cs");

// The same map, for an assistant: one line a page, linking to the markdown.
File.WriteAllText(Path.Combine(outDir, "llms.txt"), Llms.Render(root));

if (File.Exists(Path.Combine(outDir, "api", "index.html"))) sitemap.Add(("api/index.html", null));
File.WriteAllText(Path.Combine(outDir, "sitemap.xml"), Seo.Sitemap(sitemap, root));

Console.WriteLine($"built {pages} pages into {outDir}");
return 0;

// ── Helpers ──────────────────────────────────────────────────────────────

/// <summary>Renders one markdown file as a documentation page.</summary>
/// <param name="rel">Where the page goes under docs/, and what links resolve against.</param>
/// <param name="title">Its title.</param>
/// <param name="from">
/// Where to read it, relative to the repository, when that is not
/// <c>docs/{rel}</c>. A tool's README stays in the tool's folder - it is what
/// the repository shows and what NuGet packs - and is rendered here so the
/// site has it too, rather than being copied into docs/ and left to drift.
/// </param>
void RenderDoc(string rel, string title, string? from = null)
{
	string src = from != null ? Path.Combine(root, from) : Path.Combine(root, "docs", rel);
	if (!File.Exists(src)) { Console.Error.WriteLine($"  missing: {from ?? "docs/" + rel}"); return; }

	string md = File.ReadAllText(src);
	string html = Markdown.ToHtml(md, pipeline);

	// Depth of the OUTPUT page, which decides how far back ../ has to go.
	string outRel = "docs/" + Path.ChangeExtension(rel, ".html");
	int depth = outRel.Count(c => c == '/');

	// Relative links in a README were written against the tool's folder, so
	// they resolve against it: expressed relative to docs/, which is the space
	// the rewriter works in, that is "../tools/cxdbg" for tools/cxdbg.
	string? sourceDir = from == null
		? null
		: Links.Normalize("../" + (Path.GetDirectoryName(from)?.Replace('\\', '/') ?? ""));

	html = Links.Rewrite(html, rel, depth, sourceDir);

	html = Callouts.Apply(html);

	html = Shots.Frame(html);

	// Each table gets a scroll container of its own, so one genuinely wide
	// table can scroll without every table being laid out as a block.
	html = html.Replace("<table>", "<div class=\"table-scroll\"><table>", StringComparison.Ordinal)
		.Replace("</table>", "</table></div>", StringComparison.Ordinal);

	// Built before the anchors go in, so the heading text in the list is the
	// heading's words rather than its words plus a hash.
	string toc = Toc.Render(html);

	html = Toc.Anchor(html);

	string body =
		"<div class=\"container page\"><div class=\"doc-layout"
		+ (toc.Length > 0 ? " has-toc" : "") + "\">"
		+ Pages.Sidebar(rel, depth, root)
		+ "<article class=\"prose\">" + html + "</article>"
		+ toc
		+ "</div></div>";

	// "TableControl" alone says little in a list of search results.
	bool control = rel.StartsWith("controls/", StringComparison.Ordinal);
	string found = control ? $"{title} for .NET terminal apps" : title;
	string crumbs = control
		? Seo.Breadcrumbs(("Home", "index.html"), ("Controls", "controls.html"), (title, outRel))
		: Seo.Breadcrumbs(("Home", "index.html"), ("Documentation", "docs/index.html"), (title, outRel));

	Write(outRel, Shell.Render(found, Seo.Description(md, title), body, "docs", depth, outRel, crumbs), from ?? "docs/" + rel);
}

void Write(string rel, string html, string? source)
{
	sitemap.Add((rel, source));
	string path = Path.Combine(outDir, rel.Replace('/', Path.DirectorySeparatorChar));
	Directory.CreateDirectory(Path.GetDirectoryName(path)!);
	File.WriteAllText(path, html);
	pages++;
}

static void Copy(string from, string to)
{
	if (!Directory.Exists(from)) return;

	foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
	{
		string dest = Path.Combine(to, Path.GetRelativePath(from, file));
		Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
		File.Copy(file, dest, overwrite: true);
	}
}

/// <summary>A page's title: its first heading, or its filename.</summary>
static string TitleFrom(string path, string rel)
{
	foreach (string line in File.ReadLines(path))
	{
		if (line.StartsWith("# ", StringComparison.Ordinal)) return line[2..].Trim();
	}

	return Path.GetFileNameWithoutExtension(rel).Replace('_', ' ').Replace('-', ' ');
}
