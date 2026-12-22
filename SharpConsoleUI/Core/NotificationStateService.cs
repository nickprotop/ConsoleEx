// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Collections.Concurrent;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Helpers;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Logging;
using SharpConsoleUI.Themes;

namespace SharpConsoleUI.Core
{
	/// <summary>
	/// Represents the state of a single notification.
	/// </summary>
	/// <param name="Id">The unique identifier for the notification.</param>
	/// <param name="Window">The window displaying the notification.</param>
	/// <param name="Title">The notification title.</param>
	/// <param name="Message">The notification message.</param>
	/// <param name="Severity">The severity level of the notification.</param>
	/// <param name="CreatedAt">The timestamp when the notification was created.</param>
	/// <param name="TimeoutMs">The auto-dismiss timeout in milliseconds, or null for no timeout.</param>
	/// <param name="IsModal">Whether the notification blocks UI interaction.</param>
	public record NotificationInfo(
		string Id,
		Window Window,
		string Title,
		string Message,
		NotificationSeverity Severity,
		DateTime CreatedAt,
		int? TimeoutMs,
		bool IsModal);

	/// <summary>
	/// Represents the current notification system state.
	/// </summary>
	/// <param name="ActiveNotifications">The list of currently active notifications.</param>
	/// <param name="TotalShown">The total number of notifications shown since service creation.</param>
	/// <param name="TotalDismissed">The total number of notifications dismissed since service creation.</param>
	public record NotificationState(
		IReadOnlyList<NotificationInfo> ActiveNotifications,
		int TotalShown,
		int TotalDismissed)
	{
		/// <summary>Gets an empty notification state.</summary>
		public static NotificationState Empty => new(
			Array.Empty<NotificationInfo>(),
			0,
			0);

		/// <summary>Gets a value indicating whether there are any active notifications.</summary>
		public bool HasNotifications => ActiveNotifications.Count > 0;

		/// <summary>Gets the number of active notifications.</summary>
		public int ActiveCount => ActiveNotifications.Count;
	}

	/// <summary>
	/// Event arguments for notification state changes.
	/// </summary>
	public class NotificationEventArgs : EventArgs
	{
		/// <summary>Gets the notification that triggered the event.</summary>
		public NotificationInfo Notification { get; }

		/// <summary>Gets the previous notification state.</summary>
		public NotificationState PreviousState { get; }

		/// <summary>Gets the current notification state.</summary>
		public NotificationState CurrentState { get; }

		/// <summary>
		/// Initializes a new instance of the <see cref="NotificationEventArgs"/> class.
		/// </summary>
		public NotificationEventArgs(NotificationInfo notification, NotificationState previousState, NotificationState currentState)
		{
			Notification = notification;
			PreviousState = previousState;
			CurrentState = currentState;
		}
	}

	/// <summary>
	/// Centralized service for managing notification state.
	/// Tracks active notifications, provides dismissal methods, and fires events.
	/// </summary>
	public class NotificationStateService : IDisposable
	{
		private readonly object _lock = new();
		private readonly ILogService? _logService;
		private readonly ConsoleWindowSystem _windowSystem;
		private NotificationState _currentState = NotificationState.Empty;
		private readonly List<NotificationInfo> _activeNotifications = new();
		private readonly ConcurrentQueue<NotificationState> _stateHistory = new();
		private readonly Dictionary<string, CancellationTokenSource> _timeoutCancellations = new();
		private readonly HashSet<string> _dismissingIds = new();
		private const int MaxHistorySize = 100;
		private bool _isDisposed;
		private int _notificationCounter;

		/// <summary>
		/// Initializes a new instance of the <see cref="NotificationStateService"/> class.
		/// </summary>
		public NotificationStateService(ConsoleWindowSystem windowSystem, ILogService? logService = null)
		{
			_windowSystem = windowSystem ?? throw new ArgumentNullException(nameof(windowSystem));
			_logService = logService;
		}

		#region Properties

		/// <summary>Gets the current notification state.</summary>
		public NotificationState CurrentState
		{
			get
			{
				lock (_lock)
				{
					return _currentState;
				}
			}
		}

		/// <summary>Gets a value indicating whether any notifications are currently displayed.</summary>
		public bool HasNotifications => CurrentState.HasNotifications;

		/// <summary>Gets the number of active notifications.</summary>
		public int ActiveCount => CurrentState.ActiveCount;

		/// <summary>Gets all active notifications.</summary>
		public IReadOnlyList<NotificationInfo> ActiveNotifications => CurrentState.ActiveNotifications;

		#endregion

		#region Events

		/// <summary>Occurs when a notification is shown.</summary>
		public event EventHandler<NotificationEventArgs>? NotificationShown;

		/// <summary>Occurs when a notification is dismissed.</summary>
		public event EventHandler<NotificationEventArgs>? NotificationDismissed;

		/// <summary>Occurs when all notifications are dismissed.</summary>
		public event EventHandler? AllNotificationsDismissed;

		/// <summary>Occurs when notification state changes.</summary>
		public event EventHandler<NotificationState>? StateChanged;

		#endregion

		#region Public Methods

		/// <summary>
		/// Shows a notification with the specified parameters.
		/// </summary>
		/// <param name="title">The notification title.</param>
		/// <param name="message">The notification message.</param>
		/// <param name="severity">The severity level.</param>
		/// <param name="blockUi">Whether to block UI (modal).</param>
		/// <param name="timeout">Auto-dismiss timeout in milliseconds (0 or null = no timeout).</param>
		/// <param name="parentWindow">Optional parent window for modal notifications.</param>
		/// <returns>The notification ID for later reference.</returns>
		public string ShowNotification(
			string title,
			string message,
			NotificationSeverity severity,
			bool blockUi = false,
			int? timeout = ControlDefaults.NotificationDefaultTimeoutMs,
			Window? parentWindow = null)
		{
			lock (_lock)
			{
				var id = GenerateNotificationId();
				var previousState = _currentState;


				// Create the notification window
				var notificationWindow = CreateNotificationWindow(id, title, message, severity, blockUi, parentWindow);

				// Create notification info
				var notificationInfo = new NotificationInfo(
					id,
					notificationWindow,
					string.IsNullOrWhiteSpace(title) ? severity.Name ?? "Notification" : title,
					message,
					severity,
					DateTime.Now,
					timeout,
					blockUi);

				// Add to active list
				_activeNotifications.Add(notificationInfo);

				// Add the window to the system
				_windowSystem.AddWindow(notificationWindow);
				_windowSystem.SetActiveWindow(notificationWindow);

				// Set up timeout if specified
				if (timeout.HasValue && timeout.Value > 0)
				{
					SetupTimeout(id, timeout.Value);
				}

				// Update state
				UpdateStateInternal();

				// Fire events
				var args = new NotificationEventArgs(notificationInfo, previousState, _currentState);
				NotificationShown?.Invoke(this, args);

				return id;
			}
		}

		/// <summary>
		/// Dismisses a notification by ID.
		/// </summary>
		/// <returns>True if the notification was found and dismissed; otherwise, false.</returns>
		public bool DismissNotification(string notificationId)
		{
			if (_isDisposed) return false;

			lock (_lock)
			{
				if (_dismissingIds.Contains(notificationId))
					return true;

				var notification = _activeNotifications.FirstOrDefault(n => n.Id == notificationId);
				if (notification == null)
					return false;

				return DismissNotificationInternal(notification);
			}
		}

		/// <summary>
		/// Dismisses a notification by its window.
		/// </summary>
		/// <returns>True if the notification was found and dismissed; otherwise, false.</returns>
		public bool DismissNotification(Window window)
		{
			if (_isDisposed) return false;

			lock (_lock)
			{
				var notification = _activeNotifications.FirstOrDefault(n => n.Window == window);
				if (notification == null)
					return false;

				if (_dismissingIds.Contains(notification.Id))
					return true;

				return DismissNotificationInternal(notification);
			}
		}

		/// <summary>Dismisses all active notifications.</summary>
		public void DismissAll()
		{
			lock (_lock)
			{
				if (_activeNotifications.Count == 0)
					return;


				var notificationsToDismiss = _activeNotifications.ToList();

				foreach (var notification in notificationsToDismiss)
				{
					DismissNotificationInternal(notification, suppressEvents: true);
				}

				AllNotificationsDismissed?.Invoke(this, EventArgs.Empty);
			}
		}

		/// <summary>Gets a notification by ID, or null if not found.</summary>
		public NotificationInfo? GetNotification(string notificationId)
		{
			lock (_lock)
			{
				return _activeNotifications.FirstOrDefault(n => n.Id == notificationId);
			}
		}

		/// <summary>Checks if a notification with the given ID exists.</summary>
		public bool NotificationExists(string notificationId)
		{
			return GetNotification(notificationId) != null;
		}

		#endregion

		#region Private Methods

		private string GenerateNotificationId()
		{
			return $"notification_{++_notificationCounter}_{DateTime.Now.Ticks}";
		}

		/// <summary>The window size for a message: its longest line, wrapped and capped to the desktop.</summary>
		private (int Width, int Height) MeasureNotification(string message)
		{
			var desktop = _windowSystem.DesktopDimensions;
			var lines = message.Split('\n');
			int natural = lines.Max(line => Parsing.MarkupParser.StripLength(line)) + ControlDefaults.NotificationHorizontalPadding;
			int width = Math.Min(natural, desktop.Width);

			int rows = lines.Length;
			if (width < natural)
			{
				int textWidth = Math.Max(1, width - ControlDefaults.NotificationHorizontalPadding);
				rows = Parsing.MarkupParser.ParseLines(message, textWidth, Color.White, Color.Black).Count;
			}

			return (width, Math.Min(rows + ControlDefaults.NotificationVerticalPadding, desktop.Height));
		}

		private Window CreateNotificationWindow(
			string notificationId,
			string title,
			string message,
			NotificationSeverity severity,
			bool blockUi,
			Window? parentWindow)
		{
			var (messageWidth, messageHeight) = MeasureNotification(message);
			var desktop = _windowSystem.DesktopDimensions;

			var notificationWindow = new Window(_windowSystem, parentWindow)
			{
				Title = string.IsNullOrWhiteSpace(title) ? severity.Name ?? "Notification" : title,
				Left = Math.Max(0, desktop.Width / 2 - messageWidth / 2),
				Top = Math.Max(0, Math.Min(desktop.Height / 2 - 2, desktop.Height - messageHeight)),
				Width = messageWidth,
				Height = messageHeight,
				BackgroundColor = severity.WindowBackgroundColor(_windowSystem),
				ForegroundColor = _windowSystem.Theme.WindowForegroundColor,
				ActiveBorderForegroundColor = severity.ActiveBorderForegroundColor(_windowSystem),
				InactiveBorderForegroundColor = severity.InactiveBorderForegroundColor(_windowSystem),
				ActiveTitleForegroundColor = severity.ActiveTitleForegroundColor(_windowSystem),
				InactiveTitleForegroundColor = severity.InactiveTitleForegroundColor(_windowSystem),
				IsResizable = false,
				IsMaximizable = false,
				IsMinimizable = false
			};

			if (blockUi)
			{
				notificationWindow.IsModal = true;
			}

			// Hook OnClosing to ensure notification state cleanup regardless of close path
			notificationWindow.OnClosing += (sender, e) =>
			{
				// DismissNotification handles re-entrancy via _dismissingIds
				DismissNotification(notificationId);
			};

			// Allow Escape key to dismiss the notification
			notificationWindow.PreviewKeyPressed += (sender, e) =>
			{
				if (e.KeyInfo.Key == ConsoleKey.Escape)
				{
					e.Handled = true;
					notificationWindow.Close();
				}
			};

			// Add content
			var notificationContent = new MarkupControl(new List<string>()
			{
				$"{severity.Icon}{(string.IsNullOrEmpty(severity.Icon) ? string.Empty : " ")}{message}"
			})
			{
				HorizontalAlignment = HorizontalAlignment.Left
			};
			notificationWindow.AddControl(notificationContent);

			// Add close button that triggers window close. Default its role by the notification's
			// purpose so the button accent matches the severity (amber warning, red error, etc.).
			// Additive and overridable: a Default role leaves the button's legacy colours untouched.
			var closeButton = new ButtonControl()
			{
				Text = "Close",
				StickyPosition = StickyPosition.Bottom,
				Margin = new Margin() { Left = 1 },
				ColorRole = MapSeverityToRole(severity.Severity)
			};
			closeButton.Click += (sender, e) =>
			{
				notificationWindow.Close();
			};
			notificationWindow.AddControl(closeButton);

			return notificationWindow;
		}

		/// <summary>
		/// Maps a notification severity to the semantic <see cref="ColorRole"/> a themed control
		/// should adopt so its accent reflects the notification's purpose.
		/// </summary>
		/// <param name="severity">The notification severity level.</param>
		/// <returns>
		/// The matching <see cref="ColorRole"/>, or <see cref="ColorRole.Default"/> for
		/// <see cref="NotificationSeverityEnum.None"/> (no implied role).
		/// </returns>
		internal static ColorRole MapSeverityToRole(NotificationSeverityEnum severity)
		{
			return severity switch
			{
				NotificationSeverityEnum.Danger => ColorRole.Danger,
				NotificationSeverityEnum.Warning => ColorRole.Warning,
				NotificationSeverityEnum.Success => ColorRole.Success,
				NotificationSeverityEnum.Info => ColorRole.Info,
				_ => ColorRole.Default,
			};
		}

		private void SetupTimeout(string notificationId, int timeoutMs)
		{
			var cts = new CancellationTokenSource();
			_timeoutCancellations[notificationId] = cts;
			var token = cts.Token; // reading it from the source throws once a dismissal has disposed that

			Task.Run(async () =>
			{
				try
				{
					await Task.Delay(timeoutMs, token);
					if (!token.IsCancellationRequested)
					{
						// Marshal to UI thread — DismissNotification mutates UI state
						_windowSystem.EnqueueOnUIThread(() => DismissNotification(notificationId), "notificationStateService.Delay");
					}
				}
				catch (TaskCanceledException)
				{
					// Timeout was cancelled (notification dismissed manually)
				}
			}, token);
		}

		private bool DismissNotificationInternal(NotificationInfo notification, bool suppressEvents = false)
		{
			// Re-entrancy guard: if already dismissing this notification, skip
			if (!_dismissingIds.Add(notification.Id))
				return true;

			try
			{
				var previousState = _currentState;


				// Cancel timeout if active
				if (_timeoutCancellations.TryGetValue(notification.Id, out var cts))
				{
					cts.Cancel();
					cts.Dispose();
					_timeoutCancellations.Remove(notification.Id);
				}

				// Remove from active list
				_activeNotifications.Remove(notification);

				// Close the window (may re-enter via OnClosing, but _dismissingIds guards against that)
				_windowSystem.CloseWindow(notification.Window);

				// Update state
				UpdateStateInternal();

				// Fire events
				if (!suppressEvents)
				{
					var args = new NotificationEventArgs(notification, previousState, _currentState);
					NotificationDismissed?.Invoke(this, args);
				}

				return true;
			}
			finally
			{
				_dismissingIds.Remove(notification.Id);
			}
		}

		private void UpdateStateInternal()
		{
			var previousState = _currentState;

			_currentState = new NotificationState(
				_activeNotifications.ToList().AsReadOnly(),
				previousState.TotalShown + (_activeNotifications.Count > previousState.ActiveCount ? 1 : 0),
				previousState.TotalDismissed + (previousState.ActiveCount > _activeNotifications.Count ? 1 : 0));

			// Add to history
			_stateHistory.Enqueue(previousState);
			while (_stateHistory.Count > MaxHistorySize)
			{
				_stateHistory.TryDequeue(out _);
			}

			StateChanged?.Invoke(this, _currentState);
		}

		#endregion

		#region IDisposable

		/// <inheritdoc/>
		public void Dispose()
		{
			if (_isDisposed)
				return;

			_isDisposed = true;

			lock (_lock)
			{
				// Cancel all pending timeouts
				foreach (var cts in _timeoutCancellations.Values)
				{
					cts.Cancel();
					cts.Dispose();
				}
				_timeoutCancellations.Clear();

				// Clear active notifications (windows will be disposed by window system)
				_activeNotifications.Clear();
			}
		}

		#endregion
	}
}
