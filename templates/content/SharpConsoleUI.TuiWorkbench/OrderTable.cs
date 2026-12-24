using System.Collections.Specialized;
using System.Globalization;
using SharpConsoleUI;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;

namespace TuiWorkbench;

internal sealed record Order(int Id, string Customer, string Product, decimal Total, DateTime Placed);

/// <summary>
/// Gives the table its rows. The table asks only for what it shows, so the rows can just as well come from a
/// database, page by page.
/// </summary>
internal sealed class OrderTable : ITableDataSource
{
    private const decimal LargeOrder = 900m;

    private static readonly (string Header, int? Width, TextJustification Align, Func<Order, IComparable> Value, Func<Order, string> Text)[] Columns =
    [
        ("Id", 8, TextJustification.Right, order => order.Id, order => order.Id.ToString(CultureInfo.InvariantCulture)),
        ("Customer", null, TextJustification.Left, order => order.Customer, order => order.Customer),
        ("Product", null, TextJustification.Left, order => order.Product, order => order.Product),
        ("Total", 10, TextJustification.Right, order => order.Total, order => order.Total.ToString("0.00", CultureInfo.InvariantCulture)),
        ("Placed", 17, TextJustification.Left, order => order.Placed, order => order.Placed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
    ];

    private readonly IReadOnlyList<Order> _all;
    private IReadOnlyList<Order> _shown;

    public OrderTable(IReadOnlyList<Order> orders)
    {
        _all = orders;
        _shown = orders;
    }

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    public int RowCount => _shown.Count;
    public int ColumnCount => Columns.Length;
    public string GetColumnHeader(int columnIndex) => Columns[columnIndex].Header;
    public int? GetColumnWidth(int columnIndex) => Columns[columnIndex].Width;
    public TextJustification GetColumnAlignment(int columnIndex) => Columns[columnIndex].Align;
    public string GetCellValue(int rowIndex, int columnIndex) => Columns[columnIndex].Text(_shown[rowIndex]);
    public object GetRowTag(int rowIndex) => _shown[rowIndex];
    public Color? GetRowForegroundColor(int rowIndex) => _shown[rowIndex].Total >= LargeOrder ? Color.Yellow : null;

    public bool CanSort(int columnIndex) => true;

    public void Sort(int columnIndex, SortDirection direction)
    {
        var value = Columns[columnIndex].Value;
        Show(direction switch
        {
            SortDirection.Ascending => _all.OrderBy(value).ToArray(),
            SortDirection.Descending => _all.OrderByDescending(value).ToArray(),
            _ => _all
        });
    }

    public void ClearSort() => Show(_all);

    private void Show(IReadOnlyList<Order> rows)
    {
        _shown = rows;
        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
