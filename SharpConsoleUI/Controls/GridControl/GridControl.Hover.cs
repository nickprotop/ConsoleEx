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
	public partial class GridControl
	{
		private HoverPart<GridSplitter>? _hoverPart;
		private HoverPart<GridSplitter> _hover => _hoverPart ??= new HoverPart<GridSplitter>(this);
		private bool _splitterHoverEnabled = true;
		private Color? _splitterHoverForeground;

		/// <summary>Gets or sets whether a splitter lights up under the mouse, with or without the focus.</summary>
		public bool SplitterHoverEnabled
		{
			get => _splitterHoverEnabled;
			set { if (SetAppearance(ref _splitterHoverEnabled, value)) _hover.Clear(); }
		}

		/// <summary>
		/// Gets or sets the color of the line of a splitter under the mouse. Null, the default, takes the color of the
		/// theme, else the one of a splitter that has the focus.
		/// </summary>
		public Color? SplitterHoverForeground
		{
			get => _splitterHoverForeground;
			set => SetAppearance(ref _splitterHoverForeground, value);
		}

		/// <inheritdoc/>
		internal override void OnPointerOverChild() => _hoverPart?.Clear();

		/// <summary>Whether the mouse is on a splitter.</summary>
		internal bool IsSplitterHovered(GridSplitter splitter) => IsEnabled && _hoverPart?.IsLit(splitter) == true;

		/// <summary>Lights the splitter a press would take hold of, or puts it out.</summary>
		private void UpdateSplitterHover(MouseEventArgs args)
		{
			if (_activeDragSplitter != null) return;
			var splitter = !_splitterHoverEnabled || args.HasFlag(MouseFlags.MouseLeave)
				? null : _splitters.FirstOrDefault(s => HandleHitTest(s, args.Position));
			if (splitter != null) _hover.MoveTo(splitter);
			else _hoverPart?.Clear();
		}
	}
}
