using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Thrown out and coming back, as a boomerang: each update it loses <paramref name="By"/> of its speed along each way
/// it was launched, through rest and on into the way back, until it comes back as fast as it left.
/// </summary>
/// <param name="By">How much speed it loses each update along each way it was launched.</param>
public sealed record ReturningCourse(Pixels By) : ProjectileCourse
{
    /// <inheritdoc/>
    public override PixelVelocity SpeedFor(in CourseMoment at) =>
        new(Turned(at.Velocity.X, at.LaunchedWith.X), Turned(at.Velocity.Y, at.LaunchedWith.Y));

    private Pixels Turned(Pixels speed, Pixels launched)
    {
        if (launched.IsZero)
            return speed;
        Pixels back = -launched;
        if (launched.IsNegative)
            return speed + By > back ? back : speed + By;
        return speed - By < back ? back : speed - By;
    }
}
