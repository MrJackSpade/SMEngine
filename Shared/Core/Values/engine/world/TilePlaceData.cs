namespace Engine.Values;

/// <summary>Where a small picture lies in a sheet of them.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class TilePlaceData
{
    /// <summary>Its column.</summary>
    public int Column { get; set; }

    /// <summary>Its row.</summary>
    public int Row { get; set; }

    /// <summary>
    /// How it is turned in itself from the way the sheet has it, as a number: 1 flipped left for right, 2 top for bottom,
    /// 4 rows made columns, added together and done in the order 4, 2, 1; not given, as the sheet has it.
    /// </summary>
    public int? Turn { get; set; }
}
