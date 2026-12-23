using Engine.Content;

namespace Engine.Looks;

/// <summary>Where the looks of the mods laid over the assets are (#5311): a folder each in <see cref="Folder"/>, holding its <see cref="Name"/>.</summary>
public static class LookFile
{
    /// <summary>The folder of looks: everything in it is only look, and stays laid while play is held to the game's
    /// own.</summary>
    public const string Folder = "looks";

    /// <summary>The name of the data file of a look, in the look's own folder.</summary>
    public const string Name = "look.json";

    /// <summary>The data file of every look laid over the assets, by its path, in order of the looks' names.</summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    public static IReadOnlyList<string> In(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return [.. content.FilesWithin(Folder)
            .Where(file => file.EndsWith("/" + Name, StringComparison.Ordinal) && file.Count(character => character == '/') == 1)
            .Select(file => $"{Folder}/{file}")];
    }

    /// <summary>The look's own folder, of its data file at <paramref name="path"/>, ending in "/".</summary>
    /// <param name="path">The data file's path within the assets tree.</param>
    public static string FolderOf(string path) => path[..(path.LastIndexOf('/') + 1)];
}
