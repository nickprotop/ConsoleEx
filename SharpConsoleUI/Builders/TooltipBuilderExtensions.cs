// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.DataBinding;
using SharpConsoleUI.Events;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Builders;

/// <summary>The tooltip of a control, on the builder of every control.</summary>
public static class TooltipBuilderExtensions
{
	/// <summary>Sets the text that shows while the mouse rests on the control, with markup.</summary>
	/// <typeparam name="TBuilder">The builder.</typeparam>
	/// <param name="builder">The builder of the control.</param>
	/// <param name="text">The text.</param>
	/// <param name="placement">The side it takes when there is room for it.</param>
	/// <returns>The builder, to go on with.</returns>
	/// <example><code>Controls.Button("Save").WithTooltip("Writes the file to disk").Build()</code></example>
	public static TBuilder WithTooltip<TBuilder>(this TBuilder builder, string? text, TooltipPlacement placement = TooltipPlacement.Auto)
		where TBuilder : IControlBuilder<BaseControl> => With(builder, control =>
		{
			control.Tooltip = text;
			if (placement != TooltipPlacement.Auto) control.TooltipPlacement = placement;
		});

	/// <summary>
	/// Asks for the text when the mouse rested on the control, to give each row, cell or tab one of its own.
	/// </summary>
	/// <typeparam name="TBuilder">The builder.</typeparam>
	/// <param name="builder">The builder of the control.</param>
	/// <param name="handler">Sets the text for the part under the mouse.</param>
	/// <returns>The builder, to go on with.</returns>
	public static TBuilder OnTooltipRequested<TBuilder>(this TBuilder builder, EventHandler<TooltipRequestedEventArgs> handler)
		where TBuilder : IControlBuilder<BaseControl> => With(builder, control => control.TooltipRequested += handler);

	/// <summary>Sets the side the tooltip takes when there is room for it.</summary>
	/// <typeparam name="TBuilder">The builder.</typeparam>
	/// <param name="builder">The builder of the control.</param>
	/// <param name="placement">The side.</param>
	/// <returns>The builder, to go on with.</returns>
	public static TBuilder WithTooltipPlacement<TBuilder>(this TBuilder builder, TooltipPlacement placement)
		where TBuilder : IControlBuilder<BaseControl> => With(builder, control => control.TooltipPlacement = placement);

	/// <summary>Sets the colors of the tooltip.</summary>
	/// <typeparam name="TBuilder">The builder.</typeparam>
	/// <param name="builder">The builder of the control.</param>
	/// <param name="foreground">The color of the text.</param>
	/// <param name="background">The color behind it.</param>
	/// <param name="accent">The color of the bar. Null leaves it to the role and the theme.</param>
	/// <returns>The builder, to go on with.</returns>
	public static TBuilder WithTooltipColors<TBuilder>(this TBuilder builder, Color foreground, Color background, Color? accent = null)
		where TBuilder : IControlBuilder<BaseControl> => With(builder, control =>
		{
			control.TooltipForegroundColor = foreground;
			control.TooltipBackgroundColor = background;
			if (accent != null) control.TooltipAccentColor = accent;
		});

	/// <summary>Sets the color of the bar at the left of the tooltip.</summary>
	/// <typeparam name="TBuilder">The builder.</typeparam>
	/// <param name="builder">The builder of the control.</param>
	/// <param name="color">The color.</param>
	/// <returns>The builder, to go on with.</returns>
	public static TBuilder WithTooltipAccentColor<TBuilder>(this TBuilder builder, Color color)
		where TBuilder : IControlBuilder<BaseControl> => With(builder, control => control.TooltipAccentColor = color);

	/// <summary>Sets the color role of the tooltip, which is not that of the control.</summary>
	/// <typeparam name="TBuilder">The builder.</typeparam>
	/// <param name="builder">The builder of the control.</param>
	/// <param name="role">The role.</param>
	/// <returns>The builder, to go on with.</returns>
	public static TBuilder WithTooltipColorRole<TBuilder>(this TBuilder builder, ColorRole role)
		where TBuilder : IControlBuilder<BaseControl> => With(builder, control => control.TooltipColorRole = role);

	/// <summary>Sets whether a colored bar runs down the left edge of the tooltip, whatever the application says.</summary>
	/// <typeparam name="TBuilder">The builder.</typeparam>
	/// <param name="builder">The builder of the control.</param>
	/// <param name="show">Whether it does.</param>
	/// <returns>The builder, to go on with.</returns>
	public static TBuilder WithTooltipAccentBar<TBuilder>(this TBuilder builder, bool show = true)
		where TBuilder : IControlBuilder<BaseControl> => With(builder, control => control.TooltipAccentBar = show);

	private static TBuilder With<TBuilder>(TBuilder builder, Action<BaseControl> set) where TBuilder : IControlBuilder<BaseControl>
	{
		BindingHelper.AddDeferredBinding(builder, set);
		return builder;
	}
}
