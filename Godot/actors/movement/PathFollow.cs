using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Following a path set down beforehand: each update the mover is moved by the path's next step, through whatever is
/// there, until the path ends or, for one that goes round, for ever. A mover facing left follows the path's mirror
/// image where the path says it is mirrored.
/// </summary>
public sealed class PathFollow
{
    /// <summary>The path: how far the mover goes in each update of it, in order.</summary>
    public IReadOnlyList<PixelOffset> Steps { get; set; } = [];

    /// <summary>Whether the path begins again when it ends.</summary>
    public bool Loops { get; set; }

    /// <summary>Whether a mover facing left goes the other way across at each step.</summary>
    public bool MirroredByFacing { get; set; }

    /// <summary>How many of the path's steps are taken each update: more than one hurries it along the same path.</summary>
    public int StepsPerUpdate { get; set; } = 1;

    /// <summary>Which step comes next.</summary>
    public int Next { get; private set; }

    /// <summary>Whether a path that does not go round has been followed to its end.</summary>
    public bool IsOver => !Loops && Next >= Steps.Count;

    /// <summary>Begins the path again from its first step.</summary>
    public void Restart() => Next = 0;

    /// <summary>Moves <paramref name="mover"/> for one update; the end of a path that does not go round is reported as finished.</summary>
    public MoveReport Step(IMoves mover)
    {
        if (Steps.Count == 0 || IsOver)
            return MoveReport.Nothing;
        for (int taken = 0; taken < StepsPerUpdate && !IsOver; taken++)
        {
            PixelOffset step = Steps[Next];
            mover.Position += MirroredByFacing && mover.Facing == Facing.Left ? new PixelOffset(-step.X, step.Y) : step;
            Next++;
            if (Next >= Steps.Count && Loops)
                Next = 0;
        }

        return new MoveReport(false, false, false, false, IsOver);
    }
}
