namespace Engine.Values;

/// <summary>Which colouring of each thing a set of graphics shows: several sets draw a thing in the same colours, and its pictures are named for the colouring.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class GraphicsColouringsData
{
    /// <summary>The colouring's name, by the thing's.</summary>
    public Dictionary<string, string> Colourings { get; set; } = [];
}
