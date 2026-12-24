namespace Engine.Values;

/// <summary>What a shop sells: each ware by a name, in the order they are offered.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class ShopData
{
    /// <summary>The wares, each by its name.</summary>
    public Dictionary<string, WareData> Wares { get; set; } = [];
}

/// <summary>One thing a shop sells: what it costs and what the buyer gets.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class WareData
{
    /// <summary>What it costs: how much of each currency, by the amount's name. All of it is paid, or nothing is bought.</summary>
    public Dictionary<string, int> Price { get; set; } = [];

    /// <summary>What the buyer gets.</summary>
    public ItemEffectData Gives { get; set; } = new();
}
