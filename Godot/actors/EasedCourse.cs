using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Eased to a speed: each update its speed, across and down alike, comes nearer <paramref name="To"/> by no more than
/// <paramref name="By"/>, and stays there once it has reached it. A shot thrown fast that slows to a steady drift, or
/// one that comes to rest.
/// </summary>
/// <param name="To">The speed it settles at.</param>
/// <param name="By">The most its speed changes each way in an update.</param>
public sealed record EasedCourse(PixelVelocity To, Pixels By) : ProjectileCourse
{
    /// <inheritdoc/>
    public override PixelVelocity SpeedFor(in CourseMoment at) => new(Nearer(at.Velocity.X, To.X), Nearer(at.Velocity.Y, To.Y));

    private Pixels Nearer(Pixels speed, Pixels to)
    {
        if (speed < to)
            return speed + By > to ? to : speed + By;
        return speed - By < to ? to : speed - By;
    }
}
