using Engine.Input;
using Godot;

namespace Engine.Ui;

/// <summary>
/// A message as it is seen while it is shown: the box its assets draw (<see cref="BoxedMessage"/>), or something of the
/// game's own (<see cref="Core.GameDefinition.ShowsMessage"/>). The mode that shows it decides when it opens, what is
/// chosen and when it closes, and tells it.
/// </summary>
public abstract partial class ShownMessage : Control
{
    /// <summary>
    /// Has it open as far as a window of <paramref name="radius"/> lines either side of the line <paramref name="centreY"/>
    /// pixels down the screen, of the <paramref name="fullRadius"/> it opens to: told each time that changes, as it opens and,
    /// the radius falling, as it closes.
    /// </summary>
    /// <param name="centreY">How far down the standard screen the window's middle line is, in pixels.</param>
    /// <param name="radius">How far open the window is now; 0 for shut.</param>
    /// <param name="fullRadius">How far open it is fully open.</param>
    public abstract void Open(int centreY, int radius, int fullRadius);

    /// <summary>One update has passed while it shows.</summary>
    public virtual void Step()
    {
    }

    /// <summary>Tells it how many updates, once open, it stays up before it can go: told as it is first shown, before it opens.</summary>
    public virtual void Holds(int updates)
    {
    }

    /// <summary>For a question, has it show <paramref name="yes"/> or no chosen: told before it first opens, and as the choice moves.</summary>
    /// <param name="yes">Whether yes is chosen, not no.</param>
    public abstract void Choose(bool yes);

    /// <summary>For a question, where the answer <paramref name="yes"/> or no is written, from its own corner; none where it is not written.</summary>
    /// <param name="yes">Whether the answer looked for is yes, not no.</param>
    public abstract Rect2? AnswerArea(bool yes);

    /// <summary>The answer <paramref name="pointer"/> stands on (#4627): yes, no, or none where it stands on neither.</summary>
    /// <param name="pointer">The pointer on this update.</param>
    public bool? AnswerAt(Pointer pointer)
    {
        ArgumentNullException.ThrowIfNull(pointer);
        foreach (bool yes in new[] { true, false })
        {
            if (AnswerArea(yes) is { } area && pointer.IsOver(this, area))
                return yes;
        }

        return null;
    }
}
