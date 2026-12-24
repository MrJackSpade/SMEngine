namespace Engine.Values;

/// <summary>A swing of the player's: a blow struck from where they stand, through poses, each with the box it strikes in.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class SwingData
{
    /// <summary>The action whose press swings, by name.</summary>
    public string Action { get; set; } = "";

    /// <summary>What the player must be able to do to swing, by its name in the inventory; none for nothing.</summary>
    public string? Needs { get; set; }

    /// <summary>How much damage it does before its target's reaction.</summary>
    public int Damage { get; set; }

    /// <summary>The kinds its hit carries, by name.</summary>
    public List<string> Kinds { get; set; } = [];

    /// <summary>Its poses, in order; the swing ends with the last.</summary>
    public List<SwingPoseData> Poses { get; set; } = [];

    /// <summary>How many pixels an update what it hurts is pushed back; none for no knockback.</summary>
    public double? Knockback { get; set; }

    /// <summary>How many updates what it hurts is pushed back for; none for no knockback.</summary>
    public int? KnockbackUpdates { get; set; }

    /// <summary>How many updates play stops for as it lands; none for no stop.</summary>
    public int? StopUpdates { get; set; }
}

/// <summary>One pose of a swing: how long it is held, and the box it strikes in, from the player's own place as they face right.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class SwingPoseData
{
    /// <summary>How many updates it is held.</summary>
    public int Updates { get; set; }

    /// <summary>How far ahead of the player's place the box begins; behind, below nought.</summary>
    public int X { get; set; }

    /// <summary>How far below the player's place the box begins; above, below nought.</summary>
    public int Y { get; set; }

    /// <summary>How wide the box is; nought for a pose that strikes nothing.</summary>
    public int Width { get; set; }

    /// <summary>How tall the box is; nought for a pose that strikes nothing.</summary>
    public int Height { get; set; }
}
