using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// The swing of something hanging from a line: a line of a length that turns about what holds it, pulled by gravity
/// and pushed by whoever hangs. Its angle is counted from straight down, more than nothing to the right. Whoever
/// hangs is put where its end is each update (<see cref="EndFrom"/>).
/// </summary>
public sealed class LineSwing
{
    /// <summary>A swing of <paramref name="length"/> at <paramref name="angle"/>, at rest.</summary>
    /// <param name="length">How long the line is, in pixels, more than nothing.</param>
    /// <param name="angle">Its angle from straight down, in radians, more than nothing to the right.</param>
    public LineSwing(double length, double angle)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        (Length, Angle) = (length, angle);
    }

    /// <summary>The swing of a line held at <paramref name="anchor"/> whose end is at <paramref name="end"/>, at rest.</summary>
    /// <param name="anchor">Where the line is held, in the room.</param>
    /// <param name="end">Where whoever hangs is, in the room; not the same place.</param>
    public static LineSwing Between(PixelPosition anchor, PixelPosition end)
    {
        double across = end.X.Whole - anchor.X.Whole, down = end.Y.Whole - anchor.Y.Whole;
        return new LineSwing(Math.Sqrt(across * across + down * down), Math.Atan2(across, down));
    }

    /// <summary>How long the line is, in pixels: drawn in or let out by whoever hangs.</summary>
    public double Length { get; set; }

    /// <summary>Its angle from straight down, in radians, more than nothing to the right.</summary>
    public double Angle { get; private set; }

    /// <summary>How far it turns each update, in radians.</summary>
    public double Turning { get; set; }

    /// <summary>Plays one update of the swing: gravity and the push change its turning, and it turns.</summary>
    /// <param name="gravity">The speed down gained each update, in pixels.</param>
    /// <param name="push">The speed gained along the swing by whoever hangs pushing, in pixels, more than nothing to the right.</param>
    public void Step(double gravity, double push = 0)
    {
        Turning += (push - gravity * Math.Sin(Angle)) / Length;
        Angle += Turning;
    }

    /// <summary>Where the line's end is, held at <paramref name="anchor"/>.</summary>
    /// <param name="anchor">Where the line is held, in the room.</param>
    public PixelPosition EndFrom(PixelPosition anchor) => PixelPosition.FromWhole(
        anchor.X.Whole + (int)Math.Round(Math.Sin(Angle) * Length), anchor.Y.Whole + (int)Math.Round(Math.Cos(Angle) * Length));
}
