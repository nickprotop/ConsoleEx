// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Configuration;

/// <summary>
/// How the tooltips of the whole application behave. A control chooses its own text, side and colors.
/// </summary>
/// <param name="Enabled">Whether tooltips show at all.</param>
/// <param name="Delay">How long the mouse rests on a control before its tooltip shows, in milliseconds.</param>
/// <param name="MaxWidth">The most columns a tooltip takes, its edges included. Longer text wraps.</param>
/// <param name="ShowAccentBar">
/// Whether a bar in the color of the role runs down the left edge. Without it the role colors the whole tooltip.
/// <see cref="BaseControl.TooltipAccentBar"/> decides for one control.
/// </param>
/// <example>
/// It can be changed while the application runs:
/// <code>system.Options = system.Options with { Tooltips = new TooltipOptions(Delay: 800) };</code>
/// </example>
public sealed record TooltipOptions(
	bool Enabled = true,
	int Delay = ControlDefaults.TooltipDelayMs,
	int MaxWidth = ControlDefaults.TooltipMaxWidth,
	bool ShowAccentBar = true)
{
	internal static readonly TooltipOptions Default = new();
}
