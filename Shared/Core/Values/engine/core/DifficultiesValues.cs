namespace Engine.Values;

/// <summary>What a game's data file of its difficulties gives: each difficulty a file may be played on, by its name.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class DifficultiesValues
{
    /// <summary>Each difficulty, by its name. A game on none of them is played as the game is.</summary>
    public Dictionary<string, DifficultyData> Difficulties { get; set; } = [];
}

/// <summary>A difficulty (<see cref="DifficultiesValues.Difficulties"/>): the fact a file on it records, and what it scales.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class DifficultyData
{
    /// <summary>The fact a game on this difficulty records as it begins.</summary>
    public string Fact { get; set; } = "";

    /// <summary>What the damage of a hit on the player is scaled by, before anything of the player's lessens it; as it is when not given.</summary>
    public ScalingData? DamageTaken { get; set; }

    /// <summary>What the damage of a hit of the player's on an enemy is scaled by; as it is when not given.</summary>
    public ScalingData? DamageDealt { get; set; }

    /// <summary>The kinds of hit whose damage on an enemy is scaled; every kind when not given.</summary>
    public List<string>? DamageDealtBy { get; set; }

    /// <summary>What a drop gives of each amount, by the amount it adds to: its quantity scaled, or no drop at all where it is scaled by nothing.</summary>
    public Dictionary<string, ScalingData>? Drops { get; set; }
}

/// <summary>A scaling of a whole amount: so many times it, over so many.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ScalingData
{
    /// <summary>What the amount is multiplied by.</summary>
    public int Times { get; set; }

    /// <summary>What it is then divided by; one when not given.</summary>
    public int? Over { get; set; }

    /// <summary>Whether what is left over of the division rounds the answer up; it is cut off when not given.</summary>
    public bool? RoundsUp { get; set; }
}
