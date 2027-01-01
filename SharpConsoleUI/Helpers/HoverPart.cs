// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.ComponentModel;
using SharpConsoleUI.Controls;

namespace SharpConsoleUI.Helpers
{
	/// <summary>The switch for the whole application.</summary>
	internal static class HoverSwitch
	{
		/// <summary>Whether what is under the mouse lights up in the application of a control.</summary>
		public static bool IsOn(IWindowControl control) => control.Container?.GetConsoleWindowSystem?.Options.HoverHighlighting != false;
	}

	/// <summary>
	/// Remembers which part of a control the mouse is over: a row, a tab, a thumb. Puts it out by itself when the
	/// control can no longer hear that the mouse left, because it was disabled, hidden or removed.
	/// </summary>
	/// <typeparam name="T">What names a part, such as its index.</typeparam>
	internal sealed class HoverPart<T> where T : notnull
	{
		private readonly BaseControl _owner;
		private readonly Action? _changed;
		private bool _isOver;
		private T? _part;
		private int _scroll;

		/// <param name="owner">The control the parts belong to. It is drawn again when another part lights.</param>
		/// <param name="changed">Called when the mouse goes to another part, or off all of them.</param>
		public HoverPart(BaseControl owner, Action? changed = null)
		{
			_owner = owner;
			_changed = changed;
			owner.PropertyChanged += OnOwnerChanged;
		}

		/// <summary>The part under the mouse, or <paramref name="none"/>.</summary>
		public T Get(T none) => _isOver ? _part! : none;

		/// <summary>The mouse is over a part.</summary>
		/// <param name="part">The part.</param>
		/// <param name="scroll">How far the control is scrolled. The part is no longer lit when that changes.</param>
		public void MoveTo(T part, int scroll = 0)
		{
			bool same = _isOver && EqualityComparer<T>.Default.Equals(_part!, part);
			if (same && _scroll == scroll) return;
			_isOver = true;
			_part = part;
			_scroll = scroll;
			_owner.Invalidate(Invalidation.Repaint);
			if (!same) _changed?.Invoke();
		}

		/// <summary>The mouse is over no part any more, or the keyboard took over.</summary>
		public void Clear()
		{
			if (!_isOver) return;
			_isOver = false;
			_part = default;
			_owner.Invalidate(Invalidation.Repaint);
			_changed?.Invoke();
		}

		/// <summary>Whether a part is lit.</summary>
		/// <param name="part">The part.</param>
		/// <param name="scroll">How far the control is scrolled now.</param>
		public bool IsLit(T part, int scroll = 0) =>
			_isOver && _scroll == scroll && HoverSwitch.IsOn(_owner) && EqualityComparer<T>.Default.Equals(_part!, part);

		private void OnOwnerChanged(object? sender, PropertyChangedEventArgs args)
		{
			if (!_isOver) return;
			if (!_owner.Visible || _owner.Container == null || _owner is IInteractiveControl { IsEnabled: false }) Clear();
		}
	}
}
