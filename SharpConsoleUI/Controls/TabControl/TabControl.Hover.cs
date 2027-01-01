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
	public partial class TabControl
	{
		private HoverPart<(TabPage Page, bool Close)>? _hoverPart;
		private HoverPart<(TabPage Page, bool Close)> _hover => _hoverPart ??= new HoverPart<(TabPage Page, bool Close)>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>Gets or sets whether a tab, or its close button, lights up under the mouse, with or without the focus. The active tab does not: a click on it does nothing.</summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the background of a tab, or its close button, under the mouse. Null, the default, takes the color of the theme, else a
		/// tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of a tab, or its close button, under the mouse. Null, the default, keeps it readable on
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
				(theme?.TabHeaderHoverForegroundColor, theme?.TabHeaderHoverBackgroundColor), (foreground, background));
		}

		/// <inheritdoc/>
		internal override void OnPointerOverChild() => _hoverPart?.Clear();

		/// <summary>Lights the tab a click would open or the button that would close it, or puts it out.</summary>
		private void UpdateHover(MouseEventArgs args, List<TabPage> snapshot)
		{
			var hit = args.HasFlag(MouseFlags.MouseLeave) ? TabHitTestResult.None : HitTestIn(args.Position.X, args.Position.Y, snapshot);
			if (_hoverEnabled && hit.Zone is (TabHitZone.Tab or TabHitZone.CloseButton))
				_hover.MoveTo((snapshot[hit.TabIndex], hit.Zone == TabHitZone.CloseButton));
			else
				_hover.Clear();
		}
	}
}
