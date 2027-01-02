using Godot;

namespace Engine.Content;

public sealed partial class ContentLibrary
{
    /// <summary>
    /// The names of the picture at <paramref name="picture"/>: every name that shows its pixels, itself among them, as
    /// one stored picture is named for each thing that shows it. Whatever is drawn in place of a picture can be drawn in
    /// place of the others.
    /// </summary>
    /// <param name="picture">The picture's path in the tree.</param>
    public IReadOnlyList<string> TwinsOf(string picture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(picture);
        return Pictures.Sharing(picture);
    }

    /// <summary>
    /// Lays the folders at <paramref name="folders"/>, absolute paths, over the tree, the first over the rest, in place of
    /// any laid over it before, for this library and every one made from it or it from (#4860): a file is read from the
    /// first of them that holds it, and from the tree where none does; a picture in one, unturned, in place of the tree's
    /// picture of that name; a data file's values key by key, the first that gives a key giving its value
    /// (<see cref="Data{T}(string)"/>); and so the list of the pictures' names, whose stored files are read from the first that
    /// holds each, as any file is. The mods switched on are laid over the tree so. What was loaded from the folders laid over
    /// it before, or from these, is let go of, as their files may be others now; what is shown already is not loaded
    /// again: whoever shows it loads it again. Returns whether it changed what is laid over the tree.
    /// </summary>
    /// <param name="folders">The folders; none leaves the tree alone.</param>
    /// <exception cref="DirectoryNotFoundException">A folder is not there.</exception>
    public bool LayOver(IReadOnlyList<string> folders) => Lay(folders, filesChanged: false);

    /// <summary>
    /// Lays the folders at <paramref name="folders"/> over the tree as <see cref="LayOver"/> does, their files read again
    /// though the folders are those laid already: a mod's updated in its folder, or being written, its files saved from an
    /// editor.
    /// </summary>
    /// <param name="folders">The folders, the first over the rest.</param>
    /// <exception cref="DirectoryNotFoundException">A folder is not there.</exception>
    internal void LayOverChanged(IReadOnlyList<string> folders) => Lay(folders, filesChanged: true);

    /// <summary>
    /// Lays folders over the tree in place of those laid before, and lets go of all that was loaded or worked out. The
    /// tree is flattened with them first, so that folders that cannot be read or laid leave everything as it was.
    /// </summary>
    /// <param name="folders">The folders, the first over the rest.</param>
    /// <param name="filesChanged">Whether they are read again though they are the very folders laid already.</param>
    /// <returns>Whether anything was laid: false for the same folders with nothing changed.</returns>
    /// <exception cref="DirectoryNotFoundException">A folder is not there.</exception>
    private bool Lay(IReadOnlyList<string> folders, bool filesChanged)
    {
        ArgumentNullException.ThrowIfNull(folders);
        string[] full = [.. folders.Select(Path.GetFullPath)];
        if (!filesChanged && full.SequenceEqual(_textures.Layers, StringComparer.OrdinalIgnoreCase))
            return false;
        if (full.FirstOrDefault(folder => !Directory.Exists(folder)) is { } missing)
            throw new DirectoryNotFoundException($"There is no folder to lay over the assets at {missing}.");

        // The tree with the folders laid over it, worked out whole, the pictures' names with it, made before anything
        // changes, so that what cannot be read or laid leaves what is laid as it was.
        AssetTree assets = _textures.Assets.LaidOver(full);

        // Whatever was read, from the tree or a folder, may be another file's now: all of it is read again as asked.
        _textures.ByPath.Clear();
        _textures.Tiles.Clear();
        _textures.Palettes.Clear();
        _textures.Averages.Clear();
        _textures.Shown.Clear();
        _textures.ShownBent.Clear();
        _textures.Fonts = null;
        _textures.Kept.Clear();
        _textures.Assets = assets;
        _textures.Layers = full;
        _textures.Code = new Mods.ModCode();
        _textures.RegionMaps.Clear();
        _textures.Maps.Clear();
        _textures.Fronts.Clear();
        _textures.DefinedScenes.Clear();
        _textures.Parts.Clear();
        _textures.LookShaders.Clear();
        _textures.PlayedNotes.Clear();
        _textures.Layings++;
        return true;
    }

    /// <summary>
    /// The shaders of the looks laid over the tree, by their files' paths, made as they were laid
    /// (<see cref="Looks.LookShaders.Check"/>) and forgotten as what is laid changes, so that no file is read again as a room is entered.
    /// </summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<string, Shader> LookShaders => _textures.LookShaders;

    /// <summary>
    /// How many times what is laid over the tree has changed (<see cref="LayOver"/>), counted alike by every library drawn
    /// from it (<see cref="DrawnWith"/>): what keeps values it read from the library reads them again when this has
    /// changed since.
    /// </summary>
    public int Layings => _textures.Layings;

    /// <summary>
    /// The file of a mod's code whose functions answer the moments of every room (#5386): its function <c>on_</c> and a
    /// moment's name is called as the moment happens, given the room and what the moment is by. Its function <c>step</c> is
    /// called once on each update a room is played, given the room (#4798): once the player has moved, and before the
    /// enemies' shots and the drops take their turns, and not on an update that holds those still. The file is run because
    /// its mod is on, with nothing naming it, and every mod's functions are called, not only those of the mod laid over the
    /// rest: each tells by what it is given whether a moment is one of its own.
    /// </summary>
    public const string EventsFile = "code/events.luau";

    /// <summary>
    /// What tells the code of a mod whether an option of the mod's is on: whether the option's folder is among those laid, so
    /// that one set aside while play is held to the game's own is off.
    /// </summary>
    /// <param name="folder">The folder the code was laid from, the mod's own or one of its options', as an absolute path.</param>
    /// <returns>Whether the option of an id is on; it throws for one the mod has not.</returns>
    private Func<string, bool> OptionsOf(string folder)
    {
        string options = Path.GetDirectoryName(folder) is { } above && Path.GetFileName(above) == InstalledMods.OptionsFolder ? above : Path.Combine(folder, InstalledMods.OptionsFolder);
        IReadOnlyList<string> laid = _textures.Layers;
        return id =>
        {
            string option = Path.Combine(options, id);
            if (id.Length == 0 || !Directory.Exists(option))
                throw new ArgumentException($"The mod has no option \"{id}\".");
            return laid.Contains(option, StringComparer.OrdinalIgnoreCase);
        };
    }

    /// <summary>Whether <paramref name="path"/> is in the folder of looks, which a look's code alone is in and requires.</summary>
    /// <param name="path">The file's path in the mod.</param>
    private static bool IsLooksCode(string path) => path.StartsWith(Looks.LookFile.Folder + "/", StringComparison.Ordinal);

    /// <summary>
    /// The text of the file of code <paramref name="path"/>, as <c>require</c> asks for it (#5242): one of the code of the
    /// mod laid from <paramref name="folder"/>, and of no other; of a look's code where <paramref name="forLooks"/>, and of
    /// no other code.
    /// </summary>
    /// <param name="path">The file's path in the mod, as <c>require</c> names it.</param>
    /// <param name="folder">The folder the code that asks was laid from, as an absolute path.</param>
    /// <param name="forLooks">Whether it is a look's code that asks.</param>
    /// <exception cref="ContentException">It is no file of code of that mod's, or of that purpose.</exception>
    private string CodeOf(string path, string folder, bool forLooks)
    {
        if (!path.EndsWith(".luau", StringComparison.Ordinal))
            throw new ContentException(path, "is no file of code: a file of code ends in .luau.");
        if (IsLooksCode(path) != forLooks)
            throw new ContentException(path, forLooks ? "is no look's code, which a look's code cannot require." : "is a look's code, which only a look's code requires.");

        // Each mod's code is its own, whichever mod the tree reads that path from: two may each hold one of a name (#5386, #5978).
        return File.ReadAllText(_textures.Assets.FileIn(folder, path)
            ?? throw new ContentException(path, $"is a file of code that the mod laid from {folder} does not hold."));
    }

    /// <summary>The failure of the value at <paramref name="at"/> of the data file <paramref name="path"/>, which says where a mod gives it (<see cref="AssetTree.Wrong"/>).</summary>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="at">The value's place in the file, names and indexes.</param>
    /// <param name="problem">What is wrong with it.</param>
    /// <param name="cause">What was thrown as it was found.</param>
    /// <returns>The exception, for the caller to throw.</returns>
    internal ContentException Wrong(string path, string at, string problem, Exception cause) => _textures.Assets.Wrong(ForSet(path), at, problem, cause);

    /// <summary>The folder laid over the tree that <paramref name="path"/>'s file is read from, an absolute path; null where it is the tree's own, or there is none.</summary>
    /// <param name="path">A path in the tree.</param>
    internal string? LaidFolderOf(string path) => Replacement(path) is { } file
        ? _textures.Layers.First(layer => Path.GetFullPath(file).StartsWith(layer + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>
    /// How high the folder <paramref name="path"/>'s file is read from lies among those laid over the tree: 0 for the first,
    /// which is laid over the rest, and more for each beneath it; the most there is for the tree's own file.
    /// </summary>
    /// <param name="path">A path in the tree.</param>
    internal int RankOf(string path) => LaidFolderOf(path) is { } folder
        ? _textures.Layers.ToList().FindIndex(layer => string.Equals(layer, folder, StringComparison.OrdinalIgnoreCase)) : int.MaxValue;

    /// <summary>Lets go of what mods' code was given of things that are gone, as a room and what stood in it go.</summary>
    internal void LetGoOfGone() => _textures.Code.LetGoOfGone();

    /// <summary>Whether the data file at <paramref name="path"/> says what it says with nothing laid over the tree.</summary>
    internal bool IsOwn(string path) => _textures.Assets.IsOwn(path);

    /// <summary>The tree as it is with nothing laid over it: one for a library and those made from it (<see cref="WithNothingLaid"/>), another once a file of the tree's own is replaced.</summary>
    internal AssetTree Own => _textures.Assets.Own;

    /// <summary>The definitions whose scenes have been asked for since what is laid last changed (<see cref="SceneOf"/>).</summary>
    internal IReadOnlyCollection<string> DefinitionsRead => _textures.DefinedScenes.Keys;

    /// <summary>The file the first folder laid over the tree that holds one holds for <paramref name="path"/>, as an absolute path, or null where none does.</summary>
    /// <param name="path">A path in the tree, a picture's by its name.</param>
    private string? Replacement(string path) =>
        _textures.Assets.TryGetFile(ForSet(path), out AssetTree.Entry entry) && entry.Laid ? entry.File : null;

    /// <summary>The turn the picture named <paramref name="path"/> is read by: none for one laid over the tree.</summary>
    /// <param name="path">The picture's path in the tree.</param>
    private PictureTurn TurnOf(string path) => Replacement(path) is null ? Pictures.TurnOf(ForSet(path)) : PictureTurn.None;
}
