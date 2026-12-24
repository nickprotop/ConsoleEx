namespace TuiWorkbench;

/// <summary>Something to look at. Replace it with your own files, database or service.</summary>
internal static class SampleData
{
    public static Dictionary<string, string> Files() => new()
    {
        ["README.md"] = """
            # Welcome

            - **Tab** moves between the panes, and the mouse works everywhere.
            - Pick a file on the left and press **Enter** to open it.
            - In the editor, press **Enter** to type and **Esc** to stop.
            - The **Data** tab has 100,000 orders: click a header to sort, press **/** to filter.
            - In the **Charts** tab, point at the live chart for values and use the wheel to zoom.
            - Drag the lines between the panes to resize them.
            """,
        ["src/Order.cs"] = """
            namespace Shop;

            /// <summary>One line of the Data tab.</summary>
            public record Order(int Id, string Customer, string Product, decimal Total, DateTime Placed)
            {
                public bool IsLarge => Total >= 900m;
            }
            """,
        ["src/settings.json"] = """
            {
              "name": "workbench",
              "refreshSeconds": 1,
              "features": ["editor", "data", "charts"]
            }
            """,
        ["scripts/build.sh"] = """
            #!/usr/bin/env bash
            set -euo pipefail

            dotnet build --configuration Release
            echo "Done"
            """
    };

    public static readonly IReadOnlyList<Order> Orders = MakeOrders(100_000);

    private static Order[] MakeOrders(int count)
    {
        string[] customers = ["Ada", "Grace", "Linus", "Margaret", "Dennis"];
        string[] products = ["Keyboard", "Terminal", "Monitor", "Cable"];
        var random = new Random(1); // the same orders every time
        var start = new DateTime(2025, 1, 1);
        return Enumerable.Range(1, count).Select(id => new Order(
            id,
            customers[random.Next(random.Next(1, customers.Length + 1))],
            products[random.Next(products.Length)],
            random.Next(500, 100_000) / 100m,
            // Busiest in the middle of the day.
            start.AddDays(random.Next(365)).AddMinutes((random.Next(1440) + random.Next(1440)) / 2))).ToArray();
    }
}
