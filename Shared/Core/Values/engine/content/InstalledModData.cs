namespace Engine.Values;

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

    /// <summary>
    /// The GitHub repository whose <c>Mods</c> folder it was installed from, <c>owner/repository</c>, which it is updated from;
    /// none for a mod not installed from a repository (#5945). Kept here, as the mod's own manifest is its creator's.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>Its revision in <see cref="Source"/> as it was installed, which the repository's list gives; none for a mod not installed from one.</summary>
    public int? Revision { get; set; }

    /// <summary>The version of the game that installed it, by which an earlier one knows it is not made for it (#5977); none where a build with no version did, or one from before this was kept.</summary>
    public string? InstalledBy { get; set; }
}
