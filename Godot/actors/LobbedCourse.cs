using Engine.Actors.Movement;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// Lobbed along a curve of speeds: it rises by the curve's speeds from <paramref name="From"/> back to the curve's
/// start, slowing as it goes, and then falls by them from the start onward, no faster than the speed at
/// <paramref name="FastestFall"/>. Its speed across is left as it is.
/// </summary>
/// <param name="Curve">The curve its speeds up and down are read from.</param>
/// <param name="From">The place on the curve its rise begins from, in 256ths of a mark.</param>
/// <param name="Step">How far along the curve it moves each update, in 256ths of a mark.</param>
/// <param name="FastestFall">The place on the curve its fall goes no further than.</param>
public sealed record LobbedCourse(SpeedCurve Curve, int From, int Step, int FastestFall) : ProjectileCourse
{
    /// <inheritdoc/>
    public override PixelVelocity SpeedFor(in CourseMoment at)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Step);
        int rising = From - (at.Flown + 1) * Step;
        if (rising >= 0)
            return at.Velocity.WithY(-Curve.SpeedAt(rising));
        int fallen = at.Flown - From / Step;
        return at.Velocity.WithY(Curve.SpeedAt(Math.Min(fallen * Step, FastestFall)));
    }
}
