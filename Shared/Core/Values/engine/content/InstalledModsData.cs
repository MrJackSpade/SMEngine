namespace Engine.Values;

/// <summary>
/// The mods installed in the game's data (#4860), in the player's order, the first laid over the rest, and the places
/// the player added to find mods in.
/// </summary>
[Engine.Json.JsonSerializable]
[Engine.Json.JsonTolerant]
[Engine.Shared.NotForMods("The list of the mods installed, which the game keeps.")]
public sealed partial class InstalledModsData
{
    /// <summary>Each mod installed, first first.</summary>
    public List<InstalledModData> Mods { get; set; } = [];

    /// <summary>The places the player added to find mods in, beside the game's own, in the order they were added.</summary>
    public List<string> Sources { get; set; } = [];
}

/// <summary>A mod installed: which, whether it is switched on, and which of its options the player switched.</summary>
[Engine.Json.JsonSerializable]
[Engine.Json.JsonTolerant]
[Engine.Shared.NotForMods("The list of the mods installed, which the game keeps.")]
public sealed partial class InstalledModData
{
    /// <summary>Its id, which names its folder.</summary>
    public string Id { get; set; } = "";

    /// <summary>Whether it is switched on: laid over the assets.</summary>
    public bool On { get; set; }

    /// <summary>Each option the player switched, by its id, on or off; an option not here is as its mod's manifest has it.</summary>
    public Dictionary<string, bool>? Options { get; set; }

    /// <summary>The repository it was installed from, as GitHub writes its name; none for one not from a repository. A later game keeps it here alone, and not in the mod's manifest (#5977).</summary>
    public string? Source { get; set; }

    /// <summary>Its revision in <see cref="Source"/> as it was installed; none where the repository gave none.</summary>
    public int? Revision { get; set; }

    /// <summary>The version of the game that installed it, by which an earlier one knows it is not made for it (#5977); none where a build with no version did, or one from before this was kept.</summary>
    public string? InstalledBy { get; set; }
}
