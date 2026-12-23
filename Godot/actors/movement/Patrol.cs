using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Going back and forth: the mover goes the way it faces at a set speed, and turns round at a wall, at the end of the
/// ground it stands on, or at a bound set for it, as its settings say. Each turn is reported, and the mover's owner
/// decides what else comes of it.
/// </summary>
public sealed class Patrol
{
    /// <summary>How far it goes each update.</summary>
    public Pixels Speed { get; set; } = Pixels.FromWhole(1);

    /// <summary>Whether a wall turns it round. One that does not is left against the wall, and the wall reported.</summary>
    public bool TurnsAtWalls { get; set; } = true;

    /// <summary>
    /// Whether the end of its ground turns it round: a step that would leave it over nothing, when it stood on ground
    /// before, is taken back.
    /// </summary>
    public bool TurnsAtLedges { get; set; }

    /// <summary>The furthest left its place may go, in the room's pixels; null for no bound.</summary>
    public int? LeftBound { get; set; }

    /// <summary>The furthest right its place may go, in the room's pixels; null for no bound.</summary>
    public int? RightBound { get; set; }

    /// <summary>How its moves are tried; null for the way the game gives its enemies.</summary>
    public MoveOptions? Options { get; set; }

    /// <summary>
    /// Moves <paramref name="mover"/> for one update. A wall is reported as a wall, the end of its ground as an edge,
    /// and a bound reached as finished.
    /// </summary>
    public MoveReport Step(IMoves mover)
    {
        PixelPosition before = mover.Position;
        bool stood = TurnsAtLedges && Moving.OnGround(mover, Options);
        if (Moving.Across(mover, mover.Facing.Toward(Speed), Options).Blocked)
        {
            if (TurnsAtWalls)
                mover.Facing = mover.Facing.Opposite();
            return new MoveReport(true, false, false, false, false);
        }

        if (stood && !Moving.OnGround(mover, Options))
        {
            mover.Position = before;
            mover.Facing = mover.Facing.Opposite();
            return new MoveReport(false, false, false, true, false);
        }

        int x = mover.Position.X.Whole;
        if (mover.Facing == Facing.Left ? LeftBound is { } left && x <= left : RightBound is { } right && x >= right)
        {
            mover.Facing = mover.Facing.Opposite();
            return new MoveReport(false, false, false, false, true);
        }

        return MoveReport.Nothing;
    }
}
