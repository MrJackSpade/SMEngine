using System.Threading;
using System.Threading.Tasks;
using Engine.Core;
using Godot;

namespace Engine.Content;

/// <summary>A mod a GitHub repository offers (<see cref="ModRepository"/>), as its files are there.</summary>
/// <param name="Tree">The git tree of the repository's files at the commit it was found at, through which its folder is found.</param>
/// <param name="Commit">That commit, whose files are downloaded.</param>
/// <param name="Manifest">What the repository's list says of it, as the MODS page shows it before it is installed; installing it installs its own manifest (#5945).</param>
/// <param name="Repository">The repository that offers it, as GitHub writes its name.</param>
/// <param name="Revision">Its revision there, as the list gives it; none where it gives none.</param>
public sealed record RepositoryMod(string Tree, string Commit, Engine.Values.ModManifestData Manifest, string Repository, int? Revision)
{
    /// <summary>Its id.</summary>
    public string Id => Manifest.Id;

    /// <summary>
    /// Its files, each by its path in its <c>Release</c> folder, with its size in bytes, as its repository's list gives them
    /// (<see cref="Engine.Values.RepositoryModData.Files"/>); null where the list gives none.
    /// </summary>
    public IReadOnlyDictionary<string, long>? Files { get; init; }

    /// <summary>
    /// Whether it is an update of <paramref name="installed"/>, the mod of its id: whether its revision is another than the one
    /// installed, a mod installed with none taken as at none. What the repository offers this game is what goes with it, so a
    /// later one installed is taken back too: a later game that shares this one's folder of mods brings it up to that game's,
    /// which this one may not be able to play with. One that must be installed again is updated by any.
    /// </summary>
    /// <param name="installed">The mod as it is installed now; that it is the same mod is not looked at.</param>
    public bool Updates(InstalledMod installed)
    {
        ArgumentNullException.ThrowIfNull(installed);
        return installed.NeedsReinstall || (Revision ?? 0) != (installed.Revision ?? 0);
    }
}
