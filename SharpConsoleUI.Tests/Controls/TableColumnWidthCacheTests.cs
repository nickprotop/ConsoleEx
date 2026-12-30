// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>The remembered column widths, while another thread changes the rows.</summary>
public class TableColumnWidthCacheTests
{
	private static readonly TableWidthLayout Layout = new(40, false, null, 0, false, 0, 10, null);

	private sealed class Source : ITableWidthSource
	{
		public string Cell = "short";
		public Action? OnRead;
		public int ColumnCount => 1;
		public int RowCount => 1;
		public int? GetFixedWidth(int column) => null;
		public int? GetMinWidth(int column) => null;
		public bool Wraps(int column) => false;
		public string GetHeader(int column) => "A";
		public string? GetCellPrefix(int row, int column) => null;

		public string? GetCell(int row, int column)
		{
			string read = Cell;
			OnRead?.Invoke();
			return read;
		}
	}

	private static TableColumnWidthCalculator Calculator() => new(new TextMeasurementCache(text => text.Length));

	/// <summary>Rows that change during the calculation make its result old, so it isn't remembered.</summary>
	[Fact]
	public void ChangeDuringTheCalculation_IsMeasuredNextTime()
	{
		var calculator = Calculator();
		var source = new Source();
		source.OnRead = () =>
		{
			source.OnRead = null;
			source.Cell = "much longer";
			calculator.Invalidate();
		};

		Assert.Equal([5], calculator.Compute(source, Layout, useCache: true));
		Assert.Equal([11], calculator.Compute(source, Layout, useCache: true));
	}

	[Fact]
	public void ChangeFromAnotherThread_NeverLosesTheWidths()
	{
		var calculator = Calculator();
		var source = new Source();
		bool stop = false;
		var changes = Task.Run(() =>
		{
			while (!Volatile.Read(ref stop)) calculator.Invalidate();
		});

		try
		{
			for (int i = 0; i < 1_000_000; i++)
			{
				if (calculator.Compute(source, Layout, useCache: true) is not [5])
					Assert.Fail($"no widths in round {i}");
			}
		}
		finally
		{
			Volatile.Write(ref stop, true);
		}
		Assert.True(changes.Wait(TimeSpan.FromSeconds(10)));
	}
}
