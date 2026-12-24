namespace Engine.Values;

/// <summary>An item the player holds a number of and uses up one at a time: which amount counts it, and what one does when used.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class CountedItemData
{
    /// <summary>The amount of the inventory that is how many the player holds, by its name.</summary>
    public string Amount { get; set; } = "";

    /// <summary>What one does as it is used.</summary>
    public ItemEffectData WhenUsed { get; set; } = new();
}
