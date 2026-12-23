namespace Engine.Values;

/// <summary>The layers of a sound played as several at once.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class SoundLayersData
{
    /// <summary>The files of its layers.</summary>
    public List<string> Layers { get; set; } = [];
}
