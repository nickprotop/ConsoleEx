// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using SharpConsoleUI.Drivers.Input;

namespace SharpConsoleUI.Core
{
	/// <summary>
	/// Event arguments for key press events
	/// </summary>
	public class KeyPressEventArgs : EventArgs
	{
		/// <summary>
		/// The key information
		/// </summary>
		public ConsoleKeyInfo KeyInfo { get; }

		/// <summary>
		/// Timestamp when the key was pressed
		/// </summary>
		public DateTime Timestamp { get; }

		/// <summary>
		/// Whether the key press was handled
		/// </summary>
		public bool Handled { get; set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="KeyPressEventArgs"/> class.
		/// </summary>
		/// <param name="keyInfo">The key information for the pressed key.</param>
		public KeyPressEventArgs(ConsoleKeyInfo keyInfo)
		{
			KeyInfo = keyInfo;
			Timestamp = DateTime.UtcNow;
		}
	}

	/// <summary>
	/// Event arguments for idle state changes
	/// </summary>
	public class IdleStateEventArgs : EventArgs
	{
		/// <summary>
		/// Whether the system is now idle
		/// </summary>
		public bool IsIdle { get; }

		/// <summary>
		/// Duration of idle time (if becoming idle) or time since last activity
		/// </summary>
		public TimeSpan IdleDuration { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="IdleStateEventArgs"/> class.
		/// </summary>
		/// <param name="isIdle">Whether the system is now idle.</param>
		/// <param name="idleDuration">The duration of idle time.</param>
		public IdleStateEventArgs(bool isIdle, TimeSpan idleDuration)
		{
			IsIdle = isIdle;
			IdleDuration = idleDuration;
		}
	}

	/// <summary>What the driver said about the mouse, as it waits for the UI thread.</summary>
	/// <param name="Flags">What the terminal reported.</param>
	/// <param name="Position">Where, in cells.</param>
	/// <param name="At">When it arrived, which is what decides a double click.</param>
	internal readonly record struct MouseReport(List<Drivers.MouseFlags> Flags, System.Drawing.Point Position, DateTime At);

	/// <summary>
	/// Centralized service for managing input state.
	/// Provides input queue management, modifier tracking, and input history.
	/// </summary>
	public class InputStateService : IDisposable
	{
		private readonly object _lock = new();

		// One queue per kind of input, and one count across them: each item carries its place in the
		// order everything arrived in, so a click between two keys is handled between them.
		private readonly ConcurrentQueue<((ConsoleKeyInfo KeyInfo, KeyPhase Phase) Item, long Order)> _inputQueue = new();
		private readonly ConcurrentQueue<(string Item, long Order)> _pasteQueue = new();
		private readonly ConcurrentQueue<(MouseReport Item, long Order)> _mouseQueue = new();
		private long _lastOrder;
		private readonly ConcurrentQueue<(ConsoleKeyInfo Key, DateTime Time)> _inputHistory = new();
		private const int MaxHistorySize = 100;
		private DateTime _lastKeyTime = DateTime.MinValue;
		private ConsoleModifiers _lastModifiers = 0;
		private bool _isIdle = true;
		private readonly TimeSpan _idleThreshold = TimeSpan.FromMilliseconds(500);
		private bool _isDisposed;
		private Action? _wakeCallback;

		#region Properties

		/// <summary>
		/// Optional callback invoked after a key is enqueued, used to wake the main loop.
		/// Set once during initialization. Thread-safe: called outside the input lock.
		/// </summary>
		public Action? WakeCallback
		{
			get => _wakeCallback;
			set => _wakeCallback = value;
		}

		/// <summary>
		/// Gets whether there are pending keys in the queue
		/// </summary>
		public bool HasPendingInput => !_inputQueue.IsEmpty || !_pasteQueue.IsEmpty || HasPendingMouse;

		/// <summary>Whether a mouse report is waiting for the UI thread.</summary>
		internal bool HasPendingMouse => !_mouseQueue.IsEmpty;

		/// <summary>Keys and pastes the UI thread has taken and is handling.</summary>
		internal WorkInFlight KeysInFlight { get; } = new();

		/// <summary>Mouse reports the UI thread has taken and is handling.</summary>
		internal WorkInFlight MouseInFlight { get; } = new();

		/// <summary>
		/// Gets the number of pending keys in the queue
		/// </summary>
		public int PendingInputCount => _inputQueue.Count + _pasteQueue.Count + _mouseQueue.Count;

		/// <summary>
		/// Gets the time of the last key press
		/// </summary>
		public DateTime LastKeyTime
		{
			get
			{
				lock (_lock)
				{
					return _lastKeyTime;
				}
			}
		}

		/// <summary>
		/// Gets the last known modifier state
		/// </summary>
		public ConsoleModifiers LastModifiers
		{
			get
			{
				lock (_lock)
				{
					return _lastModifiers;
				}
			}
		}

		/// <summary>
		/// Gets whether the system is currently idle (no recent input)
		/// </summary>
		public bool IsIdle
		{
			get
			{
				lock (_lock)
				{
					return _isIdle;
				}
			}
		}

		/// <summary>
		/// Gets the time since the last key press
		/// </summary>
		public TimeSpan TimeSinceLastKey
		{
			get
			{
				lock (_lock)
				{
					return _lastKeyTime == DateTime.MinValue
						? TimeSpan.MaxValue
						: DateTime.UtcNow - _lastKeyTime;
				}
			}
		}

		#endregion

		#region Events

		/// <summary>
		/// Event fired when a key is pressed (after enqueue)
		/// </summary>
		public event EventHandler<KeyPressEventArgs>? KeyPressed;

		/// <summary>
		/// Event fired when idle state changes
		/// </summary>
		public event EventHandler<IdleStateEventArgs>? IdleStateChanged;

		#endregion

		#region Input Queue Management

		/// <summary>
		/// Enqueues a key for processing.
		/// </summary>
		/// <remarks>Use for ordinary input, including synthetic keys without a release.</remarks>
		/// <param name="key">The key and modifiers to deliver through normal shortcut and focus handling.</param>
		public void EnqueueKey(ConsoleKeyInfo key) => EnqueueKey(key, KeyPhase.Legacy);

		private void EnqueueKey(ConsoleKeyInfo key, KeyPhase phase)
		{
			lock (_lock)
			{
				_inputQueue.Enqueue(((key, phase), ++_lastOrder));
				_lastKeyTime = DateTime.UtcNow;
				_lastModifiers = key.Modifiers;

				// Add to history
				_inputHistory.Enqueue((key, _lastKeyTime));
				while (_inputHistory.Count > MaxHistorySize)
				{
					_inputHistory.TryDequeue(out _);
				}

				// Update idle state
				if (_isIdle)
				{
					_isIdle = false;
					FireIdleStateChanged(false, TimeSinceLastKey);
				}
			}

			// Fire key pressed event
			var args = new KeyPressEventArgs(key);
			ThreadPool.QueueUserWorkItem(_ =>
			{
				try
				{
					KeyPressed?.Invoke(this, args);
				}
				catch
				{
					// Swallow exceptions from event handlers
				}
			});

			// Wake the main loop
			_wakeCallback?.Invoke();
		}

		/// <summary>
		/// Enqueues an atomic paste block for processing on the UI thread.
		/// </summary>
		public void EnqueuePaste(string text)
		{
			lock (_lock) _pasteQueue.Enqueue((text, ++_lastOrder));
			_wakeCallback?.Invoke();
		}

		/// <summary>Leaves a mouse report for the UI thread.</summary>
		internal void EnqueueMouse(MouseReport report)
		{
			lock (_lock) _mouseQueue.Enqueue((report, ++_lastOrder));
			_wakeCallback?.Invoke();
		}

		/// <summary>The place in the order of the newest input there is.</summary>
		internal long LastOrder { get { lock (_lock) return _lastOrder; } }

		/// <summary>The place of the next item in a queue, or after everything when it is empty.</summary>
		private static long NextOrder<T>(ConcurrentQueue<(T Item, long Order)> queue) =>
			queue.TryPeek(out var next) ? next.Order : long.MaxValue;

		/// <summary>
		/// Dequeues the next pending paste block. Returns false if none.
		/// </summary>
		public bool TryDequeuePaste(out string text)
		{
			bool found = _pasteQueue.TryDequeue(out var paste);
			text = paste.Item;
			return found;
		}

		/// <summary>Dequeues the next paste, unless something that arrived before it is still waiting.</summary>
		internal bool TryDequeueDuePaste(out string text)
		{
			text = string.Empty;
			long order = NextOrder(_pasteQueue);
			if (order > NextOrder(_inputQueue) || order > NextOrder(_mouseQueue)) return false;
			return TryDequeuePaste(out text);
		}

		/// <summary>Dequeues the next key, unless a mouse report that arrived before it is still waiting.</summary>
		/// <remarks>Call after pending paste delivery to preserve arrival order.</remarks>
		internal (ConsoleKeyInfo KeyInfo, KeyPhase Phase)? DequeueDueKey() =>
			NextOrder(_inputQueue) < NextOrder(_mouseQueue) && _inputQueue.TryDequeue(out var next) ? next.Item : null;

		/// <summary>Queues a transition in the same order as regular keys, mouse reports and paste.</summary>
		/// <remarks>Use only for keys with a distinct physical phase.</remarks>
		/// <param name="transition">The activation key and its phase from the terminal.</param>
		internal void EnqueueTransition(KeyInputEvent transition)
		{
			if (transition.Phase == KeyPhase.Down)
			{
				EnqueueKey(transition.KeyInfo, transition.Phase);
				return;
			}

			lock (_lock) _inputQueue.Enqueue(((transition.KeyInfo, transition.Phase), ++_lastOrder));
			_wakeCallback?.Invoke();
		}

		/// <summary>
		/// Dequeues the next mouse report, unless something that arrived before it is still waiting, or it
		/// arrived after <paramref name="upTo"/>.
		/// </summary>
		internal bool TryDequeueDueMouse(long upTo, out MouseReport report)
		{
			report = default;
			long order = NextOrder(_mouseQueue);
			if (order > upTo || order > NextOrder(_inputQueue) || order > NextOrder(_pasteQueue)) return false;
			if (!_mouseQueue.TryDequeue(out var next)) return false;
			report = next.Item;
			return true;
		}

		/// <summary>Whether a key like this is waiting. Takes nothing out of the queue.</summary>
		internal bool HasPendingKey(Func<ConsoleKeyInfo, bool> match)
		{
			foreach (var (key, _) in _inputQueue)
			{
				if (key.Phase != KeyPhase.Up && match(key.KeyInfo)) return true;
			}
			return false;
		}

		/// <summary>
		/// Dequeues a key from the queue
		/// </summary>
		/// <returns>The key, or null if queue is empty</returns>
		public ConsoleKeyInfo? DequeueKey()
		{
			return _inputQueue.TryDequeue(out var next) ? next.Item.KeyInfo : null;
		}

		/// <summary>
		/// Peeks at the next key without removing it
		/// </summary>
		/// <returns>The key, or null if queue is empty</returns>
		public ConsoleKeyInfo? PeekKey()
		{
			return _inputQueue.TryPeek(out var next) ? next.Item.KeyInfo : null;
		}

		/// <summary>
		/// Clears all pending input
		/// </summary>
		public void ClearQueue()
		{
			_inputQueue.Clear();
			_pasteQueue.Clear();
			_mouseQueue.Clear();
		}

		/// <summary>
		/// Processes all pending input with a handler function
		/// </summary>
		/// <param name="handler">Function to handle each key (return true to continue, false to stop)</param>
		/// <returns>Number of keys processed</returns>
		public int ProcessAll(Func<ConsoleKeyInfo, bool> handler)
		{
			int count = 0;

			while (DequeueKey() is { } key)
			{
				count++;
				if (!handler(key))
					break;
			}

			return count;
		}

		#endregion

		#region Idle Detection

		/// <summary>
		/// Updates idle state based on current time.
		/// Should be called periodically from the main loop.
		/// </summary>
		public void UpdateIdleState()
		{
			lock (_lock)
			{
				var timeSinceLast = TimeSinceLastKey;
				bool shouldBeIdle = timeSinceLast > _idleThreshold && !HasPendingInput;

				if (shouldBeIdle != _isIdle)
				{
					_isIdle = shouldBeIdle;
					FireIdleStateChanged(_isIdle, timeSinceLast);
				}
			}
		}

		/// <summary>
		/// Gets a recommended sleep duration based on current activity
		/// </summary>
		/// <param name="minSleep">Minimum sleep duration (when active)</param>
		/// <param name="maxSleep">Maximum sleep duration (when idle)</param>
		/// <returns>Recommended sleep duration in milliseconds</returns>
		public int GetRecommendedSleepDuration(int minSleep = 10, int maxSleep = 100)
		{
			if (HasPendingInput)
				return minSleep;

			var timeSinceLastMs = TimeSinceLastKey.TotalMilliseconds;

			if (timeSinceLastMs < 100)
				return minSleep;

			if (timeSinceLastMs > 1000)
				return maxSleep;

			// Gradually increase sleep time
			return (int)Math.Min(maxSleep, minSleep + (timeSinceLastMs / 10));
		}

		#endregion

		#region Modifier Helpers

		/// <summary>
		/// Checks if Control modifier was held in last key press
		/// </summary>
		public bool WasControlHeld => (LastModifiers & ConsoleModifiers.Control) != 0;

		/// <summary>
		/// Checks if Alt modifier was held in last key press
		/// </summary>
		public bool WasAltHeld => (LastModifiers & ConsoleModifiers.Alt) != 0;

		/// <summary>
		/// Checks if Shift modifier was held in last key press
		/// </summary>
		public bool WasShiftHeld => (LastModifiers & ConsoleModifiers.Shift) != 0;

		#endregion

		#region Input History

		/// <summary>
		/// Gets recent input history for debugging
		/// </summary>
		public IReadOnlyList<(ConsoleKeyInfo Key, DateTime Time)> GetHistory()
		{
			return _inputHistory.ToArray();
		}

		/// <summary>
		/// Gets the last N keys from history
		/// </summary>
		public IReadOnlyList<ConsoleKeyInfo> GetLastKeys(int count)
		{
			return _inputHistory
				.ToArray()
				.TakeLast(count)
				.Select(x => x.Key)
				.ToList();
		}

		/// <summary>
		/// Clears the input history
		/// </summary>
		public void ClearHistory()
		{
			while (_inputHistory.TryDequeue(out _)) { }
		}

		/// <summary>
		/// Gets a debug string representation of current input state
		/// </summary>
		public string GetDebugInfo()
		{
			return $"Input: Pending={PendingInputCount}, " +
				   $"Idle={IsIdle}, " +
				   $"LastMods={LastModifiers}, " +
				   $"TimeSinceLast={TimeSinceLastKey.TotalMilliseconds:F0}ms";
		}

		#endregion

		#region Private Helpers

		private void FireIdleStateChanged(bool isIdle, TimeSpan idleDuration)
		{
			var args = new IdleStateEventArgs(isIdle, idleDuration);
			ThreadPool.QueueUserWorkItem(_ =>
			{
				try
				{
					IdleStateChanged?.Invoke(this, args);
				}
				catch
				{
					// Swallow exceptions from event handlers
				}
			});
		}

		#endregion

		#region IDisposable

		/// <inheritdoc/>
		public void Dispose()
		{
			if (_isDisposed)
				return;

			_isDisposed = true;
			ClearQueue();
			ClearHistory();

			// Clear event handlers
			KeyPressed = null;
			IdleStateChanged = null;
		}

		#endregion
	}
}
