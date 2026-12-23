namespace Engine.Values;

/// <summary>The pictures of an assets tree by their names.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class PictureNamesData
{
    /// <summary>Each picture, by its name.</summary>
    public Dictionary<string, PictureNameData> Pictures { get; set; } = [];
}
