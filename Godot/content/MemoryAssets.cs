using Godot;

namespace Engine.Content;

/// <summary>
/// A game's assets held in memory: what each holds, by its path. It is how the engine reads assets unless the game
/// says otherwise (<see cref="Core.GameDefinition.Assets"/>), and how a game whose assets are built into it has them:
/// a folder of the project's, shipped in the game, read whole once (<see cref="OfFolder"/>).
/// </summary>
public sealed class MemoryAssets : IAssetResolver
{
    /// <summary>What each asset holds, by its path.</summary>
    private readonly Dictionary<string, byte[]> _files;

    /// <summary>What the assets are said to be in, before an asset's path (<see cref="Where"/>).</summary>
    private readonly string _from;

    /// <summary>The assets <paramref name="files"/> hold.</summary>
    /// <param name="files">What each asset holds, by its path in the tree, its folders parted by "/".</param>
    /// <param name="from">What they are said to be in, which no other assets are said to be in: a folder's path, or a name.</param>
    public MemoryAssets(IReadOnlyDictionary<string, byte[]> files, string from)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(from);
        _files = new Dictionary<string, byte[]>(files, StringComparer.Ordinal);
        _from = from;
    }

    /// <summary>
    /// Every file under <paramref name="folder"/>, read into memory: a folder of the project's (<c>res://assets</c>),
    /// which Godot reads wherever the game keeps it, or any folder by its whole path.
    /// </summary>
    /// <param name="folder">The folder, as Godot names it or as an absolute path.</param>
    /// <exception cref="InvalidOperationException">The folder, or a file in it, cannot be read.</exception>
    public static MemoryAssets OfFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string root = folder.Replace('\\', '/').TrimEnd('/');
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        ReadFolder(root, "", files);
        return new MemoryAssets(files, root);
    }

    /// <summary>Reads every file of one folder, and of the folders in it.</summary>
    /// <param name="root">The folder all of them are under.</param>
    /// <param name="within">The folder's path below <paramref name="root"/>, ending in "/"; empty for the root itself.</param>
    /// <param name="files">What each file holds is added to, by its path below <paramref name="root"/>.</param>
    private static void ReadFolder(string root, string within, Dictionary<string, byte[]> files)
    {
        using DirAccess folder = DirAccess.Open(root + "/" + within)
            ?? throw new InvalidOperationException($"The assets cannot be read at {root}/{within}: {DirAccess.GetOpenError()}.");
        foreach (string name in folder.GetFiles())
        {
            using Godot.FileAccess file = Godot.FileAccess.Open(root + "/" + within + name, Godot.FileAccess.ModeFlags.Read)
                ?? throw new InvalidOperationException($"{root}/{within}{name} cannot be read: {Godot.FileAccess.GetOpenError()}.");
            files[within + name] = file.GetBuffer((long)file.GetLength());
        }

        foreach (string name in folder.GetDirectories())
            ReadFolder(root, within + name + "/", files);
    }

    /// <inheritdoc/>
    public IEnumerable<string> Paths => _files.Keys;

    /// <inheritdoc/>
    public bool Has(string path) => _files.ContainsKey(path);

    /// <inheritdoc/>
    public byte[] Read(string path) =>
        _files.TryGetValue(path, out byte[]? held) ? held : throw new ContentException(path, "does not exist in the assets.");

    /// <inheritdoc/>
    public string Where(string path) => _from + "/" + path;
}
