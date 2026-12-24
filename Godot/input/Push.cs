using Engine.Shared;

namespace Engine.Input;

/// <summary>
/// The way and how far an intent is asked for (<see cref="GameInput.PushOf"/>), as aiming by a stick is: a place from the middle,
/// across and down, and the angle it lies at. The one is worked out from the other here and nowhere else, so that whatever reads
/// an intent takes its <see cref="Heading"/> as it is.
/// </summary>
public readonly record struct Push
{
    /// <summary>How far a push reaches each way, which a stick's whole reach is counted as.</summary>
    public const int Reach = 256;

    /// <summary>A push to a place, at an angle.</summary>
    private Push(int x, int y, Heading? heading) => (X, Y, Heading) = (x, y, heading);

    /// <summary>No push: the middle, which lies at no angle.</summary>
    public static Push None => default;

    /// <summary>How far across, from -<see cref="Reach"/>, all the way left, to <see cref="Reach"/>.</summary>
    public int X { get; }

    /// <summary>How far down, from -<see cref="Reach"/>, all the way up, to <see cref="Reach"/>.</summary>
    public int Y { get; }

    /// <summary>The angle it lies at; none for no push.</summary>
    public Heading? Heading { get; }

    /// <summary>The push to a place, its angle worked out.</summary>
    /// <param name="x">How far across, right being more.</param>
    /// <param name="y">How far down.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is farther than <see cref="Reach"/> one way.</exception>
    public static Push To(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(x), Reach, nameof(x));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(y), Reach, nameof(y));
        return x == 0 && y == 0 ? None : new Push(x, y, Shared.Heading.Of(new PixelOffset(Pixels.FromWhole(x), Pixels.FromWhole(y))));
    }

    /// <summary>The whole push at an angle, its place worked out: for a scheme that turns an aim by buttons.</summary>
    /// <param name="heading">The angle, kept exactly as it is given.</param>
    public static Push Along(Heading heading)
    {
        PixelOffset at = heading.OnCircle(Pixels.FromWhole(Reach));
        return new Push((int)Math.Round(at.X.ToNumber()), (int)Math.Round(at.Y.ToNumber()), heading);
    }

    /// <summary>The push of an input of a scheme, whose reach is counted as 1 (<see cref="InputState"/>).</summary>
    /// <param name="state">What the input is doing.</param>
    internal static Push Of(InputState state) => To((int)MathF.Round(state.X * Reach), (int)MathF.Round(state.Y * Reach));
}
