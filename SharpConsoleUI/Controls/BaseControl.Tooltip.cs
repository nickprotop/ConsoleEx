// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Core;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Controls
{
	public abstract partial class BaseControl
	{
		private string? _tooltip;
		private TooltipPlacement _tooltipPlacement;
		private bool? _tooltipAccentBar;
		private ColorRole _tooltipColorRole;
		private Color? _tooltipBackgroundColor;
		private Color? _tooltipForegroundColor;
		private Color? _tooltipAccentColor;

		/// <summary>
		/// Gets or sets the text that shows beside the control while the mouse rests on it, with markup. Null or empty,
		/// the default, shows that of the nearest container that has one. A disabled control shows it too.
		/// </summary>
		public string? Tooltip { get => _tooltip; set => SetOption(ref _tooltip, value); }

		/// <summary>
		/// Occurs when the mouse rested on the control, before its tooltip shows, to give each row, cell or tab a text of
		/// its own. It comes once for a part and not for every move, so it may take a moment to find the text.
		/// </summary>
		/// <example>
		/// <code>files.TooltipRequested += (_, e) => { if (e.Part is ListItem item) e.Text = SizeOf(item); };</code>
		/// </example>
		public event EventHandler<TooltipRequestedEventArgs>? TooltipRequested;

		/// <summary>Whether the control may have a tooltip, by its text or by asking for one.</summary>
		internal bool MayHaveTooltip => !string.IsNullOrEmpty(_tooltip) || AsksForTooltip;

		/// <summary>Whether the application gives the text, which may differ from part to part.</summary>
		internal bool AsksForTooltip => TooltipRequested != null;

		/// <summary>Asks the application for the tooltip of a part, or of the control.</summary>
		internal TooltipRequestedEventArgs RequestTooltip(TooltipPart? part)
		{
			var args = new TooltipRequestedEventArgs(part?.Part, part?.Text is { Length: > 0 } own ? own : _tooltip, _tooltipPlacement);
			if (TooltipRequested is not { } asked) return args;
			using var scope = new UiCallbackScope(Container?.GetConsoleWindowSystem, "TooltipRequested");
			asked(this, args);
			return args;
		}

		/// <summary>The part with a tooltip of its own at a place in the control. Null: the control is one piece there.</summary>
		/// <param name="position">The place.</param>
		/// <param name="innermost">The control the window found there, this one or one inside it.</param>
		internal virtual TooltipPart? TooltipPartAt(Point position, IWindowControl innermost) => null;

		/// <summary>Gets or sets the side the tooltip takes when there is room for it.</summary>
		public TooltipPlacement TooltipPlacement { get => _tooltipPlacement; set => SetOption(ref _tooltipPlacement, value); }

		/// <summary>
		/// Gets or sets whether a colored bar runs down the left edge of the tooltip. Null, the default, does as the
		/// <see cref="Configuration.TooltipOptions.ShowAccentBar"/> of the application says.
		/// </summary>
		public bool? TooltipAccentBar { get => _tooltipAccentBar; set => SetOption(ref _tooltipAccentBar, value); }

		/// <summary>
		/// Gets or sets the color role of the tooltip, which is not that of the control. It colors the bar, or the whole
		/// tooltip when there is no bar.
		/// </summary>
		public ColorRole TooltipColorRole { get => _tooltipColorRole; set => SetOption(ref _tooltipColorRole, value); }

		/// <summary>
		/// Gets or sets the background of the tooltip. Null, the default, takes that of the role without a bar, else that
		/// of the theme, else one that stands out from the window.
		/// </summary>
		public Color? TooltipBackgroundColor { get => _tooltipBackgroundColor; set => SetOption(ref _tooltipBackgroundColor, value); }

		/// <summary>Gets or sets the text color of the tooltip. Null, the default, is one that can be read on its background.</summary>
		public Color? TooltipForegroundColor { get => _tooltipForegroundColor; set => SetOption(ref _tooltipForegroundColor, value); }

		/// <summary>
		/// Gets or sets the color of the bar. Null, the default, takes that of the role, else that of the theme, else its
		/// primary color.
		/// </summary>
		public Color? TooltipAccentColor { get => _tooltipAccentColor; set => SetOption(ref _tooltipAccentColor, value); }
	}
}
