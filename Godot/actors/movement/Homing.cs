using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors.Movement;

/// <summary>
/// Going after a place: each update the mover's speed, across and down each by itself, gains toward the place it is
/// after, up to a top speed, and gains faster while it still carries it the wrong way, so that it turns sooner than
/// it sped up. It overshoots and comes round, as a thing that flies after something does. It goes through the room's
/// blocks or is stopped by them, as its settings say.
/// </summary>
public sealed class Homing
{
    /// <summary>The speed it gains each update toward its place, each way.</summary>
    public Pixels Acceleration { get; set; } = Pixels.FromParts(0, Pixels.FractionsPerPixel / 16);

    /// <summary>The speed it gains each update while its speed carries it away from its place: its brake.</summary>
    public Pixels Brake { get; set; } = Pixels.FromParts(0, Pixels.FractionsPerPixel / 4);

    /// <summary>The most speed it has each way.</summary>
    public Pixels TopSpeed { get; set; } = Pixels.FromWhole(3);

    /// <summary>Whether the room's blocks stop it. One they do not stop goes through them.</summary>
    public bool StoppedByBlocks { get; set; }

    /// <summary>How its moves are tried where blocks stop it; null for the way the game gives its enemies.</summary>
    public MoveOptions? Options { get; set; }

    /// <summary>
    /// Moves <paramref name="mover"/> for one update after <paramref name="target"/>. Where blocks stop it, what
    /// stopped it is reported and its speed that way is lost.
    /// </summary>
    public MoveReport Step(IMoves mover, PixelPosition target)
    {
        var speed = new PixelVelocity(
            Gained(mover.Velocity.X, target.X - mover.Position.X), Gained(mover.Velocity.Y, target.Y - mover.Position.Y));
        mover.Velocity = speed;
        if (!StoppedByBlocks)
        {
            mover.Position += speed.OverOneUpdate;
            return MoveReport.Nothing;
        }

        bool hitWall = Moving.Across(mover, speed.X, Options).Blocked;
        bool stopped = Moving.Down(mover, speed.Y, Options).Blocked;
        mover.Velocity = new PixelVelocity(hitWall ? Pixels.Zero : speed.X, stopped ? Pixels.Zero : speed.Y);
        return new MoveReport(hitWall, stopped && !speed.Y.IsNegative, stopped && speed.Y.IsNegative, false, false);
    }

    /// <summary>One way's speed after an update, <paramref name="toTarget"/> being how far that way its place lies.</summary>
    private Pixels Gained(Pixels speed, Pixels toTarget)
    {
        if (toTarget.IsZero)
            return speed;
        bool wrongWay = !speed.IsZero && speed.IsNegative != toTarget.IsNegative;
        Pixels gain = wrongWay ? Brake : Acceleration;
        Pixels gained = toTarget.IsNegative ? speed - gain : speed + gain;
        if (gained > TopSpeed)
            return TopSpeed;
        return gained < -TopSpeed ? -TopSpeed : gained;
    }
}
