namespace Engine.Values;

/// <summary>One of the pieces a timeline's step shows together in place of one picture.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class TimelinePieceData
{
    /// <summary>The piece's picture, by its path.</summary>
    public string Picture { get; set; } = "";

    /// <summary>How far its left edge lies from the step's own offset, in whole pixels.</summary>
    public int X { get; set; }

    /// <summary>How far its top edge lies from the step's own offset, in whole pixels.</summary>
    public int Y { get; set; }

    /// <summary>
    /// The piece of the picture that is shown, as where its corner lies in it across and down and its width and height,
    /// in whole pixels; the whole of it when not given.
    /// </summary>
    public List<int>? From { get; set; }

    /// <summary>The turn it is shown by in itself, as the number of a turn's flags; none, unturned.</summary>
    public int? Turn { get; set; }
}
