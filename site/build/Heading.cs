// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using Markdig.Helpers;

namespace SharpConsoleUI.SiteBuild;

/// <summary>
/// The id Markdig gives a heading, worked out from the heading's text.
/// </summary>
/// <remarks>
/// <para>
/// A second implementation of someone else's slug rules is a thing that can
/// drift, so this exists only because the alternative is worse: the link has
/// to be written on the showcase page, which never parses the rendered
/// EXAMPLES.html and so cannot read the id out of it.
/// </para>
/// <para>
/// Markdig's own function for GitHub's naming, which is what the pipeline is
/// set to use: lower case, punctuation dropped, each space a dash. So a link
/// to a heading works on GitHub and on the site.
/// </para>
/// </remarks>
internal static class Heading
{
	/// <summary>The anchor for a heading's text.</summary>
	internal static string Slug(string text) => LinkHelper.UrilizeAsGfm(text);
}
