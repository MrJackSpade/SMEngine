using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Waiting, springing out and coming back: the mover rests at its home, springs away from it at a speed that falls
/// off each update until it is spent or something stops it, then comes back at a steady speed and rests again. It
/// springs upward, or downward where it hangs. It springs by itself when its wait is over, or only when it is told to.
/// </summary>
public sealed class Spring
{
    /// <summary>The speed it springs away with.</summary>
    public Pixels SpringSpeed { get; set; } = Pixels.FromWhole(6);

    /// <summary>How much of that speed it loses each update.</summary>
    public Pixels Slowing { get; set; } = Pixels.FromParts(0, Pixels.FractionsPerPixel / 4);

    /// <summary>How far it goes each update coming back.</summary>
    public Pixels ReturnSpeed { get; set; } = Pixels.FromWhole(1);

    /// <summary>Whether it springs downward, from a ceiling, and not upward.</summary>
    public bool Downward { get; set; }

    /// <summary>How many updates it rests at home between springs.</summary>
    public int WaitUpdates { get; set; } = 60;

    /// <summary>Whether it springs by itself when its wait is over. One that does not waits for <see cref="Release"/>.</summary>
    public bool SpringsItself { get; set; } = true;

    /// <summary>How its moves are tried; null for the way the game gives its enemies.</summary>
    public MoveOptions? Options { get; set; }

    /// <summary>What it is doing.</summary>
    public SpringStage Stage { get; private set; }

    private Countdown _wait = Countdown.Over;
    private Pixels _home, _speed;

    /// <summary>Springs <paramref name="mover"/> now from where it is, if it is resting; its wait is cut short.</summary>
    public void Release(IMoves mover)
    {
        if (Stage != SpringStage.Resting)
            return;
        _home = mover.Position.Y;
        _speed = SpringSpeed;
        Stage = SpringStage.Springing;
    }

    /// <summary>
    /// Moves <paramref name="mover"/> for one update. What stops its spring is reported as a ceiling or, for one that
    /// springs downward, a floor; being home again is reported as finished.
    /// </summary>
    public MoveReport Step(IMoves mover)
    {
        int away = Downward ? 1 : -1;
        switch (Stage)
        {
            case SpringStage.Resting:
                _wait = _wait.Stepped();
                if (SpringsItself && !_wait.IsRunning)
                    Release(mover);
                return MoveReport.Nothing;

            case SpringStage.Springing:
                bool stopped = Moving.Down(mover, _speed * away, Options).Blocked;
                _speed -= Slowing;
                if (stopped || _speed <= Pixels.Zero)
                    Stage = SpringStage.Returning;
                return new MoveReport(false, stopped && Downward, stopped && !Downward, false, false);

            default:
                Pixels left = (mover.Position.Y - _home).Abs();
                Moving.Down(mover, (left < ReturnSpeed ? left : ReturnSpeed) * -away, Options);
                if (mover.Position.Y != _home && left > ReturnSpeed)
                    return MoveReport.Nothing;
                Stage = SpringStage.Resting;
                _wait = Countdown.Of(WaitUpdates);
                return new MoveReport(false, false, false, false, true);
        }
    }
}

/// <summary>What a <see cref="Spring"/> is doing.</summary>
public enum SpringStage
{
    /// <summary>At home, waiting.</summary>
    Resting,

    /// <summary>Going away from home, slowing.</summary>
    Springing,

    /// <summary>Coming back home.</summary>
    Returning,
}
