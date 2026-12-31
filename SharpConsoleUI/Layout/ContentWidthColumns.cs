// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Layout
{
	/// <summary>
	/// Works out how narrow the Star columns of an <see cref="IContentWidthColumns"/> grid may become.
	/// When their contents fit beside each other, each column is at least as wide as its content. When they
	/// do not, a column that needs less than its share keeps what it needs, and the others divide the rest.
	/// </summary>
	internal sealed class ContentWidthColumns
	{
		/// <param name="Width">The width the content asks for.</param>
		/// <param name="TakesAll">Whether it takes any width it is offered, and so has none of its own.</param>
		private readonly record struct Want(int Width, bool TakesAll);

		private Want[] _wants = Array.Empty<Want>();

		/// <summary>Asks each Star column's content how wide it wants to be.</summary>
		public void Measure(IReadOnlyList<GridLength> columns,
			IReadOnlyList<(Controls.IWindowControl Control, GridPlacement Placement)> cells,
			IReadOnlyList<LayoutNode> nodes, int available, int availableHeight)
		{
			_wants = new Want[columns.Count];
			for (int i = 0; i < Math.Min(nodes.Count, cells.Count); i++)
			{
				int column = cells[i].Placement.Col;
				if (!nodes[i].IsVisible || column < 0 || column >= columns.Count || columns[column].Type != GridUnitType.Star)
					continue;

				int measured = nodes[i].Measure(LayoutConstraints.Loose(available, availableHeight)).Width;
				int declared = nodes[i].Control?.ContentWidth ?? 0;

				// Content as wide as the offer is either cut to it, and then knows a width of its own, or
				// has none: a text box, a slider.
				bool takesAll = measured >= available && declared < available;
				_wants[column] = new Want(takesAll ? declared : Math.Max(measured, declared), takesAll);
			}
		}

		/// <summary>
		/// Whether this column gets the width its content was just measured at, so that there is nothing to
		/// measure again. Nested grids would otherwise multiply the work at each level.
		/// </summary>
		public bool HasItsWidth(int column, GridLength definition) =>
			column >= 0 && column < _wants.Length && definition.Type == GridUnitType.Star
			&& !_wants[column].TakesAll && definition.Min >= _wants[column].Width;

		/// <summary>The column definitions, with the least width of each Star column for this much space.</summary>
		public IReadOnlyList<GridLength> Within(IReadOnlyList<GridLength> columns, int[] otherSizes, int available, int gap)
		{
			if (_wants.Length != columns.Count) return columns;

			int space = available - Math.Max(0, columns.Count - 1) * Math.Max(0, gap);
			for (int c = 0; c < columns.Count; c++)
				if (columns[c].Type != GridUnitType.Star) space -= otherSizes[c];
			space = Math.Max(0, space);

			int[] least = _wants.Sum(want => (long)want.Width) <= space
				? Array.ConvertAll(_wants, want => want.Width)
				: Share(columns, space);

			var result = new GridLength[columns.Count];
			for (int c = 0; c < columns.Count; c++)
			{
				var column = columns[c];
				result[c] = column.Type == GridUnitType.Star
					? GridLength.Star(column.Weight, Math.Max(column.Min ?? 0, least[c]), column.Max)
					: column;
			}
			return result;
		}

		private int[] Share(IReadOnlyList<GridLength> columns, int space)
		{
			var least = new int[columns.Count];
			var open = Enumerable.Range(0, columns.Count).Where(c => columns[c].Type == GridUnitType.Star).ToList();

			while (open.Count > 0)
			{
				double weight = open.Sum(c => columns[c].Weight);
				if (weight <= 0) break;

				var content = open.Where(c => !_wants[c].TakesAll && _wants[c].Width <= space * columns[c].Weight / weight).ToList();
				if (content.Count == 0)
				{
					foreach (int c in open) least[c] = (int)(space * columns[c].Weight / weight);
					break;
				}

				foreach (int c in content)
				{
					least[c] = _wants[c].Width;
					open.Remove(c);
				}
				space -= content.Sum(c => least[c]);
			}

			return least;
		}
	}
}
