// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Controls
{
	/// <summary>How a series is drawn.</summary>
	public enum ChartPlotType
	{
		/// <summary>Points joined by straight segments.</summary>
		Line,

		/// <summary>A line with the area beneath it filled.</summary>
		Area,

		/// <summary>One bar per point, rising from the baseline.</summary>
		Bar,

		/// <summary>Unconnected marks, one per point.</summary>
		Scatter,

		/// <summary>
		/// A grid of cells, each coloured by its value.
		/// </summary>
		/// <remarks>
		/// The only plot type that answers "what is the value at X,Y" rather than
		/// "what is the value at X". Colour stops being decoration and becomes the
		/// value channel, so the series needs a <see cref="ChartSeries.Gradient"/>
		/// and a grid set through <see cref="ChartSeries.SetGrid(double[,])"/>.
		/// </remarks>
		Heatmap,

		/// <summary>
		/// An inline readout: one row per series, the bar's length being the value.
		/// </summary>
		/// <remarks>
		/// There is no vertical dimension left in a single row, so length carries
		/// the reading and a gradient along it says where that reading sits on the
		/// scale. A label and the formatted value sit either side of the bar.
		/// </remarks>
		Gauge,
	}

	/// <summary>How the plot area is rasterised.</summary>
	/// <remarks>
	/// Deliberately a separate enum from <see cref="LineGraphMode"/>: that one's
	/// values and their order are already public, and tying a new control's surface
	/// to another control's enum couples two things that should move independently.
	/// </remarks>
	public enum ChartRenderMode
	{
		/// <summary>
		/// Half blocks, two independently coloured pixels per cell. The default,
		/// because a chart routinely shows several series and this is the only mode
		/// that keeps every series' colour where they overlap.
		/// </summary>
		Pixel,

		/// <summary>
		/// Braille dots, 2x4 per cell. Finer vertically, but a cell carries one
		/// foreground colour, so overlapping series lose one.
		/// </summary>
		Braille,

		/// <summary>Box-drawing characters, for terminals without the above.</summary>
		Ascii,
	}

	/// <summary>Which axis a reference line is measured against.</summary>
	public enum ChartReferenceAxis
	{
		/// <summary>A horizontal line at a value on the vertical axis.</summary>
		Y,

		/// <summary>A vertical line at a position on the horizontal axis.</summary>
		X,
	}

	/// <summary>A line drawn across the plot at a fixed value.</summary>
	/// <remarks>
	/// A target, a limit, an SLA, the moment of a deploy. A chart of numbers alone
	/// cannot answer "is this over the line" without the line.
	/// </remarks>
	public sealed class ChartReferenceLine
	{
		/// <summary>Where the line sits, in data coordinates.</summary>
		public required double Value { get; init; }

		/// <summary>The line colour.</summary>
		public required Color Color { get; init; }

		/// <summary>Text drawn at the line's end, if any.</summary>
		public string? Label { get; init; }

		/// <summary>Which axis <see cref="Value"/> is measured against.</summary>
		public ChartReferenceAxis Axis { get; init; } = ChartReferenceAxis.Y;
	}

	/// <summary>An arrow and label pointing at a value on the vertical axis.</summary>
	public sealed class ChartValueMarker
	{
		/// <summary>The value pointed at.</summary>
		public required double Value { get; init; }

		/// <summary>The text beside the arrow.</summary>
		public required string Label { get; init; }

		/// <summary>The marker colour.</summary>
		public required Color Color { get; init; }
	}

	/// <summary>A value past which a series takes a different colour.</summary>
	/// <param name="Above">The boundary; points at or above it take <paramref name="Color"/>.</param>
	/// <param name="Color">The colour to use.</param>
	/// <remarks>
	/// Several may be set; the highest boundary a point clears wins, so
	/// green-under-70, amber-over-70, red-over-90 reads in that order.
	/// </remarks>
	public readonly record struct ChartThreshold(double Above, Color Color);

	/// <summary>Where a chart's title and subtitle sit.</summary>
	public enum ChartTitleAlignment
	{
		/// <summary>Against the left edge. The default.</summary>
		Left,

		/// <summary>Centred over the control.</summary>
		Center,

		/// <summary>Against the right edge.</summary>
		Right,
	}

	/// <summary>Which way bars run.</summary>
	/// <remarks>
	/// Horizontal with a one-row plot is the inline gauge shape: there is no
	/// vertical dimension left, so the bar's LENGTH is the value and the colour
	/// along it says where that value sits on the scale.
	/// </remarks>
	public enum ChartOrientation
	{
		/// <summary>Bars rise from a baseline at the bottom. The default.</summary>
		Vertical,

		/// <summary>Bars run from a baseline at the left.</summary>
		Horizontal,
	}

	/// <summary>How the plot spends its width.</summary>
	/// <remarks>
	/// A live feed wants the second of these: a chart that rescales every time a
	/// sample lands makes the whole trace shift under the reader, while a fixed
	/// step lets it march rightward with earlier samples staying put. That is how
	/// <see cref="SparklineControl"/> has always behaved.
	/// </remarks>
	public enum ChartSizing
	{
		/// <summary>
		/// The data spans the whole plot, rescaling as points are added. The default.
		/// </summary>
		Stretch,

		/// <summary>
		/// Each point takes a fixed number of cells, so the plot grows with the data
		/// and earlier points do not move.
		/// </summary>
		FixedStep,
	}

	/// <summary>Which direction a series gradient runs in.</summary>
	/// <remarks>
	/// The library had two gradient meanings before this control: LineGraph coloured
	/// by position along the plot, Sparkline and BarGraph by value. Both are useful
	/// and they answer different questions - "where in the run is this?" against
	/// "how big is this?" - so the chart expresses both and lets each series choose.
	/// </remarks>
	public enum ChartGradientAxis
	{
		/// <summary>
		/// Along the plot, left to right: progression. The default, matching
		/// <see cref="LineGraphControl"/>.
		/// </summary>
		X,

		/// <summary>
		/// By value, bottom to top: magnitude. Low values take the first stop and
		/// high values the last, so a threshold is visible without reading the axis.
		/// </summary>
		Y,

		/// <summary>
		/// A diagonal blend of both positions.
		/// </summary>
		/// <remarks>
		/// One gradient sampled at the mean of the two positions, not a
		/// two-dimensional colour field: the result reads as a diagonal sweep. Most
		/// useful for scatter, where both coordinates carry information.
		/// </remarks>
		Both,
	}

	/// <summary>What an axis's numbers mean.</summary>
	public enum ChartAxisKind
	{
		/// <summary>Plain numbers.</summary>
		Numeric,

		/// <summary>DateTime ticks; labels are formatted as dates and times.</summary>
		Time,

		/// <summary>Indices into a list of category labels.</summary>
		Category,
	}

	/// <summary>Where the legend sits relative to the plot.</summary>
	public enum ChartLegendPosition
	{
		/// <summary>Above the plot.</summary>
		Top,

		/// <summary>Below the plot.</summary>
		Bottom,

		/// <summary>Left of the plot.</summary>
		Left,

		/// <summary>Right of the plot.</summary>
		Right,

		/// <summary>Not shown.</summary>
		None,
	}

	/// <summary>How a legend presents what a colour means.</summary>
	public enum ChartLegendStyle
	{
		/// <summary>One swatch and name per series.</summary>
		Swatches,

		/// <summary>
		/// A continuous bar of the series gradient, labelled with its ends.
		/// </summary>
		/// <remarks>
		/// For a series whose COLOUR carries the value - a gradient trace, a
		/// heatmap - where a single swatch would show one colour out of twenty
		/// and imply the rest do not exist.
		/// </remarks>
		ColorBar,
	}

	/// <summary>One datum: a position and an optional label.</summary>
	/// <param name="X">Position along the X axis.</param>
	/// <param name="Y">The value, measured against the Y axis.</param>
	/// <param name="Label">A category name or point annotation, if any.</param>
	public readonly record struct ChartPoint(double X, double Y, string? Label = null);

	/// <summary>Carries the point a selection or activation refers to.</summary>
	public sealed class ChartPointEventArgs : EventArgs
	{
		/// <summary>The point, or null when the selection was cleared.</summary>
		public ChartPoint? Point { get; init; }

		/// <summary>The series the point belongs to, or null when cleared.</summary>
		public ChartSeries? Series { get; init; }
	}

	/// <summary>Carries the visible X range after a zoom or pan.</summary>
	public sealed class ChartRangeEventArgs : EventArgs
	{
		/// <summary>Low end of the visible range.</summary>
		public double Min { get; init; }

		/// <summary>High end of the visible range.</summary>
		public double Max { get; init; }

		/// <summary>False when the chart has been reset to the full data range.</summary>
		public bool IsZoomed { get; init; }
	}

	/// <summary>
	/// A named set of points with its own appearance.
	/// </summary>
	/// <remarks>
	/// <see cref="PlotType"/> is per series and defaults to the chart's, which is
	/// what makes a combo chart - bars with a line over them - a configuration
	/// rather than a special case.
	/// </remarks>
	public sealed class ChartSeries
	{
		// Held only to touch the list: a feed appends on its own thread while the chart is drawn.
		private readonly object _pointsLock = new();
		private readonly List<ChartPoint> _points = new();

		/// <summary>Told after every change, so the chart that draws this series redraws itself.</summary>
		/// <remarks>Raised outside the lock, on whichever thread made the change.</remarks>
		internal Action? Changed { get; set; }

		/// <summary>The name shown in the legend and in hover readouts.</summary>
		public required string Name { get; init; }

		/// <summary>The series colour.</summary>
		public required Color Color
		{
			get => _color;
			set { if (Equals(_color, value)) return; _color = value; Changed?.Invoke(); }
		}

		private Color _color;

		/// <summary>How this series is drawn; null follows the chart's own setting.</summary>
		public ChartPlotType? PlotType
		{
			get => _plotType;
			set { if (Equals(_plotType, value)) return; _plotType = value; Changed?.Invoke(); }
		}

		private ChartPlotType? _plotType;

		/// <summary>Colours the series from a gradient instead of using <see cref="Color"/>.</summary>
		public ColorGradient? Gradient
		{
			get => _gradient;
			set { if (Equals(_gradient, value)) return; _gradient = value; Changed?.Invoke(); }
		}

		private ColorGradient? _gradient;

		/// <summary>
		/// Which direction <see cref="Gradient"/> runs in. Defaults to
		/// <see cref="ChartGradientAxis.X"/>.
		/// </summary>
		public ChartGradientAxis GradientAxis
		{
			get => _gradientAxis;
			set { if (Equals(_gradientAxis, value)) return; _gradientAxis = value; Changed?.Invoke(); }
		}

		private ChartGradientAxis _gradientAxis = ChartGradientAxis.X;

		/// <summary>Whether the series is drawn. The legend toggles this.</summary>
		public bool IsVisible
		{
			get => _isVisible;
			set { if (Equals(_isVisible, value)) return; _isVisible = value; Changed?.Invoke(); }
		}

		private bool _isVisible = true;

		/// <summary>
		/// Measures this series against the chart's secondary vertical axis.
		/// </summary>
		/// <remarks>
		/// For a series in different units from the rest - latency beside request
		/// rate - which on a shared scale flattens onto the floor and says nothing.
		/// </remarks>
		public bool UseSecondaryAxis
		{
			get => _useSecondaryAxis;
			set { if (Equals(_useSecondaryAxis, value)) return; _useSecondaryAxis = value; Changed?.Invoke(); }
		}

		private bool _useSecondaryAxis;

		/// <summary>The points, in the order given.</summary>
		public IReadOnlyList<ChartPoint> Points => _points;

		/// <summary>Colour boundaries, highest-first. Empty unless set.</summary>
		internal IReadOnlyList<ChartThreshold> Thresholds => _thresholds;

		private ChartThreshold[] _thresholds = Array.Empty<ChartThreshold>();

		/// <summary>
		/// Makes the series change colour past the given values.
		/// </summary>
		/// <param name="thresholds">The boundaries, in any order.</param>
		/// <remarks>
		/// Sorted highest-first so the first match wins, which is what makes
		/// overlapping boundaries read in the order a person would expect.
		/// Ignored when the series has a <see cref="Gradient"/>: both set is a
		/// contradiction, and the gradient is the more specific request.
		/// </remarks>
		public void SetThresholds(params ChartThreshold[] thresholds)
		{
			ArgumentNullException.ThrowIfNull(thresholds);
			_thresholds = thresholds.OrderByDescending(t => t.Above).ToArray();
			Changed?.Invoke();
		}

		/// <summary>Removes every colour boundary.</summary>
		public void ClearThresholds()
		{
			if (_thresholds.Length == 0) return;
			_thresholds = Array.Empty<ChartThreshold>();
			Changed?.Invoke();
		}

		/// <summary>The colour a value takes, honouring any thresholds.</summary>
		internal Color ColorForValue(double value)
		{
			foreach (var t in _thresholds)
			{
				if (value >= t.Above) return t.Color;
			}
			return Color;
		}

		/// <summary>Replaces the points.</summary>
		/// <param name="points">The new points. Non-finite coordinates are dropped.</param>
		public void SetPoints(IEnumerable<ChartPoint> points)
		{
			ArgumentNullException.ThrowIfNull(points);
			ReplacePoints(points.Where(p => IsFinite(p.X) && IsFinite(p.Y)));
		}

		/// <summary>Replaces the points with evenly spaced values, X running 0, 1, 2…</summary>
		/// <param name="yValues">The values. Non-finite ones are dropped.</param>
		public void SetValues(IEnumerable<double> yValues)
		{
			ArgumentNullException.ThrowIfNull(yValues);
			// Numbered after the filter, so a dropped value closes the gap rather than leaving a hole
			// in the X run.
			ReplacePoints(yValues.Where(IsFinite).Select((y, i) => new ChartPoint(i, y)));
		}

		/// <summary>Replaces the points with labelled categories, X being the index.</summary>
		/// <param name="data">Category name and value pairs.</param>
		public void SetCategories(IEnumerable<(string Category, double Value)> data)
		{
			ArgumentNullException.ThrowIfNull(data);
			ReplacePoints(data.Where(d => IsFinite(d.Value)).Select((d, i) => new ChartPoint(i, d.Value, d.Category)));
		}

		/// <summary>Replaces the points with a time series; X carries <see cref="DateTime.Ticks"/>.</summary>
		/// <param name="data">Timestamp and value pairs.</param>
		public void SetTimeSeries(IEnumerable<(DateTime When, double Value)> data)
		{
			ArgumentNullException.ThrowIfNull(data);
			ReplacePoints(data.Where(d => IsFinite(d.Value)).Select(d => new ChartPoint(d.When.Ticks, d.Value)));
		}

		/// <summary>Appends one point, for streaming data.</summary>
		/// <param name="point">The point. Ignored when either coordinate is non-finite.</param>
		public void AddPoint(ChartPoint point)
		{
			if (!IsFinite(point.X) || !IsFinite(point.Y)) return;
			lock (_pointsLock) { _points.Add(point); }
			Changed?.Invoke();
		}

		/// <summary>The grid a heatmap draws, or null when this is not one.</summary>
		/// <remarks>
		/// Indexed [row, column]. Kept apart from <see cref="Points"/> rather than
		/// folded into it: a heatmap cell is addressed by integer grid position,
		/// not a continuous X, and overloading a double to mean a column index is
		/// the kind of relabelling that bites later. Keeping it separate also means
		/// the line, area and bar paths never see it.
		/// </remarks>
		private double?[,]? _grid;

		/// <summary>Whether this series carries a heatmap grid.</summary>
		public bool HasGrid => _grid != null;

		/// <summary>Columns in the grid, or zero when there is none.</summary>
		public int GridWidth => _grid?.GetLength(1) ?? 0;

		/// <summary>Rows in the grid, or zero when there is none.</summary>
		public int GridHeight => _grid?.GetLength(0) ?? 0;

		/// <summary>
		/// The value at a grid position, or null where the grid has no value.
		/// </summary>
		/// <param name="x">Column, from the left.</param>
		/// <param name="y">Row, from the top.</param>
		public double? GridValue(int x, int y)
		{
			var grid = _grid;
			if (grid == null) return null;
			if ((uint)y >= (uint)grid.GetLength(0)) return null;
			if ((uint)x >= (uint)grid.GetLength(1)) return null;
			return grid[y, x];
		}

		/// <summary>Replaces the grid with a dense block of values.</summary>
		/// <param name="values">Indexed [row, column]. Non-finite values become holes.</param>
		public void SetGrid(double[,] values)
		{
			ArgumentNullException.ThrowIfNull(values);

			int rows = values.GetLength(0), cols = values.GetLength(1);
			var grid = new double?[rows, cols];
			for (int y = 0; y < rows; y++)
				for (int x = 0; x < cols; x++)
					if (IsFinite(values[y, x])) grid[y, x] = values[y, x];

			SetGridCells(grid);
		}

		/// <summary>
		/// Replaces the grid from scattered cells, sized to the largest given.
		/// </summary>
		/// <param name="cells">Column, row and value. Non-finite values are dropped.</param>
		/// <remarks>
		/// Cells nobody mentions stay holes rather than reading as zero, because a
		/// missing measurement and a measurement of zero are different facts.
		/// </remarks>
		public void SetGrid(IEnumerable<(int X, int Y, double Value)> cells)
		{
			ArgumentNullException.ThrowIfNull(cells);

			var kept = cells.Where(c => IsFinite(c.Value) && c.X >= 0 && c.Y >= 0).ToList();
			if (kept.Count == 0) { SetGridCells(null); return; }

			int cols = kept.Max(c => c.X) + 1;
			int rows = kept.Max(c => c.Y) + 1;

			var grid = new double?[rows, cols];
			foreach (var (x, y, value) in kept) grid[y, x] = value;

			SetGridCells(grid);
		}

		/// <summary>Removes the grid.</summary>
		public void ClearGrid() => SetGridCells(null);

		private void SetGridCells(double?[,]? grid)
		{
			if (grid == null && _grid == null) return;
			_grid = grid;
			Changed?.Invoke();
		}

		/// <summary>Removes every point.</summary>
		public void Clear()
		{
			lock (_pointsLock)
			{
				if (_points.Count == 0) return;
				_points.Clear();
			}
			Changed?.Invoke();
		}

		/// <summary>Swaps in new points at once, so a chart drawn meanwhile never shows half of them.</summary>
		private void ReplacePoints(IEnumerable<ChartPoint> points)
		{
			var kept = points.ToList();
			lock (_pointsLock)
			{
				_points.Clear();
				_points.AddRange(kept);
			}
			Changed?.Invoke();
		}

		/// <summary>A copy of the points, safe to walk while a feed adds more.</summary>
		internal List<ChartPoint> SnapshotPoints()
		{
			lock (_pointsLock) { return _points.ToList(); }
		}

		/// <summary>The newest point, or null when there is none.</summary>
		internal ChartPoint? LastPoint
		{
			get { lock (_pointsLock) { return _points.Count > 0 ? _points[^1] : null; } }
		}

		/// <summary>The point at an index, or null when there is none any more.</summary>
		internal ChartPoint? PointAt(int index)
		{
			lock (_pointsLock) { return (uint)index < (uint)_points.Count ? _points[index] : null; }
		}

		/// <summary>
		/// Keeps only the most recent <paramref name="max"/> points.
		/// </summary>
		/// <param name="max">How many points to keep. Negative counts as zero.</param>
		/// <remarks>For a live feed that would otherwise grow without bound.</remarks>
		public void TrimTo(int max)
		{
			if (max < 0) max = 0;
			lock (_pointsLock)
			{
				if (_points.Count <= max) return;
				_points.RemoveRange(0, _points.Count - max);
			}
			Changed?.Invoke();
		}

		/// <summary>
		/// True when a value can take part in arithmetic.
		/// </summary>
		/// <remarks>
		/// NaN and the infinities are dropped at the door. One of them reaching the
		/// axis bounds makes every tick on that axis NaN, so the whole chart goes
		/// blank from a single bad sample - which a metrics feed will eventually send.
		/// </remarks>
		private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
	}
}
