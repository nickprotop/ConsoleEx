using System.Globalization;
using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Core;
using SharpConsoleUI.Drawing;
using SharpConsoleUI.Extensions;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Highlighting;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Rendering;
using SharpConsoleUI.Themes;

namespace ControlBoard;

/// <summary>One window, one grid, and a control in every box.</summary>
internal sealed class Board
{
	private const int HistoryLength = 120;

	private const string Code = """
		namespace Shop;

		/// <summary>One order.</summary>
		public record Order(int Id, decimal Total)
		{
		    // Large orders ship first.
		    public bool IsLarge => Total >= 900m;

		    public override string ToString()
		        => $"#{Id}: {Total:N2}";
		}
		""";

	private readonly ConsoleWindowSystem _system;
	private readonly Orders _orders = new();
	private readonly ChartControl _chart;
	private readonly List<(PanelControl Box, string Name)> _boxes = [];
	private readonly MarkupControl _status = Controls.Markup().WithMargin(0, 1, 0, 0).Build();
	private Color _boxColor;
	private Color _titleColor;

	/// <param name="boxColor">The color of the lines around the boxes.</param>
	/// <param name="titleColor">The color of their names.</param>
	public Board(ConsoleWindowSystem system, Color boxColor, Color titleColor)
	{
		_system = system;
		_boxColor = boxColor;
		_titleColor = titleColor;
		_status.SetContent(StatusLines());
		_chart = Fill(Controls.Chart()
			.WithRenderMode(ChartRenderMode.Braille)
			.WithYRange(0, 100)
			.WithLegend()
			.WithReferenceLine(90, Color.Red, "limit")
			.Interactive()
			.Build());
	}

	/// <summary>Shows the board alone on the screen.</summary>
	public void Show() => new WindowBuilder(_system)
		.WithTitle("Controls")
		.Maximized()
		.Frameless()
		.WithBackgroundGradient(
			ColorGradient.FromColors(new Color(16, 28, 58), new Color(8, 10, 24)),
			GradientDirection.Vertical)
		.AddControls(Contents("Quit", () => _system.Shutdown(), "Ctrl+Q"))
		.WithWindowThreadOnUI(async (_, token) => await UpdateChartAsync(token))
		.BuildAndShow();

	/// <summary>The menu, the boxes and the status bar, for any window.</summary>
	/// <param name="closeText">What the last entry of the File menu says.</param>
	/// <param name="close">What it does.</param>
	/// <param name="closeKey">The key that does the same, for the status bar.</param>
	public IWindowControl[] Contents(string closeText, Action close, string? closeKey = null)
	{
		var grid = Controls.Grid()
			.Columns(GridLength.Star(5), GridLength.Star(6), GridLength.Star(6), GridLength.Star(6))
			.Rows(GridLength.Star(12), GridLength.Star(14), GridLength.Star(13))
			.ColumnGap(1)
			.Place(Box("Chart", _chart), 0, 0, colSpan: 2)
			.Place(Box("Heatmap", Heatmap()), 0, 2)
			.Place(Box("Form", Form()), 0, 3)
			.Place(Box("Tree", Tree()), 1, 0)
			.Place(Box("Code editor", Editor()), 1, 1, colSpan: 2)
			.Place(Box("Pixels", Pixels()), 1, 3)
			.Place(Box("Table, 100,000 rows", Table()), 2, 0, colSpan: 3)
			.Place(Box("Bars and markup", BarsAndMarkup()), 2, 3)
			.WithAlignment(HorizontalAlignment.Stretch)
			.WithVerticalAlignment(VerticalAlignment.Fill)
			.Build();

		var menu = Controls.Menu()
			.Horizontal()
			.Sticky()
			.AddItem("File", file => file
				.AddItem("Save", Save)
				.AddSeparator()
				.AddItem(closeText, closeKey ?? "", close))
			.AddItem("Help", help => help
				.AddItem("About", () => _system.ToastService.Show("Every box is one control, or a few", NotificationSeverity.Info)))
			.Build();

		var status = Controls.StatusBar()
			.AddLeft("Tab", "Next control")
			.AddLeft("/", "Filter the table")
			.StickyBottom();
		if (closeKey != null) status.AddRight(closeKey, closeText, close);

		return [menu, grid, status.Build()];
	}

	#region The boxes

	/// <summary>Takes other colors, for an application that changes its theme while the board is open.</summary>
	public void Recolor(Color boxColor, Color titleColor)
	{
		(_boxColor, _titleColor) = (boxColor, titleColor);
		foreach (var (box, name) in _boxes)
		{
			box.Title = Title(name);
			box.BorderColor = boxColor;
		}
		_status.SetContent(StatusLines());
	}

	private string Title(string name) => $"[{_titleColor.ToMarkup()}]{name}[/]";

	private IWindowControl Box(string name, params IWindowControl[] controls)
	{
		var panel = Controls.Panel()
			.WithHeader(Title(name))
			.HeaderLeft()
			.Rounded()
			.WithBorderColor(_boxColor)
			.WithPadding(1, 0)
			.StretchHorizontal()
			.FillVertical();
		foreach (var control in controls) panel.AddControl(control);
		var box = panel.Build();
		_boxes.Add((box, name));
		return box;
	}

	private ChartControl Heatmap()
	{
		double[,] perHour = _orders.PerHour();
		return Fill(Controls.Chart()
			.WithYRange(0, perHour.Cast<double>().Max())
			.AddHeatmap("Orders", perHour, ColorGradient.Predefined["spectrum"])
			.Build());
	}

	private IWindowControl[] Form() =>
	[
		Controls.Prompt("Name: ").WithInput("Ada").WithInputWidth(18).Build(),
		Controls.Dropdown("Mode: ").AddItems("Balanced", "Fast", "Quiet").SelectedIndex(0).Build(),
		Controls.DatePicker("Date: ").WithFormat("yyyy-MM-dd").WithSelectedDate(new DateTime(2027, 1, 4)).Build(),
		Controls.TimePicker("Time: ").WithCulture(CultureInfo.InvariantCulture).WithSelectedTime(new TimeSpan(9, 30, 0)).Build(),
		Controls.Slider().WithRange(0, 100).WithValue(60).ShowValueLabel().Horizontal().WithMargin(0, 1, 0, 1).Build(),
		Controls.Checkbox("Scale automatically").Checked().Build(),
		Controls.Checkbox("Send a report").Build(),
		Controls.Button("Save").OnClick((_, _) => Save()).WithMargin(1, 1, 0, 0).Build()
	];

	private static TreeControl Tree()
	{
		var tree = Controls.Tree()
			.WithGuide(TreeGuide.Line)
			.WithVerticalAlignment(VerticalAlignment.Fill)
			.Build();
		var root = tree.AddRootNode("Shop");
		var source = root.AddChild("src");
		foreach (string file in new[] { "Order.cs", "Cart.cs", "settings.json" }) source.AddChild(file);
		root.AddChild("tests").AddChild("OrderTests.cs");
		root.AddChild("scripts").AddChild("build.sh");
		root.AddChild("README.md");
		return tree;
	}

	private static MultilineEditControl Editor()
	{
		var editor = Fill(Controls.MultilineEdit().WithLineNumbers().WithHighlightCurrentLine().Build());
		editor.SyntaxHighlighter = SyntaxHighlighters.For("cs");
		editor.Content = Code;
		return editor;
	}

	private TableControl Table() => Controls.Table()
		.WithDataSource(_orders)
		.Interactive()
		.WithFiltering()
		.StretchHorizontal()
		.WithVerticalAlignment(VerticalAlignment.Fill)
		.Build();

	private IWindowControl[] BarsAndMarkup() =>
	[
		Bar("CPU ", 42, ColorRole.Success),
		Bar("Mem ", 73, ColorRole.Warning),
		Bar("Disk", 91, ColorRole.Danger),
		_status
	];

	private List<string> StatusLines()
	{
		string green = Readable(Color.Green), yellow = Readable(Color.Yellow), red = Readable(Color.Red), cyan = Readable(Color.Cyan1);
		return
		[
			$"[{green}]●[/] web-01 [bold]ok[/]",
			$"[{yellow}]●[/] api latency [{yellow}]182 ms[/]",
			$"[{green}]●[/] backup [dim]finished[/]",
			$"[{red}]●[/] cache miss [bold {red}]41%[/]",
			$"[{green}]●[/] scaled to [{cyan}]4 workers[/]",
			$"[{green}]●[/] certificate [underline]renewed[/]"
		];
	}

	/// <summary>The color, or a darker one of the same kind on a window so light that it could not be read.</summary>
	private string Readable(Color color) => PaletteColors.EnsureContrastRatio(color, _system.Theme.WindowBackgroundColor).ToMarkup();

	private static BarGraphControl Bar(string label, double value, ColorRole role) => Controls.BarGraph()
		.WithLabel(label)
		.WithValue(value)
		.WithMaxValue(100)
		.WithValueFormat("0")
		.WithColorRole(role)
		.Build();

	/// <summary>A canvas drawn in pixels, two in every cell.</summary>
	private static CanvasControl Pixels()
	{
		var night = new Color(9, 12, 34);
		var dusk = new Color(150, 62, 96);
		var canvas = Fill(Controls.Canvas().AutoSize().Build());
		canvas.Paint += (_, _) =>
		{
			var pixels = canvas.Pixels;
			int width = pixels.Width, height = pixels.Height;
			for (int y = 0; y < height; y++)
				pixels.FillRect(0, y, width, 1, PixelSurface.Lerp(night, dusk, (double)y / height));

			var random = new Random(7); // the same stars every time
			for (int star = 0; star < 12; star++)
				pixels.Set(random.Next(width), random.Next(height / 2), Color.White);

			double sunX = width * 0.68, sunY = height * 0.5;
			pixels.Glow(sunX, sunY, height * 0.62, new Color(255, 180, 90), 0.55);
			pixels.FillCircle(sunX, sunY, height * 0.24, new Color(255, 214, 130));

			for (int x = 0; x < width; x++)
			{
				int far = (int)(height * (0.74 + 0.10 * Math.Sin(x / 5.0) + 0.05 * Math.Sin(x / 2.3)));
				int near = (int)(height * (0.86 + 0.06 * Math.Sin(x / 7.0 + 2)));
				pixels.FillRect(x, far, 1, height - far, new Color(52, 34, 84));
				pixels.FillRect(x, near, 1, height - near, new Color(20, 16, 44));
			}
			canvas.PresentPixels(night);
		};
		return canvas;
	}

	private static T Fill<T>(T control) where T : IWindowControl
	{
		control.HorizontalAlignment = HorizontalAlignment.Stretch;
		control.VerticalAlignment = VerticalAlignment.Fill;
		return control;
	}

	#endregion

	private void Save() => _system.ToastService.Show("Saved", NotificationSeverity.Success);

	/// <summary>Moves the chart one step every second. It runs on the UI thread, so it changes the series directly.</summary>
	public async Task UpdateChartAsync(CancellationToken token)
	{
		(ChartSeries Series, double Middle, double Height, double Speed)[] lines =
		[
			(_chart.AddSeries("Requests", Color.Cyan1), 56, 24, 9),
			(_chart.AddSeries("Latency", new Color(255, 190, 70)), 40, 16, 14),
			(_chart.AddSeries("Errors", new Color(255, 110, 170)), 14, 7, 6)
		];
		for (int step = 0; !token.IsCancellationRequested; step++)
		{
			foreach (var line in lines)
				line.Series.SetValues(Enumerable.Range(step, HistoryLength)
					.Select(i => line.Middle + line.Height * Math.Sin(i / line.Speed) + 3 * Math.Sin(i * 1.7)).ToList());
			await Task.Delay(1000, token);
		}
	}
}
