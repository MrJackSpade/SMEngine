namespace Engine.Values;

/// <summary>One step of a timeline: the picture shown, for how long, and the cues it gives.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class TimelineStepData
{
    /// <summary>The picture shown, by its path; none when the thing shows nothing for the step.</summary>
    public string? Picture { get; set; }

    /// <summary>How many updates the step lasts.</summary>
    public int Updates { get; set; }

    /// <summary>The cues the step gives as it begins; none when it gives none.</summary>
    public List<string>? Cues { get; set; }

    /// <summary>
    /// Where the picture lies from the timeline's own offset, for a picture that moves about as the timeline plays.
    /// </summary>
    public Point? Offset { get; set; }

    /// <summary>
    /// How the step is shown turned about the place of the thing shown, as the number of a turn's flags (1 flipped left
    /// for right, 2 top for bottom, 4 its rows made its columns, done in the order 4, 2, 1); none, the timeline's.
    /// </summary>
    public int? Turn { get; set; }

    /// <summary>The pieces shown together in place of one picture, the first the furthest beneath: one sprite shown several times, or several.</summary>
    public List<TimelinePieceData>? Pieces { get; set; }

    /// <summary>The pictures of the parts of a thing drawn in parts, in place of one picture.</summary>
    public List<string>? Pictures { get; set; }

    /// <summary>
    /// The name of the form what shows this step is given by whatever draws it otherwise than by its picture; none
    /// where it is shown as its picture. The engine carries it and reads nothing of it.
    /// </summary>
    public string? Form { get; set; }

    /// <summary>
    /// Which part of one longer step this is, from 0, and of how many, for a step written as several so that each may show
    /// a picture of its own: what holds a step longer than its own time is shared out among them. None for a whole step.
    /// </summary>
    public List<int>? Part { get; set; }
}
