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
using SharpConsoleUI.Layout;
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

		/// <summary>What the mouse is on: a control or a part of it, and where that is on the screen.</summary>
		private readonly record struct Target(BaseControl Control, TooltipPart? Part, Rectangle About)
		{
			public bool IsSame(Target? other) => other is { } o && ReferenceEquals(Control, o.Control) && Equals(Part?.Part, o.Part?.Part);
		}

		// What waits for its tooltip or has it, and where the mouse was then.
		private Target? _target;
		private Point _mouse;
		private bool _waits;
		private long _waitsSince;
		private TimeSpan _wait;

		// The user pressed or typed here: no tooltip until the mouse has been elsewhere.
		private Target? _quiet;

		private DesktopPortal? _portal;
		// Whose text is shown: what the mouse is on, or a container around it.
		private Target _shown;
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
				if (!wheel) _quiet = TargetAt(point);
				return;
			}

			if (TargetAt(point) is not { } target) { _quiet = null; Stop(); return; }
			if (!target.IsSame(_quiet)) _quiet = null;
			if (_quiet != null) { Stop(); return; }

			if (_portal != null && target.IsSame(_target))
			{
				if (!_portal.Bounds.Contains(point)) return; // it stays where it is
				Stop(); // in something tall the mouse can reach it, and wants to see what is there
				_leftAt = null;
			}
			else if (!target.IsSame(_target)) Stop();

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
			var now = TargetsAt(_mouse);
			if (now.Count > 0 && target.IsSame(now[0]) && now.Exists(one => one.IsSame(_shown) && one.About == _shown.About)) return;

			// Not in the middle of a frame.
			_system.EnqueueOnUIThread(() => { if (ReferenceEquals(_portal, shown)) Stop(); }, "tooltip");
		}

		/// <summary>Takes the tooltip away, and shows none until the mouse moves.</summary>
		public void Stop()
		{
			_waits = false;
			_target = null;
			if (_portal is not { } portal) return;
			_shown.Control.PropertyChanged -= OnShownChanged;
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
			if (!Options.Enabled || _target is not { } target) return;
			var targets = TargetsAt(_mouse);
			if (targets.Count == 0 || !target.IsSame(targets[0])) return;

			foreach (var one in targets)
			{
				var asked = one.Control.RequestTooltip(one.Part);
				if (_target == null) return; // the application closed the window, say
				if (string.IsNullOrEmpty(asked.Text)) continue;
				Show(one, asked.Text, asked.Placement);
				return;
			}
		}

		private void Show(Target target, string text, TooltipPlacement placement)
		{
			var content = new TooltipContent(target.Control, text, target.Control.TooltipAccentBar ?? Options.ShowAccentBar);
			var screen = new Rectangle(_system.DesktopUpperLeft, new Size(_system.DesktopDimensions.Width, _system.DesktopDimensions.Height));
			int widest = Math.Max(ControlDefaults.TooltipMinWidth, Options.MaxWidth);
			if (TooltipPositioner.Place(target.About, _mouse, screen, placement, room => content.Measure(Math.Min(room, widest)),
				afterText: target.Part is { AfterText: true }, besideAll: target.Part is { BesideAll: true }) is not { } bounds) return;

			content.Place(bounds);
			DesktopPortal? portal = null;
			portal = _system.DesktopPortalService.CreatePortal(new DesktopPortalOptions(content, bounds,
				DismissOnClickOutside: false, ConsumeClickOnDismiss: false, CapturesInput: false, IsHitTestVisible: false,
				OnDismiss: () => { if (ReferenceEquals(_portal, portal)) _portal = null; }));
			_portal = portal;
			_shown = target;
			target.Control.PropertyChanged += OnShownChanged;
		}

		private void OnShownChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
		{
			if (args.PropertyName?.StartsWith(nameof(BaseControl.Tooltip), StringComparison.Ordinal) == true) Refresh((BaseControl)sender!);
		}

		/// <summary>Another text or color of a control: if its tooltip shows, it is shown again at once.</summary>
		public void Refresh(BaseControl control) => _system.EnqueueOnUIThread(() =>
		{
			if (_portal == null || !ReferenceEquals(control, _shown.Control)) return;
			var target = _target;
			Stop();
			_target = target;
			Show();
		}, "tooltip");

		/// <summary>What may have a tooltip at a cell of the screen, from the innermost control outward.</summary>
		private List<Target> TargetsAt(Point point)
		{
			var targets = new List<Target>();

			// Under an open menu, a list or a notification nothing is pointed at.
			if (_system.DesktopPortalService.TopCapturingPortal != null || _system.DesktopPortalService.HitTest(point) != null) return targets;
			if (_system.GetWindowAtPoint(point) is not { EventDispatcher: { } dispatcher } window || window != _system.ActiveWindow) return targets;

			var inWindow = GeometryHelpers.TranslateToRelative(window, point, _system.DesktopUpperLeft.Y);
			if (dispatcher.GetControlAtPosition(inWindow) is not { } innermost) return targets;

			if (innermost is PortalContentBase popup)
			{
				// What is behind a popup is not what the mouse is on, and the text of the control is about the control.
				var corner = Origin(popup);
				if (popup.TooltipAt(new Point(point.X - corner.X, point.Y - corner.Y)) is not var (owner, part) || !owner.AsksForTooltip) return targets;
				var about = new Rectangle(corner.X + part.Bounds.X, corner.Y + part.Bounds.Y, part.Bounds.Width, part.Bounds.Height);
				targets.Add(new Target(owner, part, about));
				return targets;
			}

			if (innermost is BaseControl host && host.OwnChildAt(dispatcher.GetControlRelativePosition(host, inWindow)) is (BaseControl child, var place))
			{
				var origin = Origin(host);
				Add(child, new Point(origin.X + place.X, origin.Y + place.Y), new Size(place.Width, place.Height), child);
			}
			for (var control = innermost; control != null; control = control.Container as IWindowControl)
				if (control is BaseControl found) Add(found, Origin(found), new Size(found.ActualWidth, found.ActualHeight), innermost);
			return targets;

			Point Origin(IWindowControl control)
			{
				var at = dispatcher.GetControlRelativePosition(control, inWindow);
				return new Point(point.X - at.X, point.Y - at.Y);
			}

			void Add(BaseControl control, Point origin, Size size, IWindowControl deepest)
			{
				var part = control.TooltipPartAt(new Point(point.X - origin.X, point.Y - origin.Y), deepest);
				bool ownText = part?.Text is { Length: > 0 };
				if (!control.MayHaveTooltip && !ownText) return;
				if (!control.AsksForTooltip && !ownText) part = null; // one text for all of it: it must not blink from row to row

				Rectangle about;
				if (part is { Row: { } row }) about = Visible(window, Origin(row), new Size(row.ActualWidth - 1, row.ActualHeight), default); // no gap beside a pane
				else if (part is { } piece) about = Visible(window, new Point(origin.X + piece.Bounds.X, origin.Y + piece.Bounds.Y), new Size(piece.Bounds.Width, piece.Bounds.Height), default);
				else about = Visible(window, origin, size, control.Margin);
				if (about.Width > 0 && about.Height > 0) targets.Add(new Target(control, part, about));
			}
		}

		private Target? TargetAt(Point point) => TargetsAt(point) is [var first, ..] ? first : null;

		/// <summary>A place without the margin and without what the window hides.</summary>
		private Rectangle Visible(Window window, Point origin, Size size, Margin margin)
		{
			var place = new Rectangle(origin.X + margin.Left, origin.Y + margin.Top, Math.Max(1, size.Width - margin.Left - margin.Right), Math.Max(1, size.Height - margin.Top - margin.Bottom));
			place.Intersect(new Rectangle(window.Left + window.InsetLeft, window.Top + window.InsetTop + _system.DesktopUpperLeft.Y, window.ContentWidth, window.ContentHeight));
			return place;
		}
	}
}
