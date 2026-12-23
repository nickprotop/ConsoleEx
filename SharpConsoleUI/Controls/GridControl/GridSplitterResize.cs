// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using SharpConsoleUI.Layout;

namespace SharpConsoleUI.Controls
{
	/// <summary>
	/// Pure resize logic for a GridControl splitter: given the two adjacent track definitions, their
	/// current arranged sizes (in cells), and a cell delta (positive = track A grows / track B shrinks),
	/// returns the two NEW <see cref="GridLength"/> values per WinUI GridSplitter semantics.
	/// Star beside a fixed track resizes the fixed one, and the star fills the rest; Star|Star conserves the weight sum; an Auto track bakes
	/// to Fixed(currentSize) on resize; min/max are respected and the delta is clamped so neither track
	/// crosses its minimum.
	/// </summary>
	internal static class GridSplitterResize
	{
		public static (GridLength A, GridLength B) ApplyResize(
			GridLength a, GridLength b, int deltaCells, int sizeA, int sizeB)
		{
			if (deltaCells == 0)
				return (a, b);

			int minA = a.Min ?? 0;
			int minB = b.Min ?? 0;
			int maxA = a.Max ?? int.MaxValue;
			int maxB = b.Max ?? int.MaxValue;

			int total = sizeA + sizeB;
			int lowest = Math.Max(minA, total - maxB);
			int highest = Math.Min(maxA, total - minB);
			if (lowest > highest)
				return (a, b); // the limits leave no room for both tracks

			int newSizeA = Math.Clamp(sizeA + deltaCells, lowest, highest);
			if (newSizeA == sizeA || newSizeA > sizeA != deltaCells > 0)
				return (a, b);
			int newSizeB = total - newSizeA;

			GridLength ea = a.Type == GridUnitType.Auto ? GridLength.Cells(sizeA, a.Min, a.Max) : a;
			GridLength eb = b.Type == GridUnitType.Auto ? GridLength.Cells(sizeB, b.Min, b.Max) : b;

			bool aStar = ea.Type == GridUnitType.Star;
			bool bStar = eb.Type == GridUnitType.Star;

			if (aStar && bStar)
			{
				double sum = ea.Weight + eb.Weight;
				double frac = total > 0 ? (double)newSizeA / total : 0.5;
				double wA = sum * frac;
				double wB = sum - wA;
				return (GridLength.Star(wA <= 0 ? 0.0001 : wA, ea.Min, ea.Max),
						GridLength.Star(wB <= 0 ? 0.0001 : wB, eb.Min, eb.Max));
			}

			// The star track fills whatever the other one leaves, so it is the other one that is resized.
			if (aStar)
				return (ea, GridLength.Cells(newSizeB, eb.Min, eb.Max));
			if (bStar)
				return (GridLength.Cells(newSizeA, ea.Min, ea.Max), eb);

			return (GridLength.Cells(newSizeA, ea.Min, ea.Max),
					GridLength.Cells(newSizeB, eb.Min, eb.Max));
		}
	}
}
