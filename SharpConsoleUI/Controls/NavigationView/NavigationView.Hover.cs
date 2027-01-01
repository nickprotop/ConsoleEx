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
	public partial class NavigationView
	{
		private HoverPart<NavigationItem>? _hoverPart;
		private HoverPart<NavigationItem> _hover => _hoverPart ??= new HoverPart<NavigationItem>(this, OnHoverChanged);
		private bool _hoverEnabled = true;
		private Color? _hoverBackgroundColor;
		private Color? _hoverForegroundColor;

		/// <summary>Gets or sets whether an entry lights up under the mouse, with or without the focus. The selected one does not.</summary>
		public bool HoverEnabled
		{
			get => _hoverEnabled;
			set { if (SetAppearance(ref _hoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the background of an entry under the mouse. Null, the default, takes the color of the theme, else a
		/// tint that is just strong enough to be seen.
		/// </summary>
		public Color? HoverBackgroundColor
		{
			get => _hoverBackgroundColor;
			set { if (SetAppearance(ref _hoverBackgroundColor, value)) RefreshAllItemMarkup(); }
		}

		/// <summary>
		/// Gets or sets the text color of an entry under the mouse. Null, the default, keeps it readable on
		/// <see cref="HoverBackgroundColor"/>.
		/// </summary>
		public Color? HoverForegroundColor
		{
			get => _hoverForegroundColor;
			set { if (SetAppearance(ref _hoverForegroundColor, value)) RefreshAllItemMarkup(); }
		}

		/// <summary>The entry that is drawn lit, in the pane or in the popup over it.</summary>
		private NavigationItem? _hoverItem;

		/// <summary>Listens for the mouse on the row of an entry.</summary>
		private void TrackHover(MarkupControl row, NavigationItem item)
		{
			row.MouseEnter += (_, _) => LightEntry(item);
			row.MouseMove += (_, _) => LightEntry(item);
			row.MouseLeave += (_, _) => { if (_hover.IsLit(item)) _hover.Clear(); };
		}

		/// <summary>An entry of the pane. Its tooltip goes beside the pane, where it covers no other entry.</summary>
		internal override TooltipPart? TooltipPartAt(System.Drawing.Point position, IWindowControl innermost)
		{
			lock (_itemsLock)
			{
				int index = innermost is MarkupControl row ? _itemControls.IndexOf(row) : -1;
				return index >= 0 && index < _items.Count ? new TooltipPart(_items[index], default, BesideAll: true, Row: _itemControls[index]) : null;
			}
		}

		private void LightEntry(NavigationItem item)
		{
			if (_hoverEnabled && IsEnabled && (item.ItemType == NavigationItemType.Header || IsSelectable(item))) _hover.MoveTo(item);
			else _hover.Clear();
		}

		private void OnHoverChanged()
		{
			lock (_itemsLock)
			{
				var before = _hoverItem;
				_hoverItem = _hover.Get(null!);
				foreach (var item in new[] { before, _hoverItem })
				{
					if (item == null) continue;
					RefreshRow(item);
					RefreshPopupRow(item);
				}
			}
		}

		/// <summary>What is behind the rows, in the popup while it is open.</summary>
		private Color RowSurface() => _portalContent != null ? PopupBackground()
			: ColorResolver.SurfaceBehind(_itemControls.Count > 0 ? _itemControls[0] : this);

		/// <summary>How a row that is not selected starts: its color, and under the mouse what is behind it too.</summary>
		private string RowColors(NavigationItem item, Color foreground)
		{
			if (!IsEnabled || !ReferenceEquals(item, _hoverItem) || !HoverSwitch.IsOn(this) || item is { ItemType: NavigationItemType.Item, IsEnabled: false })
				return Rgb(foreground);

			Color surface = RowSurface();
			var theme = Container?.GetConsoleWindowSystem?.Theme;
			var lit = ColorResolver.ResolveHover((_hoverForegroundColor, _hoverBackgroundColor), null,
				ColorRole == Themes.ColorRole.Default ? (theme?.NavigationHoverForegroundColor, theme?.NavigationHoverBackgroundColor) : default,
				foreground, surface);
			Color background = Color.Blend(lit.Background, surface);
			return $"{Rgb(Color.Blend(lit.Foreground, background))} on {Rgb(background)}";
		}
	}
}
