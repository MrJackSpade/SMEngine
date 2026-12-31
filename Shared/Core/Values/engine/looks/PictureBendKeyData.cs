namespace Engine.Values;

/// <summary>The limb of a picture drawn turned, in a picture's key (<see cref="PictureKeyData"/>).</summary>
[Engine.Json.JsonSerializable]
[Engine.Shared.NotForMods("A part of a seen picture's key.")]
public sealed partial class PictureBendKeyData
{
    /// <summary>Where the limb turns about, across and down.</summary>
    public List<double> Joint { get; set; } = [];

    /// <summary>The corners of the shape the limb lies in, across and down by turns.</summary>
    public List<double> Limb { get; set; } = [];

    /// <summary>How far the limb is turned, in radians clockwise.</summary>
    public double Angle { get; set; }

    /// <summary>The limb drawn in place of the one cut out, from another picture; none to draw the one cut out.</summary>
    public PictureLimbKeyData? From { get; set; }

    /// <summary>Whether the limb is drawn behind the rest of the picture.</summary>
    public bool Behind { get; set; }

    /// <summary>Whether the limb leans rather than turns.</summary>
    public bool Leans { get; set; }

    /// <summary>Where the limb's top left lay from its thing's own place, across and down.</summary>
    public List<int> Offset { get; set; } = [];
}
