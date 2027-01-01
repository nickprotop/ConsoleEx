// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Drivers;
using SharpConsoleUI.Events;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	public partial class CollapsiblePanel
	{
		private HoverPart<int>? _hoverPart;
		private HoverPart<int> _hover => _hoverPart ??= new HoverPart<int>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>Gets or sets whether the header lights up under the mouse, with or without the focus. Only the header of a panel that can collapse does.</summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the background of the header under the mouse. Null, the default, takes the color of the theme, else a
		/// tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of the header under the mouse. Null, the default, keeps it readable on
		/// <see cref="HoverBackgroundColor"/>.
		/// </summary>
		public Color? HoverForegroundColor
		{
			get => _hoverForegroundColor;
			set => SetAppearance(ref _hoverForegroundColor, value);
		}

		/// <summary>The colors under the mouse, on top of those there are now.</summary>
		private (Color Foreground, Color Background) HoverFace(Color foreground, Color background)
		{
			var theme = Container?.GetConsoleWindowSystem?.Theme;
			return ColorResolver.HoverFace(this, (_hoverForegroundColor, _hoverBackgroundColor), ColorRole,
				(theme?.CollapsibleHeaderHoverForegroundColor, theme?.CollapsibleHeaderHoverBackgroundColor), (foreground, background));
		}

		/// <inheritdoc/>
		internal override void OnPointerOverChild() => _hoverPart?.Clear();

		/// <summary>Lights the header when a click on it would open or close the panel, or puts it out.</summary>
		private void UpdateHover(MouseEventArgs args)
		{
			bool isOver = !args.HasFlag(MouseFlags.MouseLeave) && _collapsible && EffectiveShowHeader
				&& args.Position.Y >= Margin.Top && args.Position.Y < Margin.Top + HeaderHeight;
			if (_hoverEnabled && isOver) _hover.MoveTo(0);
			else _hover.Clear();
		}

		/// <summary>The colors of the header row: the title or line, and what is behind it.</summary>
		private (Color Foreground, Color Background) HeaderFace(Color chrome, Color background) =>
			_isEnabled && _collapsible && _hover.IsLit(0) ? HoverFace(chrome, background) : (chrome, background);
	}
}
