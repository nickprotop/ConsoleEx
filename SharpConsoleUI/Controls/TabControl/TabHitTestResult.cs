// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Controls;

/// <summary>
/// What part of a <see cref="TabControl"/> a position falls on, returned from
/// <see cref="TabControl.HitTest"/>.
/// </summary>
public readonly struct TabHitTestResult
{
	/// <summary>Creates a result.</summary>
	/// <param name="zone">The part of the control hit.</param>
	/// <param name="tabIndex">The tab, or -1.</param>
	public TabHitTestResult(TabHitZone zone, int tabIndex)
	{
		Zone = zone;
		TabIndex = tabIndex;
	}

	/// <summary>The part of the control the position falls on.</summary>
	public TabHitZone Zone { get; }

	/// <summary>
	/// The tab hit, as <see cref="TabControl.ActiveTabIndex"/> counts tabs: the tab under the position
	/// for <see cref="TabHitZone.Tab"/> and <see cref="TabHitZone.CloseButton"/>, the active tab for
	/// <see cref="TabHitZone.Content"/>, and -1 otherwise.
	/// </summary>
	public int TabIndex { get; }

	/// <summary>A position outside the control.</summary>
	public static TabHitTestResult None { get; } = new(TabHitZone.None, -1);
}

/// <summary>
/// The parts of a <see cref="TabControl"/> a <see cref="TabHitTestResult"/> can name.
/// </summary>
public enum TabHitZone
{
	/// <summary>Outside the control, or on its margin.</summary>
	None,

	/// <summary>A tab's title.</summary>
	Tab,

	/// <summary>A closable tab's close button.</summary>
	CloseButton,

	/// <summary>The header but no tab: the fill after the tabs, a separator, a scroll indicator, or the
	/// header's second row.</summary>
	Header,

	/// <summary>The active page's content.</summary>
	Content,
}
