// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Diagnostics;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Video;

namespace SharpConsoleUI.Controls
{
	public partial class VideoControl
	{
		#region Playback Lifecycle

		private void StartPlayback()
		{
			StartPlaybackAtTime(0);
		}

		private void StartPlaybackAtTime(double seekTime)
		{
			StopPlayback();

			if (string.IsNullOrEmpty(_source)) return;

			_playbackCts = new CancellationTokenSource();
			_frameCount = 0;
			_currentTime = seekTime;
			PlaybackState = VideoPlaybackState.Playing;

			var ct = _playbackCts.Token;
			string source = _source;
			_ = Task.Run(() => PlaybackLoopAsync(source, seekTime, ct), ct);
		}

		private void StopPlayback()
		{
			_playbackCts?.Cancel();
			_playbackCts?.Dispose();
			_playbackCts = null;

			// The lock waits for a frame being handed over. After it the cancelled loop delivers
			// nothing more: it looks at its token under the same lock.
			IVideoFrameSink? sink;
			lock (_frameLock)
			{
				_frameReader?.Dispose();
				_frameReader = null;
				sink = _sink;
			}

			// Release any terminal-side state held by the sink (e.g. transmitted Kitty images)
			// without destroying the sink itself — the user may press Play again and we want
			// the mode resolution to stick.
			sink?.OnStopped();

			PlaybackState = VideoPlaybackState.Stopped;
		}

		private void RestartPlayback()
		{
			if (_playbackState == VideoPlaybackState.Stopped) return;
			double savedTime = _currentTime;
			StartPlaybackAtTime(savedTime);
		}

		#endregion

		#region Playback Loop

		// A stop or a restart can come at any await and during any blocking call below, and then the
		// control's fields belong to the next playback. So the loop keeps its own reader and frame
		// count, disposes the reader itself, and publishes only while its token is live.
		private async Task PlaybackLoopAsync(string source, double startTime, CancellationToken ct)
		{
			VideoFrameReader? reader = null;
			try
			{
				// Check FFmpeg availability first — show friendly message if missing
				if (!VideoFrameReader.IsFfmpegAvailable())
				{
					Container?.GetConsoleWindowSystem?.EnqueueOnUIThread(() =>
					{
						if (ct.IsCancellationRequested) return;
						ErrorMessage = VideoDefaults.FfmpegNotFoundMessage;
						PlaybackState = VideoPlaybackState.Stopped;
					}, "videoControl.PlaybackLoopAsync");
					return;
				}

				// Clear any previous error (only if it was a transient one like FFmpeg-not-found;
				// the Kitty-fallback warning surfaced by ResolveSink is intentional and sticky)
				Container?.GetConsoleWindowSystem?.EnqueueOnUIThread(() =>
				{
					if (ErrorMessage == VideoDefaults.FfmpegNotFoundMessage)
						ErrorMessage = null;
				}, "videoControl.PlaybackLoopAsync");

				// Determine target cell size from current layout bounds
				int cellCols = Math.Max(1, ActualWidth - Margin.Left - Margin.Right);
				int cellRows = Math.Max(1, ActualHeight - Margin.Top - Margin.Bottom);

				// If control hasn't been laid out yet, use reasonable defaults
				if (cellCols <= 1 || cellRows <= 1)
				{
					cellCols = VideoDefaults.FallbackCellCols;
					cellRows = VideoDefaults.FallbackCellRows;
				}

				IVideoFrameSink sink;
				lock (_frameLock)
				{
					ct.ThrowIfCancellationRequested();
					sink = ResolveSink();
				}
				var (pixW, pixH) = sink.GetPreferredPixelSize(cellCols, cellRows);

				// Ensure even dimensions (FFmpeg requirement for many codecs)
				pixW = Math.Max(2, pixW + (pixW % 2));
				pixH = Math.Max(2, pixH + (pixH % 2));

				reader = VideoFrameReader.Open(source, pixW, pixH, startTime);
				lock (_frameLock)
				{
					ct.ThrowIfCancellationRequested();
					_frameReader = reader;
				}

				long frame = 0;
				double fps = Math.Min(reader.Fps, _targetFps);
				double spf = 1.0 / fps; // seconds per frame
				var frameBuffer = new byte[reader.FrameSize];

				var sw = Stopwatch.StartNew();

				while (!ct.IsCancellationRequested)
				{
					// Handle pause — stop the stopwatch to freeze elapsed time
					if (_playbackState == VideoPlaybackState.Paused)
					{
						sw.Stop();
						await Task.Delay(VideoDefaults.PausePollDelayMs, ct);
						continue;
					}

					// Resume: restart stopwatch if it was stopped by pause
					if (!sw.IsRunning)
						sw.Start();

					double targetTime = frame * spf;
					double elapsed = sw.Elapsed.TotalSeconds;

					// If we're behind, skip frames (but cap skips)
					if (elapsed > targetTime + spf * VideoDefaults.FrameSkipThreshold)
					{
						long expectedFrame = (long)(elapsed / spf);
						long framesToSkip = Math.Min(
							expectedFrame - frame,
							VideoDefaults.MaxFrameSkip);

						for (long i = 0; i < framesToSkip && !ct.IsCancellationRequested; i++)
						{
							if (!await reader.ReadFrameAsync(frameBuffer, ct))
							{
								HandlePlaybackEnd(ct);
								return;
							}
							frame++;
						}
					}

					// Read next frame
					if (!await reader.ReadFrameAsync(frameBuffer, ct))
					{
						HandlePlaybackEnd(ct);
						return;
					}

					// Hand the frame to the sink (cell mode: renders to cells; Kitty mode:
					// transmits to terminal). The sink is thread-safe against concurrent Paint.
					// We pass the target cell dimensions explicitly so the Kitty sink transmits
					// at the correct placement size on the very first frame — a Paint hasn't
					// necessarily run yet when the first frame arrives.
					var bg = Container?.BackgroundColor ?? Color.Black;
					frame++;
					lock (_frameLock)
					{
						ct.ThrowIfCancellationRequested();
						sink.IngestFrame(frameBuffer, reader.Width, reader.Height, cellCols, cellRows, bg);
						_frameCount = frame;
						_currentTime = startTime + frame * spf;
					}

					// Signal repaint
					Invalidate(Invalidation.Relayout);

					// Sleep until next frame target time
					double nextTarget = frame * spf;
					double sleepMs = (nextTarget - sw.Elapsed.TotalSeconds) * 1000;
					if (sleepMs > VideoDefaults.MinSleepThresholdMs)
						await Task.Delay((int)sleepMs, ct);
				}
			}
			catch (OperationCanceledException)
			{
				// Normal cancellation
			}
			catch (Exception)
			{
				// FFmpeg failed or other error: stop gracefully, unless what failed is a playback that
				// was already stopped (its reader is closed under it) and another may be running.
				Container?.GetConsoleWindowSystem?.EnqueueOnUIThread(() =>
				{
					if (!ct.IsCancellationRequested)
						PlaybackState = VideoPlaybackState.Stopped;
				}, "videoControl.Delay");
			}
			finally
			{
				reader?.Dispose();
			}
		}

		/// <summary>
		/// Handles end-of-stream. Dispatches to UI thread for looping or stop
		/// to avoid modifying UI state from the background thread (CLAUDE.md rule 13).
		/// </summary>
		private void HandlePlaybackEnd(CancellationToken ct)
		{
			Container?.GetConsoleWindowSystem?.EnqueueOnUIThread(() =>
			{
				if (ct.IsCancellationRequested) return; // stopped or restarted before this turn came
				if (_looping)
				{
					StartPlayback();
				}
				else
				{
					PlaybackState = VideoPlaybackState.Stopped;
					Core.AsyncEvent.Raise(PlaybackEnded, PlaybackEndedAsync, this, EventArgs.Empty, Container?.GetConsoleWindowSystem?.LogService);
				}
			}, "videoControl.HandlePlaybackEnd");
		}

		#endregion
	}
}
