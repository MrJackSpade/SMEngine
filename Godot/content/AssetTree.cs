using Engine.Json;

namespace Engine.Content;

/// <summary>
/// The assets tree with the folders laid over it flattened, worked out whole before anything of it is read (#4883): the
/// one file every path reads, from the first folder laid over the tree that holds it, or else the tree's; every data
/// file's values, read and laid key by key (<see cref="JsonLayers"/>); and the pictures' names, the tree's
/// with the folders' laid over them (<see cref="PictureNames"/>). What a path reads is never looked for on the disk once
/// it is made. The tree alone is made as the first library is made (<see cref="Of"/>); the folders are laid over it as
/// they are laid over the library (<see cref="LaidOver"/>), the tree itself not read again.
/// </summary>
/// <remarks>
/// Beneath the tree lie the project's own files (<see cref="OwnFiles"/>): the rooms and the definitions, which are
/// committed with the project and no part of the assets made. They are data files like any other, laid over the same
/// way.
/// <para>
/// A data file may be made from another, which <c>made_from</c> names: it has all that one has, with its own values laid
/// over them, so that what differs a little from what there is says only how (#4975).
/// </para>
/// </remarks>
internal sealed class AssetTree
{
    /// <summary>The file a path reads, and whether a folder laid over the tree holds it.</summary>
    /// <param name="File">Where it is: the absolute path of a file a folder laid over the tree holds, where the assets say theirs is (<see cref="IAssetResolver.Where"/>), and for one of the project's own, its path under <see cref="OwnFiles.Folder"/>.</param>
    /// <param name="Laid">Whether a folder laid over the tree holds it; false for the tree's own and the project's.</param>
    /// <param name="Own">Whether it is one of the project's own, which the assets have none of.</param>
    internal readonly record struct Entry(string File, bool Laid, bool Own = false);

    /// <summary>The key by which a data file names the one it is made from.</summary>
    private const string MadeFrom = "made_from";

    /// <summary>The file each path reads, by its path in the tree, its folders parted by "/".</summary>
    private readonly Dictionary<string, Entry> _files;

    /// <summary>Told each path as it is asked for, whether or not there is a file for it, from any thread; null for no one. The trees laid over from this one tell it too.</summary>
    public Action<string>? Asked { get; set; }

    /// <summary>Each data file's values as the tree and the folders laid over it give them, as the text of one JSON document, by its path, what it is made from not laid under it.</summary>
    private readonly Dictionary<string, string> _given;

    /// <summary>Each data file's values whole, with those of what it is made from.</summary>
    private readonly Dictionary<string, string> _data;

    /// <summary>The folders laid over the tree that hold each data file any of them holds, first first, by its path.</summary>
    private readonly Dictionary<string, List<string>> _holders;

    /// <summary>The tree alone, which folders are laid over; null for the tree alone itself.</summary>
    private readonly AssetTree? _tree;

    /// <summary>The game's assets, which the tree's own files are read through.</summary>
    private readonly IAssetResolver _assets;

    /// <summary>The tree alone, with nothing laid over it: itself where nothing is.</summary>
    public AssetTree Own => _tree ?? this;

    /// <summary>Whether the data file at <paramref name="path"/> says what the tree alone has it say, what it is made from with it.</summary>
    public bool IsOwn(string path) => _data.GetValueOrDefault(path) == Own._data.GetValueOrDefault(path);

    /// <summary>What each data file has been read as, once, by its path and the type it was read as (<see cref="Read"/>).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Path, Type Type), object> _read = new();

    /// <summary>What another tree found and read, shared with it whole, with no folder laid over it.</summary>
    /// <param name="alone">The tree alone, which goes on reading for both.</param>
    private AssetTree(AssetTree alone)
    {
        (_files, _given, _data, _read, Pictures, _holders, _tree, _assets) = (alone._files, alone._given, alone._data, alone._read, alone.Pictures, [], alone, alone._assets);
    }

    /// <summary>The tree <paramref name="alone"/> with files of its own added, what was read of the rest kept as read.</summary>
    /// <param name="alone">The tree alone, left as it is.</param>
    /// <param name="added">The text of each data file added, by its path in the tree, where the tree has none or in place of its own.</param>
    private AssetTree(AssetTree alone, IReadOnlyDictionary<string, string> added)
    {
        (Pictures, _holders, _tree, _assets) = (alone.Pictures, [], null, alone._assets);
        _files = new(alone._files, StringComparer.Ordinal);
        _given = new(alone._given, StringComparer.Ordinal);
        foreach ((string path, string text) in added)
            (_files[path], _given[path]) = (new Entry(OwnFiles.Folder + "/" + path, Laid: false, Own: true), text);
        // What a file the tree has already is made of may be made from it: only files new to it leave the rest as they were.
        if (added.Keys.Any(alone._given.ContainsKey))
        {
            _data = WithWhatTheyAreMadeFrom();
            return;
        }

        _data = new(alone._data, StringComparer.Ordinal);
        foreach ((string path, string text) in added)
            _data[path] = text;
        MakeWhole(_data, added.Keys);
        _read = new(alone._read);
    }

    /// <summary>A tree of what has been found, its data files made whole with what each is made from.</summary>
    /// <param name="files">The file each path reads.</param>
    /// <param name="given">Each data file's values, layers laid together, before what it is made from is laid under them.</param>
    /// <param name="pictures">The pictures' names, the folders' laid over the tree's.</param>
    /// <param name="holders">For each path any folder laid over the tree holds, those folders, first first; empty for the tree alone.</param>
    /// <param name="tree">The tree alone, beneath the folders; null for the tree alone itself.</param>
    /// <param name="assets">The game's assets.</param>
    private AssetTree(Dictionary<string, Entry> files, Dictionary<string, string> given, PictureNames pictures, Dictionary<string, List<string>> holders, AssetTree? tree, IAssetResolver assets)
    {
        (_files, _given, Pictures, _holders, _tree, _assets) = (files, given, pictures, holders, tree, assets);
        _data = WithWhatTheyAreMadeFrom();
    }

    /// <summary>
    /// The pictures by their names: the tree's list (<see cref="PictureNames.File"/>) with the folders' lists laid over it.
    /// The list is the pictures' own form, the index every picture is asked through, and not a data file's values.
    /// </summary>
    public PictureNames Pictures { get; }

    /// <summary>The tree at <paramref name="root"/>, an absolute path, alone, over <paramref name="own"/>, the project's own data files by their paths: every file of it found, every data file read, and its pictures' names.</summary>
    /// <param name="assets">The game's assets.</param>
    /// <param name="own">The text of each of the project's own data files, by its path in the tree.</param>
    /// <exception cref="ContentException">The pictures' names cannot be read, or a data file cannot be laid over the project's own.</exception>
    public static AssetTree Of(IAssetResolver assets, IReadOnlyDictionary<string, string> own)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(own);
        var files = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var data = new Dictionary<string, string>(own, StringComparer.Ordinal);
        foreach (string path in own.Keys)
            files[path] = new Entry(OwnFiles.Folder + "/" + path, Laid: false, Own: true);
        foreach (string path in assets.Paths)
        {
            files[path] = new Entry(assets.Where(path), Laid: false);
            if (!IsData(path))
                continue;
            string text = TextOf(assets.Read(path));
            data[path] = data.TryGetValue(path, out string? under) ? Laid(path, [text, under], []) : text;
        }

        return new AssetTree(files, data, PictureNames.Of(assets), [], tree: null, assets);
    }

    /// <summary>The text <paramref name="bytes"/> are, as a file of them is read as text: UTF-8 unless they begin by saying otherwise.</summary>
    /// <param name="bytes">What an asset holds.</param>
    internal static string TextOf(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>What the file <paramref name="path"/> reads holds: a folder's laid over the tree, the assets', or the project's own.</summary>
    /// <param name="path">A path in the tree, its folders parted by "/".</param>
    /// <exception cref="ContentException">No file is read for it.</exception>
    public byte[] ReadBytes(string path)
    {
        if (!_files.TryGetValue(path, out Entry entry))
            throw new ContentException(path, "does not exist in the assets.");
        if (entry.Laid)
            return File.ReadAllBytes(entry.File);
        return entry.Own ? System.Text.Encoding.UTF8.GetBytes((_tree ?? this)._given[path]) : _assets.Read(path);
    }

    /// <summary>
    /// The tree alone once more, for another library beside the one that reads this: what is found and read is shared, and
    /// folders laid over either are laid over it alone.
    /// </summary>
    public AssetTree Beside() => new(Own) { Asked = Asked };

    /// <summary>The tree alone with the data files <paramref name="added"/> among its own, each read from memory; this one is left as it is.</summary>
    /// <param name="added">The text of each, by its path in the tree.</param>
    public AssetTree With(IReadOnlyDictionary<string, string> added) => new(Own, added);

    /// <summary>
    /// The tree with the folders at <paramref name="folders"/>, absolute paths, laid over it, the first over the rest, in
    /// place of any laid over it before: every file of each found, and every data file each holds laid over the tree's.
    /// </summary>
    /// <param name="folders">The folders, as mods' are; none for the tree alone.</param>
    /// <exception cref="ContentException">A data file's layers are not JSON documents that lay over one another, or a folder's pictures' names cannot be read.</exception>
    public AssetTree LaidOver(IReadOnlyList<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        AssetTree tree = Own;
        var holders = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string folder in folders)
        {
            foreach ((string path, _) in FilesOf(folder))
            {
                if (!holders.TryGetValue(path, out List<string>? held))
                    holders[path] = held = [];
                held.Add(folder);
            }
        }

        var files = new Dictionary<string, Entry>(tree._files, StringComparer.Ordinal);
        var data = new Dictionary<string, string>(tree._given, StringComparer.Ordinal);
        IReadOnlyList<(string Folder, string Text)> names = [];
        foreach ((string path, List<string> held) in holders)
        {
            files[path] = new Entry(Path.GetFullPath(Path.Combine(held[0], path)), Laid: true);
            if (path == PictureNames.File)
            {
                names = [.. held.Select(folder => (folder, File.ReadAllText(Path.Combine(folder, path))))];
                continue;
            }

            if (!IsData(path))
                continue;
            List<string> layers = [.. held.Select(folder => File.ReadAllText(Path.Combine(folder, path)))];
            if (tree._given.TryGetValue(path, out string? under))
                layers.Add(under);
            data[path] = Laid(path, layers, held);
        }

        return new AssetTree(files, data, tree.Pictures.LaidOver(names), holders, tree, tree._assets) { Asked = Asked };
    }

#if TOOLS
    /// <summary>The values of the data file at <paramref name="path"/> as the tree alone gives them; null where it has none.</summary>
    /// <param name="path">The data file's path in the tree.</param>
    internal string? BeneathLayers(string path) => (_tree ?? this)._given.GetValueOrDefault(path);

    /// <summary>The tree alone, its file at <paramref name="path"/>, which is the project's own, being <paramref name="text"/>.</summary>
    /// <param name="path">The file's path in the tree, new to it or not.</param>
    /// <param name="text">What the file now holds.</param>
    internal AssetTree WithOwn(string path, string text)
    {
        AssetTree tree = _tree ?? this;
        return new AssetTree(new(tree._files, StringComparer.Ordinal) { [path] = new Entry(OwnFiles.Folder + "/" + path, Laid: false, Own: true) },
            new(tree._given, StringComparer.Ordinal) { [path] = text }, tree.Pictures, [], tree: null, tree._assets);
    }
#endif

    /// <summary>The values of the data file at <paramref name="path"/>, <paramref name="layers"/> laid over one another, the first of them held by <paramref name="folders"/>.</summary>
    /// <param name="path">The file's path in the tree, which an error names.</param>
    /// <param name="layers">The text of each layer, the topmost first.</param>
    /// <param name="folders">The folders that hold the first of the layers, in the same order; the layers past them are the game's own.</param>
    private static string Laid(string path, IReadOnlyList<string> layers, IReadOnlyList<string> folders)
    {
        try
        {
            return JsonLayers.Merge(layers);
        }
        catch (JsonReadException exception)
        {
            throw new ContentException(path, exception.Message, exception)
            {
                InMod = exception.Layer is { } layer && layer < folders.Count ? new ModPlace(folders[layer], path, exception.Line) : null,
            };
        }
    }

    /// <summary>Every data file's values, those of what it is made from laid under its own.</summary>
    /// <exception cref="ContentException">A file is made from one there is not, or from itself.</exception>
    private Dictionary<string, string> WithWhatTheyAreMadeFrom()
    {
        var whole = new Dictionary<string, string>(_given, StringComparer.Ordinal);
        MakeWhole(whole, _given.Keys);
        return whole;
    }

    /// <summary>Lays what each of <paramref name="paths"/> is made from under its own values in <paramref name="whole"/>.</summary>
    /// <param name="whole">Every data file's values, changed here: those of the paths as given, the rest as given or whole.</param>
    /// <param name="paths">The data files made whole.</param>
    /// <exception cref="ContentException">A file is made from one there is not, or from itself.</exception>
    private void MakeWhole(Dictionary<string, string> whole, IEnumerable<string> paths)
    {
        var made = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in paths)
            Make(path, []);

        string Make(string path, HashSet<string> making)
        {
            string text = whole[path];
            if (made.Contains(path) || !text.Contains($"\"{MadeFrom}\"", StringComparison.Ordinal))
                return text;
            JsonObject given = Parsed(path);
            if (given[MadeFrom] is not { } named)
                return text;
            string from = (named as JsonText)?.Value ?? throw Wrong(path, MadeFrom, $"\"{MadeFrom}\" is not the path of a data file");
            if (!whole.ContainsKey(from))
                throw Wrong(path, MadeFrom, $"it is made from \"{from}\", which there is not");
            if (!making.Add(path))
                throw Wrong(path, MadeFrom, $"it is made from itself, by way of {string.Join(", ", making)}");
            whole[path] = JsonLayers.MadeFrom(text, Make(from, making), MadeFrom);
            made.Add(path);
            return whole[path];
        }
    }

    /// <summary>The values a data file gives of its own, parsed.</summary>
    /// <param name="path">The file's path in the tree.</param>
    /// <exception cref="ContentException">It is not JSON, or its JSON is no object.</exception>
    private JsonObject Parsed(string path)
    {
        try
        {
            return JsonValue.Parse(_given[path]) as JsonObject ?? throw Wrong(path, "", "A data file made from another is an object, and this one's JSON is not.");
        }
        catch (JsonReadException exception)
        {
            throw Wrong(path, exception.Path, exception.Message, exception);
        }
    }

    /// <summary>
    /// The failure of the value at <paramref name="at"/> of the data file <paramref name="path"/>, a path of names and
    /// indexes in it: where a mod laid over the tree gives the value, or the nearest object that should, it says where.
    /// </summary>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="at">The value's place in the file, as "shots.spit.kinds[0]".</param>
    /// <param name="problem">What is wrong with it.</param>
    /// <param name="cause">What was thrown as it was found; null for nothing.</param>
    /// <returns>The exception, for the caller to throw.</returns>
    public ContentException Wrong(string path, string at, string problem, Exception? cause = null) =>
        new(path, problem, cause) { InMod = WhereGiven(path, at) };

    /// <summary>
    /// Where a folder laid over the tree gives the value at <paramref name="at"/>: of those that hold the file, the one
    /// that goes furthest along the path to it, the first of them where several go as far; or the one whose file is no JSON.
    /// </summary>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="at">The value's place in the file, names and indexes.</param>
    /// <returns>The folder, the file and the line; null where none gives the whole of the path and the game's own file is there to be wrong itself.</returns>
    private ModPlace? WhereGiven(string path, string at)
    {
        (int Depth, ModPlace? Place) best = (-1, null);
        foreach (string folder in _holders.TryGetValue(path, out List<string>? held) ? held : [])
        {
            int depth, line;
            try
            {
                (depth, line) = Reached(File.ReadAllText(Path.Combine(folder, path)), at);
            }
            catch (JsonReadException wrong)
            {
                // A file that is no JSON gives no value: it is what is wrong itself.
                return new ModPlace(folder, path, wrong.Line);
            }

            if (depth > best.Depth)
                best = (depth, new ModPlace(folder, path, line));
        }

        // A value the mods leave out is the game's own, and wrong of itself, unless all of the file is a mod's.
        return best.Depth == NamesOf(at).Length || !(_tree ?? this)._given.ContainsKey(path) ? best.Place : null;
    }

    /// <summary>How far along the path <paramref name="at"/> the values of <paramref name="text"/> go, and the line of the last of them on it.</summary>
    /// <param name="text">The text of a data file.</param>
    /// <param name="at">A value's place in it, names and indexes, as "shots.spit.kinds[0]".</param>
    internal static (int Depth, int Line) Reached(string text, string at)
    {
        JsonValue value = JsonValue.Parse(text);
        int depth = 0;
        foreach (string name in NamesOf(at))
        {
            JsonValue? next = value switch
            {
                JsonObject members => members[name],
                JsonArray items when int.TryParse(name.TrimEnd(']'), out int index) && index < items.Items.Count => items.Items[index],
                _ => null,
            };
            if (next is null)
                break;
            (value, depth) = (next, depth + 1);
        }

        return (depth, value.Line);
    }

    /// <summary>The names and indexes of the path <paramref name="at"/>, each index with the bracket that closes it.</summary>
    private static string[] NamesOf(string at) => at.Split(['.', '['], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Whether the file at <paramref name="path"/> is a data file: one written as JSON, but the pictures' names, which are
    /// the pictures' own form, and the pictures' tags, which are for tools and never read (<see cref="PictureNames.TagsFile"/>).
    /// </summary>
    /// <param name="path">The file's path in the tree; a room's file counts too.</param>
    internal static bool IsData(string path) =>
        (path.EndsWith(".json", StringComparison.Ordinal) && path is not (PictureNames.File or PictureNames.TagsFile))
        || path.EndsWith(World.RoomBuilder.Ending, StringComparison.Ordinal);

    /// <summary>Every file under <paramref name="folder"/>, by its path below the folder, its folders parted by "/", with its absolute path.</summary>
    /// <param name="folder">The folder, as an absolute path.</param>
    private static IEnumerable<(string Path, string File)> FilesOf(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => (Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'), file));

    /// <summary>The file <paramref name="path"/> reads, if any does.</summary>
    /// <param name="path">A path in the tree, its folders parted by "/".</param>
    /// <param name="entry">The file, and whether it is laid over the tree.</param>
    /// <returns>Whether there is one.</returns>
    public bool TryGetFile(string path, out Entry entry)
    {
        Asked?.Invoke(path);
        return _files.TryGetValue(path, out entry);
    }

    /// <summary>The file the folder <paramref name="folder"/>, laid over the tree, itself holds at <paramref name="path"/>, whichever folder the path is read from; null where it holds none.</summary>
    /// <param name="folder">A folder laid over the tree, as an absolute path.</param>
    /// <param name="path">The file's path in the folder, its folders parted by "/".</param>
    /// <returns>The file's absolute path.</returns>
    public string? FileIn(string folder, string path)
    {
        Asked?.Invoke(path);
        return _holders.TryGetValue(path, out List<string>? held) && held.Contains(folder, StringComparer.OrdinalIgnoreCase) ? Path.GetFullPath(Path.Combine(folder, path)) : null;
    }

    /// <summary>The values of the data file at <paramref name="path"/>, as the text of one JSON document, if there is one.</summary>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="text">Its values whole, with those of what it is made from.</param>
    /// <returns>Whether there is one.</returns>
    public bool TryGetData(string path, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out string text)
    {
        Asked?.Invoke(path);
        return _data.TryGetValue(path, out text);
    }

    /// <summary>
    /// The data file at <paramref name="path"/> as <paramref name="read"/> makes it of its values, a <paramref name="type"/>:
    /// read once, as it is first asked for, and the same every time after, from any thread. A tree laid over anew
    /// (<see cref="LaidOver"/>) reads again.
    /// </summary>
    /// <typeparam name="T">What it is made into.</typeparam>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="type">What it is kept under beside its path, so that one file may be read as several types.</param>
    /// <param name="read">Makes it of the text of its values.</param>
    /// <exception cref="ContentException">There is no such data file.</exception>
    /// <exception cref="JsonReadException">Its values are not what <paramref name="read"/> reads.</exception>
    public T Read<T>(string path, Type type, Func<string, T> read)
        where T : notnull
    {
        Asked?.Invoke(path);
        return (T)_read.GetOrAdd((path, type), _ => _data.TryGetValue(path, out string? text) ? read(text) : throw new ContentException(path, "does not exist in the assets."));
    }

    /// <summary>
    /// What the data file at <paramref name="path"/> holds in the tree and in each folder laid over it, the tree's first and
    /// the folder laid over all the rest last: for what is made of all of them in turn and not of their values laid together.
    /// </summary>
    /// <param name="path">The data file's path in the tree; one that is nowhere gives nothing.</param>
    /// <returns>Each layer's text, and the folder that holds it; null for the tree's own.</returns>
    public IEnumerable<(string Text, string? Folder)> LayersOf(string path)
    {
        Asked?.Invoke(path);
        if ((_tree ?? this)._given.TryGetValue(path, out string? own))
            yield return (own, null);
        if (!_holders.TryGetValue(path, out List<string>? held))
            yield break;
        foreach (string folder in Enumerable.Reverse(held))
            yield return (File.ReadAllText(Path.Combine(folder, path)), folder);
    }

    /// <summary>The data files that have <paramref name="text"/> in them, by their paths.</summary>
    /// <param name="text">What is looked for in the text of their values, letter for letter.</param>
    public IEnumerable<string> DataHolding(string text) => _data.Where(file => file.Value.Contains(text, StringComparison.Ordinal)).Select(file => file.Key);

    /// <summary>The paths below <paramref name="folder"/> of every file under it, its folders parted by "/".</summary>
    /// <param name="folder">A folder's path in the tree, a closing "/" or none.</param>
    public IEnumerable<string> FilesWithin(string folder)
    {
        string prefix = folder.TrimEnd('/') + "/";
        return _files.Keys.Where(path => path.StartsWith(prefix, StringComparison.Ordinal)).Select(path => path[prefix.Length..]);
    }
}
