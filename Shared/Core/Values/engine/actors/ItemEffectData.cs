namespace Engine.Values;

/// <summary>
/// What an item does to the one who uses or buys it, named in data: each thing it does is given or left out, and those
/// given are done in the order they stand here.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class ItemEffectData
{
    /// <summary>The amounts it raises the most of, each by how much, by the amount's name.</summary>
    public Dictionary<string, int>? Expands { get; set; }

    /// <summary>The amounts it adds to, each by how much, by the amount's name; what there is no room for is not taken.</summary>
    public Dictionary<string, int>? Adds { get; set; }

    /// <summary>The equipment it gives, by name.</summary>
    public List<string>? Grants { get; set; }

    /// <summary>The facts it records.</summary>
    public List<string>? Records { get; set; }
}
