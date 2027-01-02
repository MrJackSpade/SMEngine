using System.IO.Compression;

namespace Engine.Content;

/// <summary>
/// A clip of a mod: what a player is shown of a mod before they have it. It is not a film but a scene and as much of the mod
/// as the scene needs, which the game plays with the assets the player has, so that it holds nothing of the game's own. The file
/// is a zip of files of the mod, each at its path in the mod's <c>Release</c> folder. A repository keeps it apart from
/// the mod's own files, and it is brought alone (<see cref="ModRepository.Clip"/>).
/// </summary>
public static class ModClip
{
    /// <summary>The ending of a clip's name, which the mod's id begins.</summary>
    public const string Ending = ".clip";

    /// <summary>The most bytes a clip may be: a larger one is not brought, as it is brought unasked.</summary>
    public const long Most = 1024 * 1024;

    /// <summary>The time every file in a clip is given, so that the same files make the same clip.</summary>
    private static readonly DateTimeOffset Undated = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The clip of <paramref name="files"/>, the same bytes for the same files.</summary>
    /// <param name="files">Each file by its path within the mod, its folders parted by "/".</param>
    /// <exception cref="InvalidDataException">It is larger than a clip may be.</exception>
    public static byte[] Of(IEnumerable<(string Path, byte[] Bytes)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        using var made = new MemoryStream();
        using (var archive = new ZipArchive(made, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string path, byte[] bytes) in files.OrderBy(static file => file.Path, StringComparer.Ordinal))
            {
                ZipArchiveEntry entry = archive.CreateEntry(path, CompressionLevel.SmallestSize);
                entry.LastWriteTime = Undated;
                using Stream written = entry.Open();
                written.Write(bytes);
            }
        }

        return made.Length <= Most ? made.ToArray() : throw new InvalidDataException($"The clip is {made.Length} bytes, where it may be {Most} at most.");
    }

    /// <summary>The files in <paramref name="clip"/>, each by its path within the mod.</summary>
    /// <param name="clip">The clip as its file has it.</param>
    /// <exception cref="InvalidDataException">It is no zip.</exception>
    public static IReadOnlyList<(string Path, byte[] Bytes)> FilesIn(byte[] clip)
    {
        using var archive = new ZipArchive(new MemoryStream(clip), ZipArchiveMode.Read);
        var files = new List<(string Path, byte[] Bytes)>();
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => !entry.FullName.EndsWith('/')))
        {
            using Stream read = entry.Open();
            using var bytes = new MemoryStream();
            read.CopyTo(bytes);
            files.Add((entry.FullName, bytes.ToArray()));
        }

        return files;
    }
}
