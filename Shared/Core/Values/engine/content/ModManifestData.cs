namespace Engine.Values;

/// <summary>
/// A mod's manifest, <c>mod.json</c> at the top of its archive or folder (#4860): what the mod is, who made it, the options
/// the player switches in it (#4859), and the tags and preview pictures it is shown with. It is the mod's one manifest
/// (#5945), which its creator gives and the game only reads, a mod installed from a repository's as much as any: the game
/// writes nothing in it, and keeps what it knows of a mod beside it (<see cref="InstalledModData"/>). A mod has no version. A name it does not know is passed over, as the manifests of mods installed by games before 2.1.0 give
/// their version and the game versions they were made for.
/// </summary>
[Engine.Json.JsonSerializable]
[Engine.Json.JsonTolerant]
public sealed partial class ModManifestData
{
    /// <summary>
    /// What the mod is known by: lower-case letters, figures, '-' and '_'. A mod installed under an id already installed
    /// takes that one's place.
    /// </summary>
    public string Id { get; set; } = "";

    /// <summary>Its name, as the MODS page shows it.</summary>
    public string Name { get; set; } = "";

    /// <summary>Who made it; none for a mod that does not say.</summary>
    public string? Author { get; set; }

    /// <summary>What it does, as the MODS page shows it among its details; none for a mod that does not say.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// The version of what the game offers mods' code that the mod's code is written for (#4974); null for a mod with no code.
    /// </summary>
    public int? Api { get; set; }

    /// <summary>The mods, by their ids, it needs switched on beside it; none for a mod that needs none.</summary>
    public List<string>? Requires { get; set; }

    /// <summary>The mods, by their ids, it cannot be switched on beside; none for a mod that has none.</summary>
    public List<string>? Conflicts { get; set; }

    /// <summary>
    /// The parts of it the player switches on and off on their own (<see cref="ModOptionData"/>), in the order the mod's
    /// page lists them: an option higher in the list is laid over those below it. None for a mod that has none.
    /// </summary>
    public List<ModOptionData>? Options { get; set; }

    /// <summary>
    /// The options, by their ids, the game's settings show too, each with the tab of them it is shown on: the same
    /// switch as on the mod's page. Only an option of look or sound is shown there. None for a mod with none.
    /// </summary>
    public Dictionary<string, string>? Settings { get; set; }

    /// <summary>
    /// The one host its code may reach (#5921): an exact hostname, as <c>example.com</c>, with no wildcard, no port and no
    /// address in figures, reached over <c>wss</c> and <c>https</c> on port 443 alone. None for a mod that reaches nothing.
    /// It gives its caps beside it, and the player approves both before its code may reach it (#5922).
    /// </summary>
    public string? Host { get; set; }

    /// <summary>What it may send and be sent over its connection to its host (#5924); given exactly where it gives a host.</summary>
    public ModCapsData? Caps { get; set; }

    /// <summary>
    /// How many bytes its store of its own may hold, keys and values as UTF-8 (#5928), which the player approves (#5922) and
    /// the game holds it to; none for a mod with no store.
    /// </summary>
    public int? Storage { get; set; }

    /// <summary>
    /// The GitHub repository whose <c>Mods</c> folder publishes it, <c>owner/repository</c>, which a copy installed from
    /// elsewhere, as from a file, is updated from; none for a mod its creator publishes nowhere. The creator gives it; the game
    /// writes nothing here, and keeps the repository a mod was installed from in its own list (<see cref="InstalledModData.Source"/>).
    /// </summary>
    public string? Source { get; set; }

    /// <summary>The words it is found by, as the MODS page shows them and as its search and its TAG go by; none for a mod that gives none.</summary>
    public List<string>? Tags { get; set; }

    /// <summary>
    /// Its preview pictures, in the order the MODS page shows them, each by its path in the mod: a PNG. One larger
    /// than the game's standard screen is shown by its middle. None for a mod that gives none.
    /// </summary>
    public List<string>? Previews { get; set; }
}
