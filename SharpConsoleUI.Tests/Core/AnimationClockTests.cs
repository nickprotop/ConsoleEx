// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using SharpConsoleUI;
using SharpConsoleUI.Animation;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Drivers;
using Xunit;

namespace SharpConsoleUI.Tests.Core;

/// <summary>
/// Animations advance by wall time, however often the loop ticks.
/// </summary>
/// <remarks>
/// The main loop measured elapsed time from the last RENDER but advanced
/// animations on every TICK. A tick that did not render left the timestamp
/// alone, so the next tick counted that span again - and a window being
/// dragged produces many such ticks, which is why an animated desktop
/// background visibly sped up while the mouse moved.
/// </remarks>
public class AnimationClockTests
{
	/// <summary>An animation that only records how far it was advanced.</summary>
	private sealed class Recorder : IAnimation
	{
		public TimeSpan Total { get; private set; }

		public bool IsComplete => false;

		public int Calls { get; private set; }

		public void Update(TimeSpan deltaTime)
		{
			Total += deltaTime;
			Calls++;
		}

		public void Cancel() { }
	}

	/// <summary>A clock that moves only when told to.</summary>
	private sealed class ManualClock : TimeProvider
	{
		private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

		public override DateTimeOffset GetUtcNow() => _now;

		public void Advance(TimeSpan by) => _now += by;
	}

	[Fact]
	public void Animations_advance_by_time_since_they_last_advanced()
	{
		// The loop ticks far more often than it renders, and animations advance on
		// EVERY tick. Told "time since the last RENDER" instead, a tick that does
		// not render re-counts a span already counted - and the more such ticks,
		// the faster animations run. Dragging a window is exactly that case, which
		// is where an animated desktop background was seen speeding up.
		//
		// One frame a second, ticked by hand without idling, so nearly every tick is
		// one that does not render. Hosted rather than run in the background: a second
		// thread ticking the same system races this one for the timestamp.
		const int ticks = 200;
		var step = TimeSpan.FromMilliseconds(1);
		var clock = new ManualClock();
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(40, 10), ConsoleWindowSystemOptions.Create() with
		{
			PipedInput = new PipedInputOptions(Enabled: false),
			TargetFPS = 1,
			Time = new TimeOptions { Animation = clock }
		})
		{
			BlockWhenIdle = false
		};

		using var session = system.BeginHosted();
		var recorder = new Recorder();
		system.Animations.Add(recorder);
		session.Tick();
		var baseline = recorder.Total;
		int callsBefore = recorder.Calls;

		for (int i = 0; i < ticks; i++)
		{
			clock.Advance(step);
			session.Tick();
		}

		Assert.Equal(ticks, recorder.Calls - callsBefore);
		Assert.Equal(step * ticks, recorder.Total - baseline);
	}
}
