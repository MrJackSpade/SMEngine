namespace Engine.Values;

/// <summary>A shake of the room.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class RoomShakeData
{
    /// <summary>How hard the room is thrown about.</summary>
    public int Strength { get; set; }

    /// <summary>How many updates it lasts.</summary>
    public int Updates { get; set; }

    /// <summary>The way the room is thrown; across when not given.</summary>
    public ShakeWay? Way { get; set; }

    /// <summary>What of the room is thrown about.</summary>
    public ShakeReach Reach { get; set; }
}
