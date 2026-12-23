namespace Engine.Values;

/// <summary>An armour of the player's: what a hit's damage is divided by while they can do what it is named for.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ArmourData
{
    /// <summary>The ability that is the armour: it counts while equipment switched on grants it.</summary>
    public string Ability { get; set; } = "";

    /// <summary>What damage is divided by with it, 1 or more.</summary>
    public int DividesBy { get; set; } = 1;
}
