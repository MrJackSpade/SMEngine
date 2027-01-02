using System.Threading;
using System.Threading.Tasks;
using Engine.Core;
using Godot;

namespace Engine.Content;

/// <summary>
/// The mods a GitHub repository holds (#4860), read from it as the player browses. Every repository holds them as the
/// project's does, in a folder <c>Mods</c> at its top: its list of them, <c>Mods/mods.json</c>
/// (<see cref="Engine.Values.ModRepositoryData"/>), names each mod there; a mod's files are in <c>Mods/&lt;id&gt;/Release/</c>,
/// laid out as a mod's are, beside whatever else of the mod is kept above <c>Release</c>, its tools and checks, which is
/// never downloaded. A mod has no versions: it is offered as its files are, with its revision, which the repository raises
/// whenever a file of the mod changes (the project's own by its workflow, <c>.github/workflows/mod-revisions.yml</c>), and
/// which tells the game an update. Everything is read at the repository's newest
/// commit, of the project's own repository on the branch the running game was released from (<see cref="ProjectBranch"/>),
/// so that what main holds for later games never reaches a released one.
/// </summary>
public static class ModRepository
{
    /// <summary>The folder at a repository's top that holds its mods.</summary>
    public const string Folder = "Mods";

    /// <summary>The folder within a mod's of a repository that holds its files: all of it that is downloaded.</summary>
    public const string Released = "Release";

    /// <summary>The folder within <see cref="Folder"/> that holds the mods' clips (<see cref="ModClip"/>), each named by its mod's id.</summary>
    public const string Clips = "clips";

    /// <summary>A repository's list of its mods, in its <c>Mods</c> folder: every mod it holds.</summary>
    [Engine.Mods.ModFile(typeof(Engine.Values.ModRepositoryData))]
    public const string Manifest = "mods.json";


    /// <summary>Where GitHub serves a repository's files as they were at a commit.</summary>
    private const string Files = "https://raw.githubusercontent.com";

    /// <summary>How a file Git LFS keeps elsewhere begins in the repository, in its place.</summary>
    private static readonly byte[] LfsPointer = "version https://git-lfs.github.com/spec/"u8.ToArray();

    /// <summary>
    /// The repository <paramref name="named"/>, named in any case, as GitHub writes its name, and the mods it offers to a
    /// game of version <paramref name="running"/>, which says which branch of the project's own repository is read.
    /// </summary>
    /// <param name="named">The repository's owner and name with a slash between, as in GitHub's addresses.</param>
    /// <param name="running">The game's own version; null for a developer's build, which has none.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <exception cref="GitHubNotFoundException">The repository or its list of mods is not there.</exception>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">Its list is wrong: a mod's id or name.</exception>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    public static async Task<(string Repository, IReadOnlyList<RepositoryMod> Mods)> List(string named, NuGetVersion? running, GitHub github, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(named);
        var found = new Engine.Values.GitHubRepositoryData();
        found.Deserialize(await Text($"{GitHub.Api}/repos/{named}", github, cancel));
        string repository = found.FullName;
        var commit = new Engine.Values.GitHubCommitData();
        string read = string.Equals(repository, github.Project, StringComparison.OrdinalIgnoreCase) ? ProjectBranch(running) : "HEAD";
        commit.Deserialize(await Text($"{GitHub.Api}/repos/{repository}/commits/{Uri.EscapeDataString(read)}", github, cancel));
        var manifest = new Engine.Values.ModRepositoryData();
        string path = $"{Folder}/{Manifest}";
        try
        {
            manifest.Deserialize(await Text(FileOf(repository, commit.Sha, path), github, cancel));
        }
        catch (Engine.Json.JsonReadException wrong)
        {
            throw new InvalidDataException($"{repository}'s {path} cannot be read: {wrong.Message}", wrong);
        }

        var offered = new List<RepositoryMod>();
        foreach ((string id, Engine.Values.RepositoryModData mod) in manifest.Mods)
        {
            try
            {
                offered.Add(new RepositoryMod(commit.Commit.Tree.Sha, commit.Sha, Described(id, mod), repository, mod.Revision) { Files = mod.Files });
            }
            catch (InvalidDataException wrong)
            {
                throw new InvalidDataException($"{repository}'s {path} gives a wrong mod \"{id}\": {wrong.Message}", wrong);
            }
        }

        return (repository, offered);
    }

    /// <summary>
    /// The manifest of the mod <paramref name="id"/>, as <paramref name="repository"/>'s list of mods describes it in
    /// <paramref name="mod"/>, checked: what BROWSE shows of it before it is installed. What is installed is the mod's own
    /// <c>mod.json</c>, in its <c>Release</c> folder (<see cref="Fill"/>), which nothing here writes.
    /// </summary>
    /// <param name="id">The name the list has it under, which is its folder's too.</param>
    /// <param name="mod">What the list says of it: its name, author, description, revision, options, tags and previews.</param>
    /// <exception cref="InvalidDataException">It is not a mod's manifest: a wrong id, name or option.</exception>
    public static Engine.Values.ModManifestData Described(string id, Engine.Values.RepositoryModData mod)
    {
        ArgumentNullException.ThrowIfNull(mod);
        var described = new Engine.Values.ModManifestData
        {
            Id = id,
            Name = mod.Name,
            Author = mod.Author,
            Description = mod.Description,
            Options = mod.Options,
            Settings = mod.Settings,
            Tags = mod.Tags,
            Previews = mod.Previews,
        };
        return InstalledMods.Checked(described);
    }

    /// <summary>
    /// Downloads every file of <paramref name="mod"/>'s <c>Release</c> folder, at the commit it was found at, by its path
    /// there, for <see cref="Install"/>; nothing is changed by it. <paramref name="progress"/> is told how much of it is done,
    /// from none to all (#4926): the bytes of its files downloaded of all of them.
    /// </summary>
    /// <param name="mod">The mod as it was found in its repository's list.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <param name="progress">Told a share from 0 to 1, again and again as the bytes come.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">Its folder is not there, GitHub gave it cut short, or it holds a manifest of its own, a submodule or a file Git LFS keeps elsewhere.</exception>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancel"/> was cancelled before it ended.</exception>
    public static async Task<IReadOnlyList<(string Path, byte[] Bytes)>> Download(RepositoryMod mod, GitHub github, IProgress<double> progress, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(mod);
        ArgumentNullException.ThrowIfNull(progress);
        IReadOnlyDictionary<string, long> files = await ReleaseFiles(mod, github, cancel);
        return await FilesOf(mod, files, github, progress, cancel);
    }

    /// <summary>How many files are downloaded at once.</summary>
    private const int AtOnce = 8;

    private static async Task<IReadOnlyList<(string Path, byte[] Bytes)>> FilesOf(RepositoryMod mod, IReadOnlyDictionary<string, long> files, GitHub github, IProgress<double> progress, CancellationToken cancel)
    {
        string repository = mod.Repository;
        string within = WithinOf(mod);
        if (!files.ContainsKey(InstalledMods.ManifestFile))
            throw new InvalidDataException($"{repository}'s {within} holds no {InstalledMods.ManifestFile}: a repository's mod gives its own manifest in its {Released} folder.");
        long total = files.Values.Sum();
        long downloaded = 0;
        progress.Report(0);

        // Several at once, as each is a request of its own and most are small; the first that fails gives up the rest.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        using var room = new SemaphoreSlim(AtOnce);
        async Task<(string Path, byte[] Bytes)> One(string file)
        {
            string path = $"{within}/{file}";
            await room.WaitAsync(stop.Token);
            try
            {
                byte[] bytes = await github.Get(FileOf(repository, mod.Commit, path), length =>
                {
                    downloaded += length;
                    progress.Report(total == 0 ? 0 : Math.Min(1, (double)downloaded / total));
                }, stop.Token);
                RefusePointer(bytes, path);
                return (file, bytes);
            }
            catch
            {
                stop.Cancel();
                throw;
            }
            finally
            {
                room.Release();
            }
        }

        return await Task.WhenAll(files.Keys.Select(One));
    }

    /// <summary>
    /// Installs <paramref name="mod"/> into <paramref name="mods"/> from the <paramref name="files"/> of its folder
    /// (<see cref="Download"/>), with its manifest as the repository's gives it. Nothing is changed where it cannot be installed.
    /// </summary>
    /// <param name="mods">The player's installed mods, which it joins, or takes the place of an earlier one of its id in.</param>
    /// <param name="mod">The mod as it was found in its repository's list.</param>
    /// <param name="files">Each file by its path within the mod.</param>
    /// <exception cref="InvalidDataException">A file lies outside the mod, or what it needs cannot be read.</exception>
    public static InstalledMod Install(InstalledMods mods, RepositoryMod mod, IReadOnlyList<(string Path, byte[] Bytes)> files)
    {
        ArgumentNullException.ThrowIfNull(mods);
        ArgumentNullException.ThrowIfNull(mod);
        return mods.Install(staging => Fill(staging, mod.Id, files), (mod.Repository, mod.Revision));
    }

    /// <summary>Downloads <paramref name="mod"/>'s files (<see cref="Download"/>) and installs it into <paramref name="mods"/> from them.</summary>
    /// <param name="mods">The player's installed mods, which it joins, or takes the place of an earlier one of its id in.</param>
    /// <param name="mod">The mod as it was found in its repository's list.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <param name="progress">Told a share from 0 to 1, again and again as the bytes come.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">It cannot be downloaded or installed as it is.</exception>
    public static async Task<InstalledMod> Install(InstalledMods mods, RepositoryMod mod, GitHub github, IProgress<double> progress)
    {
        IReadOnlyList<(string Path, byte[] Bytes)> files = await Download(mod, github, progress);
        InstalledMod installed = await Task.Run(() => Install(mods, mod, files));
        progress.Report(1);
        return installed;
    }

    /// <summary>
    /// Puts a mod's <paramref name="files"/> in the folder <paramref name="staging"/> as the mod is installed, as they are,
    /// its own manifest (<see cref="InstalledMods.ManifestFile"/>) among them, and checks that the manifest is the mod's.
    /// </summary>
    /// <param name="staging">An empty folder, put in place as the mod once it is filled.</param>
    /// <param name="id">The id the repository's list has the mod under, which its manifest must give.</param>
    /// <param name="files">Each file by its path within the mod, written unchanged.</param>
    /// <exception cref="InvalidDataException">A file lies outside the mod, the mod gives no manifest, or its manifest gives another id.</exception>
    public static void Fill(string staging, string id, IEnumerable<(string Path, byte[] Bytes)> files)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(files);
        foreach ((string path, byte[] bytes) in files)
            File.WriteAllBytes(InstalledMods.PlaceIn(staging, path), bytes);
        string manifest = InstalledMods.PlaceIn(staging, InstalledMods.ManifestFile);
        if (!File.Exists(manifest))
            throw new InvalidDataException($"The mod \"{id}\" gives no {InstalledMods.ManifestFile} of its own.");
        if (InstalledMods.ManifestOf(File.ReadAllText(manifest)).Id is var given && given != id)
            throw new InvalidDataException($"The repository lists the mod as \"{id}\", and its {InstalledMods.ManifestFile} says it is \"{given}\".");
    }

    /// <summary>
    /// The preview pictures of <paramref name="mod"/>, in the order its manifest gives them, downloaded from its
    /// <c>Release</c> folder at the commit it was found at.
    /// </summary>
    /// <param name="mod">The mod as it was found in its repository's list; one with no previews asks GitHub nothing.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">A preview is not in its folder, is kept by Git LFS, or is no PNG.</exception>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    public static async Task<IReadOnlyList<Image>> Previews(RepositoryMod mod, GitHub github, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(mod);
        IReadOnlyList<string> previews = mod.Manifest.Previews ?? [];
        if (previews.Count == 0)
            return [];
        string within = WithinOf(mod);
        IReadOnlyDictionary<string, long> files = await ReleaseFiles(mod, github, cancel);
        var pictures = new List<Image>();
        foreach (string preview in previews)
        {
            if (!files.ContainsKey(preview))
                throw new InvalidDataException($"{mod.Repository}'s {within} has no {preview}, which its {Folder}/{Manifest} names as a preview.");
            string path = $"{within}/{preview}";
            byte[] bytes = await github.Get(FileOf(mod.Repository, mod.Commit, path), cancel);
            RefusePointer(bytes, path);
            pictures.Add(PictureOf(bytes, preview));
        }

        return pictures;
    }

    /// <summary>
    /// Those of <paramref name="mods"/> that have a clip (<see cref="ModClip"/>) no larger than one may be, with none of them
    /// brought. Each repository is asked once, for what its folder of clips holds: GitHub answers only so many requests an hour.
    /// </summary>
    /// <param name="mods">Mods as <see cref="List"/> found them.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="Engine.Json.JsonReadException">What it answered is no list of a folder.</exception>
    public static async Task<IReadOnlyList<RepositoryMod>> WithClips(IReadOnlyList<RepositoryMod> mods, GitHub github, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(mods);
        var with = new List<RepositoryMod>();
        foreach (IGrouping<(string Repository, string Commit), RepositoryMod> held in mods.GroupBy(static mod => (mod.Repository, mod.Commit)))
        {
            if (!s_clips.TryGetValue(held.Key, out IReadOnlySet<string>? clips))
            {
                try
                {
                    clips = ClipsIn(await Text($"{GitHub.Api}/repos/{held.Key.Repository}/contents/{Folder}/{Clips}?ref={held.Key.Commit}", github, cancel));
                }
                catch (GitHubNotFoundException)
                {
                    // It has no folder of clips.
                    clips = new HashSet<string>();
                }

                s_clips[held.Key] = clips;
            }

            with.AddRange(held.Where(mod => clips.Contains(mod.Id)));
        }

        return with;
    }

    /// <summary>The mods with a clip in each repository as it was at a commit, which never changes, once read.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Repository, string Commit), IReadOnlySet<string>> s_clips = new();

    /// <summary>The ids of the mods whose clips are in a folder of them, of those no larger than a clip may be.</summary>
    /// <param name="listed">The folder as GitHub lists it: each thing in it with its name, its type and its size.</param>
    /// <exception cref="Engine.Json.JsonReadException">It is not JSON.</exception>
    public static IReadOnlySet<string> ClipsIn(string listed)
    {
        ArgumentNullException.ThrowIfNull(listed);
        var reader = new Engine.Json.JsonReader(listed);
        var clips = new HashSet<string>(StringComparer.Ordinal);
        reader.BeginArray();
        while (reader.NextItem())
        {
            var entry = new Engine.Values.GitHubEntryData();
            entry.ReadJson(reader);
            if (entry.Type == "file" && entry.Size <= ModClip.Most && entry.Name.EndsWith(ModClip.Ending, StringComparison.Ordinal))
                clips.Add(entry.Name[..^ModClip.Ending.Length]);
        }

        reader.End();
        return clips;
    }

    /// <summary>The files in the clip of <paramref name="mod"/>, one that has one (<see cref="WithClips"/>), brought alone, with none of the mod's own files.</summary>
    /// <param name="mod">The mod as it was found in its repository's list.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">It is no clip, or is kept by Git LFS.</exception>
    public static async Task<IReadOnlyList<(string Path, byte[] Bytes)>> Clip(RepositoryMod mod, GitHub github, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(mod);
        string path = $"{Folder}/{Clips}/{mod.Id}{ModClip.Ending}";
        byte[] clip = await github.Get(FileOf(mod.Repository, mod.Commit, path), cancel);
        RefusePointer(clip, path);
        return ModClip.FilesIn(clip);
    }

    /// <summary>The picture of the PNG <paramref name="png"/>, the mod's file <paramref name="path"/>.</summary>
    /// <param name="png">The file's bytes.</param>
    /// <param name="path">Its path within the mod, named in the error where it is no PNG.</param>
    /// <exception cref="InvalidDataException">It is no PNG.</exception>
    public static Image PictureOf(byte[] png, string path)
    {
        var picture = new Image();
        Error read = picture.LoadPngFromBuffer(png);
        return read == Error.Ok ? picture : throw new InvalidDataException($"The mod's preview {path} cannot be read as a PNG: {read}.");
    }

    /// <summary>The path in its repository of the <c>Release</c> folder of <paramref name="mod"/>.</summary>
    private static string WithinOf(RepositoryMod mod) => $"{Folder}/{mod.Id}/{Released}";

    /// <summary>
    /// The files of the <c>Release</c> folder of <paramref name="mod"/>, each by its path there, with its size: those its
    /// repository's list gives, GitHub asked nothing (#5820), or, where the list gives none, those GitHub's API says the
    /// folder holds.
    /// </summary>
    /// <param name="mod">The mod, whose repository's tree is gone down folder by folder from the commit it was found at where its files are not listed.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">The folder is not there, GitHub gave it cut short, or it holds a submodule.</exception>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    public static async Task<IReadOnlyDictionary<string, long>> ReleaseFiles(RepositoryMod mod, GitHub github, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(mod);
        if (mod.Files is { } listed)
            return listed;
        string repository = mod.Repository;
        string within = WithinOf(mod);
        string sha = mod.Tree;
        foreach (string step in within.Split('/'))
        {
            sha = (await Tree(repository, sha, whole: false, github, cancel)).Tree.FirstOrDefault(entry => entry.Path == step && entry.Type == "tree")?.Sha
                ?? throw new InvalidDataException($"{repository} has no folder {within}, which its {Folder}/{Manifest} names.");
        }

        Engine.Values.GitHubTreeData folder = await Tree(repository, sha, whole: true, github, cancel);
        if (folder.Truncated)
            throw new InvalidDataException($"GitHub gave {repository}'s {within} cut short.");
        if (folder.Tree.FirstOrDefault(entry => entry.Type == "commit") is { } submodule)
            throw new InvalidDataException($"{repository}'s {within}/{submodule.Path} is a submodule, which a mod cannot hold.");
        return folder.Tree.Where(entry => entry.Type == "blob").ToDictionary(file => file.Path,
            file => file.Size ?? throw new InvalidDataException($"GitHub gave {repository}'s {within}/{file.Path} no size."), StringComparer.Ordinal);
    }

    /// <summary>
    /// Updates <paramref name="mod"/> from the repository its manifest names, read as a game of version
    /// <paramref name="running"/> reads it: installs it as the repository has it where its revision there is later than the
    /// one installed, and gives null where it is not. <paramref name="progress"/> is told how much of the install is done
    /// (<see cref="Install"/>).
    /// </summary>
    /// <param name="mods">The player's installed mods, which the update is installed into.</param>
    /// <param name="mod">The mod as it is installed now.</param>
    /// <param name="running">The game's own version; null for a developer's build, which has none.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <param name="progress">Told a share from 0 to 1; not at all where there is no update.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">The repository offers it no more, or it cannot be installed.</exception>
    /// <exception cref="InvalidOperationException">The mod names no repository.</exception>
    public static async Task<InstalledMod?> Update(InstalledMods mods, InstalledMod mod, NuGetVersion? running, GitHub github, IProgress<double> progress)
    {
        return await UpdateOf(mod, running, github) is { } update ? await Install(mods, update, github, progress) : null;
    }

    /// <summary>
    /// The update of <paramref name="mod"/> the repository its manifest names offers, read as a game of version
    /// <paramref name="running"/> reads it: the mod as the repository has it, where its revision there is another than the one
    /// installed (<see cref="RepositoryMod.Updates"/>); null where it is not.
    /// </summary>
    /// <param name="mod">The mod as it is installed now, whose manifest must name a repository.</param>
    /// <param name="running">The game's own version; null for a developer's build, which has none.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <exception cref="IOException">GitHub could not be asked, or did not answer.</exception>
    /// <exception cref="InvalidDataException">The repository offers it no more, or its list is wrong.</exception>
    /// <exception cref="InvalidOperationException">The mod names no repository.</exception>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    public static async Task<RepositoryMod?> UpdateOf(InstalledMod mod, NuGetVersion? running, GitHub github, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(mod);
        string repository = mod.Source ?? throw new InvalidOperationException($"The mod \"{mod.Id}\" was installed from no repository to update from.");
        RepositoryMod offered = (await List(repository, running, github, cancel)).Mods.FirstOrDefault(each => each.Id == mod.Id)
            ?? throw new InvalidDataException($"{repository} offers no mod \"{mod.Id}\".");
        return offered.Updates(mod) ? offered : null;
    }

    /// <summary>Refuses <paramref name="bytes"/>, downloaded as the file at <paramref name="path"/>, where they are the pointer Git LFS leaves in a file's place.</summary>
    /// <param name="bytes">The file as GitHub served it, of which only the beginning is looked at.</param>
    /// <param name="path">The file's path in the repository, named in the error.</param>
    /// <exception cref="InvalidDataException">They are.</exception>
    public static void RefusePointer(byte[] bytes, string path)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.AsSpan().StartsWith(LfsPointer))
            throw new InvalidDataException($"{path} is kept by Git LFS, which a mod's files cannot be.");
    }

    /// <summary>
    /// The branch of the project's own repository a game of version <paramref name="running"/> reads its mods from: the one
    /// its release was made on. A release is tagged on its release branch, <c>release/vX.Y.0</c> for every X.Y.Z; a
    /// pre-release, and a developer's build with no version, on main.
    /// </summary>
    /// <param name="running">The game's own version; null for a developer's build.</param>
    public static string ProjectBranch(NuGetVersion? running) =>
        running is null || running.IsPreRelease ? "main" : $"release/v{running.Major}.{running.Minor}.0";

    /// <summary>The trees read so far. A tree's hash is of what it holds, so one never changes, and GitHub answers only so many requests an hour.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Repository, string Sha, bool Whole), Engine.Values.GitHubTreeData> s_trees = new();

    /// <summary>The tree <paramref name="sha"/> of <paramref name="repository"/>; <paramref name="whole"/>, with everything beneath it.</summary>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    private static async Task<Engine.Values.GitHubTreeData> Tree(string repository, string sha, bool whole, GitHub github, CancellationToken cancel)
    {
        if (s_trees.TryGetValue((repository, sha, whole), out Engine.Values.GitHubTreeData? known))
            return known;
        var tree = new Engine.Values.GitHubTreeData();
        tree.Deserialize(await Text($"{GitHub.Api}/repos/{repository}/git/trees/{sha}{(whole ? "?recursive=1" : "")}", github, cancel));
        return s_trees[(repository, sha, whole)] = tree;
    }

    /// <summary>Where the file <paramref name="path"/> of <paramref name="repository"/> is served as it was at <paramref name="commit"/>.</summary>
    /// <param name="repository">As GitHub writes its name.</param>
    /// <param name="commit">The commit's git hash.</param>
    /// <param name="path">From the repository's top, its folders divided by slashes; written into the address escaped.</param>
    private static string FileOf(string repository, string commit, string path) =>
        $"{Files}/{repository}/{commit}/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}";

    /// <summary>What GitHub answers at an address, read as UTF-8 text.</summary>
    /// <param name="url">The address, of its API or of a file.</param>
    /// <param name="github">GitHub, as the game asks it.</param>
    /// <param name="cancel">Cancelled to give it up; nothing is then answered.</param>
    private static async Task<string> Text(string url, GitHub github, CancellationToken cancel) => System.Text.Encoding.UTF8.GetString(await github.Get(url, cancel));
}
