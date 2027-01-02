using Engine.Shared;

namespace Engine.World;

/// <summary>
/// Something that can be latched onto, as by a grappling line: it says where the line holds, and is told when it is
/// taken hold of, with where the line's end then was, and when it is let go. Whatever latches asks this; it never
/// asks what kind of thing it has hold of.
/// </summary>
public interface ILatchable
{
    /// <summary>Whether it can be latched onto right now.</summary>
    bool CanBeLatched { get; }

    /// <summary>Where a line latched onto it holds, in the room.</summary>
    PixelPosition LatchPoint { get; }

    /// <summary>Tells it a line has taken hold of it, and where in the room the line's end was as it did.</summary>
    /// <param name="at">Where the line's end was, which need not be where it holds (<see cref="LatchPoint"/>).</param>
    void Latched(PixelPosition at);

    /// <summary>Tells it the line has let go.</summary>
    void Unlatched();

    /// <summary>
    /// Tells it the line holds it on this update: on the update it takes hold and on each after that it still does, as the
    /// line's own update is played. What being held does is its own, as a live wire drains whoever holds it; nothing,
    /// unless it says otherwise.
    /// </summary>
    void Held()
    {
    }
}
