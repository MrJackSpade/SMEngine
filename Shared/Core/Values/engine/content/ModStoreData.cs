namespace Engine.Values;

/// <summary>A mod's store of its own (#5928): text kept by text, kept with the player's files and never in a save.</summary>
[Engine.Json.JsonSerializable]
[Engine.Shared.NotForMods("A mod's store, which its code reads and writes by key and never as a file.")]
public sealed partial class ModStoreData
{
    /// <summary>What is kept, each by its key.</summary>
    public Dictionary<string, string> Values { get; set; } = [];
}
