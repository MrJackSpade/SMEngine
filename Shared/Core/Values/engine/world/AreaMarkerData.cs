namespace Engine.Values;

/// <summary>A marker on an area's map: a small picture it shows, or a picture of its own.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class AreaMarkerData
{
    /// <summary>The column of its cell.</summary>
    public int Column { get; set; }

    /// <summary>The row of its cell.</summary>
    public int Row { get; set; }

    /// <summary>When it shows; with its cell when not given.</summary>
    public AreaMarkerShows? When { get; set; }

    /// <summary>The small picture it shows.</summary>
    public string? Shows { get; set; }

    /// <summary>A picture of its own.</summary>
    public string? Picture { get; set; }

    /// <summary>
    /// How its own picture, and its changed one, is turned in itself from the way its file has it, as a number: 1 flipped
    /// left for right, 2 top for bottom, 4 rows made columns, added together and done in the order 4, 2, 1; not given, as
    /// the file has it.
    /// </summary>
    public int? Turn { get; set; }

    /// <summary>How far across its own picture lies in its cell.</summary>
    public int? X { get; set; }

    /// <summary>How far down its own picture lies in its cell.</summary>
    public int? Y { get; set; }

    /// <summary>The facts that change its own picture.</summary>
    public List<string>? Facts { get; set; }

    /// <summary>Its picture once the facts hold.</summary>
    public string? ChangedPicture { get; set; }

    /// <summary>A fact under which it does not show.</summary>
    public string? Unless { get; set; }

    /// <summary>The edge of its cell it lies on, as a half of a door does; none for one within its cell.</summary>
    public AreaCellEdge? Edge { get; set; }
}
