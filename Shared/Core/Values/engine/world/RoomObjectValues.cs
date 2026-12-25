namespace Engine.Values;

/// <summary>What the data file of a room object gives it.</summary>
[Engine.Json.JsonSerializable]
public partial class RoomObjectValues
{
    /// <summary>The scene a thing placed by this file is made from (<see cref="DefinitionData"/>); none for values no thing is placed by.</summary>
    public string? Scene { get; set; }

    /// <summary>The file of code, by its path in the mod, whose functions take the place of the thing's own of their names; what it has none of goes on as the thing's own.</summary>
    public string? Code { get; set; }

    /// <summary>The sizes of its colliders, each by its name; as its scene sizes them when not given.</summary>
    public Dictionary<string, Box>? Colliders { get; set; }

    /// <summary>Where its pictures lie from its place.</summary>
    public Point? PictureOffset { get; set; }
    /// <summary>Its timelines, each by its name.</summary>
    public Dictionary<string, TimelineData>? Timelines { get; set; }
}
