namespace Engine.Shared;

/// <summary>One step of a <see cref="FrameTimeline"/>.</summary>
/// <param name="Picture">The picture shown during the step, as a path within the assets tree; empty for none.</param>
/// <param name="Updates">How many updates the step lasts.</param>
/// <param name="Cues">The names of the cues reached as the step begins.</param>
public sealed record TimelineStep(string Picture, int Updates, IReadOnlyList<string> Cues)
{
    /// <summary>
    /// Where the picture's top-left corner lies from the place of the thing shown, in whole pixels across and down,
    /// beyond any offset the thing has of its own: the timeline's, and the step's own added to it where it has one.
    /// </summary>
    public (int X, int Y) Offset { get; init; }

    /// <summary>
    /// How the step is shown turned about the place of the thing shown: its picture, or its pieces, and where they lie
    /// with them. None shows it as it is.
    /// </summary>
    public Engine.Content.PictureTurn Turn { get; init; }

    /// <summary>
    /// How far what the step shows is turned about its own middle, in degrees clockwise, by any amount: the timeline's.
    /// It is turned after any <see cref="Turn"/> and before the thing shown is mirrored.
    /// </summary>
    public int Tilt { get; init; }

    /// <summary>
    /// The pieces shown together in place of one picture, the first the furthest beneath; null for a step of one
    /// picture. <see cref="Picture"/> is then the first of them.
    /// </summary>
    public IReadOnlyList<TimelinePiece>? Pieces { get; init; }
}

/// <summary>One of the pieces a step shows together: a sprite of its own, shown where the step puts it.</summary>
/// <param name="Picture">The piece's picture, as a path within the assets tree.</param>
/// <param name="At">Where its top-left corner lies from the step's own offset, in whole pixels across and down.</param>
/// <param name="Turn">The turn it is shown by in itself, its corner staying where it lies.</param>
public sealed record TimelinePiece(string Picture, (int X, int Y) At, Engine.Content.PictureTurn Turn)
{
    /// <summary>
    /// The piece of the picture that is shown, as where its corner lies in the picture and its size, in whole pixels;
    /// null for all of it. A bar of which more shows at each step is one picture, and each step a piece of it.
    /// </summary>
    public (int X, int Y, int Width, int Height)? From { get; init; }
}
