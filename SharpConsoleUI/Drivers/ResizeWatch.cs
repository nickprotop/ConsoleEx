// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Helpers;

namespace SharpConsoleUI.Drivers;

/// <summary>
/// Decides when the terminal has a new size, and when it has finished changing.
/// </summary>
/// <remarks>
/// A terminal that is resized rearranges or drops what it shows, and the next frame only writes the
/// cells the application changed. A size that goes away and comes back between two looks therefore
/// left the damage on screen for good. So does a frame written while the terminal was still moving
/// its lines. Once the size has been still for a moment, everything is painted once more.
/// </remarks>
internal sealed class ResizeWatch
{
	private int _width;
	private int _height;
	private long _unsettledSince;
	private bool _unsettled;
	private volatile bool _signalled;

	internal ResizeWatch(Size size) => (_width, _height) = (size.Width, size.Height);

	/// <summary>The system says the terminal was resized. Callable from any thread.</summary>
	internal void Signal() => _signalled = true;

	/// <summary>Takes a look at the size. True when it is a new one.</summary>
	/// <param name="size">The size the terminal has now.</param>
	/// <param name="nowMs">A clock in milliseconds.</param>
	internal bool IsNewSize(Size size, long nowMs)
	{
		bool changed = size.Width != _width || size.Height != _height;
		if (changed || _signalled)
		{
			_signalled = false;
			_unsettled = true;
			_unsettledSince = nowMs;
		}
		(_width, _height) = (size.Width, size.Height);
		return changed;
	}

	/// <summary>True once, when the size has been still for long enough after a resize.</summary>
	/// <param name="nowMs">The same clock as for <see cref="IsNewSize"/>.</param>
	internal bool HasSettled(long nowMs)
	{
		if (!_unsettled || nowMs - _unsettledSince < Configuration.SystemDefaults.ResizeSettleMs) return false;
		_unsettled = false;
		return true;
	}
}
