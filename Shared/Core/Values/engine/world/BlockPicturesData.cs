namespace Engine.Values;

/// <summary>The pictures of a block.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class BlockPicturesData
{
    /// <summary>Its picture intact.</summary>
    public string? Intact { get; set; }

    /// <summary>The pictures of its parts intact, for a block drawn in parts.</summary>
    public List<string>? IntactParts { get; set; }

    /// <summary>Its one picture intact, for a block of several tiles drawn whole: each tile shows the part of it that lies on it.</summary>
    public BlockWholePictureData? IntactWhole { get; set; }

    /// <summary>Its picture hidden.</summary>
    public string? Hidden { get; set; }
}
