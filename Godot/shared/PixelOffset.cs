namespace Engine.Shared;

/// <summary>An exact distance and direction in two dimensions: how far right and how far down.</summary>
/// <param name="X">The distance rightward; negative is leftward.</param>
/// <param name="Y">The distance downward; negative is upward.</param>
public readonly record struct PixelOffset(Pixels X, Pixels Y)
{
    /// <summary>No distance.</summary>
    public static PixelOffset Zero => default;

    /// <summary>A whole number of pixels each way.</summary>
    /// <param name="x">How many pixels right; less than nothing for leftward.</param>
    /// <param name="y">How many pixels down; less than nothing for upward.</param>
    public static PixelOffset FromWhole(int x, int y) => new(Pixels.FromWhole(x), Pixels.FromWhole(y));

    /// <summary>The two distances one after the other.</summary>
    /// <param name="left">The distance gone first.</param>
    /// <param name="right">The distance gone on from there; which is first makes no difference.</param>
    public static PixelOffset operator +(PixelOffset left, PixelOffset right) => new(left.X + right.X, left.Y + right.Y);

    /// <summary>The same distance the other way.</summary>
    /// <param name="value">The distance turned about.</param>
    public static PixelOffset operator -(PixelOffset value) => new(-value.X, -value.Y);
}
