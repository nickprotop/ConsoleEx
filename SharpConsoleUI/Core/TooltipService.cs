// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Drawing;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Helpers;
using Size = System.Drawing.Size;

namespace SharpConsoleUI.Core
{
	/// <summary>
	/// Shows the tooltip of the control the mouse rests on, and takes it away when the mouse goes elsewhere, when the
	/// user types, clicks or scrolls, and when the control moves or is gone.
	/// </summary>
	internal sealed class TooltipService
	{
		private readonly ConsoleWindowSystem _system;
		private readonly TimeProvider _time;
		private ITimer? _timer;

		// What waits for its tooltip or has it, and where the mouse was then.
		private BaseControl? _target;
		private Point _mouse;
		private bool _waits;
		private long _waitsSince;
		private TimeSpan _wait;

		// The user pressed or typed here: no tooltip until the mouse has been elsewhere.
		private BaseControl? _quiet;

		private DesktopPortal? _portal;
		private Rectangle _about;
		private long? _leftAt;

		public TooltipService(ConsoleWindowSystem system, TimeProvider time)
		{
			_system = system;
			_time = time;
		}

		private TooltipOptions Options => _system.Options.Tooltips ?? TooltipOptions.Default;

		/// <summary>The tooltip on the screen, or null.</summary>
		internal DesktopPortal? Shown => _portal;

		/// <summary>Takes a mouse event before anything else acts on it.</summary>
		public void OnMouse(List<MouseFlags> flags, Point point)
		{
			if (!Options.Enabled) { Stop(); return; }
			if (!flags.TrueForAll(IsMovement))
			{
				bool wheel = !flags.Exists(flag => !IsMovement(flag) && flag is not (MouseFlags.WheeledUp or MouseFlags.WheeledDown or MouseFlags.WheeledLeft or MouseFlags.WheeledRight));
				Stop();
				_leftAt = null;
				if (!wheel) _quiet = TargetAt(point)?.Control;
				return;
			}

			var target = TargetAt(point)?.Control;
			if (!ReferenceEquals(target, _quiet)) _quiet = null;
			if (target == null || _quiet != null) { Stop(); return; }

			if (_portal != null && ReferenceEquals(target, _target))
			{
				if (!_portal.Bounds.Contains(point)) return; // it stays where it is
				Stop(); // in something tall the mouse can reach it, and wants to see what is there
				_leftAt = null;
			}
			else if (!ReferenceEquals(target, _target)) Stop();

			_target = target;
			_mouse = point;
			bool follows = _leftAt is { } left && _time.GetElapsedTime(left).TotalMilliseconds < ControlDefaults.TooltipFollowsMs;
			Wait(TimeSpan.FromMilliseconds(Math.Max(0, follows ? Math.Min(ControlDefaults.TooltipNextDelayMs, Options.Delay) : Options.Delay)));
		}

		/// <summary>The user types: the tooltip goes, and does not come back while the mouse stays.</summary>
		public void OnKey()
		{
			if (_target == null) return;
			_quiet = _target;
			Stop();
			_leftAt = null;
		}

		/// <summary>After the windows were drawn: a tooltip whose control moved, scrolled away or is gone has to go.</summary>
		public void OnFrame()
		{
			if (_portal is not { } shown || _target is not { } target) return;
			if (TargetAt(_mouse) is { } now && ReferenceEquals(now.Control, target) && now.About == _about) return;

			// Not in the middle of a frame.
			_system.EnqueueOnUIThread(() => { if (ReferenceEquals(_portal, shown)) Stop(); }, "tooltip");
		}

		/// <summary>Takes the tooltip away, and shows none until the mouse moves.</summary>
		public void Stop()
		{
			_waits = false;
			if (_target != null) _target.PropertyChanged -= OnTargetChanged;
			_target = null;
			if (_portal is not { } portal) return;
			_portal = null;
			_leftAt = _time.GetTimestamp();
			_system.DesktopPortalService.RemovePortal(portal);
		}

		private static bool IsMovement(MouseFlags flag) => flag is MouseFlags.ReportMousePosition or MouseFlags.None
			or MouseFlags.ButtonShift or MouseFlags.ButtonAlt or MouseFlags.ButtonCtrl;

		private void Wait(TimeSpan delay)
		{
			_waits = true;
			_waitsSince = _time.GetTimestamp();
			_wait = delay;
			_timer ??= _time.CreateTimer(_ => _system.EnqueueOnUIThread(OnTime, "tooltip"), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
			_timer.Change(delay, Timeout.InfiniteTimeSpan);
		}

		private void OnTime()
		{
			if (!_waits) return;
			if (_time.GetElapsedTime(_waitsSince) < _wait - TimeSpan.FromMilliseconds(ControlDefaults.TooltipTimerSlackMs)) return; // of an earlier wait
			_waits = false;
			Show();
		}

		private void Show()
		{
			if (!Options.Enabled || TargetAt(_mouse) is not var (target, about) || !ReferenceEquals(target, _target)) return;
			if (target.Tooltip is not { Length: > 0 } text) return;

			var content = new TooltipContent(target, text, target.TooltipAccentBar ?? Options.ShowAccentBar);
			var screen = new Rectangle(_system.DesktopUpperLeft, new Size(_system.DesktopDimensions.Width, _system.DesktopDimensions.Height));
			int widest = Math.Max(ControlDefaults.TooltipMinWidth, Options.MaxWidth);
			if (TooltipPositioner.Place(about, _mouse, screen, target.TooltipPlacement, room => content.Measure(Math.Min(room, widest))) is not { } bounds) return;

			content.Place(bounds);
			_about = about;
			DesktopPortal? portal = null;
			portal = _system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(content, bounds,
				DismissOnClickOutside: false, ConsumeClickOnDismiss: false, CapturesInput: false, IsHitTestVisible: false,
				OnDismiss: () => { if (ReferenceEquals(_portal, portal)) _portal = null; }));
			_portal = portal;
			target.PropertyChanged += OnTargetChanged;
		}

		/// <summary>Another text or color while it shows: it is shown again at once.</summary>
		private void OnTargetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
		{
			if (args.PropertyName?.StartsWith(nameof(BaseControl.Tooltip), StringComparison.Ordinal) != true) return;
			_system.EnqueueOnUIThread(() =>
			{
				if (_portal == null || !ReferenceEquals(sender, _target)) return;
				var target = _target;
				Stop();
				_target = target;
				Show();
			}, "tooltip");
		}

		/// <summary>The innermost control with a tooltip at a cell of the screen, and where that control is.</summary>
		private (BaseControl Control, Rectangle About)? TargetAt(Point point)
		{
			// Under an open menu, a list or a notification nothing is pointed at.
			if (_system.DesktopPortalService.TopCapturingPortal != null || _system.DesktopPortalService.HitTest(point) != null) return null;
			if (_system.GetWindowAtPoint(point) is not { EventDispatcher: { } dispatcher } window || window != _system.ActiveWindow) return null;

			var inWindow = GeometryHelpers.TranslateToRelative(window, point, _system.DesktopUpperLeft.Y);
			var innermost = dispatcher.GetControlAtPosition(inWindow);
			if (innermost is BaseControl host && host.OwnChildAt(dispatcher.GetControlRelativePosition(host, inWindow)) is (BaseControl { Tooltip.Length: > 0 } child, var bounds))
			{
				var at = dispatcher.GetControlRelativePosition(host, inWindow);
				return Visible(window, child, new Rectangle(point.X - at.X + bounds.X, point.Y - at.Y + bounds.Y, bounds.Width, bounds.Height));
			}

			for (var control = innermost; control != null; control = control.Container as IWindowControl)
			{
				if (control is not BaseControl { Tooltip.Length: > 0 } found) continue;
				var at = dispatcher.GetControlRelativePosition(found, inWindow);
				return Visible(window, found, new Rectangle(point.X - at.X, point.Y - at.Y, found.ActualWidth, found.ActualHeight));
			}
			return null;
		}

		/// <summary>The place of a control without its margin and without what its window hides.</summary>
		private (BaseControl Control, Rectangle About)? Visible(Window window, BaseControl control, Rectangle place)
		{
			var margin = control.Margin;
			place = new Rectangle(place.X + margin.Left, place.Y + margin.Top, Math.Max(1, place.Width - margin.Left - margin.Right), Math.Max(1, place.Height - margin.Top - margin.Bottom));
			place.Intersect(new Rectangle(window.Left + window.InsetLeft, window.Top + window.InsetTop + _system.DesktopUpperLeft.Y, window.ContentWidth, window.ContentHeight));
			return place.Width > 0 && place.Height > 0 ? (control, place) : null;
		}
	}
}
