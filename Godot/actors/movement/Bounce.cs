using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Bouncing: the mover goes by its speed and falls under gravity, and what it meets throws it back, keeping a share of
/// the speed it met it with. It comes to rest when it lands too slowly to bounce again.
/// </summary>
public sealed class Bounce
{
    /// <summary>The speed downward it gains each update.</summary>
    public Pixels Gravity { get; set; } = Pixels.FromParts(0, Pixels.FractionsPerPixel / 8);

    /// <summary>The most speed downward it reaches.</summary>
    public Pixels FallLimit { get; set; } = Pixels.FromWhole(5);

    /// <summary>The share of its speed it keeps off a floor or a ceiling, in 256ths: 256 loses none, none stops it dead.</summary>
    public int KeptOffFloor { get; set; } = 192;

    /// <summary>The share of its speed across it keeps off a wall, in 256ths.</summary>
    public int KeptOffWall { get; set; } = 256;

    /// <summary>The speed it must land with to bounce again; landing slower, it rests.</summary>
    public Pixels RestSpeed { get; set; } = Pixels.FromWhole(1);

    /// <summary>How its moves are tried; null for the way the game gives its enemies.</summary>
    public MoveOptions? Options { get; set; }

    /// <summary>Whether it has come to rest on the ground. Giving it a speed again and calling <see cref="Launch"/> sets it going.</summary>
    public bool IsAtRest { get; private set; }

    /// <summary>Sets it going again with the speed <paramref name="mover"/> has.</summary>
    public void Launch(IMoves mover) => IsAtRest = false;

    /// <summary>
    /// Moves <paramref name="mover"/> for one update, and reports what it bounced off. Coming to rest is reported as
    /// finished, with the floor it rests on.
    /// </summary>
    public MoveReport Step(IMoves mover)
    {
        if (IsAtRest)
            return MoveReport.Nothing;
        PixelVelocity speed = mover.Velocity;
        bool hitWall = !speed.X.IsZero && Moving.Across(mover, speed.X, Options).Blocked;
        if (hitWall)
            speed = speed.WithX(-speed.X.Share(KeptOffWall, 256));
        bool falling = !speed.Y.IsNegative;
        bool stopped = Moving.Down(mover, speed.Y, Options).Blocked;
        if (!stopped)
        {
            Pixels faster = speed.Y + Gravity;
            mover.Velocity = speed.WithY(faster > FallLimit ? FallLimit : faster);
            return new MoveReport(hitWall, false, false, false, false);
        }

        if (falling && speed.Y < RestSpeed)
        {
            IsAtRest = true;
            mover.Velocity = PixelVelocity.Zero;
            return new MoveReport(hitWall, true, false, false, true);
        }

        mover.Velocity = speed.WithY(-speed.Y.Share(KeptOffFloor, 256));
        return new MoveReport(hitWall, falling, !falling, false, false);
    }
}
