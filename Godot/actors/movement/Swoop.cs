using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Diving from a perch and climbing back: the mover waits on its perch until it is launched, dives the way it faces
/// until it has gone its depth or met the ground, then climbs, still going across, until it is as high as its perch
/// was or meets a ceiling, and is perched again there.
/// </summary>
public sealed class Swoop
{
    /// <summary>How far it goes down each update of its dive.</summary>
    public Pixels DiveSpeed { get; set; } = Pixels.FromWhole(3);

    /// <summary>How far it goes up each update of its climb.</summary>
    public Pixels ClimbSpeed { get; set; } = Pixels.FromWhole(2);

    /// <summary>How far it goes across each update, diving and climbing.</summary>
    public Pixels AcrossSpeed { get; set; } = Pixels.FromWhole(2);

    /// <summary>How far below its perch the dive bottoms out, in pixels, where no ground stops it sooner.</summary>
    public int Depth { get; set; } = 96;

    /// <summary>How its moves are tried; null for the way the game gives its enemies.</summary>
    public MoveOptions? Options { get; set; }

    /// <summary>What it is doing.</summary>
    public SwoopStage Stage { get; private set; }

    private Pixels _perch;

    /// <summary>Starts a dive from where <paramref name="mover"/> is, the way it faces. One already swooping goes on as it was.</summary>
    public void Launch(IMoves mover)
    {
        if (Stage != SwoopStage.Perched)
            return;
        _perch = mover.Position.Y;
        Stage = SwoopStage.Diving;
    }

    /// <summary>
    /// Moves <paramref name="mover"/> for one update. The ground that ends a dive is reported as a floor, a wall as a
    /// wall, and coming to perch again as finished.
    /// </summary>
    public MoveReport Step(IMoves mover)
    {
        if (Stage == SwoopStage.Perched)
            return MoveReport.Nothing;
        bool hitWall = Moving.Across(mover, mover.Facing.Toward(AcrossSpeed), Options).Blocked;
        if (Stage == SwoopStage.Diving)
        {
            bool hitFloor = Moving.Down(mover, DiveSpeed, Options).Blocked;
            if (hitFloor || mover.Position.Y.Whole - _perch.Whole >= Depth)
                Stage = SwoopStage.Climbing;
            return new MoveReport(hitWall, hitFloor, false, false, false);
        }

        Pixels left = mover.Position.Y - _perch;
        bool hitCeiling = Moving.Down(mover, -(left < ClimbSpeed ? left : ClimbSpeed), Options).Blocked;
        bool perched = hitCeiling || mover.Position.Y <= _perch;
        if (perched)
            Stage = SwoopStage.Perched;
        return new MoveReport(hitWall, false, hitCeiling, false, perched);
    }
}

/// <summary>What a <see cref="Swoop"/> is doing.</summary>
public enum SwoopStage
{
    /// <summary>Waiting on its perch to be launched.</summary>
    Perched,

    /// <summary>Going down.</summary>
    Diving,

    /// <summary>Going back up.</summary>
    Climbing,
}
