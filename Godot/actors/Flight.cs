using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// How a piece thrown off something flies (<see cref="Effect.Thrown"/>): what pulls it down, what slows it across,
/// how it spins, and how long it lasts.
/// </summary>
/// <param name="Gravity">The speed downward it gains each update, once it has moved that update.</param>
/// <param name="FallLimit">The most speed it falls at; none for no limit.</param>
/// <param name="Drag">The speed across it loses each update, down to rest.</param>
/// <param name="SpinDegrees">How far its picture turns each update, clockwise; the other way when negative.</param>
/// <param name="LastsUpdates">How many updates it flies before it is gone; none for one that goes when its timeline ends.</param>
public readonly record struct Flight(Pixels Gravity, Pixels FallLimit = default, Pixels Drag = default, float SpinDegrees = 0, int LastsUpdates = 0)
{
    /// <summary>The speed a piece moving at <paramref name="speed"/> has after an update of this flight.</summary>
    public PixelVelocity After(PixelVelocity speed)
    {
        Pixels across = speed.X.Abs() - Drag;
        if (across.IsNegative)
            across = Pixels.Zero;
        Pixels down = speed.Y + Gravity;
        if (!FallLimit.IsZero && down > FallLimit)
            down = FallLimit;
        return new PixelVelocity(speed.X.IsNegative ? -across : across, down);
    }
}
