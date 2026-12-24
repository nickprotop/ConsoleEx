// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using ScHost.Models;
using Spectre.Console;

namespace ScHost.Packaging;

/// <summary>
/// Generates a simple SVG icon from the app title if no custom icon is provided.
/// </summary>
public static class IconGenerator
{
	private static string GeneratedName(SchostConfig config) => $"{config.AssemblyName ?? "App"}.svg";

	private static string IconSource(SchostConfig config) =>
		Path.GetFullPath(config.Icon!, Path.GetDirectoryName(config.CsprojPath) ?? Directory.GetCurrentDirectory());

	/// <summary>The name the icon has in the package.</summary>
	internal static string IconFileName(SchostConfig config) =>
		!string.IsNullOrEmpty(config.Icon) && File.Exists(IconSource(config)) ? Path.GetFileName(config.Icon) : GeneratedName(config);

	/// <summary>
	/// Copies the custom icon or generates an SVG icon in the output directory.
	/// Returns the path to the icon file.
	/// </summary>
	public static string? GenerateIcon(SchostConfig config, string outputDir)
	{
		if (!string.IsNullOrEmpty(config.Icon))
		{
			var iconSource = IconSource(config);

			if (File.Exists(iconSource))
			{
				var iconDest = Path.Combine(outputDir, Path.GetFileName(iconSource));
				File.Copy(iconSource, iconDest, overwrite: true);
				return iconDest;
			}

			AnsiConsole.MarkupLineInterpolated($"[yellow]Warning:[/] Icon file not found: {config.Icon}");
		}

		// Generate SVG with title initial
		var title = config.GetEffectiveTitle();
		var initial = title.Length > 0 ? char.ToUpperInvariant(title[0]).ToString() : "A";

		var svg = $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64">
              <rect width="64" height="64" rx="12" fill="#00b4d8"/>
              <text x="32" y="44" font-family="sans-serif" font-size="36"
                    font-weight="bold" fill="white" text-anchor="middle">{System.Security.SecurityElement.Escape(initial)}</text>
            </svg>
            """;

		var svgPath = Path.Combine(outputDir, GeneratedName(config));
		File.WriteAllText(svgPath, svg);
		return svgPath;
	}
}
