// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Panel;

/// <summary>
/// Abstract base class implementing IPanelElement with sensible defaults.
/// Elements that don't need to inherit from something else should extend this.
/// </summary>
public abstract class PanelElement : IPanelElement
{
	/// <summary>
	/// Initializes a new PanelElement with the given name.
	/// </summary>
	/// <param name="name">The unique name of this element.</param>
	protected PanelElement(string name)
	{
		Name = name;
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public bool Visible { get; set; } = true;

	/// <inheritdoc/>
	public virtual int? FixedWidth => null;

	/// <inheritdoc/>
	public virtual int FlexGrow => 0;

	/// <inheritdoc/>
	public virtual int? MinWidth => null;

	/// <inheritdoc/>
	public virtual int? MaxWidth => null;

	/// <summary>
	/// Gets the parent panel this element is attached to, or null if detached.
	/// </summary>
	protected Panel? Owner { get; private set; }

	/// <summary>
	/// Gets the console window system via the parent panel, or null if not attached.
	/// </summary>
	protected ConsoleWindowSystem? WindowSystem => Owner?.WindowSystem;

	/// <inheritdoc/>
	public virtual int MeasureWidth() => FixedWidth ?? 0;

	/// <inheritdoc/>
	public abstract void Render(Layout.CharacterBuffer buffer, int x, int y, int width, Color fg, Color bg);

	/// <inheritdoc/>
	public virtual bool ProcessMouseEvent(Events.MouseEventArgs args, int elementX, int elementWidth) => false;

	private bool _pressSeen;

	/// <summary>
	/// Whether a press or a click begins a new click, for an element that acts on the press.
	/// </summary>
	/// <remarks>
	/// A click arrives twice: its press, and then its release as <c>Button1Clicked</c>. Only a click whose
	/// press was not seen, as a diagnostics client may send it, begins with the second one.
	/// </remarks>
	private protected bool StartsClick(Events.MouseEventArgs args)
	{
		if (args.HasFlag(Drivers.MouseFlags.Button1Pressed)) return _pressSeen = true;
		bool endsPress = _pressSeen;
		_pressSeen = false;
		return !endsPress;
	}

	/// <inheritdoc/>
	public void OnAttached(Panel panel)
	{
		Owner = panel;
		OnOwnerChanged();
	}

	/// <inheritdoc/>
	public void OnDetached()
	{
		Owner = null;
		OnOwnerChanged();
	}

	/// <inheritdoc/>
	public void OnOwnerReady() => OnOwnerChanged();

	/// <summary>
	/// Called when this element gains or loses its panel, or its panel gains a system.
	/// </summary>
	/// <remarks>
	/// An element that repaints periodically starts its schedule here, not in its
	/// constructor: <see cref="WindowSystem"/> is reached through the panel, so at
	/// construction there is nothing to schedule against and the request is silently
	/// dropped.
	/// </remarks>
	protected virtual void OnOwnerChanged()
	{
	}

	/// <summary>
	/// Notifies the parent panel that this element needs to be redrawn.
	/// </summary>
	protected void Invalidate()
	{
		Owner?.MarkDirty();
	}
}
