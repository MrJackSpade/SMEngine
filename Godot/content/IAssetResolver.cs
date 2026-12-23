namespace Engine.Content;

/// <summary>
/// Where a game's assets are. Every asset the engine reads, a picture, a sound, a font or a data file, it reads through
/// one of these, by the asset's path in the assets tree, so that a game whose assets are built into it and a game whose
/// assets are files on the disk are one to the engine. The game's definition gives it
/// (<see cref="Core.GameDefinition.Assets"/>); plainly the assets are held in memory (<see cref="MemoryAssets"/>).
/// </summary>
/// <remarks>
/// Mods are laid over what it gives (<see cref="AssetTree"/>). A mod's files are the mod's own, in its folder on the
/// disk wherever the game's assets are, and are read from there.
/// </remarks>
public interface IAssetResolver
{
    /// <summary>The path of every asset, its folders parted by "/".</summary>
    IEnumerable<string> Paths { get; }

    /// <summary>Whether there is an asset at <paramref name="path"/>.</summary>
    /// <param name="path">A path in the tree, its folders parted by "/".</param>
    bool Has(string path);

    /// <summary>What the asset at <paramref name="path"/> holds.</summary>
    /// <param name="path">The asset's path in the tree.</param>
    /// <exception cref="ContentException">There is no such asset.</exception>
    byte[] Read(string path);

    /// <summary>
    /// Where the asset at <paramref name="path"/> is, as a failure names it and as what is loaded from it is told from
    /// what is loaded from another: no two assets, of this or of any other, are in one place.
    /// </summary>
    /// <param name="path">The asset's path in the tree.</param>
    string Where(string path);
}
