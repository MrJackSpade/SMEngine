using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Round a circle: about whatever launched it, wherever that goes, or about a centre fixed as it is launched, which
/// lies so that it starts on the circle at <paramref name="From"/>.
/// </summary>
/// <param name="Radius">How far from the centre it goes round.</param>
/// <param name="TurnPerUpdate">How far round it goes each update (<see cref="Heading.PerTurn"/> to a whole turn); the other way when negative.</param>
/// <param name="From">Where on the circle it starts.</param>
/// <param name="AboutLauncher">Whether the centre is whatever launched it, followed as it moves.</param>
public sealed record OrbitingCourse(Pixels Radius, int TurnPerUpdate, Heading From, bool AboutLauncher = false) : ProjectileCourse
{
    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">It goes about its launcher, and has none.</exception>
    public override PixelVelocity SpeedFor(in CourseMoment at)
    {
        PixelPosition centre = AboutLauncher
            ? at.Launcher ?? throw new InvalidOperationException("A projectile that orbits its launcher was launched by nothing.")
            : at.LaunchedAt - From.OnCircle(Radius);
        PixelOffset to = centre + From.Turned(TurnPerUpdate * (at.Flown + 1)).OnCircle(Radius) - at.Position;
        return new PixelVelocity(to.X, to.Y);
    }
}
