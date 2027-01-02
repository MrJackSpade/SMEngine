using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Engine.Content;

/// <summary>
/// The mods installed in the game's own data (#4860): each a folder of files laid out as the assets tree is, with its
/// manifest (<c>mod.json</c>) at its top, unpacked from an archive or downloaded, and the list of them, in the player's
/// order with each switched on or off, in <c>installed.json</c> beside them, with the places the player added to find
/// mods in. They are installed, switched, ordered and taken
/// away only through the game, and nothing else writes where they lie, so the assets made again with an update leave
/// them as they are. The switched-on mods are laid over the assets (<see cref="ContentLibrary.LayOver"/>), the first over
/// the rest.
/// </summary>
/// <remarks>
/// A mod may have options (#4859), parts the player switches on and off on their own, which its manifest lists: each
/// option's files lie in the mod's folder <c>options/&lt;id&gt;/</c>, and are laid over the mod's own files, the first
/// option over the rest, while the mod and the option are both on. A part, the mod's own files or an option's, changes
/// play unless every file it holds is one the game names as only look or sound
/// (<see cref="Core.GameDefinition.IsLookOrSound"/>): while play is held to the game's own, those parts are not laid.
/// </remarks>
public sealed partial class InstalledMods
{
    /// <summary>A mod's manifest, at the top of its folder and of its archive: what the mod is, and what it is made for.</summary>
    [Mods.ModFile(typeof(ModManifestData))]
    public const string ManifestFile = "mod.json";

    /// <summary>The folder of the game's own folder the mods are installed in.</summary>
    public const string Folder = "mods";

    /// <summary>The folder in a mod that holds its options' files, each option's in a folder named by its id.</summary>
    public const string OptionsFolder = "options";

    /// <summary>
    /// No mods, and none can be installed: what a session plays with that is no player's game, a recording's or a
    /// check's, so that it reads the game's own assets alone.
    /// </summary>
    public static InstalledMods None { get; } = new();

    /// <summary>
    /// The argument that has the running program play with the mod in the folder after it, where it lies, installing nothing
    /// (<see cref="PlayWith"/>, #5073).
    /// </summary>
    public const string FolderArgument = "--mod=";

    /// <summary>The folder of the mod <paramref name="arguments"/> ask to be played with, after <see cref="FolderArgument"/>, as an absolute path; null when none asks.</summary>
    /// <param name="arguments">The program's arguments, the engine's own and the user's.</param>
    /// <exception cref="ArgumentException">The argument names no folder.</exception>
    /// <exception cref="DirectoryNotFoundException">There is no folder where it names.</exception>
    public static string? AskedFolder(IEnumerable<string> arguments) => ContentLibrary.AskedFolder(arguments, FolderArgument);

    /// <summary>The list of the mods installed, beside their folders.</summary>
    private const string ListFile = "installed.json";

    /// <summary>The folder a mod is unpacked into before it takes its place, beside their folders.</summary>
    private const string Staging = ".installing";

    /// <summary>The folder they are installed in, an absolute path.</summary>
    private readonly string _folder;

    /// <summary>Whether a file, by its path in a mod, is only look or sound.</summary>
    private readonly Func<string, bool> _isLookOrSound;

    /// <summary>The version of the running game; null for a developer's build, which has none.</summary>
    private readonly NuGetVersion? _running;

    /// <summary>The mods installed, and any played with where it lies, in the player's order.</summary>
    private readonly List<InstalledMod> _mods = [];

    /// <summary>The places the player added to find mods in, in the order they were added.</summary>
    private readonly List<string> _sources = [];

    /// <summary>
    /// How many times anything of the mods has changed, so that what is made of them is made again only where it is another:
    /// what is laid is asked for on every update of play (<see cref="Core.GameSession.LayMods()"/>).
    /// </summary>
    internal int Changes { get; private set; }

    /// <summary>The mods switched on that cannot be played with as they are, each by its id with what is wrong (<see cref="SetAside"/>).</summary>
    private readonly Dictionary<string, ModFailure> _setAside = new(StringComparer.Ordinal);

    /// <summary>No mods, kept nowhere (<see cref="None"/>).</summary>
    private InstalledMods()
    {
        _folder = "";
        _isLookOrSound = static _ => false;
    }

    /// <summary>Whether mods can be installed here: not in <see cref="None"/>.</summary>
    public bool Installs => _folder.Length > 0;

    /// <summary>
    /// The mods installed in <paramref name="folder"/>, made if it is not there, each judged as changing play or not by
    /// <paramref name="isLookOrSound"/>. One whose manifest cannot be read is among them, unread (<see cref="InstalledMod.Unread"/>).
    /// </summary>
    /// <param name="folder">The folder that holds the mods' folders and the list of them.</param>
    /// <param name="isLookOrSound">Whether a file, by its path in a mod, is only look or sound, as the game's definition says.</param>
    /// <exception cref="ContentException">The list cannot be read.</exception>
    public InstalledMods(string folder, Func<string, bool> isLookOrSound)
        : this(folder, isLookOrSound, NuGetVersion.Running())
    {
    }

    /// <summary>The mods installed in <paramref name="folder"/>, as a game of version <paramref name="running"/> has them.</summary>
    /// <param name="folder">The folder that holds the mods' folders and the list of them.</param>
    /// <param name="isLookOrSound">Whether a file, by its path in a mod, is only look or sound, as the game's definition says.</param>
    /// <param name="running">The game's version; null for a developer's build, which has none.</param>
    /// <exception cref="ContentException">The list cannot be read.</exception>
    public InstalledMods(string folder, Func<string, bool> isLookOrSound, NuGetVersion? running)
    {
        _running = running;
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(isLookOrSound);
        _folder = Path.GetFullPath(folder);
        _isLookOrSound = isLookOrSound;
        Directory.CreateDirectory(_folder);
        string list = Path.Combine(_folder, ListFile);
        if (!File.Exists(list))
            return;
        var installed = new Engine.Values.InstalledModsData();
        Read(list, installed.Deserialize);
        foreach (Engine.Values.InstalledModData mod in installed.Mods)
        {
            InstalledMod loaded = LoadFrom(Path.Combine(_folder, mod.Id), mod.Id, mod.On, mod.Options ?? []) with { ListedSource = mod.Source, ListedRevision = mod.Revision, InstalledBy = mod.InstalledBy };
            _mods.Add(IsOfLaterGame(loaded) ? loaded with { On = false, NeedsReinstall = true, WasOn = mod.On } : loaded);
        }

        _sources.AddRange(installed.Sources);
    }

    /// <summary>
    /// Whether <paramref name="mod"/> was installed from a repository by a later version of the game than the one running, as
    /// where the player has gone back to an earlier one: it is that version's of the mod, which this one may not be able to
    /// play with (#5977).
    /// </summary>
    /// <param name="mod">The mod, as it is listed.</param>
    private bool IsOfLaterGame(InstalledMod mod) => mod.Source is not null
        && (_running is not null && mod.InstalledBy is { } by && NuGetVersion.Parse(by).IsAfter(_running)
            // This version names the repository in the manifest it installs: one named in the list alone is of 2.3 or later.
            || mod.Unread is null && mod.Manifest.Source is null);

    /// <summary>
    /// Plays with the mod in <paramref name="folder"/> for as long as the program runs, read where it lies: as one installed
    /// is, switched on, in the place of an installed one of its id, or else last. Nothing of it is copied or kept in the
    /// list, and its folder is never changed.
    /// </summary>
    /// <param name="folder">The mod's folder, its manifest at its top.</param>
    /// <exception cref="ContentException">Its manifest is missing or wrong.</exception>
    public void PlayWith(string folder)
    {
        string files = Path.GetFullPath(folder);
        Engine.Values.ModManifestData manifest;
        try
        {
            manifest = ReadManifest(Path.Combine(files, ManifestFile));
        }
        catch (InvalidDataException wrong)
        {
            throw new ContentException(Path.Combine(files, ManifestFile), wrong.Message, wrong);
        }

        int at = _mods.FindIndex(mod => mod.Id == manifest.Id);
        InstalledMod played = LoadFrom(files, manifest.Id, on: true, new Dictionary<string, bool>()) with { IsTemporary = true, InPlaceOf = at < 0 ? null : _mods[at] };
        if (at < 0)
            _mods.Add(played);
        else
            _mods[at] = played;
        Changes++;
    }

    /// <summary>Each mod installed, in the player's order: the first is laid over the rest.</summary>
    public IReadOnlyList<InstalledMod> All => _mods;

    /// <summary>
    /// These mods with the one named <paramref name="id"/> switched on, and what it needs, and the others off, the options as
    /// they are: for a game beside the one played that shows what the mod does. They are kept nowhere, and what becomes of
    /// them there changes nothing here.
    /// </summary>
    /// <param name="id">The mod's id.</param>
    /// <exception cref="KeyNotFoundException">The mod is not installed.</exception>
    public InstalledMods Alone(string id)
    {
        var on = new HashSet<string>(StringComparer.Ordinal);
        var needed = new Queue<string>([Find(id).Id]);
        while (needed.TryDequeue(out string? next))
        {
            if (on.Add(next) && Has(next))
                (Find(next).Manifest.Requires ?? []).ForEach(needed.Enqueue);
        }

        var alone = new InstalledMods();
        alone._mods.AddRange(_mods.Select(mod => mod with { On = on.Contains(mod.Id) && !mod.NeedsReinstall }));
        return alone;
    }

    /// <summary>
    /// The folders to lay over the assets, first first: of each mod switched on, in order, its options switched on, then
    /// its own files, but for the parts that change play while <paramref name="playHeld"/>, as play is held to the game's
    /// own.
    /// </summary>
    /// <param name="playHeld">Whether only what is look or sound is laid, as while play is held to the game's
    /// own.</param>
    public IReadOnlyList<string> Layers(bool playHeld) =>
        [.. _mods.Where(IsPlayedWith)
            .SelectMany(mod => mod.Parts(option => option.On && !(playHeld && option.ChangesPlay), own: !(playHeld && mod.OwnFilesChangePlay)))];

    /// <summary>Whether <paramref name="mod"/> is switched on and nothing found wrong with it keeps it out.</summary>
    /// <param name="mod">One of the mods here.</param>
    public bool IsPlayedWith(InstalledMod mod) => mod.On && mod.Unread is null && !_setAside.ContainsKey(mod.Id);

    /// <summary>
    /// The mods a recording made now is played again with, first first: the parts that change play of those switched on, and
    /// those that give control schemes, as a recording is of the schemes' inputs (#5088). Of a mod whose own files change play,
    /// every option on is among them, as its code may go by any.
    /// </summary>
    public IReadOnlyList<RecordedMod> ForRecording() =>
    [
        .. from mod in _mods
           where IsPlayedWith(mod)
           let options = mod.Options.Where(option => option.On && (mod.OwnFilesChangePlay || option.ChangesPlay || GivesControls(option.Folder))).Select(option => option.Id).ToList()
           where mod.OwnFilesChangePlay || GivesControls(mod.Folder) || options.Count > 0
           select new RecordedMod { Id = mod.Id, Name = mod.Manifest.Name, Options = options },
    ];

    /// <summary>Whether a part of a mod gives control schemes: whether it has a folder of them (<see cref="Input.ControlScheme.Folder"/>).</summary>
    /// <param name="folder">The part's folder, the mod's own or an option's, as an absolute path.</param>
    private static bool GivesControls(string folder) => Directory.Exists(Path.Combine(folder, Input.ControlScheme.Folder));

    /// <summary>Takes the mods' files as they are in their folders now, whatever was known of them: for one whose maker changes them there as the game runs.</summary>
    internal void ReadAgain()
    {
        for (int at = 0; at < _mods.Count; at++)
            _mods[at] = LoadFrom(_mods[at].Folder, _mods[at].Id, _mods[at].On, _mods[at].Options.ToDictionary(option => option.Id, option => option.On)) with { IsTemporary = _mods[at].IsTemporary, InPlaceOf = _mods[at].InPlaceOf, ListedSource = _mods[at].ListedSource, ListedRevision = _mods[at].ListedRevision, InstalledBy = _mods[at].InstalledBy, NeedsReinstall = _mods[at].NeedsReinstall, WasOn = _mods[at].WasOn };
        Changed();
    }

    /// <summary>Whether the folder at <paramref name="folder"/> is one mods are installed in, by the list it holds.</summary>
    /// <param name="folder">Any folder's path; one that is not there is none.</param>
    public static bool IsMods(string folder) => File.Exists(Path.Combine(folder, ListFile));

    /// <summary>Whether the mod <paramref name="id"/> is installed.</summary>
    /// <param name="id">The mod's id, as its manifest gives it; one switched off is installed all the same.</param>
    public bool Has(string id) => _mods.Any(mod => mod.Id == id);

    /// <summary>The mod the folder laid at <paramref name="folder"/> is of, and the path within it of the folder, its own or an option's; null where it is none of these mods'.</summary>
    /// <param name="folder">A folder laid over the assets, as an absolute path.</param>
    /// <returns>The mod, and the path within it, empty for its own folder and otherwise ending in "/".</returns>
    internal (InstalledMod Mod, string Within)? HolderOf(string folder)
    {
        if (_mods.FirstOrDefault(mod => folder == mod.Folder || folder.StartsWith(mod.Folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)) is not { } holder)
            return null;
        return (holder, folder == holder.Folder ? "" : Path.GetRelativePath(holder.Folder, folder).Replace(Path.DirectorySeparatorChar, '/') + "/");
    }

    /// <summary>
    /// Leaves the mod <paramref name="failure"/> is of out of what is laid, though it is switched on, until the mods change:
    /// nothing is played with a mod that is wrong, and the player is told of it.
    /// </summary>
    /// <param name="failure">What is wrong, and with which mod.</param>
    internal void SetAside(ModFailure failure)
    {
        _setAside[failure.Mod] = failure;
        Changes++;
    }

    /// <summary>What is wrong with the mods set aside.</summary>
    public IReadOnlyCollection<ModFailure> AllSetAside => _setAside.Values;

    /// <summary>
    /// What keeps a mod switched on from being played with whatever its other files hold: that its manifest cannot be read,
    /// that its code is written for another version than <paramref name="api"/> of what the game offers code, or that a mod
    /// it needs is not on, or that one it cannot be beside is. Null where nothing does.
    /// </summary>
    /// <param name="api">The version of what the game offers mods' code.</param>
    internal ModFailure? Unfit(int api)
    {
        InstalledMod[] on = [.. _mods.Where(mod => mod.On && !_setAside.ContainsKey(mod.Id))];
        if (on.FirstOrDefault(mod => mod.Unread is not null) is { } unread)
            return unread.Unread;
        foreach (InstalledMod mod in on)
        {
            ModFailure Wrong(string words, params (string, string)[] given) => new(mod.Id, mod.Manifest.Name, null, 0, null, (words, given));
            if (mod.Manifest.Api is { } written && written != api)
                return Wrong("mod_other_api", ("api", $"{written}"), ("offered", $"{api}"));
            if ((mod.Manifest.Requires ?? []).FirstOrDefault(id => on.All(each => each.Id != id)) is { } needed)
                return Wrong("mod_needs", ("mod", Has(needed) ? Find(needed).Manifest.Name : needed));

            if ((mod.Manifest.Conflicts ?? []).FirstOrDefault(id => on.Any(each => each.Id == id)) is { } beside)
                return Wrong("mod_conflicts", ("mod", Find(beside).Manifest.Name));
        }

        return null;
    }

    /// <summary>
    /// Another folder of mods, at <paramref name="folder"/>, with <paramref name="play"/> installed there and switched on,
    /// and nothing else, copied from here: what a recording is played with.
    /// </summary>
    /// <param name="folder">Where the copy is made, its folders made where they are not there.</param>
    /// <param name="play">The mods of the recording, first first, each with the options it was made with.</param>
    /// <exception cref="InvalidDataException">A mod of them is not installed.</exception>
    public void CopyTo(string folder, IReadOnlyList<RecordedMod> play)
    {
        ArgumentNullException.ThrowIfNull(play);
        (RecordedMod Recorded, InstalledMod Here)[] mods = [.. play.Select(recorded => (recorded,
            _mods.FirstOrDefault(mod => mod.Id == recorded.Id)
                ?? throw new InvalidDataException($"The recording was made with the mod {recorded.Name}, which is not installed.")))];
        if (mods.FirstOrDefault(mod => mod.Here.NeedsReinstall).Here is { } later)
            throw new InvalidDataException($"The recording was made with the mod {later.Manifest.Name}, which a later version of the game installed: it must be installed again.");
        string to = Path.GetFullPath(folder);
        Directory.CreateDirectory(to);
        foreach ((_, InstalledMod here) in mods)
        {
            foreach (string file in Directory.EnumerateFiles(here.Folder, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(to, here.Id, Path.GetRelativePath(here.Folder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy, overwrite: true);
            }
        }

        var list = new Engine.Values.InstalledModsData
        {
            Mods = [.. mods.Select(mod => new Engine.Values.InstalledModData
            {
                Id = mod.Here.Id,
                On = true,
                Options = mod.Here.Options.ToDictionary(option => option.Id, option => mod.Recorded.Options.Contains(option.Id)),
                Source = mod.Here.Source,
                Revision = mod.Here.Revision,
                InstalledBy = mod.Here.InstalledBy,
            })],
        };
        File.WriteAllText(Path.Combine(to, ListFile), list.Serialize());
    }

    /// <summary>
    /// Installs the mod <paramref name="fill"/> puts in the empty folder it is given, its manifest at the top: a mod's files
    /// downloaded, an archive unpacked, a sprite set made from a sheet. A mod of an id already installed takes its place,
    /// its place in the order, its being switched on or off and how its options that it still has are switched kept; a new
    /// one goes last, switched on, its options as its manifest has them. Nothing is changed where the mod cannot be
    /// installed.
    /// </summary>
    /// <param name="fill">Puts the mod's files in the folder, each at <see cref="PlaceIn"/>, or unpacks it there (<see cref="Unpack"/>).</param>
    /// <returns>The mod installed.</returns>
    /// <exception cref="InvalidDataException">A file of it lies outside it, or its manifest is missing or wrong.</exception>
    public InstalledMod Install(Action<string> fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        string staging = Fresh(Staging);
        try
        {
            fill(staging);
            return Place(staging);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    /// <summary>
    /// Where the file <paramref name="path"/>, a path in a mod with '/' between its folders, lies in the mod's folder
    /// <paramref name="folder"/>, its folders made.
    /// </summary>
    /// <param name="folder">The mod's folder.</param>
    /// <param name="path">The file's path in the mod.</param>
    /// <returns>The file's absolute path; the file itself is not made.</returns>
    /// <exception cref="InvalidDataException">The path leads outside the mod.</exception>
    public static string PlaceIn(string folder, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string top = Path.GetFullPath(folder);
        string file = Path.GetFullPath(Path.Combine(top, path));
        if (Path.IsPathRooted(path) || !file.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException($"The mod's {path} names a place outside the mod.");
        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? top);
        return file;
    }

    /// <summary>The places the player added to find mods in, in the order they were added.</summary>
    public IReadOnlyList<string> Sources => _sources;

    /// <summary>Adds <paramref name="source"/> to the places mods are found in, last; one already there stays where it is.</summary>
    /// <param name="source">The place, as the player wrote it; whatever its case, it is the same one.</param>
    public void AddSource(string source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (_sources.Contains(source, StringComparer.OrdinalIgnoreCase))
            return;
        _sources.Add(source);
        Save();
    }

    /// <summary>Takes <paramref name="source"/> away from the places mods are found in; the mods installed from it stay.</summary>
    /// <param name="source">The place, whatever its case.</param>
    /// <exception cref="KeyNotFoundException">It is not one of them.</exception>
    public void RemoveSource(string source)
    {
        if (_sources.RemoveAll(each => string.Equals(each, source, StringComparison.OrdinalIgnoreCase)) == 0)
            throw new KeyNotFoundException($"\"{source}\" is not a place mods are found in.");
        Save();
    }

    /// <summary>
    /// Takes the mod <paramref name="id"/> away, its files with it where it still has any. One played
    /// with where it lies (<see cref="PlayWith"/>) is only played with no more, and what was installed in its place is there again.
    /// </summary>
    /// <param name="id">The mod's id; one not installed is an error.</param>
    public void Uninstall(string id)
    {
        InstalledMod mod = Find(id);
        if (mod.IsTemporary)
        {
            int at = _mods.IndexOf(mod);
            if (mod.InPlaceOf is { } installed)
                _mods[at] = installed;
            else
                _mods.RemoveAt(at);
            Changed();
            return;
        }

        _mods.Remove(mod);
        Changed();
        if (Directory.Exists(mod.Folder))
            Directory.Delete(mod.Folder, recursive: true);
    }

    /// <summary>Switches the mod <paramref name="id"/> on or off.</summary>
    /// <param name="id">The mod's id; one not installed is an error.</param>
    /// <param name="on">True to switch it on, false to switch it off.</param>
    /// <exception cref="InvalidOperationException">It is to be switched on, and must be installed again first (<see cref="InstalledMod.NeedsReinstall"/>).</exception>
    public void Switch(string id, bool on)
    {
        int at = _mods.IndexOf(Find(id));
        if (on && _mods[at].NeedsReinstall)
            throw new InvalidOperationException($"The mod \"{id}\" was installed by a later version of the game, and is not switched on until it is installed again.");
        _mods[at] = _mods[at] with { On = on };
        Changed();
    }

    /// <summary>Switches the option <paramref name="option"/> of the mod <paramref name="id"/> on or off.</summary>
    /// <param name="id">The mod's id.</param>
    /// <param name="option">The option's id.</param>
    /// <param name="on">True to switch it on, false to switch it off.</param>
    /// <exception cref="KeyNotFoundException">The mod is not installed, or has no such option.</exception>
    public void SwitchOption(string id, string option, bool on)
    {
        int at = _mods.IndexOf(Find(id));
        InstalledMod mod = _mods[at];
        if (mod.Options.All(each => each.Id != option))
            throw new KeyNotFoundException($"The mod \"{id}\" has no option \"{option}\".");
        _mods[at] = mod with { Options = [.. mod.Options.Select(each => each.Id == option ? each with { On = on } : each)] };
        Changed();
    }

    /// <summary>Moves the mod <paramref name="id"/> <paramref name="by"/> places down the order, no further than its ends.</summary>
    /// <param name="id">The mod's id; one not installed is an error.</param>
    /// <param name="by">How many places down, beneath the mods it passes; less than nothing for up.</param>
    public void Move(string id, int by)
    {
        InstalledMod mod = Find(id);
        int from = _mods.IndexOf(mod);
        int to = Math.Clamp(from + by, 0, _mods.Count - 1);
        _mods.RemoveAt(from);
        _mods.Insert(to, mod);
        Changed();
    }

    /// <summary>The mod installed as <paramref name="id"/>.</summary>
    /// <param name="id">The mod's id.</param>
    /// <exception cref="KeyNotFoundException">None is.</exception>
    public InstalledMod Find(string id) =>
        _mods.FirstOrDefault(mod => mod.Id == id) ?? throw new KeyNotFoundException($"No mod \"{id}\" is installed.");

    /// <summary>
    /// Unpacks the mod in <paramref name="archive"/>, a zip whose manifest lies at its top or at the top of its one folder,
    /// into <paramref name="folder"/>, its manifest's folder its top.
    /// </summary>
    /// <param name="archive">The zip, open for reading.</param>
    /// <param name="folder">Where the mod's files go, an empty folder.</param>
    /// <exception cref="InvalidDataException">The archive has no manifest, or names a file outside itself.</exception>
    public static void Unpack(ZipArchive archive, string folder)
    {
        ArgumentNullException.ThrowIfNull(archive);
        string[] manifests = ManifestsIn(archive);
        if (manifests.Length != 1)
            throw new InvalidDataException(manifests.Length == 0
                ? $"The archive has no {ManifestFile} at its top or at the top of its one folder."
                : $"The archive has {manifests.Length} manifests: {string.Join(", ", manifests)}.");
        string top = manifests[0][..^ManifestFile.Length];
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/'))
                continue;
            if (!name.StartsWith(top, StringComparison.Ordinal))
                throw new InvalidDataException($"The archive's {name} lies outside the folder of its manifest.");
            entry.ExtractToFile(PlaceIn(folder, name[top.Length..]));
        }
    }

    /// <summary>
    /// Whether the zip <paramref name="archive"/> holds a manifest at its top or at the top of its one folder: whether it
    /// is a mod's archive, which <see cref="Unpack"/> unpacks, and not something the game makes a mod of (#4884).
    /// </summary>
    /// <param name="archive">The zip, open for reading; nothing in it is unpacked.</param>
    public static bool HoldsManifest(ZipArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        return ManifestsIn(archive).Length > 0;
    }

    /// <summary>The manifests in <paramref name="zip"/> at its top or at the top of one of its folders, by their paths in it.</summary>
    /// <param name="zip">The zip, open for reading.</param>
    private static string[] ManifestsIn(ZipArchive zip) => [.. zip.Entries.Select(entry => entry.FullName.Replace('\\', '/'))
        .Where(name => name == ManifestFile || (name.EndsWith("/" + ManifestFile, StringComparison.Ordinal) && name.Count(c => c == '/') == 1))];

    /// <summary>
    /// The manifest of a mod the game makes of something the player imported, a sprite sheet, a shader pack or a music pack: named
    /// <paramref name="name"/>, its id <paramref name="kind"/>, '-', and the name in lower case with whatever an id cannot
    /// hold made '-'.
    /// </summary>
    /// <param name="kind">What it is made of, as the first part of its id.</param>
    /// <param name="name">The name it shows, as the player's file gives it.</param>
    public static Engine.Values.ModManifestData MadeManifest(string kind, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(name);
        string id = new([.. name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]);
        return new Engine.Values.ModManifestData { Id = $"{kind}-{id}", Name = name };
    }

    /// <summary>
    /// Puts the mod unpacked in <paramref name="staging"/> in its place, in place of one installed under its id, and
    /// lists it.
    /// </summary>
    /// <param name="staging">The folder it was unpacked into, which becomes the mod's own.</param>
    /// <returns>The mod as it is now installed.</returns>
    /// <exception cref="InvalidDataException">Its manifest is wrong.</exception>
    private InstalledMod Place(string staging)
    {
        Engine.Values.ModManifestData manifest = ReadManifest(Path.Combine(staging, ManifestFile));
        string folder = Path.Combine(_folder, manifest.Id);
        int at = _mods.FindIndex(mod => mod.Id == manifest.Id);
        bool on = at < 0 || _mods[at].On || _mods[at].WasOn;
        Dictionary<string, bool> choices = at < 0 ? [] : _mods[at].Options.ToDictionary(option => option.Id, option => option.On);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        Directory.Move(staging, folder);
        InstalledMod placed = LoadFrom(folder, manifest.Id, on, choices) with { InstalledBy = _running?.Text };
        if (at < 0)
            _mods.Add(placed);
        else
            _mods[at] = placed;
        Changed();
        return placed;
    }

    /// <summary>
    /// The mod <paramref name="id"/> whose files lie in <paramref name="folder"/>, its options switched as <paramref name="choices"/>
    /// says where it says; unread where the folder or the manifest is not there, or the manifest is wrong or another mod's (#5113).
    /// </summary>
    /// <param name="folder">Its folder, an absolute path.</param>
    /// <param name="id">The id it is known by, which its manifest must give too.</param>
    /// <param name="on">Whether it is switched on.</param>
    /// <param name="choices">Whether each option the player has switched is on, by its id; one not among them is as the manifest has it.</param>
    private InstalledMod LoadFrom(string folder, string id, bool on, IReadOnlyDictionary<string, bool> choices)
    {
        if (!Directory.Exists(folder))
            return Unread(new ModFailure(id, id, null, 0, null, ("mod_no_folder", [("folder", id)])));
        string file = Path.Combine(folder, ManifestFile);
        if (!File.Exists(file))
            return Unread(new ModFailure(id, id, null, 0, null, ("mod_no_manifest", [("folder", id)])));
        Engine.Values.ModManifestData manifest;
        try
        {
            manifest = ManifestOf(File.ReadAllText(file));
        }
        catch (InvalidDataException wrong)
        {
            return Unread(new ModFailure(id, id, ManifestFile, 0, wrong.Message));
        }

        if (manifest.Id != id)
            return Unread(new ModFailure(id, id, ManifestFile, 0, $"It is for the mod \"{manifest.Id}\", but is in the folder of \"{id}\"."));
        bool ownFilesChangePlay = ChangesPlay(folder, path => path != ManifestFile && !path.StartsWith(OptionsFolder + "/", StringComparison.Ordinal));

        // An option whose folder is not there has no files to lay, and is not offered.
        InstalledOption[] options = [.. (manifest.Options ?? []).Where(option => Directory.Exists(Path.Combine(folder, OptionsFolder, option.Id))).Select(option =>
        {
            string within = Path.Combine(folder, OptionsFolder, option.Id);
            return new InstalledOption(option.Id, option.Name, option.Description, choices.TryGetValue(option.Id, out bool chosen) ? chosen : option.On,
                within, ChangesPlay(within, static _ => true))
            {
                SettingsTab = manifest.Settings?.GetValueOrDefault(option.Id),
            };
        })];
        return new InstalledMod(id, manifest, on, folder, ownFilesChangePlay, options);

        // The choices the player made of its options stay in the list, for when it is installed again.
        InstalledMod Unread(ModFailure why) => new(id, new Engine.Values.ModManifestData { Id = id, Name = id }, on, folder, OwnFilesChangePlay: false,
            [.. choices.Select(choice => new InstalledOption(choice.Key, choice.Key, null, choice.Value, Path.Combine(folder, OptionsFolder, choice.Key), ChangesPlay: false))])
        {
            Unread = why,
        };
    }

    /// <summary>Whether a file in <paramref name="folder"/> whose path there <paramref name="counts"/> is not only look or sound.</summary>
    /// <param name="folder">The folder of a mod or of one of its options, an absolute path.</param>
    /// <param name="counts">Whether a file, by its path in that folder, is one of the part asked about.</param>
    private bool ChangesPlay(string folder, Func<string, bool> counts) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Select(file => Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'))
        .Any(path => counts(path) && !_isLookOrSound(path));

    /// <summary>The manifest at <paramref name="file"/>, checked.</summary>
    /// <param name="file">The manifest's absolute path.</param>
    /// <exception cref="InvalidDataException">It is missing, not a manifest, or gives a wrong id, or no name.</exception>
    private static Engine.Values.ModManifestData ReadManifest(string file) =>
        File.Exists(file) ? ManifestOf(File.ReadAllText(file)) : throw new InvalidDataException($"The mod has no {ManifestFile}.");

    /// <summary>The manifest <paramref name="text"/> gives, checked (<see cref="Checked"/>).</summary>
    /// <param name="text">The manifest's JSON.</param>
    /// <exception cref="InvalidDataException">It is not a manifest, or gives a wrong id or source, or no name.</exception>
    public static Engine.Values.ModManifestData ManifestOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var manifest = new Engine.Values.ModManifestData();
        try
        {
            manifest.Deserialize(text);
        }
        catch (Engine.Json.JsonReadException wrong)
        {
            throw new InvalidDataException($"Its {ManifestFile} cannot be read: {wrong.Message}", wrong);
        }

        return Checked(manifest);
    }

    /// <summary><paramref name="manifest"/>, once it is known to give a right id, source, needs, options, tags and previews, and a name.</summary>
    /// <param name="manifest">The manifest as it was read.</param>
    /// <returns>The same manifest.</returns>
    /// <exception cref="InvalidDataException">It gives a wrong id, source, mod it needs, option, tag or preview, or no name.</exception>
    public static Engine.Values.ModManifestData Checked(Engine.Values.ModManifestData manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (!ModId().IsMatch(manifest.Id))
            throw new InvalidDataException($"Its id \"{manifest.Id}\" is not lower-case letters, figures, '-' and '_', beginning with a letter or figure.");
        if (manifest.Name.Length == 0)
            throw new InvalidDataException($"Its {ManifestFile} gives no name.");
        if (manifest.Source is { } source && !Source().IsMatch(source))
            throw new InvalidDataException($"Its source \"{source}\" is not a GitHub repository, owner/repository.");
        var optionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (Engine.Values.ModOptionData option in manifest.Options ?? [])
        {
            if (!ModId().IsMatch(option.Id))
                throw new InvalidDataException($"Its option's id \"{option.Id}\" is not lower-case letters, figures, '-' and '_', beginning with a letter or figure.");
            if (!optionIds.Add(option.Id))
                throw new InvalidDataException($"It gives the option \"{option.Id}\" twice.");
            if (option.Name.Length == 0)
                throw new InvalidDataException($"Its option \"{option.Id}\" has no name.");
        }

        if (manifest.Settings?.Keys.FirstOrDefault(id => !optionIds.Contains(id)) is { } unknown)
            throw new InvalidDataException($"Its settings name \"{unknown}\", which is not an option of it.");

        if ((manifest.Requires ?? []).FirstOrDefault(id => !ModId().IsMatch(id)) is { } needed)
            throw new InvalidDataException($"The mod it needs \"{needed}\" is not named by an id, lower-case letters, figures, '-' and '_', beginning with a letter or figure.");

        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string tag in manifest.Tags ?? [])
        {
            if (tag.Trim().Length == 0 || tag.Trim() != tag)
                throw new InvalidDataException($"Its tag \"{tag}\" is empty, or begins or ends with a space.");
            if (!tags.Add(tag))
                throw new InvalidDataException($"It gives the tag \"{tag}\" twice.");
        }

        foreach (string preview in manifest.Previews ?? [])
        {
            if (!PreviewPath().IsMatch(preview) || preview.Split('/').Any(part => part is "" or "." or ".."))
                throw new InvalidDataException($"Its preview \"{preview}\" is not a path in the mod to a .png, its folders parted by '/'.");
        }

        return manifest;
    }

    /// <summary>The player has the mods otherwise now: the list is written, and those set aside are tried again as they are next laid.</summary>
    private void Changed()
    {
        _setAside.Clear();
        Changes++;
        Save();
    }

    /// <summary>Writes the list of the mods installed, in order: one played with where it lies is none of them, and what is installed in its place is.</summary>
    private void Save()
    {
        var installed = new Engine.Values.InstalledModsData
        {
            Mods = [.. _mods.Select(mod => mod.IsTemporary ? mod.InPlaceOf : mod).OfType<InstalledMod>().Select(mod => new Engine.Values.InstalledModData
            {
                Id = mod.Id,
                On = mod.On || mod.WasOn,
                Options = mod.Options.Count == 0 ? null : mod.Options.ToDictionary(option => option.Id, option => option.On),
                Source = mod.Source,
                Revision = mod.Revision,
                InstalledBy = mod.InstalledBy,
            })],
            Sources = [.. _sources],
        };
        File.WriteAllText(Path.Combine(_folder, ListFile), installed.Serialize());
    }

    /// <summary>An empty folder named <paramref name="name"/> beside the mods, what was there before taken away.</summary>
    /// <param name="name">The folder's name, which no mod's id can be.</param>
    /// <returns>Its absolute path.</returns>
    private string Fresh(string name)
    {
        if (!Installs)
            throw new InvalidOperationException("No mods are kept where none can be installed.");
        string folder = Path.Combine(_folder, name);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Reads the data file at <paramref name="file"/> through <paramref name="deserialize"/>, naming it in a failure.</summary>
    /// <param name="file">The file's absolute path.</param>
    /// <param name="deserialize">Takes the text of its JSON in.</param>
    private static void Read(string file, Action<string> deserialize)
    {
        try
        {
            deserialize(File.ReadAllText(file));
        }
        catch (Engine.Json.JsonReadException wrong)
        {
            throw new ContentException(file, wrong.Message, wrong);
        }
    }

    /// <summary>A right id, a mod's or an option's: lower-case letters, figures, '-' and '_', beginning with a letter or figure.</summary>
    [GeneratedRegex("^[a-z0-9][a-z0-9_-]*$")]
    private static partial Regex ModId();

    /// <summary>A right source: a GitHub repository, its owner and its name with '/' between.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex Source();

    /// <summary>The letters a preview's path may be made of, ending ".png"; that no part of it leads up or is empty is asked beside this.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_./-]+\.png$")]
    private static partial Regex PreviewPath();
}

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

    /// <summary>The repository the list of mods says it was installed from, which is where a later game keeps it (#5977); null where the list does not say.</summary>
    internal string? ListedSource { get; init; }

    /// <summary>Its revision as the list of mods says it was installed; null where the list does not say.</summary>
    internal int? ListedRevision { get; init; }

    /// <summary>The repository it was installed from, as GitHub writes its name; null for one not from a repository.</summary>
    public string? Source => ListedSource ?? Manifest.Source;

    /// <summary>Its revision there as it was installed; null where none is known.</summary>
    public int? Revision => ListedRevision ?? Manifest.Revision;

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

    /// <summary>Whether it is played with where it lies for as long as the program runs, and is not installed (<see cref="InstalledMods.PlayWith"/>).</summary>
    public bool IsTemporary { get; init; }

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

/// <summary>An option of a mod installed (<see cref="InstalledMods"/>), a part of it the player switches on its own.</summary>
/// <param name="Id">Its id, which names its folder.</param>
/// <param name="Name">Its name, as the mod's page shows it.</param>
/// <param name="Description">What it does; none where the mod does not say.</param>
/// <param name="On">Whether it is switched on.</param>
/// <param name="Folder">Its folder of files, an absolute path.</param>
/// <param name="ChangesPlay">Whether it holds a file that is not only look or sound, and so is not laid while play is held to the game's own.</param>
public sealed record InstalledOption(string Id, string Name, string? Description, bool On, string Folder, bool ChangesPlay)
{
    /// <summary>The tab of the game's settings it asks to be shown on too; none where it is on the mod's page alone.</summary>
    public string? SettingsTab { get; init; }
}
