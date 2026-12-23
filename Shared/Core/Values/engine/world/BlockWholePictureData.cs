namespace Engine.Values;

/// <summary>The one picture of a block of several tiles, and how the tiles lie on it.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class BlockWholePictureData
{
    /// <summary>The picture, as large as the whole block.</summary>
    public string Picture { get; set; } = "";

    /// <summary>How many tiles the block is across.</summary>
    public int Across { get; set; }

    /// <summary>How many tiles the block is down.</summary>
    public int Down { get; set; }

    /// <summary>How many pixels a tile is across and down.</summary>
    public int TileSize { get; set; }
}
