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

    /// <summary>
    /// The name of the form what shows this step is given by whatever draws it otherwise than by its picture; empty
    /// where it is shown as its picture. The engine carries it and reads nothing of it.
    /// </summary>
    public string Form { get; init; } = "";

    /// <summary>Which part of one longer step this is, from 0, and of how many; the one part of itself for a whole step.</summary>
    public (int At, int Of) Part { get; init; } = (0, 1);

    /// <summary>What falls to this step of the <paramref name="longer"/> updates the whole step it is a part of is held beyond its own: all of them for a whole step.</summary>
    /// <param name="longer">How many updates the whole step is held longer.</param>
    public int ShareOf(int longer) => (longer * (Part.At + 1) / Part.Of) - (longer * Part.At / Part.Of);
}
