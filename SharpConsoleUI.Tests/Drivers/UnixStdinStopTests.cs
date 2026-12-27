// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Charlie
// Email: linux-charlie@ogmaintelligence.ai
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// A stopped reader must leave the terminal alone.
/// </summary>
/// <remarks>
/// Cancelling a token does not interrupt a read on a tty, so a reader parked in one stayed there after
/// Stop and took the first line typed for the program that was given the terminal next. With a readiness
/// wait the reader only reads when bytes are there, and Stop can wait for it to finish.
/// </remarks>
public class UnixStdinStopTests
{
	private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

	/// <summary>Hands out one chunk per read and records what was asked of it.</summary>
	private sealed class RecordingStream : Stream
	{
		private readonly Queue<string> _chunks;

		public RecordingStream(params string[] chunks) => _chunks = new Queue<string>(chunks);

		public int Reads { get; private set; }
		public byte[]? Buffer { get; private set; }
		public bool HasData => _chunks.Count > 0;

		public override int Read(byte[] buffer, int offset, int count)
		{
			Reads++;
			Buffer = buffer;
			if (_chunks.Count == 0)
				return 0;

			byte[] bytes = System.Text.Encoding.ASCII.GetBytes(_chunks.Dequeue());
			Array.Copy(bytes, 0, buffer, offset, bytes.Length);
			return bytes.Length;
		}

		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => 0;
		public override long Position { get => 0; set { } }
		public override void Flush() { }
		public override long Seek(long offset, SeekOrigin origin) => 0;
		public override void SetLength(long value) { }
		public override void Write(byte[] buffer, int offset, int count) { }
	}

	private static Task RunReader(
		Stream stream, Func<int, bool> wait, CancellationToken token, List<ConsoleKeyInfo> keys)
	{
		return Task.Run(() =>
		{
			using var reader = new UnixStdinReader(stream, new AnsiInputParser(), wait);
			reader.ReadLoop(
				token,
				onKey: key => { lock (keys) keys.Add(key); },
				onMouse: (_, _) => { },
				onPaste: _ => { },
				continuousButtonPressedHandler: (_, _) => { });
		});
	}

	[Fact]
	public void WithNoInput_NeverReads_AndEndsWhenCancelled()
	{
		using var cts = new CancellationTokenSource();
		using var waiting = new ManualResetEventSlim();
		var stream = new RecordingStream("a");
		var keys = new List<ConsoleKeyInfo>();

		var loop = RunReader(stream, _ => { waiting.Set(); Thread.Sleep(5); return false; }, cts.Token, keys);

		Assert.True(waiting.Wait(Limit));
		cts.Cancel();
		Assert.True(loop.Wait(Limit));
		Assert.Equal(0, stream.Reads);
	}

	[Fact]
	public void CancelledWhileInputBecomesReady_DoesNotRead()
	{
		using var cts = new CancellationTokenSource();
		var stream = new RecordingStream("a");
		var keys = new List<ConsoleKeyInfo>();

		var loop = RunReader(stream, _ => { cts.Cancel(); return true; }, cts.Token, keys);

		Assert.True(loop.Wait(Limit));
		Assert.Equal(0, stream.Reads);
	}

	[Fact]
	public void WithInput_DeliversTheKey_AndLeavesTheBufferZeroed()
	{
		using var cts = new CancellationTokenSource();
		var stream = new RecordingStream("a");
		var keys = new List<ConsoleKeyInfo>();

		var loop = RunReader(stream, _ => true, cts.Token, keys);

		Assert.True(loop.Wait(Limit)); // the stream ends after its one chunk
		Assert.Equal('a', Assert.Single(keys).KeyChar);
		Assert.NotNull(stream.Buffer);
		Assert.All(stream.Buffer!, b => Assert.Equal(0, b));
	}

	[Fact]
	public void LoneEscape_WithNothingFollowing_IsDeliveredWithoutASecondRead()
	{
		using var cts = new CancellationTokenSource();
		var stream = new RecordingStream("\x1b");
		var keys = new List<ConsoleKeyInfo>();

		var loop = RunReader(stream, _ => { Thread.Sleep(1); return stream.HasData; }, cts.Token, keys);

		Assert.True(SpinWait.SpinUntil(() => { lock (keys) return keys.Count == 1; }, Limit));
		cts.Cancel();
		Assert.True(loop.Wait(Limit));
		Assert.Equal(ConsoleKey.Escape, keys[0].Key);
		Assert.Equal(1, stream.Reads);
	}

	[Fact]
	public void WaitForReader_GivesUpAtTheLimit()
	{
		var never = new TaskCompletionSource();
		var clock = Stopwatch.StartNew();

		NetConsoleDriver.WaitForReader(never.Task, TimeSpan.FromMilliseconds(100));

		Assert.InRange(clock.Elapsed, TimeSpan.FromMilliseconds(80), Limit);
	}

	[Fact]
	public void WaitForReader_AcceptsNoReader_AndAFaultedOne()
	{
		NetConsoleDriver.WaitForReader(null, Limit);
		NetConsoleDriver.WaitForReader(Task.FromException(new InvalidOperationException()), Limit);
	}
}
