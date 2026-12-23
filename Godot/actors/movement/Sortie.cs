using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Coming out, flying off and being home again: the mover waits at its home until it is launched, comes out of it
/// upward or downward for a set distance, flies off the way it faces, and, once it has left the view, is put back at
/// its home to wait again. It goes through whatever is there, as a thing that comes out of a pipe or a wall does.
/// </summary>
public sealed class Sortie
{
    /// <summary>How far it goes each update coming out.</summary>
    public Pixels EmergeSpeed { get; set; } = Pixels.FromWhole(1);

    /// <summary>How far it comes out before it flies off, in pixels.</summary>
    public int EmergeDistance { get; set; } = 16;

    /// <summary>Whether it comes out downward, and not upward.</summary>
    public bool EmergesDownward { get; set; }

    /// <summary>How far it goes across each update flying off.</summary>
    public Pixels FlightSpeed { get; set; } = Pixels.FromWhole(2);

    /// <summary>How far past the view's edges it must be to count as gone, in pixels (<see cref="World.Room.IsInView(PixelPosition, int)"/>).</summary>
    public int GoneMargin { get; set; } = 16;

    /// <summary>What it is doing.</summary>
    public SortieStage Stage { get; private set; }

    private PixelPosition _home;

    /// <summary>Sends <paramref name="mover"/> out from where it is, which is its home. One already out goes on as it was.</summary>
    public void Launch(IMoves mover)
    {
        if (Stage != SortieStage.Home)
            return;
        _home = mover.Position;
        Stage = SortieStage.Emerging;
    }

    /// <summary>Moves <paramref name="mover"/> for one update; being home again is reported as finished.</summary>
    public MoveReport Step(IMoves mover)
    {
        switch (Stage)
        {
            case SortieStage.Home:
                return MoveReport.Nothing;

            case SortieStage.Emerging:
                mover.Position += new PixelOffset(Pixels.Zero, EmergesDownward ? EmergeSpeed : -EmergeSpeed);
                if (Math.Abs(mover.Position.Y.Whole - _home.Y.Whole) >= EmergeDistance)
                    Stage = SortieStage.Flying;
                return MoveReport.Nothing;

            default:
                mover.Position += new PixelOffset(mover.Facing.Toward(FlightSpeed), Pixels.Zero);
                if (mover.Room.IsInView(mover.Position, GoneMargin))
                    return MoveReport.Nothing;
                mover.Position = _home;
                Stage = SortieStage.Home;
                return new MoveReport(false, false, false, false, true);
        }
    }
}

/// <summary>What a <see cref="Sortie"/> is doing.</summary>
public enum SortieStage
{
    /// <summary>At home, waiting to be launched.</summary>
    Home,

    /// <summary>Coming out of its home.</summary>
    Emerging,

    /// <summary>Flying off.</summary>
    Flying,
}
