using Engine.Values;

namespace Engine.Shared;

/// <summary>
/// A box things are scattered about in: a corner and, added to it each way, some binary digits of one number drawn at
/// random. One draw places one thing, so what is scattered takes one draw each from the play's generator.
/// </summary>
/// <param name="Corner">The box's corner, from whatever the scatter is laid about.</param>
/// <param name="AcrossFrom">The lowest of the draw's digits that place a thing across.</param>
/// <param name="AcrossDigits">How many digits place it across.</param>
/// <param name="DownFrom">The lowest of the draw's digits that place a thing down.</param>
/// <param name="DownDigits">How many digits place it down.</param>
public readonly record struct Scatter(PixelOffset Corner, int AcrossFrom, int AcrossDigits, int DownFrom, int DownDigits)
{
    /// <summary>The scatter a data file gives.</summary>
    public static Scatter From(ScatterData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new Scatter(PixelOffset.FromWhole(data.X, data.Y), data.Across.From, data.Across.Digits, data.Down.From, data.Down.Digits);
    }

    /// <summary>Where <paramref name="draw"/> puts a thing, from whatever the scatter is laid about.</summary>
    public PixelOffset Place(RandomDraw draw) =>
        Corner + PixelOffset.FromWhole(draw.Part(AcrossFrom, AcrossDigits), draw.Part(DownFrom, DownDigits));
}
