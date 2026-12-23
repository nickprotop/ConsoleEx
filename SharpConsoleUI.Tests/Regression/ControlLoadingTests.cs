// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Flows;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Video;
using Xunit;
using Ctl = SharpConsoleUI.Builders.Controls;

namespace SharpConsoleUI.Tests.Regression;

/// <summary>Loads, playback and flows that are replaced or thrown away while still running.</summary>
public class ControlLoadingTests : ControlAuditBase
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

	private static async Task Eventually(Func<bool> condition, string what)
	{
		var clock = Stopwatch.StartNew();
		while (!condition())
		{
			Assert.True(clock.Elapsed < Patience, $"Never happened: {what}");
			await Task.Delay(10);
		}
	}

	/// <summary>A local web server that answers each path when the test says so.</summary>
	private sealed class SlowServer : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
		private readonly Func<string, Task<(string Type, byte[] Body)>> _answer;
		public string Root { get; }

		public SlowServer(Func<string, Task<(string, byte[])>> answer)
		{
			_answer = answer;
			_listener.Start();
			Root = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
			_ = Accept();
		}

		private async Task Accept()
		{
			try { while (true) _ = Serve(await _listener.AcceptTcpClientAsync()); }
			catch (Exception e) when (e is ObjectDisposedException or SocketException or InvalidOperationException) { }
		}

		private async Task Serve(TcpClient client)
		{
			try
			{
				using (client)
				{
					var stream = client.GetStream();
					using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
					string path = (await reader.ReadLineAsync())!.Split(' ')[1].TrimStart('/');
					while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
					var (type, body) = await _answer(path);
					await stream.WriteAsync(Encoding.ASCII.GetBytes(
						$"HTTP/1.1 200 OK\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
					await stream.WriteAsync(body);
				}
			}
			catch (IOException) { } // the control hung up, which is what these tests make it do
		}

		public void Dispose() => _listener.Stop();
	}

	private static (string, byte[]) Page(string html) => ("text/html", Encoding.UTF8.GetBytes(html));

	#region Web pages

	[Fact]
	public async Task ALoadThatWasReplaced_LeavesTheNewOneAlone()
	{
		var never = new TaskCompletionSource<(string, byte[])>();
		var second = new TaskCompletionSource<(string, byte[])>();
		using var server = new SlowServer(path => path == "first" ? never.Task : second.Task);
		var html = new HtmlControl();
		Show(html);
		int completed = 0;
		html.LoadingCompleted += (_, _) => Interlocked.Increment(ref completed);

		var one = html.LoadUrlAsync(server.Root + "first");
		var two = html.LoadUrlAsync(server.Root + "second");
		await one.WaitAsync(Patience);

		Assert.True(html.IsLoading);
		Assert.Contains("second", html.LoadingStatus);
		Assert.Equal(0, Volatile.Read(ref completed));

		second.SetResult(Page("<p>arrived</p>"));
		await two.WaitAsync(Patience);
		Assert.False(html.IsLoading);
		await Eventually(() => Volatile.Read(ref completed) == 1, "the second load reports its end");
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ContentSetDuringALoad_EndsTheLoad(bool byTogglingImages)
	{
		var never = new TaskCompletionSource<(string, byte[])>();
		using var server = new SlowServer(_ => never.Task);
		var html = new HtmlControl { ShowImages = false };
		Show(html);
		html.SetContent("<p>before</p>");
		int completed = 0;
		html.LoadingCompleted += (_, _) => Interlocked.Increment(ref completed);

		var load = html.LoadUrlAsync(server.Root + "page");
		if (byTogglingImages) html.ShowImages = true; else html.SetContent("<p>mine</p>");
		await load.WaitAsync(Patience);

		Assert.False(html.IsLoading);
		await Eventually(() => html.LoadingStatus == null, "the banner goes");
		await Eventually(() => Volatile.Read(ref completed) == 1, "the load that was cut short reports its end");
		Assert.Contains(byTogglingImages ? "before" : "mine", html.RawHtml);
	}

	[Fact]
	public async Task ALoadTheAppCancels_StillReportsItsEnd()
	{
		var never = new TaskCompletionSource<(string, byte[])>();
		using var server = new SlowServer(_ => never.Task);
		using var cancel = new CancellationTokenSource();
		var html = new HtmlControl();
		Show(html);
		int completed = 0;
		html.LoadingCompleted += (_, _) => Interlocked.Increment(ref completed);

		var load = html.LoadUrlAsync(server.Root + "page", cancel.Token);
		cancel.Cancel();
		await load.WaitAsync(Patience);

		Assert.False(html.IsLoading);
		Assert.Null(html.LoadingStatus);
		await Eventually(() => Volatile.Read(ref completed) == 1, "the cancelled load reports its end");
	}

	[Fact]
	public async Task LinksCanBeReadWhileThePageIsLaidOutAgain()
	{
		var html = new HtmlControl { ShowImages = false };
		Show(html);
		string page = string.Concat(Enumerable.Range(0, 60).Select(i => $"<p><a href='http://x/{i}'>link {i}</a></p>"));
		html.SetContent(page);
		html.FocusedLinkIndex = 3;

		using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(2));
		var layouts = Task.Run(() => { while (!stop.IsCancellationRequested) html.SetContent(page); });
		while (!stop.IsCancellationRequested && !layouts.IsFaulted)
		{
			int seen = 0;
			foreach (var link in html.GetAllLinks()) { Assert.NotNull(link.link.Url); seen++; }
			Assert.Equal(60, seen);
		}
		await layouts.WaitAsync(Patience);
	}

	[Fact]
	public async Task ImagesArriving_KeepThePageBackground()
	{
		byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
		using var server = new SlowServer(path => Task.FromResult(path == "dot.png"
			? ("image/png", png)
			: Page("<body bgcolor='#102030'><p>words</p><img src='dot.png' width='8' height='16'></body>")));
		var html = new HtmlControl { UsePageBackground = true, ShowImages = true };
		Show(html);
		int completed = 0;
		html.LoadingCompleted += (_, _) => Interlocked.Increment(ref completed);

		await html.LoadUrlAsync(server.Root + "page").WaitAsync(Patience);
		await Eventually(() => Volatile.Read(ref completed) == 1, "the images are in");

		// Read before any paint, which would lay the page out again by another path.
		var words = html.LayoutLines.First(l => l.Cells is { Length: > 0 } && l.Cells.Any(c => c.Character.ToString() == "w"));
		Assert.Equal(new Color(0x10, 0x20, 0x30), words.Cells.First(c => c.Character.ToString() == "w").Background);
	}

	[Fact]
	public void ASelection_IsDroppedWhenItsLinesBecomeOtherText()
	{
		var html = new HtmlControl { ShowImages = false };
		Show(html);
		html.SetContent("<p>one two three four five six seven eight nine ten eleven twelve thirteen fourteen</p>");
		Render(); Render();
		int row = Array.FindIndex(html.LayoutLines, l => l.Cells?.Length > 12) + html.LayoutLines[0].Y;
		Press(0, row); Drag(9, row); Release(9, row);
		Assert.True(html.HasSelection);
		string chosen = html.GetSelectedText();

		html.BlockSpacing += 3; // same width, but the lines move down
		if (html.HasSelection) Assert.Equal(chosen, html.GetSelectedText());

		Press(0, row); Drag(9, row); Release(9, row);
		string again = html.GetSelectedText();
		html.ForegroundColor = Color.Red; // the same lines in another colour
		Render();
		Assert.True(html.HasSelection);
		Assert.Equal(again, html.GetSelectedText());
	}

	[Fact]
	public async Task ASelection_IsDroppedWhenTheWindowNarrows()
	{
		var html = new HtmlControl { ShowImages = false };
		Show(html);
		html.SetContent("<p>one two three four five six seven eight nine ten eleven twelve thirteen fourteen</p>");
		await Settle(html);
		int index = Array.FindLastIndex(html.LayoutLines, l => l.Cells?.Length > 5);
		int row = html.LayoutLines[index].Y;
		Press(0, row); Drag(5, row); Release(5, row);
		string chosen = html.GetSelectedText();
		Assert.NotEmpty(chosen);

		int before = html.LayoutLines.Length;
		Window.Width = 24;
		Render();
		await Eventually(() => html.LayoutLines.Length != before, "the page is laid out at the new width");

		Assert.True(!html.HasSelection || html.GetSelectedText() == chosen, $"'{chosen}' became '{html.GetSelectedText()}'");
	}

	private async Task Settle(HtmlControl html)
	{
		Render();
		await Task.Delay(300); // the pause the control waits for before laying out at a new width
		Render();
		Assert.NotEmpty(html.LayoutLines);
	}

	#endregion

	#region Log table

	[Fact]
	public void ANewEntry_GoesWhereTheSortPutsIt()
	{
		Show(Ctl.Markup("window").Build());
		var log = new LogService { MinimumLevel = LogLevel.Trace };
		log.Log(LogLevel.Information, "b");
		log.Log(LogLevel.Information, "d");
		using var source = new LogTableDataSource(log);
		source.AttachSystem(System);
		source.Sort(3, SortDirection.Descending);

		log.Log(LogLevel.Information, "c");
		log.Log(LogLevel.Information, "e");
		System.DrainPendingUIActionsForTest();

		Assert.Equal(new[] { "e", "d", "c", "b" }, Enumerable.Range(0, source.RowCount).Select(r => source.GetCellValue(r, 3)));
	}

	[Fact]
	public void ARowInsertedAboveTheCursor_LeavesTheCursorOnItsEntry()
	{
		Show(Ctl.Markup("window").Build());
		var log = new LogService { MinimumLevel = LogLevel.Trace };
		log.Log(LogLevel.Information, "b");
		log.Log(LogLevel.Information, "d");
		using var source = new LogTableDataSource(log);
		source.AttachSystem(System);
		source.Sort(3, SortDirection.Descending);
		var table = new TableControl { DataSource = source };
		Show(table);
		table.SelectedRowIndex = 1;

		log.Log(LogLevel.Information, "e");
		System.DrainPendingUIActionsForTest();

		Assert.Equal("b", source.GetCellValue(table.SelectedRowIndex, 3));
	}

	[Fact]
	public void ADisposedLogTable_IgnoresWhatWasAlreadyOnItsWay()
	{
		Show(Ctl.Markup("window").Build());
		var log = new LogService { MinimumLevel = LogLevel.Trace };
		var source = new LogTableDataSource(log);
		source.AttachSystem(System);
		int changes = 0;
		source.CollectionChanged += (_, _) => changes++;

		log.Log(LogLevel.Information, "late");
		log.ClearLogs();
		source.Dispose();
		System.DrainPendingUIActionsForTest();

		Assert.Equal(0, changes);
	}

	#endregion

	#region Flows

	[Fact]
	public async Task AFlowStartedRightAfterAnother_KeepsItsStep()
	{
		var flow = new FlowControl { Placeholder = Ctl.Markup("idle").Build() };
		Show(flow);
		await flow.Run(_ => Task.FromResult(1)).WaitAsync(Patience);

		var body = Ctl.Markup("second step").Build();
		var stay = new TaskCompletionSource<int>();
		var second = flow.Run(_ => stay.Task);
		flow.ShowStep(Array.Empty<IWindowControl>(), body, Array.Empty<IWindowControl>(), "step");
		System.DrainPendingUIActionsForTest(); // the first run's "back to idle" arrives now

		Assert.Contains(body, flow.GetChildren());
		stay.SetResult(2);
		await second.WaitAsync(Patience);
		System.DrainPendingUIActionsForTest();
		Assert.Contains(flow.Placeholder, flow.GetChildren());
	}

	[Fact]
	public async Task AFlowCanBeTakenOutWhileItEnds()
	{
		Show(Ctl.Markup("window").Build());
		var clock = Stopwatch.StartNew();
		while (clock.Elapsed < TimeSpan.FromSeconds(3))
		{
			var flow = new FlowControl();
			Window.AddControl(flow);
			var end = new TaskCompletionSource<int>();
			var run = flow.Run(_ => end.Task);
			var finish = Task.Run(() => end.SetResult(1));
			flow.Container = null; // threw ObjectDisposedException when it met the end of the run
			await finish;
			await run.WaitAsync(Patience);
			Window.RemoveContent(flow);
			System.DrainPendingUIActionsForTest();
		}
	}

	#endregion

	#region Video

	/// <summary>Skipped where ffmpeg is not installed.</summary>
	private sealed class FfmpegFactAttribute : FactAttribute
	{
		public FfmpegFactAttribute()
		{
			if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/ffmpeg") || !File.Exists("/usr/bin/ffprobe"))
				Skip = "Needs Linux with ffmpeg.";
		}
	}

	private static string MakeVideo()
	{
		string path = Path.Combine(Path.GetTempPath(), $"cxvideo-{Guid.NewGuid():N}.avi");
		using var make = Process.Start(new ProcessStartInfo("ffmpeg",
			$"-v quiet -f lavfi -i testsrc=duration=60:size=64x48:rate=10 -c:v mpeg4 {path}") { RedirectStandardInput = true })!;
		Assert.True(make.WaitForExit(20000));
		return path;
	}

	private static int DecodersOf(string path)
	{
		int count = 0;
		foreach (var dir in Directory.GetDirectories("/proc").Where(d => char.IsDigit(Path.GetFileName(d)[0])))
			try { if (File.ReadAllText(Path.Combine(dir, "cmdline")).Contains(path)) count++; }
			catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
		return count;
	}

	[FfmpegFact]
	public async Task StoppingAVideoThatIsStarting_LeavesNoDecoder()
	{
		Show(Ctl.Markup("window").Build());
		string path = MakeVideo();
		try
		{
			foreach (int wait in new[] { 0, 40, 80, 120, 160 })
			{
				var video = new VideoControl { Source = path };
				Window.AddControl(video);
				video.Play();
				await Task.Delay(wait);
				video.Dispose();
				Window.RemoveContent(video);
			}
			await Task.Delay(2500); // long enough for a late start to show itself
			await Eventually(() => DecodersOf(path) == 0, "every ffmpeg is gone");
		}
		finally { File.Delete(path); }
	}

	[FfmpegFact]
	public async Task RestartingAVideo_KeepsItPlaying()
	{
		string path = MakeVideo();
		var video = new VideoControl { Source = path };
		try
		{
			Show(video);
			for (int i = 0; i < 12; i++)
			{
				video.Stop();
				video.Play();
				await Task.Delay(60 + i * 20);
				System.DrainPendingUIActionsForTest();
				Assert.Equal(VideoPlaybackState.Playing, video.PlaybackState);
			}
			await Eventually(() => video.CurrentTime > 0.3, "frames keep coming");
			System.DrainPendingUIActionsForTest();
			Assert.Equal(VideoPlaybackState.Playing, video.PlaybackState);
			Assert.Equal(1, DecodersOf(path));
		}
		finally { video.Dispose(); File.Delete(path); }
	}

	#endregion
}
