namespace Engine.Values;

/// <summary>A band of a banded backdrop.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class BackdropBandData
{
    /// <summary>The row it begins at.</summary>
    public int From { get; set; }

    /// <summary>How far it drifts each update.</summary>
    public Pixels Drift { get; set; }
}
