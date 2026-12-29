using System.Collections.Specialized;
using System.Globalization;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;

namespace ControlBoard;

internal sealed record Order(int Id, string Customer, string Product, decimal Total, DateTime Placed);

/// <summary>100,000 orders. The table asks only for the rows it shows.</summary>
internal sealed class Orders : ITableDataSource
{
	private const int Count = 100_000;

	private static readonly string[] Headers = ["Id", "Customer", "Product", "Total", "Placed"];
	private static readonly int?[] Widths = [8, null, null, 10, 17];

	public IReadOnlyList<Order> All { get; } = Make();

	/// <summary>Never raised: these orders do not change.</summary>
	public event NotifyCollectionChangedEventHandler? CollectionChanged { add { } remove { } }

	public int RowCount => All.Count;
	public int ColumnCount => Headers.Length;
	public string GetColumnHeader(int columnIndex) => Headers[columnIndex];
	public int? GetColumnWidth(int columnIndex) => Widths[columnIndex];

	public TextJustification GetColumnAlignment(int columnIndex) =>
		Headers[columnIndex] is "Id" or "Total" ? TextJustification.Right : TextJustification.Left;

	public string GetCellValue(int rowIndex, int columnIndex)
	{
		var order = All[rowIndex];
		return Headers[columnIndex] switch
		{
			"Id" => order.Id.ToString(CultureInfo.InvariantCulture),
			"Customer" => order.Customer,
			"Product" => order.Product,
			"Total" => order.Total.ToString("0.00", CultureInfo.InvariantCulture),
			_ => order.Placed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
		};
	}

	/// <summary>How many orders came in each hour of each day of the week.</summary>
	public double[,] PerHour()
	{
		var counts = new double[7, 24];
		foreach (var order in All) counts[(int)order.Placed.DayOfWeek, order.Placed.Hour]++;
		return counts;
	}

	private static Order[] Make()
	{
		string[] customers = ["Ada", "Grace", "Linus", "Margaret", "Dennis"];
		string[] products = ["Keyboard", "Terminal", "Monitor", "Cable"];
		var random = new Random(1); // the same orders every time
		var start = new DateTime(2025, 1, 1);
		return Enumerable.Range(1, Count).Select(id => new Order(
			id,
			customers[random.Next(customers.Length)],
			products[random.Next(products.Length)],
			random.Next(500, 100_000) / 100m,
			// Busiest in the middle of the day.
			start.AddDays(random.Next(365)).AddMinutes((random.Next(1440) + random.Next(1440)) / 2))).ToArray();
	}
}
