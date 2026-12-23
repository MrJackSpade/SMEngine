namespace Engine.Values;

/// <summary>A curve of speeds, one at each mark.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class SpeedCurveData
{
    /// <summary>The speed at each mark.</summary>
    public List<Pixels> Speeds { get; set; } = [];
}
