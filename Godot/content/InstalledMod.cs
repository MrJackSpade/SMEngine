using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Engine.Content;

/// <summary>A mod installed (<see cref="InstalledMods"/>).</summary>
/// <param name="Id">Its id, which names its folder.</param>
/// <param name="Manifest">Its manifest.</param>
/// <param name="On">Whether it is switched on.</param>
/// <param name="Folder">Its folder, an absolute path.</param>
/// <param name="OwnFilesChangePlay">
/// Whether its own files, outside its options', hold one that is not only look or sound, and so are not laid while play
/// is held to the game's own.
/// </param>
/// <param name="Options">Its options, in its manifest's order, the first laid over the rest.</param>
public sealed record InstalledMod(string Id, Engine.Values.ModManifestData Manifest, bool On, string Folder, bool OwnFilesChangePlay, IReadOnlyList<InstalledOption> Options)
{
    /// <summary>Whether a part of it, its own files or an option's, changes play, which is set aside while play is held
    /// to the game's own.</summary>
    public bool ChangesPlay => OwnFilesChangePlay || Options.Any(option => option.ChangesPlay);

    /// <summary>Whether it is played with where it lies for as long as the program runs, and is not installed (<see cref="InstalledMods.PlayWith"/>).</summary>
    public bool IsTemporary { get; init; }

    /// <summary>The GitHub repository it was installed from, as the list of the mods installed keeps it; none for one not installed from a repository (#5945).</summary>
    public string? InstalledFrom { get; init; }

    /// <summary>The GitHub repository it is updated from: the one it was installed from, or else the one its manifest says publishes it; none for neither.</summary>
    public string? Source => InstalledFrom ?? Manifest.Source;

    /// <summary>Its revision in the repository it was installed from, as it was installed; none for one not installed from a repository.</summary>
    public int? Revision { get; init; }

    /// <summary>The version of the game that installed it; null where the list of mods does not say.</summary>
    internal string? InstalledBy { get; init; }

    /// <summary>
    /// Whether a later version of the game than the one running installed it from a repository, as where the player has gone
    /// back to an earlier one (#5977): it is off, and cannot be switched on until it is installed again. Nothing is
    /// downloaded for it unasked, and nothing of it deleted.
    /// </summary>
    public bool NeedsReinstall { get; init; }

    /// <summary>For one that must be installed again, whether the player had it on: as it is then again, here or in the later version.</summary>
    internal bool WasOn { get; init; }

    /// <summary>
    /// Why its manifest could not be read; null where it was. One unread is never played with: its manifest is only its id, and
    /// its options are only the player's choices of them.
    /// </summary>
    public ModFailure? Unread { get; init; }

    /// <summary>For one played with so, the mod installed under its id, which it stands in the place of; null where none is.</summary>
    internal InstalledMod? InPlaceOf { get; init; }

    /// <summary>The folders of it to lay, first first: those of its options <paramref name="option"/> takes, and its own where <paramref name="own"/>.</summary>
    /// <param name="option">Whether an option's files are laid.</param>
    /// <param name="own">Whether the mod's own files are laid, beneath its options'.</param>
    internal IEnumerable<string> Parts(Func<InstalledOption, bool> option, bool own) => Options.Where(option).Select(each => each.Folder).Concat(own ? [Folder] : []);
}
