namespace Engine.Values;

/// <summary>
/// A picture a thing of the game showed, by what it was and how it was shown, and not by its pixels (#5929): its file, how its
/// colours were changed, whether it was mirrored and turned, and the limb of it bent. A look reads it as a seen picture's
/// <c>key</c> and draws the picture again from it (<c>picture_of</c>), from the assets of whatever game it is drawn in, as
/// another player's Samus is drawn in a game played online.
/// </summary>
[Engine.Json.JsonSerializable]
[Engine.Shared.NotForMods("A seen picture's key, which a look reads and gives back as text and never opens.")]
public sealed partial class PictureKeyData
{
    /// <summary>The picture, by its path within the assets tree.</summary>
    public string Picture { get; set; } = "";

    /// <summary>How the game had changed its colours, in the order the changes were made.</summary>
    public List<ColourSwapKeyData> Swaps { get; set; } = [];

    /// <summary>Whether it was drawn mirrored left to right.</summary>
    public bool Mirrored { get; set; }

    /// <summary>How far it was drawn turned about its middle, in degrees clockwise before it was mirrored.</summary>
    public int Tilt { get; set; }

    /// <summary>The limb of it drawn turned; none where it was drawn whole.</summary>
    public PictureBendKeyData? Bend { get; set; }
}
