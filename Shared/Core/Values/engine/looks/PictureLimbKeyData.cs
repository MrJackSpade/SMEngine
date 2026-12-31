namespace Engine.Values;

/// <summary>A limb drawn from another picture, in a picture's key (<see cref="PictureBendKeyData"/>).</summary>
[Engine.Json.JsonSerializable]
[Engine.Shared.NotForMods("A part of a seen picture's key.")]
public sealed partial class PictureLimbKeyData
{
    /// <summary>The picture the limb is taken from, by its path.</summary>
    public string Picture { get; set; } = "";

    /// <summary>Where the limb turns about in that picture, across and down.</summary>
    public List<double> Joint { get; set; } = [];

    /// <summary>The corners of the shape the limb lies in there, across and down by turns.</summary>
    public List<double> Limb { get; set; } = [];

    /// <summary>Whether it is taken mirrored.</summary>
    public bool Mirrored { get; set; }
}
