using Engine.Content;

namespace Engine.Shared;

/// <summary>
/// A timed sequence gameplay follows: ordered steps, each with a picture, a length in updates and any cues, and what
/// happens after the last step. Animations whose timing matters to play are these, stepped by their owner once per
/// update; Godot's own animation playback is never the clock.
/// </summary>
/// <remarks>
/// <code>
/// { "steps": [ { "picture": "a.png", "updates": 4 }, { "picture": "b.png", "updates": 4, "cues": ["fire"] } ],
///   "loops_to": 0, "offset": { "x": -8, "y": -8 } }
/// </code>
/// "offset" is where the top-left corner of each of its pictures lies from the place of the thing shown; when not
/// given the pictures lie where the thing itself puts them. A step may have an "offset" of its own, which is added
/// to the timeline's for that step: a picture that moves about as the timeline plays.
/// A step may show "pieces" in place of a "picture": <c>"pieces": [ { "picture": "spark.png", "x": 0, "y": 4 }, ... ]</c>,
/// sprites shown together where each lies from the step's offset, each with a "turn" of its own if it has one, and "from" (left, top, width, height) where only a piece of the picture shows. "turn",
/// on the timeline or on a step, shows the step turned about the place of the thing shown, its offset with it: one
/// drawing shown each way a thing faces. A turn is the number of <see cref="PictureTurn"/>'s flags.
/// "tilt", on the timeline, shows each of its pictures turned about its own middle, that many degrees clockwise.
/// </remarks>
public sealed class FrameTimeline
{
    /// <summary>A timeline of <paramref name="steps"/> that loops back to step <paramref name="loopsTo"/>, or ends when that is null.</summary>
    /// <param name="steps">The steps, in order, one at least.</param>
    /// <param name="loopsTo">The step's place, the first being 0.</param>
    /// <exception cref="ArgumentException">There are no steps, a step lasts no updates, or the loop names no step.</exception>
    public FrameTimeline(IReadOnlyList<TimelineStep> steps, int? loopsTo)
    {
        if (steps.Count == 0)
            throw new ArgumentException("A timeline has at least one step.", nameof(steps));
        if (steps.Any(step => step.Updates <= 0))
            throw new ArgumentException("Every step of a timeline lasts at least one update.", nameof(steps));
        if (loopsTo is < 0 || loopsTo >= steps.Count)
            throw new ArgumentException("A timeline loops back to one of its own steps.", nameof(loopsTo));
        Steps = steps;
        LoopsTo = loopsTo;
    }

    /// <summary>The steps, in order.</summary>
    public IReadOnlyList<TimelineStep> Steps { get; }

    /// <summary>How many updates its steps last, played once through.</summary>
    public int Updates => Steps.Sum(step => step.Updates);

    /// <summary>
    /// The step that shows whole step <paramref name="whole"/> when <paramref name="gone"/> of its <paramref name="lasts"/>
    /// updates are gone, for a count of play's that knows only whole steps: the part of it that far through, where it is
    /// written in parts (<see cref="TimelineStep.Part"/>), and otherwise the step itself.
    /// </summary>
    /// <param name="whole">Which whole step, from 0.</param>
    /// <param name="gone">How many of its updates are gone.</param>
    /// <param name="lasts">How many it lasts, one at least.</param>
    public int StepAt(int whole, int gone, int lasts)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lasts);
        int first = 0;
        for (int passed = 0; passed < whole; passed++)
            first += Steps[first].Part.Of;
        return first + (Math.Clamp(gone, 0, lasts - 1) * Steps[first].Part.Of / lasts);
    }

    /// <summary>The step played after the last one; null when the timeline ends there.</summary>
    public int? LoopsTo { get; }

    /// <summary>The data file it was read from (<see cref="Read"/>), by its path; empty for one made in code.</summary>
    public string File { get; private set; } = "";

    /// <summary>The timeline <paramref name="data"/> writes.</summary>
    /// <param name="data">The timeline as a data file writes it.</param>
    /// <exception cref="InvalidDataException">It is not a usable timeline.</exception>
    public static FrameTimeline From(TimelineData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        (int X, int Y) offset = data.Offset is { } given ? (given.X, given.Y) : (0, 0);
        static PictureTurn TurnOf(int? written) => written is null or (>= 0 and <= (int)PictureTurns.Every)
            ? (PictureTurn)(written ?? 0)
            : throw new InvalidDataException($"A timeline is not usable: {written} is no turn; a turn is a number from 0 to {(int)PictureTurns.Every}.");
        PictureTurn turn = TurnOf(data.Turn);
        var steps = data.Steps.Select(step =>
        {
            if (step.Pieces is { Count: 0 } || (step.Pieces is not null && step.Picture is not null))
                throw new InvalidDataException("A timeline is not usable: a step shows one picture or its pieces, one piece at least.");
            if (step.Pieces?.FirstOrDefault(piece => piece.Picture.Length == 0) is not null)
                throw new InvalidDataException("A timeline is not usable: a piece of a step names no picture.");
            return new TimelineStep(step.Picture ?? step.Pieces?[0].Picture ?? "", step.Updates, step.Cues ?? [])
            {
                Offset = step.Offset is { } own ? (offset.X + own.X, offset.Y + own.Y) : offset,
                Turn = step.Turn is null ? turn : TurnOf(step.Turn),
                Tilt = data.Tilt ?? 0,
                Form = step.Form ?? "",
                Part = step.Part switch
                {
                    null => (0, 1),
                    [int at and >= 0, int of] when at < of => (at, of),
                    _ => throw new InvalidDataException("A timeline is not usable: a step's part is not given as which it is, from 0, and of how many."),
                },
                Pieces = step.Pieces is { } pieces ? [.. pieces.Select(piece => new TimelinePiece(piece.Picture, (piece.X, piece.Y), TurnOf(piece.Turn))
                {
                    From = piece.From switch
                    {
                        null => null,
                        [int left, int top, int wide and > 0, int high and > 0] => (left, top, wide, high),
                        _ => throw new InvalidDataException($"A timeline is not usable: a piece of {piece.Picture} is not given as its left, top, width and height."),
                    },
                })] : null,
            };
        }).ToList();
        try
        {
            return new FrameTimeline(steps, data.LoopsTo);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException($"A timeline is not usable: {exception.Message}", exception);
        }
    }

    /// <summary>Reads the timeline in the data file at <paramref name="path"/>.</summary>
    /// <param name="content">The library the file is read from.</param>
    /// <param name="path">The data file's path within the assets tree.</param>
    /// <exception cref="ContentException">The file is not a usable timeline.</exception>
    public static FrameTimeline Read(ContentLibrary content, string path)
    {
        ArgumentNullException.ThrowIfNull(content);
        TimelineData data = content.Data<TimelineData>(path);
        FrameTimeline read = ContentLibrary.Made(path, () => From(data));
        read.File = path;
        return read;
    }
}
