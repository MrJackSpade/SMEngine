namespace Engine.Values;

/// <summary>
/// What the player has allowed mods to reach and keep on this device (#5922): each mod, by its id, with its manifest as it was
/// when the player allowed it, so that a manifest changed since is asked about again.
/// </summary>
[Engine.Json.JsonSerializable]
[Engine.Json.JsonTolerant]
[Engine.Shared.NotForMods("What the player allowed mods, which the game keeps on the device.")]
public sealed partial class ModApprovalsData
{
    /// <summary>Each mod allowed, by its id, with a digest of its manifest's text as it was allowed.</summary>
    public Dictionary<string, string> Allowed { get; set; } = [];
}
