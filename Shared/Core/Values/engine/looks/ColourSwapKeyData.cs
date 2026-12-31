namespace Engine.Values;

/// <summary>One change of a picture's colours, in a picture's key (<see cref="PictureKeyData"/>).</summary>
[Engine.Json.JsonSerializable]
[Engine.Shared.NotForMods("A part of a seen picture's key.")]
public sealed partial class ColourSwapKeyData
{
    /// <summary>The colour changed, as RRGGBB.</summary>
    public string From { get; set; } = "";

    /// <summary>What it was changed to, as RRGGBBAA.</summary>
    public string To { get; set; } = "";

    /// <summary>The region of the picture it was changed in.</summary>
    public int Region { get; set; }
}
