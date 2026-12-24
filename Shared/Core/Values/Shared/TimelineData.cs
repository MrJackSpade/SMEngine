namespace Engine.Values;

/// <summary>A timed sequence of pictures and cues, as a data file writes it.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class TimelineData
{
    /// <summary>The steps, in order.</summary>
    public List<TimelineStepData> Steps { get; set; } = [];

    /// <summary>The step played after the last one; none when the timeline ends there.</summary>
    public int? LoopsTo { get; set; }

    /// <summary>
    /// Where the top-left corner of each picture lies from the place of the thing shown; none for where the thing puts
    /// them.
    /// </summary>
    public Point? Offset { get; set; }

    /// <summary>
    /// How every step is shown turned about the place of the thing shown, as the number of a turn's flags
    /// (<see cref="TimelineStepData.Turn"/>), where the step gives none of its own; none, as it is.
    /// </summary>
    public int? Turn { get; set; }

    /// <summary>
    /// How far each picture is shown turned about its own middle, in degrees clockwise, by any amount, after any
    /// <see cref="Turn"/>; none for not at all.
    /// </summary>
    public int? Tilt { get; set; }
}
