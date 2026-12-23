using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Going along in a wave: the mover goes the way it faces at a set speed, and rises and falls about the height it
/// started at, as far as the wave's height each way, once round in the wave's length of updates. A mover with no
/// speed across bobs in place.
/// </summary>
public sealed class Wave
{
    /// <summary>How far it goes across each update.</summary>
    public Pixels AcrossSpeed { get; set; } = Pixels.FromWhole(1);

    /// <summary>How far above and below its middle height the wave carries it.</summary>
    public Pixels Height { get; set; } = Pixels.FromWhole(16);

    /// <summary>How far round the wave it goes each update (<see cref="Heading.PerTurn"/> to a whole wave).</summary>
    public int TurnPerUpdate { get; set; } = Heading.PerTurn / 64;

    /// <summary>Whether a wall turns it round.</summary>
    public bool TurnsAtWalls { get; set; } = true;

    /// <summary>How its moves are tried; null for the way the game gives its enemies.</summary>
    public MoveOptions? Options { get; set; }

    /// <summary>Where round the wave it is: it starts at its middle height, going down.</summary>
    public Heading Place { get; set; }

    /// <summary>Moves <paramref name="mover"/> for one update, and reports a wall, floor or ceiling that stopped it.</summary>
    public MoveReport Step(IMoves mover)
    {
        Pixels from = Place.OnCircle(Height).Y;
        Place = Place.Turned(TurnPerUpdate);
        Pixels by = Place.OnCircle(Height).Y - from;

        bool hitWall = !AcrossSpeed.IsZero && Moving.Across(mover, mover.Facing.Toward(AcrossSpeed), Options).Blocked;
        if (hitWall && TurnsAtWalls)
            mover.Facing = mover.Facing.Opposite();
        bool stopped = !by.IsZero && Moving.Down(mover, by, Options).Blocked;
        return new MoveReport(hitWall, stopped && !by.IsNegative, stopped && by.IsNegative, false, false);
    }
}
