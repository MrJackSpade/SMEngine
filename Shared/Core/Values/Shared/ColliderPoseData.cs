namespace Engine.Values;

/// <summary>One pose of a thing's colliders: the size of each it changes, by its name.</summary>
[Engine.Json.JsonSerializable]
public partial class ColliderPoseData
{
    /// <summary>The sizes of the colliders the pose changes, each by its name.</summary>
    public Dictionary<string, Box> Colliders { get; set; } = [];

    /// <summary>The answer each part gives a hit in the pose, by the part's name; those not named answer as ever.</summary>
    public Dictionary<string, string>? Shots { get; set; }

    /// <summary>What each part does at a touch in the pose, by the part's name, in its owner's own words.</summary>
    public Dictionary<string, string>? Touches { get; set; }
}
