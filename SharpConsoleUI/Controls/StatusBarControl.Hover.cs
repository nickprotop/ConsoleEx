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
	public partial class StatusBarControl
	{
		private HoverPart<StatusBarItem>? _hoverPart;
		private HoverPart<StatusBarItem> _hover => _hoverPart ??= new HoverPart<StatusBarItem>(this);
		private bool _hoverEnabled = true;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>Gets or sets whether an item that can be clicked lights up under the mouse, with or without the focus. An item can be clicked when it has an <see cref="StatusBarItem.OnClick"/>, and all can when <see cref="ItemClicked"/> is used.</summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the background of an item that can be clicked under the mouse. Null, the default, takes the color of the theme, else a
		/// tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set => SetAppearance(ref _hoverBackgroundColor, value);
		}

		/// <summary>
		/// Gets or sets the text color of an item that can be clicked under the mouse. Null, the default, keeps it readable on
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
				(theme?.StatusBarHoverForegroundColor, theme?.StatusBarHoverBackgroundColor), (foreground, background));
		}

		/// <summary>The item at a place in the bar. Where items overlap, the one drawn last is the one shown.</summary>
		private StatusBarItem? ItemAt(System.Drawing.Point position)
		{
			if (position.Y != Margin.Top + (_showAboveLine ? 1 : 0)) return null;
			int x = position.X + ActualX;
			var item = _cachedLayout.LastOrDefault(rendered => x >= rendered.StartX && x < rendered.EndX).Item;
			return item is { IsSeparator: false } ? item : null;
		}

		/// <inheritdoc/>
		internal override TooltipPart? TooltipPartAt(System.Drawing.Point position, IWindowControl innermost)
		{
			if (ItemAt(position) is not { } item) return null;
			var drawn = _cachedLayout.Last(rendered => ReferenceEquals(rendered.Item, item));
			return new TooltipPart(item, new Layout.LayoutRect(drawn.StartX - ActualX, position.Y, drawn.EndX - drawn.StartX, 1));
		}

		private bool CanClick(StatusBarItem item) => item.OnClick != null || ItemClicked != null || ItemClickedAsync != null;

		/// <summary>Lights the item a click would act on, or puts it out.</summary>
		private void UpdateHover(MouseEventArgs args)
		{
			var item = args.HasFlag(MouseFlags.MouseLeave) ? null : ItemAt(args.Position);
			if (_hoverEnabled && item != null && CanClick(item)) _hover.MoveTo(item);
			else _hover.Clear();
		}

		/// <summary>One background for the whole item, unless a part of it has its own.</summary>
		private void LightItem(StatusBarItem item, ref Color shortcutFg, ref Color shortcutBg, ref Color labelFg, ref Color labelBg)
		{
			(labelFg, labelBg) = HoverFace(labelFg, labelBg);
			shortcutBg = item.ShortcutBackground == null ? labelBg : HoverFace(shortcutFg, shortcutBg).Background;
			shortcutFg = _hoverForegroundColor ?? PaletteColors.EnsureContrastRatio(shortcutFg,
				Color.Blend(shortcutBg, ColorResolver.SurfaceBehind(this)), PaletteColors.TextContrast);
		}
	}
}
