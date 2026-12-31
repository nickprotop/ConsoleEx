// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------
using System.Drawing;
using SharpConsoleUI.Controls;

namespace SharpConsoleUI
{
	/// <summary>
	/// A portal opened with <see cref="ConsoleWindowSystem.OpenPortal(PortalContentContainer, Func{Size, Rectangle})"/>
	/// or <see cref="Window.OpenPortal(PortalContentBase, IWindowControl)"/>, until it is closed: by <see cref="Close"/>,
	/// by Escape or a click outside, or with its window.
	/// </summary>
	public sealed class OpenPortal : IDisposable
	{
		private readonly Func<Size, Rectangle>? _place;
		private readonly Action<OpenPortal> _remove;
		private Size _placedFor;

		/// <param name="content">What it shows.</param>
		/// <param name="place">Where it goes in an area of a size, or null when it stays where it is.</param>
		/// <param name="placedFor">The size it has been placed for.</param>
		/// <param name="remove">Takes it off the screen and gives the focus back.</param>
		internal OpenPortal(PortalContentBase content, Func<Size, Rectangle>? place, Size placedFor, Action<OpenPortal> remove)
		{
			Content = content;
			_place = place;
			_placedFor = placedFor;
			_remove = remove;
			content.DismissRequested += OnDismissRequested;
		}

		/// <summary>What the portal shows.</summary>
		public PortalContentBase Content { get; }

		/// <summary>Whether it is still open.</summary>
		public bool IsOpen { get; private set; } = true;

		/// <summary>Occurs once, when the portal has closed, whatever closed it.</summary>
		public event EventHandler? Closed;

		/// <summary>Closes the portal, and gives the focus back to what had it. Does nothing the second time.</summary>
		public void Close()
		{
			if (!IsOpen) return;
			IsOpen = false;
			Content.DismissRequested -= OnDismissRequested;
			_remove(this);
			Closed?.Invoke(this, EventArgs.Empty);
		}

		/// <inheritdoc/>
		public void Dispose() => Close();

		/// <summary>Moves the content to its place in an area that has another size now. Returns whether it moved.</summary>
		internal bool PlaceFor(Size size)
		{
			if (_place == null || size == _placedFor) return false;
			_placedFor = size;
			Content.MoveTo(_place(size));
			return true;
		}

		/// <summary>Has it placed again although the area has the same size: its content wants another one.</summary>
		internal void PlaceAgain()
		{
			if (!IsOpen) return;
			_placedFor = new Size(-1, -1);
			Content.Invalidate(Invalidation.Relayout);
		}

		private void OnDismissRequested(object? sender, EventArgs e) => Close();
	}
}
