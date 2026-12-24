// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Configuration;

namespace SharpConsoleUI.Layout
{
	/// <summary>
	/// Shares the rows a container has left among its Fill children, in order. The shares always add up to
	/// the rows there were: what does not divide evenly goes to the first children, a row each.
	/// </summary>
	internal struct FillShare
	{
		private const double RoundingSlack = 1e-9;

		private int _rows;
		private double _weight;

		/// <param name="rows">The rows left once every other child has its own.</param>
		/// <param name="weight">The weights of all the Fill children together: their number, when they are equal.</param>
		public FillShare(int rows, double weight)
		{
			_rows = Math.Max(0, rows);
			_weight = weight;
			HasRoom = weight > 0 && _rows >= weight;
		}

		/// <summary>
		/// Whether there is at least a row for each child. When there is not, a container that scrolls gives
		/// its Fill children <see cref="HeightWithoutRoom"/>, so that they can be scrolled to.
		/// </summary>
		public bool HasRoom { get; }

		/// <summary>The rows of the next Fill child.</summary>
		public int Next(double weight = 1)
		{
			if (_weight <= 0) return 0;

			int share = Math.Min(_rows, (int)Math.Ceiling(_rows * (weight / _weight) - RoundingSlack));
			_rows -= share;
			_weight -= weight;
			return share;
		}

		/// <summary>
		/// The height of a child when the content around it has used up the viewport: its own, up to the
		/// height a scroll panel has when nobody gives it one.
		/// </summary>
		/// <param name="measure">Measures the child's height under some constraints.</param>
		/// <param name="width">The width the child is laid out at.</param>
		/// <param name="fills">Whether the child fills, and so may have no height of its own to give.</param>
		public static int HeightWithoutRoom(Func<LayoutConstraints, int> measure, int width, bool fills)
		{
			int natural = measure(LayoutConstraints.Loose(width, int.MaxValue));
			if (natural > 0) return Math.Min(natural, ControlDefaults.ScrollablePanelDefaultUnboundedHeight);
			return fills ? ControlDefaults.ScrollablePanelDefaultUnboundedHeight : 0;
		}
	}
}
