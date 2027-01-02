using Godot;

namespace Engine.Content;

/// <summary>
/// Loads the game's assets: art, sound, room layouts and data files, each named by its path within the assets tree.
/// It is the one place that turns such a path into what is read, and it reads the game's assets through what the
/// game's definition gives (<see cref="IAssetResolver"/>), wherever they are. A picture's path is its name: the picture
/// is stored once, by what it shows, with every flip and rotation of it, and its name turned into its file and the turn
/// that makes it from the file by the tree's list of names, read whole as the library is made
/// (<see cref="PictureNames"/>, <see cref="PictureTurn"/>, #4749). The mods switched on are laid over the tree, the
/// first over the rest (<see cref="LayOver"/>, #4860): a file is read from the first that holds it, in place of the
/// tree's file or picture of the same name, and a data file's values from the first that gives each key, the list of
/// the pictures' names among them, and a picture's stored file from the first that holds it.
/// </summary>
public sealed class ContentLibrary
{
    /// <summary>The folder <paramref name="arguments"/> name after <paramref name="argument"/>, as an absolute path; null when none does.</summary>
    /// <param name="arguments">The program's arguments, of which the first that begins so is taken.</param>
    /// <param name="argument">What the argument begins with, its "=" with it; the folder is the rest.</param>
    /// <exception cref="ArgumentException">The argument names no folder.</exception>
    /// <exception cref="DirectoryNotFoundException">There is no folder where it names.</exception>
    public static string? AskedFolder(IEnumerable<string> arguments, string argument)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string? asked = arguments.FirstOrDefault(each => each.StartsWith(argument, StringComparison.Ordinal));
        if (asked is null)
            return null;
        string folder = asked[argument.Length..];
        if (folder.Length == 0)
            throw new ArgumentException($"\"{asked}\" names no folder.");
        folder = Path.GetFullPath(folder);
        return Directory.Exists(folder) ? folder : throw new DirectoryNotFoundException($"There is no folder at {folder}, as \"{asked}\" asks.");
    }

    /// <summary>
    /// The game's own folder, which its saves and its mods are in: the folder of the exported game's executable, or on
    /// Android the game's own folder of the device's storage, which a computer can copy into and the game needs no
    /// permission to read, or on macOS Godot's user folder, as an update replaces the application whole and macOS may
    /// run a downloaded one from a copy that cannot be written to (#5359); the project's folder in the editor.
    /// </summary>
    public static string GameFolder =>
#if TOOLS
        ProjectSettings.GlobalizePath("res://");
#else
        OS.GetName() switch
        {
            "Android" => OS.GetSystemDir(OS.SystemDir.Documents, sharedStorage: false),
            "macOS" => Path.TrimEndingDirectorySeparator(ProjectSettings.GlobalizePath("user://")),
            _ => Path.GetDirectoryName(OS.GetExecutablePath()) ?? throw new InvalidOperationException("The game's executable has no folder."),
        };
#endif

    /// <summary>
    /// The textures loaded and kept, by their files (<see cref="TextureKey"/>), each with the stretch of play it was last
    /// asked for in: names that show the same picture share one. A library and those made from it for a set of graphics
    /// share them.
    /// </summary>
    private readonly LoadedPictures _textures;

    /// <summary>The textures a library keeps, and the stretch of play now under way (<see cref="LetGoOfUnusedPictures"/>).</summary>
    private sealed class LoadedPictures
    {
        /// <summary>The textures, by their files (<see cref="TextureKey"/>), each with the stretch of play it was last asked for in.</summary>
        public Dictionary<string, (Texture2D Texture, int Stretch)> ByPath { get; } = new(StringComparer.Ordinal);

        /// <summary>The textures kept for as long as the library, never let go of between rooms (<see cref="LoadKeptTexture"/>).</summary>
        public HashSet<string> Kept { get; } = new(StringComparer.Ordinal);

        /// <summary>The stretch of play now under way, a room's, counted from 0 (<see cref="LetGoOfUnusedPictures"/>).</summary>
        public int Stretch { get; set; }

        /// <summary>The pictures of rooms' tiles read so far, as images, by their files (<see cref="TextureKey"/>, <see cref="TileSurfaces"/>).</summary>
        public Dictionary<string, PictureSurfaces> Tiles { get; } = new(StringComparer.Ordinal);

        /// <summary>The colours of the pictures asked for so far, by their files (<see cref="Palette"/>).</summary>
        public Dictionary<string, Color[]> Palettes { get; } = new(StringComparer.Ordinal);

        /// <summary>The colours the pictures asked for so far are drawn in on average, by their files (<see cref="AverageColour"/>).</summary>
        public Dictionary<string, Color?> Averages { get; } = new(StringComparer.Ordinal);

        /// <summary>The pictures asked for so far as things of the game showed them, by their files, colours and mirroring (<see cref="Shown"/>).</summary>
        public Dictionary<string, ShownPicture> Shown { get; } = new(StringComparer.Ordinal);

        /// <summary>Those shown with a limb turned, by the same, the limb and where the picture lay (<see cref="MostBent"/>).</summary>
        public Dictionary<(string Shown, Actors.Components.PictureBend Limb, Vector2I Offset), ShownPicture> ShownBent { get; } = [];

        /// <summary>
        /// The tree with the folders laid over it flattened: the file every path reads and every data file's values,
        /// worked out whole before anything is read, so nothing is looked for on the disk while the game runs (#4883).
        /// </summary>
        public required AssetTree Assets { get; set; }

        /// <summary>Each picture asked for so far and the name of its map of regions, by name; none where it has none (<see cref="RegionsOf"/>).</summary>
        public Dictionary<string, string?> RegionMaps { get; } = new(StringComparer.Ordinal);

        /// <summary>Each picture's map by each name, by the picture's name; null for a picture with none (<see cref="MapOf"/>).</summary>
        public Dictionary<(string Path, string Map), string?> Maps { get; } = [];

        /// <summary>Each picture's front part by the picture's name; null for one with none (<see cref="FrontOf"/>).</summary>
        public Dictionary<string, string?> Fronts { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// The pictures others are drawn from, read as images as large as their files are, by their names: many pictures share
        /// a few parts, read once for as long as what is laid over the tree stays (<see cref="DrawnFromParts"/>).
        /// </summary>
        public Dictionary<string, Image> Parts { get; } = new(StringComparer.Ordinal);

        /// <summary>The font files asked for so far, by their paths (<see cref="LoadFont"/>); none before one is.</summary>
        public Dictionary<string, FontFile>? Fonts { get; set; }

        /// <summary>The folders laid over the tree, first first, as absolute paths; none while none are (<see cref="LayOver"/>).</summary>
        public IReadOnlyList<string> Layers { get; set; } = [];

        /// <summary>How many times <see cref="Layers"/> has changed, shared by every library drawn from the one it was laid on.</summary>
        public int Layings { get; set; }

        /// <summary>The shaders of the looks laid, by their files' paths (<see cref="LookShaders"/>).</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, Shader> LookShaders { get; } = new(StringComparer.Ordinal);

        /// <summary>The scene each definition asked for so far names, by its path (<see cref="SceneOf"/>).</summary>
        public Dictionary<string, string> DefinedScenes { get; } = new(StringComparer.Ordinal);

        /// <summary>The frames of the pieces of music played from their notes so far, by their files' paths (<see cref="PlayNotes"/>).</summary>
        public Dictionary<string, byte[]> PlayedNotes { get; } = new(StringComparer.Ordinal);

        /// <summary>The code of the folders laid over the tree.</summary>
        public Mods.ModCode Code { get; set; } = new();
    }

    /// <summary>
    /// The scenes loaded so far, by path, by every library of the process: Godot's loader finds a scene, and the
    /// resources it carries, by its path from anywhere, so a scene is kept for as long as the process runs, however
    /// many libraries come and go in it.
    /// </summary>
    private static readonly Dictionary<string, PackedScene> Scenes = new(StringComparer.Ordinal);

    /// <summary>The pictures by their names, as the folders laid over the tree lay them. A library and those made from it share them.</summary>
    private PictureNames Pictures => _textures.Assets.Pictures;

    /// <summary>What a picture's path has put for <see cref="GraphicsPlaceholder"/>; empty for a library that puts nothing.</summary>
    private readonly string _graphics = "";

    /// <summary>
    /// What stands in a picture's path for the set of graphics a room is drawn with. Something that looks different
    /// from one set of graphics to another, as a door's cap does, keeps a picture for each set and names them all by
    /// one path with this in it.
    /// </summary>
    public const string GraphicsPlaceholder = "{graphics}";

    /// <summary>
    /// What opens, in a picture's path, the name of a thing whose colouring the set of graphics says (#5514, #5515, #5540):
    /// <c>objects/door_cap/{colouring:blue_cap}/left.png</c>. Several sets draw a thing in the same colours, so a picture
    /// is named for its colouring and not once for each set; the set's own file, <see cref="ColouringsFile"/>, says which
    /// colouring of each thing it shows.
    /// </summary>
    public const string ColouringOpening = "{colouring:";

    /// <summary>The file of a set of graphics that says which colouring of each thing the set shows (<see cref="ColouringOpening"/>).</summary>
    public const string ColouringsFile = "tiles/{graphics}/colourings.json";

    /// <summary>
    /// A library reading the assets <paramref name="assets"/> over <paramref name="own"/>, the project's own data
    /// files by their paths (<see cref="OwnFiles"/>); none for assets that are all there is.
    /// </summary>
    /// <param name="assets">The game's assets, every one of which is found, and every data file read, as the library is made.</param>
    /// <param name="own">The text of each of the project's own data files, by its path in the tree; null for none.</param>
    public ContentLibrary(IAssetResolver assets, IReadOnlyDictionary<string, string>? own = null)
    {
        ArgumentNullException.ThrowIfNull(assets);
        _textures = new LoadedPictures { Assets = AssetTree.Of(assets, own ?? new Dictionary<string, string>()) };
    }

    /// <summary>A library reading what another reads, and sharing all it has loaded, for one set of graphics (<see cref="DrawnWith"/>).</summary>
    /// <param name="whole">The library it is made from.</param>
    /// <param name="graphics">The name of the set; empty for none.</param>
    private ContentLibrary(ContentLibrary whole, string graphics)
    {
        _textures = whole._textures;
        _graphics = graphics;
        PlayersTrackForms = whole.PlayersTrackForms;
    }

    /// <summary>
    /// A library of the same tree with nothing laid over it yet, which keeps what it loads to itself: for another game beside
    /// the one played, with mods of its own laid.
    /// </summary>
    public ContentLibrary WithNothingLaid() => new(this, new LoadedPictures { Assets = _textures.Assets.LaidOver([]) });

    /// <summary>
    /// Tells <paramref name="told"/> each path asked of this library, and of those made from it afterwards
    /// (<see cref="WithNothingLaid"/>), whether or not there is a file for it: for what finds which of a mod's files a
    /// stretch of play reads (<see cref="ModClip"/>).
    /// </summary>
    /// <param name="told">Called from whatever thread asks; null to tell no one again.</param>
    internal void TellAsked(Action<string>? told) => _textures.Assets.Asked = told;

    private ContentLibrary(ContentLibrary of, LoadedPictures textures)
    {
        PlayersTrackForms = of.PlayersTrackForms;
        _textures = textures;
    }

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
    /// This library as a room drawn with the set of graphics named <paramref name="graphics"/> reads it: the same
    /// files, with that name put for <see cref="GraphicsPlaceholder"/> in the path of every picture loaded and every
    /// file read.
    /// </summary>
    /// <param name="graphics">The name of the set, as a room's file gives it; empty for a library that puts none.</param>
    public ContentLibrary DrawnWith(string graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        return graphics == _graphics ? this : new ContentLibrary(this, graphics);
    }

    /// <summary>The library for the running program, reading the assets its game's definition gives (<see cref="Core.GameDefinition.Assets"/>) over the project's own files.</summary>
    public static ContentLibrary ForProject() => new(Core.GameDefinition.OfProject().Assets(), OwnFiles.All);

#if TOOLS
    /// <summary>The editor's library, made the first time it is asked for (<see cref="ForEditor"/>).</summary>
    private static ContentLibrary? _forEditor;

    /// <summary>The library Godot's editor shows the project's scenes from, one for all of them, its own files as they were when it was first asked for or last replaced.</summary>
    public static ContentLibrary ForEditor => _forEditor ??= new(Core.GameDefinition.OfProject().Assets(), OwnFiles.Read());

    /// <summary>The project's own file at <paramref name="path"/>, with no mod laid over it; null where it has none.</summary>
    /// <param name="path">The file's path in the tree.</param>
    internal string? OwnText(string path) => _textures.Assets.BeneathLayers(path);

    /// <summary>Reads <paramref name="text"/> for the project's own file at <paramref name="path"/> from now on, as it was just saved.</summary>
    /// <param name="path">The file's path in the tree.</param>
    /// <param name="text">What the file now holds.</param>
    internal void ReplaceOwn(string path, string text)
    {
        _textures.Assets = _textures.Assets.WithOwn(path, text).LaidOver(_textures.Layers);
        _textures.Layings++;
    }
#endif

    /// <summary>The world's rooms, the mods' among them, each by its file's path (<see cref="World.RoomBuilder"/>), in order.</summary>
    public IReadOnlyList<string> Rooms =>
        [.. FilesWithin(World.RoomBuilder.Folder).Where(file => file.EndsWith(World.RoomBuilder.Ending, StringComparison.Ordinal)).Select(file => $"{World.RoomBuilder.Folder}/{file}")];

    /// <summary>The scene what is defined by the file at <paramref name="definition"/> is made from (<see cref="DefinitionData"/>).</summary>
    /// <param name="definition">The definition's path in the tree.</param>
    /// <returns>The scene's path in the project.</returns>
    /// <exception cref="ContentException">There is no such file, or it names no scene.</exception>
    public string SceneOf(string definition)
    {
        if (_textures.DefinedScenes.TryGetValue(definition, out string? known))
            return known;
        DefinitionData data = Data<DefinitionData>(definition);
        return _textures.DefinedScenes[definition] = data.Scene ?? throw _textures.Assets.Wrong(definition, "", "names no scene, so nothing can be made from it");
    }

    /// <summary>
    /// Makes a thing from the definition at <paramref name="definition"/>: its scene, instantiated, and
    /// <paramref name="forEditing"/> kept being that scene's, so that only what is set on it is its own.
    /// </summary>
    /// <param name="definition">The definition's path in the tree.</param>
    /// <param name="forEditing">Whether it goes on being an instance of its scene, as Godot's editor needs it to be.</param>
    /// <returns>The scene's root, in no tree yet; the definition's values are not given to it here.</returns>
    /// <exception cref="ContentException">There is no such definition, or it names no scene.</exception>
    public Node MakeFrom(string definition, bool forEditing = false)
    {
        string scene = SceneOf(definition);
        if (forEditing)
            return LoadScene(scene).Instantiate(PackedScene.GenEditState.Instance);
        string code = CodeOfDefinition(definition);
        if (code.Length == 0)
            return LoadScene(scene).Instantiate();
        Node made = Mods.ModClass.SceneOf(scene, LoadScene(scene)).Instantiate();
        // A thing with no data file of its own, as an item, is told its code here.
        if (made is World.RoomObject placed)
            placed.Code = code;
        return made;
    }

    /// <summary>The file of a mod's code that the definition at <paramref name="definition"/> names; empty for none.</summary>
    /// <param name="definition">The definition's path in the tree; empty for a thing with none.</param>
    internal string CodeOfDefinition(string definition) => definition.Length == 0 ? "" : Data<DefinitionData>(definition).Code ?? "";

    /// <summary>Makes an enemy from the definition at <paramref name="definition"/>, whose values it reads as it enters a room.</summary>
    /// <param name="definition">The definition's path in the tree.</param>
    /// <exception cref="ContentException">There is no such definition, or it defines no enemy.</exception>
    public Actors.Enemy MakeEnemy(string definition)
    {
        Node made = MakeFrom(definition);
        if (made is not Actors.Enemy enemy)
        {
            made.Free();
            throw _textures.Assets.Wrong(definition, "scene", "defines no enemy");
        }

        enemy.DataFile = definition;
        return enemy;
    }

    /// <summary>Every definition of what is made from the scene at <paramref name="scene"/>, by its path, in order.</summary>
    /// <param name="scene">The scene's path in the project, as definitions write it.</param>
    internal IReadOnlyList<string> DefinitionsOf(string scene) => [.. _textures.Assets.DataHolding(scene).Where(path => SceneOf(path) == scene).Order(StringComparer.Ordinal)];

    /// <summary>Whether the assets tree holds a file at <paramref name="path"/>, or a picture by that name, or a folder laid over it does.</summary>
    /// <param name="path">A path in the tree, a picture's told by its ending ".png".</param>
    public bool Has(string path) => Replacement(path) is not null
        || (IsPicture(path) ? Pictures.Has(ForSet(path)) || LaidBeside(path) is not null : _textures.Assets.TryGetFile(ForSet(path), out _));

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
    /// The functions of the file of code at <paramref name="path"/>, with the mod's code they are part of (#4979): the
    /// first folder laid over the tree that holds it. The game's own assets hold no code.
    /// </summary>
    /// <param name="path">The file's path in the mod, as "code/hopper.luau".</param>
    /// <param name="runFor">What it is to be run for, which says which files of code may be asked for.</param>
    /// <returns>The code of the mod that holds it, and the file's number there.</returns>
    /// <exception cref="ContentException">No folder laid over the tree holds it.</exception>
    /// <remarks>
    /// A control scheme's code, which a saved game does not keep its mod for, plays nothing else: only for
    /// <see cref="Mods.ModCodeFor.Controls"/> is it given. A look's, in <c>looks/</c>, is given for
    /// <see cref="Mods.ModCodeFor.Looks"/> alone, and is all that is given for it, run apart from the rest of its mod's code
    /// and requiring none of it, so that a look cannot reach play through it (#5311).
    /// </remarks>
    internal (Mods.ModThings Mod, int Module) LoadCode(string path, Mods.ModCodeFor runFor = Mods.ModCodeFor.Play)
    {
        bool forLooks = runFor == Mods.ModCodeFor.Looks;
        if (runFor != Mods.ModCodeFor.Controls && path.StartsWith(Input.ControlScheme.Folder + "/", StringComparison.Ordinal))
            throw new ContentException(path, "is a control scheme's code, and nothing else goes by it.");
        if (IsLooksCode(path) != forLooks)
            throw new ContentException(path, forLooks ? "is no look's code: a look's code is in looks/." : "is a look's code, and nothing else goes by it.");
        string file = Replacement(path) ?? throw new ContentException(path, "is a file of code that no mod laid over the assets holds.");
        string folder = LaidFolderOf(path)!;
        return _textures.Code.Load(path, folder, Path.GetFullPath(file), required => CodeOf(required, folder, forLooks), OptionsOf(folder), forLooks);
    }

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
    /// The code of each folder laid over the tree that holds <see cref="EventsFile"/>, with the file's number there: the
    /// folder laid over all the rest last.
    /// </summary>
    /// <exception cref="Mods.ModCodeException">One of them cannot be run.</exception>
    internal IReadOnlyList<(Mods.ModThings Mod, int Module)> LoadEventCode()
    {
        var all = new List<(Mods.ModThings Mod, int Module)>();
        foreach (string folder in _textures.Layers.Reverse())
        {
            // The tree knows only the first folder's file at a path; each folder's own is read from the folder.
            string file = Path.GetFullPath(Path.Combine(folder, EventsFile));
            if (File.Exists(file))
                all.Add(_textures.Code.Load(EventsFile, folder, file, required => CodeOf(required, folder, forLooks: false), OptionsOf(folder), forLooks: false));
        }

        return all;
    }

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

    /// <summary>Whether <paramref name="path"/> names a picture, which is found by its name (<see cref="PictureNames"/>) rather than as a file.</summary>
    /// <param name="path">A path in the tree, told by its ending alone.</param>
    private static bool IsPicture(string path) => path.EndsWith(".png", StringComparison.Ordinal);

    /// <summary>
    /// The names, without their ".json", of the data files directly in the folder at <paramref name="folder"/> of the
    /// tree and of the folders laid over it, in order of their names: the files of a kind the tree holds however many of,
    /// as the languages are, a mod's among them.
    /// </summary>
    /// <param name="folder">The folder's path in the tree; the files of folders within it are not named.</param>
    /// <exception cref="ContentException">Neither the tree nor a folder laid over it has such a folder.</exception>
    public IReadOnlyList<string> DataNamesIn(string folder)
    {
        string[] files = [.. _textures.Assets.FilesWithin(ForSet(folder))];
        if (files.Length == 0)
            throw new ContentException(folder, "is not a folder of the assets folder, nor of a mod laid over it.");
        return [.. files.Where(file => !file.Contains('/', StringComparison.Ordinal) && file.EndsWith(".json", StringComparison.Ordinal))
            .Select(file => file[..^".json".Length]).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Every file under the folder at <paramref name="folder"/>, in the folders laid over the tree and in the tree, by its
    /// path below that folder, its folders parted by "/", in order: a file in several is named once, as it is read from
    /// the first that holds it (<see cref="FileOf"/>). A folder none holds has no files.
    /// </summary>
    /// <param name="folder">The folder's path in the tree.</param>
    public IReadOnlyList<string> FilesWithin(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return [.. _textures.Assets.FilesWithin(ForSet(folder)).Order(StringComparer.Ordinal)];
    }

    /// <summary>What the file read for <paramref name="path"/> holds: that of the first folder laid over the tree that holds it, or the assets'.</summary>
    /// <param name="path">A path in the tree.</param>
    /// <exception cref="ContentException">Neither holds it.</exception>
    public byte[] ReadBytes(string path) => ReadFile(path);

    /// <summary>
    /// Where the file read for <paramref name="path"/> is: the absolute path of the first folder laid over the tree's
    /// that holds it, or where the assets say theirs is (<see cref="IAssetResolver.Where"/>). Two names that are read
    /// from one file are in one place.
    /// </summary>
    /// <param name="path">A path in the tree, a picture's by its name.</param>
    /// <exception cref="ContentException">Neither holds it.</exception>
    public string WhereOf(string path) => RequireFile(path);

    /// <summary>What the file read for <paramref name="path"/> holds, as text (<see cref="ReadBytes"/>).</summary>
    /// <param name="path">A path in the tree.</param>
    /// <exception cref="ContentException">Neither a folder laid over the tree nor the assets hold it.</exception>
    public string ReadText(string path) => AssetTree.TextOf(ReadFile(path));

    /// <summary>
    /// The file a mod switched on holds for <paramref name="path"/>, as an absolute path: the first folder laid over the
    /// tree that holds it. What reads files beside it by their places, as a filter's shaders beside its preset, reads
    /// them so; the assets' own files are in no folder, and are read through the library.
    /// </summary>
    /// <param name="path">A path in the tree.</param>
    /// <exception cref="ContentException">No mod switched on holds it.</exception>
    public string ModFileOf(string path) => Replacement(path) ?? throw new ContentException(path, "is a file of no mod switched on.");

    /// <summary>
    /// The data file at <paramref name="path"/> as the class <typeparamref name="T"/> it is written as: its JSON read once, as
    /// it is first asked for, and the one <typeparamref name="T"/> given every reader after, which none changes. Where
    /// folders laid over the tree hold the file too, its values are theirs key by key, the first that gives a key giving its
    /// value, and a key none gives the tree's (<see cref="Engine.Json.JsonLayers"/>), as they were laid when the assets were
    /// flattened (<see cref="AssetTree"/>).
    /// </summary>
    /// <exception cref="ContentException">Neither the tree nor a folder laid over it holds the file, or the values are not that class written as JSON.</exception>
    /// <typeparam name="T">The class the file is written as.</typeparam>
    /// <param name="path">The data file's path in the tree.</param>
    public T Data<T>(string path)
        where T : class, Engine.Json.IJsonDocument, new() => Data(path, static () => new T());

    /// <summary>
    /// The data file at <paramref name="path"/> as the class <paramref name="make"/> makes, a <typeparamref name="T"/> or one
    /// derived from it, as <see cref="Data{T}(string)"/> reads it: the one filled where none of that class is read yet.
    /// </summary>
    /// <exception cref="ContentException">Neither the tree nor a folder laid over it holds the file, or the values are not that class written as JSON.</exception>
    /// <typeparam name="T">The class the caller has it as.</typeparam>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="make">Makes an empty one of the class it is to be read as, called each time and used only the first.</param>
    public T Data<T>(string path, Func<T> make)
        where T : class, Engine.Json.IJsonDocument
    {
        ArgumentNullException.ThrowIfNull(make);
        T made = make();
        return Read(path, made.GetType(), values =>
        {
            made.Deserialize(values);
            return made;
        });
    }

    /// <summary>
    /// The data file at <paramref name="path"/> as <paramref name="read"/> makes it of its JSON, read once, as
    /// <see cref="Data{T}(string)"/> is: for a file read as no class of its own, one <paramref name="read"/> for each <typeparamref name="T"/>.
    /// </summary>
    /// <exception cref="ContentException">Neither the tree nor a folder laid over it holds the file, or <paramref name="read"/> cannot read it.</exception>
    /// <typeparam name="T">What it is made into, and is kept by.</typeparam>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="read">Makes it of the text of its JSON.</param>
    public T Read<T>(string path, Func<string, T> read)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(read);
        return Read(path, typeof(T), read);
    }

    /// <summary>
    /// The data file at <paramref name="path"/> as <paramref name="read"/> makes it, kept by its path and
    /// <paramref name="type"/>; a value that cannot be read is told of with the place in a mod that gives it.
    /// </summary>
    /// <typeparam name="T">The class the caller has it as.</typeparam>
    /// <param name="path">The data file's path in the tree, its set of graphics not yet put in.</param>
    /// <param name="type">The class it is made as, which may be one derived from <typeparamref name="T"/>.</param>
    /// <param name="read">Makes it of the text of its JSON.</param>
    /// <exception cref="ContentException">There is no such file, or <paramref name="read"/> cannot read it.</exception>
    private T Read<T>(string path, Type type, Func<string, T> read)
        where T : notnull
    {
        string set = ForSet(path);
        AssetTree assets = _textures.Assets;
        try
        {
            return assets.Read(set, type, read);
        }
        catch (Engine.Json.JsonReadException exception)
        {
            throw assets.Wrong(set, exception.Path, exception.Message, exception);
        }
    }

    /// <summary>
    /// Reads the data file at <paramref name="path"/> through <paramref name="read"/> as the tree has it and then as each
    /// folder laid over it does, the first over the rest last, each by itself: for what each of them adds to, and not only
    /// takes the place of, what those beneath it give.
    /// </summary>
    /// <param name="path">The data file's path in the tree.</param>
    /// <param name="read">Takes one layer's values in, and the folder that gives them, null for the tree; called once for each, on top of what it took before.</param>
    /// <exception cref="ContentException">One of them cannot be read.</exception>
    internal void ReadLayers(string path, Action<Engine.Json.JsonObject, string?> read)
    {
        foreach ((string text, string? folder) in _textures.Assets.LayersOf(path))
        {
            try
            {
                read(Engine.Json.JsonValue.Parse(text) as Engine.Json.JsonObject ?? throw new Engine.Json.JsonReadException("", 1, "is not an object"), folder);
            }
            catch (Engine.Json.JsonReadException wrong)
            {
                throw new ContentException(path, wrong.Message, wrong) { InMod = folder is null ? null : new ModPlace(folder, path, wrong.Line) };
            }
        }
    }

    /// <summary>
    /// Makes what <paramref name="make"/> makes from the values of the data file at <paramref name="path"/>, naming the
    /// file in a failure of the values to make it.
    /// </summary>
    /// <param name="path">The data file the values came from, which the failure names.</param>
    /// <param name="make">What makes it; an <see cref="InvalidDataException"/> it throws is the values' failure, and any other goes on as it is.</param>
    /// <exception cref="ContentException">The values cannot make it.</exception>
    public static void Made(string path, Action make)
    {
        ArgumentNullException.ThrowIfNull(make);
        Made(path, () =>
        {
            make();
            return true;
        });
    }

    /// <inheritdoc cref="Made(string, Action)"/>
    public static T Made<T>(string path, Func<T> make)
    {
        ArgumentNullException.ThrowIfNull(make);
        try
        {
            return make();
        }
        catch (InvalidDataException exception)
        {
            throw new ContentException(path, exception.Message, exception);
        }
    }

    /// <summary>What a file of code a mod holds ends in.</summary>
    public const string CodeEnding = ".luau";

    /// <summary>What a picture's map of regions is named: the picture's own name with this in place of its ending.</summary>
    public const string RegionMapEnding = ".regions.png";

    /// <summary>
    /// The scene at <paramref name="path"/>, a path of the project's. A scene is loaded once and kept for as long as
    /// the process runs, and everything made from a scene named by its path is made from this one: a room, a shot's
    /// projectile, a weapon's. A scene loaded for one use and let go is found again by Godot's loader for as long as
    /// it exists, and one found after the collector has taken its managed half and before its finalizer has run has
    /// none: for a scene that is an error in the log, and for the scripted resources a scene carries (a room's
    /// versions and their conditions) it ends the process. The loader finds them from any library, so a library let
    /// go must not take its scenes with it, as a run of checks making a library for each play found: kept for the
    /// process, a scene and what it carries live as long as they can be asked for.
    /// </summary>
    /// <param name="path">The scene's path, as "res://game/objects/gate/gate.tscn".</param>
    /// <exception cref="InvalidOperationException">There is no scene at the path.</exception>
    public PackedScene LoadScene(string path)
    {
        if (Scenes.TryGetValue(path, out PackedScene? loaded))
            return loaded;
        PackedScene scene = ResourceLoader.Load<PackedScene>(path)
            ?? throw new InvalidOperationException($"There is no scene at \"{path}\".");
        Scenes[path] = scene;
        return scene;
    }

    /// <summary>
    /// The picture at <paramref name="path"/>, as a texture. A picture is loaded once and shared while it is kept
    /// (<see cref="LetGoOfUnusedPictures"/>). A picture with a map
    /// of regions beside it (the same name ending <see cref="RegionMapEnding"/>: greys, each pixel as far from white
    /// as the number of the region the picture's pixel there lies in) is a texture drawn with that map as its
    /// specular texture, which whatever changes its colours region by region reads (<see cref="Ui.Recolouring"/>).
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D LoadTexture(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.ByPath.TryGetValue(key, out (Texture2D Texture, int) loaded))
        {
            _textures.ByPath[key] = (loaded.Texture, _textures.Stretch);
            return loaded.Texture;
        }

        PictureSurfaces read = ReadSurfaces(path);

        // The specular texture is the map of regions, read by whatever changes a picture's colours region by region; it
        // gives no shine. Each is drawn at the picture's size in the game's pixels, whatever size its file is (#4759).
        Vector2I? size = Pictures.SizeOf(path);
        Texture2D texture = new CanvasTexture
        {
            DiffuseTexture = Sized(read.Picture, size),
            NormalTexture = Sized(read.Surface, size),
            SpecularTexture = read.Regions is { } regions ? Sized(regions, size) : null,
            SpecularColor = Colors.Black,
        };
        _textures.ByPath[key] = (texture, _textures.Stretch);
        return texture;
    }

    /// <summary>
    /// The font file at <paramref name="path"/>, a TrueType or OpenType font, as a mod's look writes in one (#5471): read once and kept until
    /// the mods are laid again. It is drawn with hard edges and never helped out by a font of the system's, so that one drawn on a grid of
    /// pixels stays on it.
    /// </summary>
    /// <exception cref="ContentException">There is no such file, or it is no font.</exception>
    public FontFile LoadFont(string path)
    {
        path = ForSet(path);
        Dictionary<string, FontFile> fonts = _textures.Fonts ??= new(StringComparer.Ordinal);
        if (fonts.TryGetValue(path, out FontFile? loaded))
            return loaded;
        var font = new FontFile
        {
            Data = ReadFile(path),
            Antialiasing = TextServer.FontAntialiasing.None,
            Hinting = TextServer.Hinting.None,
            SubpixelPositioning = TextServer.SubpixelPositioning.Disabled,
            DisableEmbeddedBitmaps = true,
            AllowSystemFallback = false,
        };
        if (font.GetFaceCount() < 1)
            throw new ContentException(path, "is no font: a TrueType or OpenType font file is wanted.");
        return fonts[path] = font;
    }

    /// <summary>
    /// <paramref name="image"/> as a texture drawn at <paramref name="size"/>, in the game's pixels, where that is not
    /// its own: a picture redrawn at a higher resolution shows its finer detail at the size it is drawn at in the game,
    /// the window being drawn at its own resolution (#4759). Drawn at its own size where it has none given.
    /// </summary>
    /// <param name="image">The picture as its file has it.</param>
    /// <param name="size">The size it is drawn at, in the game's pixels; null for its own.</param>
    private static ImageTexture Sized(Image image, Vector2I? size)
    {
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        if (size is { } drawn && drawn != image.GetSize())
            texture.SetSizeOverride(drawn);
        return texture;
    }

    /// <summary>
    /// What tells one loaded picture from another, for the picture named <paramref name="path"/> (its set of graphics
    /// put in): its file and its map of regions' file, each with the turn it is read by, which names that show the same
    /// pixels with the same map share.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    private string TextureKey(string path) => RegionsOf(path) is { } regions
        ? $"{Stored(path)}|{Stored(regions)}"
        : Stored(path);

    /// <summary>
    /// The picture at <paramref name="path"/> alone, its own colours and clearness, as a shader samples a picture it is
    /// given: the texture <see cref="LoadTexture"/> draws with, without the surface and regions drawn beside it.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D LoadPicture(string path) =>
        ((CanvasTexture)LoadTexture(path)).DiffuseTexture ?? throw new InvalidOperationException($"The picture \"{path}\" has no colours.");

    /// <summary>
    /// Ends a stretch of play (a room's) and begins the next, letting go of each picture kept that nothing draws now
    /// and that was not asked for in the stretch ending: one asked for again is loaded again. Kept for ever, every
    /// picture of a long session stays on the graphics card, until a device runs out of room for them (#4103).
    /// </summary>
    public void LetGoOfUnusedPictures()
    {
        // The library's own hold on a texture is its one reference; a texture drawn by anything has more.
        foreach ((string path, (Texture2D texture, int stretch)) in _textures.ByPath.ToArray())
        {
            if (stretch < _textures.Stretch && texture.GetReferenceCount() <= 1 && !_textures.Kept.Contains(path))
                _textures.ByPath.Remove(path);
        }

        _textures.Stretch++;
    }

    /// <summary>
    /// A picture of a room's tiles as images, four bytes a pixel, as <see cref="LoadTexture"/> makes a texture of them:
    /// the picture, the map of how its surface faces, and its map of regions where it has one beside it. For whatever
    /// packs many pictures into one texture (<see cref="World.TileAtlas"/>) and reads where a tile is drawn. Each is read
    /// once and kept for as long as the library, by it and those made from it, in memory and never on the graphics
    /// card: every room read each of its tiles' pictures from its file as it was entered, twice, most of the time
    /// entering it took (#4439). Whoever asks reads them and changes nothing of them. One redrawn larger is read here a
    /// game pixel to a pixel; what draws it asks for <see cref="TileSurfacesDrawn"/>.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public PictureSurfaces TileSurfaces(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.Tiles.TryGetValue(key, out PictureSurfaces? known))
            return known;
        PictureSurfaces read = ReadSurfaces(path, Pictures.SizeOf(path));
        read.Picture.Convert(Image.Format.Rgba8);
        return _textures.Tiles[key] = read;
    }

    /// <summary>
    /// The colours a picture is drawn in, the most used first, its clear pixels passed over: for what a look throws in the
    /// colours of what it came from (#5311), a tile, an enemy or an item. Worked out the first time it is asked for, from the
    /// file the picture is read from now, as the mods laid over the assets have it: a picture of a room's tiles from what
    /// <see cref="TileSurfaces"/> keeps of it, any other read from its file once (<see cref="ReadPicture"/>), never from the
    /// graphics card; and kept until the mods are laid again.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <returns>Each colour once, wholly opaque; a pixel less than half opaque counts as clear.</returns>
    public IReadOnlyList<Color> Palette(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.Palettes.TryGetValue(key, out Color[]? known))
            return known;
        byte[] pixels = PixelsOfFile(path, key);
        var used = new Dictionary<int, (int Count, int First)>();
        for (int at = 0; at + 3 < pixels.Length; at += 4)
        {
            if (pixels[at + 3] < 128)
                continue;
            int colour = pixels[at] << 16 | pixels[at + 1] << 8 | pixels[at + 2];
            used[colour] = used.TryGetValue(colour, out (int Count, int First) seen) ? (seen.Count + 1, seen.First) : (1, at);
        }

        // The most used first, and of those used alike, the first met: the same picture gives the same colours each time.
        return _textures.Palettes[key] = [.. used.OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Value.First)
            .Select(pair => Color.Color8((byte)(pair.Key >> 16), (byte)(pair.Key >> 8), (byte)pair.Key))];
    }

    /// <summary>
    /// The colour a picture is drawn in on average, each pixel counted by how much of it is drawn: for a look that takes the
    /// colour of a liquid's picture (#5311), as #5267's water does. Worked out the first time it is asked for, from the file
    /// the picture is read from now, as <see cref="Palette"/> is, never from the graphics card; and kept until the mods are
    /// laid again. None for a picture with nothing drawn.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Color? AverageColour(string path)
    {
        path = ForSet(path);
        string key = TextureKey(path);
        if (_textures.Averages.TryGetValue(key, out Color? known))
            return known;
        byte[] pixels = PixelsOfFile(path, key);
        float red = 0, green = 0, blue = 0, drawn = 0;
        for (int at = 0; at + 3 < pixels.Length; at += 4)
        {
            float alpha = pixels[at + 3] / 255f;
            (red, green, blue, drawn) = (red + pixels[at] * alpha, green + pixels[at + 1] * alpha, blue + pixels[at + 2] * alpha, drawn + alpha);
        }

        return _textures.Averages[key] = drawn == 0 ? null : new Color(red / drawn / 255f, green / drawn / 255f, blue / drawn / 255f);
    }

    /// <summary>
    /// The picture at <paramref name="path"/> as a thing of the game showed it, for a look that draws it or reads its pixels
    /// (#5311): each colour changed as <paramref name="swaps"/> change it, in the order a thing's change of colours looks
    /// through them (<see cref="Ui.Recolouring.Live"/>), region by region where the picture has a map of regions, the first
    /// change that holds for a pixel shown and its pixel drawn that much less opaque, as the shader that changes a thing's
    /// colours shows it; a limb of it turned as <paramref name="bend"/> says; turned about its middle by <paramref name="tilt"/> degrees, on the game's own pixels, over the
    /// rectangle it then lies within; and mirrored left to right where <paramref name="mirrored"/>. Worked out the first time it is asked
    /// for, from the picture's file and its map of regions as the mods laid over the assets have them, never from the graphics
    /// card; and kept by picture, changes, tilt and mirroring until the mods are laid again, but only the last
    /// <see cref="MostBent"/> or fewer of those with a limb turned, which may turn a little more each update.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <param name="swaps">The changes of colours it was shown with; none for its own colours.</param>
    /// <param name="mirrored">Whether it was shown mirrored left to right.</param>
    /// <param name="tilt">How far it was shown turned about its middle, in degrees clockwise before it was mirrored.</param>
    /// <param name="bend">The limb of it that was shown turned, and where the picture's top left lay from its thing's own place before it was mirrored, which is where the limb's places are measured from; none where it was shown whole.</param>
    public ShownPicture Shown(string path, IReadOnlyList<Shared.ColourSwap> swaps, bool mirrored, int tilt = 0, (Actors.Components.PictureBend Limb, Vector2I Offset)? bend = null)
    {
        ArgumentNullException.ThrowIfNull(swaps);
        path = ForSet(path);
        string key = $"{TextureKey(path)}|{(mirrored ? "mirrored" : "")}|{tilt}|{string.Join(";", swaps.Select(swap => $"{swap.From.ToHtml(false)}>{swap.To.ToHtml(true)}@{swap.Region}"))}";
        if (bend is { } asked ? _textures.ShownBent.TryGetValue((key, asked.Limb, asked.Offset), out ShownPicture? known) : _textures.Shown.TryGetValue(key, out known))
            return known;
        (byte[] pixels, byte[]? regions, Vector2I size) = PixelsAndRegionsOf(path);
        if (bend is { } bent)
            (pixels, regions) = Actors.Components.BentPictures.Of((pixels, regions), size, bent.Limb, mirrored, bent.Offset, bent.Limb.From is { } lent ? PixelsAndRegionsOf(ForSet(lent.Picture)) : null);
        (int width, int height) = (size.X, size.Y);

        Vector2I corner = Vector2I.Zero;
        int?[]? turned = null;
        if (tilt != 0)
        {
            (Rect2I within, turned) = Actors.Components.TurnedPixels.Places(pixels, new Vector2I(width, height), tilt);
            (corner, width, height) = (within.Position, within.Size.X, within.Size.Y);
        }

        var colours = new Color[width * height];
        var drawn = new bool[width * height];
        byte[] shown = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x, to = y * width + (mirrored ? width - 1 - x : x);
                if ((turned is null ? at : turned[at]) is not { } pixel)
                    continue;
                int from = pixel * 4;
                var colour = Color.Color8(pixels[from], pixels[from + 1], pixels[from + 2], pixels[from + 3]);
                int region = regions is null ? 0 : 255 - regions[from];
                foreach (Shared.ColourSwap swap in swaps)
                {
                    if ((swap.Region == Shared.ColourSwap.Everywhere || swap.Region == region)
                        && swap.From.R8 == colour.R8 && swap.From.G8 == colour.G8 && swap.From.B8 == colour.B8)
                    {
                        colour = swap.To with { A = colour.A * swap.To.A };
                        break;
                    }
                }

                (colours[to], drawn[to]) = (colour, pixels[from + 3] >= 128);
                (shown[to * 4], shown[to * 4 + 1], shown[to * 4 + 2], shown[to * 4 + 3]) = ((byte)colour.R8, (byte)colour.G8, (byte)colour.B8, (byte)colour.A8);
            }
        }

        Texture2D texture = ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rgba8, shown));
        var made = new ShownPicture(corner, width, height, colours, drawn, texture);
        if (bend is not { } turnedLimb)
            return _textures.Shown[key] = made;
        if (_textures.ShownBent.Count >= MostBent)
            _textures.ShownBent.Clear();
        return _textures.ShownBent[(key, turnedLimb.Limb, turnedLimb.Offset)] = made;
    }

    /// <summary>The most pictures shown with a limb turned that are kept for looks at once.</summary>
    private const int MostBent = 256;

    /// <summary>The pixels of a picture's file and of its map of regions, four bytes each, none where it has no map, and the size of both.</summary>
    /// <param name="path">The picture's path in the tree, its set of graphics put in.</param>
    private (byte[] Pixels, byte[]? Regions, Vector2I Size) PixelsAndRegionsOf(string path)
    {
        Image picture = ReadPicture(path);
        if (RegionsOf(path) is not { } map)
            return (picture.GetData(), null, picture.GetSize());
        Image regions = AtGameSize(ReadImage(map), picture.GetSize());
        regions.Convert(Image.Format.Rgba8);
        return (picture.GetData(), regions.GetData(), picture.GetSize());
    }

    /// <summary>
    /// A picture as a thing of the game showed it (<see cref="Shown"/>): where it lies, how wide and high it is, the colour of each of its
    /// pixels as shown, row by row from its top left as it is drawn, whether each is drawn (at least half opaque in the
    /// picture's own file), and the texture a look draws it with.
    /// </summary>
    /// <param name="From">Where its top left lies from the picture's own as it is drawn unturned; nought where it is not tilted.</param>
    /// <param name="Width">How wide it is, in the game's pixels.</param>
    /// <param name="Height">How high it is, in the game's pixels.</param>
    /// <param name="Colours">The colour of each pixel as shown, row by row from the top left.</param>
    /// <param name="Drawn">For each of the same pixels, whether the picture's file has it at least half opaque.</param>
    /// <param name="Texture">The picture as shown, to be drawn.</param>
    public sealed record ShownPicture(Vector2I From, int Width, int Height, IReadOnlyList<Color> Colours, IReadOnlyList<bool> Drawn, Texture2D Texture);

    /// <summary>
    /// The pixels of the picture at <paramref name="path"/> (kept by <paramref name="key"/>), four bytes each, red, green, blue and
    /// how much is drawn: a picture of a room's tiles from what <see cref="TileSurfaces"/> keeps of it, any other read from its
    /// file (<see cref="ReadPicture"/>).
    /// </summary>
    /// <param name="path">The picture's path in the tree, its set of graphics put in.</param>
    /// <param name="key">What it is kept by (<see cref="TextureKey"/>).</param>
    private byte[] PixelsOfFile(string path, string key) =>
        (_textures.Tiles.TryGetValue(key, out PictureSurfaces? tile) ? tile.Picture : ReadPicture(path)).GetData();

    /// <summary>
    /// A picture of a room's tiles as images, as <see cref="TileSurfaces"/> reads it, but for drawing: one redrawn larger
    /// than its size in the game's pixels has its file's every pixel (#5100). Such a one is read from its file each time
    /// it is asked for, and whoever asks keeps it: kept here, every tile of a long session would stay in memory at its
    /// larger size.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public PictureSurfaces TileSurfacesDrawn(string path)
    {
        PictureSurfaces read = TileSurfaces(path);
        if (!read.Resized)
            return read;
        PictureSurfaces whole = ReadSurfaces(ForSet(path));
        whole.Picture.Convert(Image.Format.Rgba8);
        return whole;
    }

    /// <summary>
    /// A picture as images, read from its files: the picture, the map of how its surface faces, and its map of regions
    /// where it has one beside it; each at <paramref name="atSize"/>, the picture's size in the game's pixels, where one
    /// is given (<see cref="AtGameSize"/>), or else as its files are.
    /// </summary>
    /// <param name="path">The picture's path in the tree, its set of graphics put in.</param>
    /// <param name="atSize">The size each is brought to, in the game's pixels; null to leave them as their files are.</param>
    private PictureSurfaces ReadSurfaces(string path, Vector2I? atSize = null)
    {
        Image image = ReadImage(path);
        bool resized = atSize is { } size && size != image.GetSize();
        image = AtGameSize(image, atSize);
        string? regions = RegionsOf(path);

        // A map of regions is written in greys, one value a pixel; it is read as every picture is, four bytes a pixel, its
        // grey in each colour.
        Image? regionImage = regions is null ? null : AtGameSize(ReadImage(regions), atSize);
        regionImage?.Convert(Image.Format.Rgba8);

        // Every picture carries a map of how its surface faces, worked out from its own shape and shading, so that a
        // light falling on it picks out its edges and bevels (the experiment of #3999).
        return new PictureSurfaces(image, SurfaceOf(image), regionImage, resized);
    }

    /// <summary>
    /// The name of the map of regions of the picture named <paramref name="path"/>, beside it, or null where it has none.
    /// Looked for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree; a map of regions itself has none.</param>
    private string? RegionsOf(string path)
    {
        if (!_textures.RegionMaps.TryGetValue(path, out string? regions))
        {
            string beside = Path.ChangeExtension(path, null) + RegionMapEnding;
            _textures.RegionMaps[path] = regions = !path.EndsWith(RegionMapEnding, StringComparison.Ordinal) && Has(beside) ? beside : null;
        }

        return regions;
    }

    /// <summary>
    /// A picture as images: the picture, the map of how its surface faces, and its map of regions or none; and whether the
    /// picture's file is of another size than the one it was read at.
    /// </summary>
    /// <param name="Picture">Its own colours, with nothing of its surface or regions in them.</param>
    /// <param name="Surface">How its surface faces, a normal map of the same size.</param>
    /// <param name="Regions">Its map of regions, a grey for each pixel; null for a picture with none.</param>
    /// <param name="Resized">Whether its file is of another size than the one it was read at.</param>
    public sealed record PictureSurfaces(Image Picture, Image Surface, Image? Regions, bool Resized);

    /// <summary>
    /// The picture at <paramref name="path"/>, read as a plain image with nothing beside it, four bytes a pixel: for a
    /// picture that is light itself rather than something light falls on (a hot room's glow), which needs no map of how
    /// its surface faces, and which its reader changes as it goes. Read each time it is asked for; whoever asks keeps it.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <returns>A new image, at the picture's size in the game's pixels.</returns>
    public Image ReadPicture(string path)
    {
        path = ForSet(path);
        Image image = AtGameSize(ReadImage(path), Pictures.SizeOf(path));
        image.Convert(Image.Format.Rgba8);
        return image;
    }

    /// <summary>
    /// <paramref name="image"/>, a picture read from its file, at <paramref name="size"/>, its size in the game's pixels,
    /// where that is given and is not its own: for code that reads a picture's pixels, which reads them a game pixel to
    /// a pixel however large a player has redrawn the picture (#4812). Each game pixel is read as the file's pixel at
    /// its place, so that a picture redrawn larger pixel for pixel reads as its original, and a map's values (a map of
    /// regions' greys) stay whole. Changed in place.
    /// </summary>
    /// <param name="image">The picture, which is itself changed.</param>
    /// <param name="size">Its size in the game's pixels; null to leave it as it is.</param>
    /// <returns>The same image.</returns>
    private static Image AtGameSize(Image image, Vector2I? size)
    {
        if (size is { } game && game != image.GetSize())
            image.Resize(game.X, game.Y, Image.Interpolation.Nearest);
        return image;
    }

    /// <summary>
    /// The pixels of a picture loaded as a texture (<see cref="LoadTexture"/>, <see cref="LoadPicture"/>, or a map of
    /// one), its own colours where it is drawn with maps beside it, a game pixel to a pixel: at the size it is drawn at
    /// in the game, however large its file (#4812). For code that reads a picture's pixels. A copy, whoever asks keeps it.
    /// </summary>
    /// <param name="texture">The texture, read back from the graphics card.</param>
    public static Image PixelsOf(Texture2D texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        Texture2D own = texture is CanvasTexture { DiffuseTexture: { } diffuse } ? diffuse : texture;
        Image image = own.GetImage() ?? throw new InvalidOperationException("The texture has no pixels to read.");
        return AtGameSize(image, (Vector2I)own.GetSize());
    }

    /// <summary>
    /// What the front part of a picture of a room's tiles, or of what lies behind a room, is named: the picture's
    /// own name with this in place of its ending.
    /// </summary>
    public const string FrontEnding = ".front.png";

    /// <summary>
    /// The name of a picture's emission map, the map most glows go by (<see cref="LoadMapOf"/>): the picture's own pixels
    /// where it gives off light of its own, clear elsewhere (a door cap's surface in its colour, not the metal band
    /// behind it).
    /// </summary>
    public const string EmissionMap = "emission";

    /// <summary>
    /// The map named <paramref name="map"/> of the picture at <paramref name="path"/>, as a texture, or null for a
    /// picture with none: what of the picture glows by that map, beside it named as it is with the map's name before its
    /// ending (<c>x.emission.png</c> beside <c>x.png</c>). A picture may have several, each for a glow of its own: a
    /// flying enemy's jet flame, which lights what is about it, and its eye (<c>eye</c>), which lights nothing. Looked
    /// for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <param name="map">The map's name, as <see cref="EmissionMap"/>.</param>
    public Texture2D? LoadMapOf(string path, string map) => MapOf(path, map) is { } found ? LoadTexture(found) : null;

    /// <summary>The path of the map named <paramref name="map"/> beside the picture at <paramref name="path"/> (<see cref="LoadMapOf"/>), or null where it has none. Looked for once.</summary>
    /// <param name="path">The picture's path in the tree; a map itself has no map of its own name.</param>
    /// <param name="map">The map's name, as <see cref="EmissionMap"/>.</param>
    public string? MapOf(string path, string map)
    {
        path = ForSet(path);
        if (!_textures.Maps.TryGetValue((path, map), out string? found))
        {
            string ending = $".{map}.png";
            string beside = Path.ChangeExtension(path, null) + ending;
            _textures.Maps[(path, map)] = found = !path.EndsWith(ending, StringComparison.Ordinal) && Has(beside) ? beside : null;
        }

        return found;
    }

    /// <summary>
    /// The picture at <paramref name="path"/> as <see cref="LoadTexture"/> makes it, kept for as long as the library and
    /// those made from it: never let go of between rooms. For the player's own pictures, shown in every room, which were
    /// read again, and their surfaces worked out again, as the player came to show each again after a room they did not
    /// show it in (#4439). They are a bounded set, the player's alone, where #4103's leak grew without bound.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D LoadKeptTexture(string path)
    {
        Texture2D texture = LoadTexture(path);
        _textures.Kept.Add(TextureKey(ForSet(path)));
        return texture;
    }

    /// <summary>
    /// The part of the picture at <paramref name="path"/> that lies in front of the things standing in a room, as a
    /// texture, or null for a picture with none: a picture of a room's tiles, or of what lies behind a room, has
    /// that part beside it, named as it is with <see cref="FrontEnding"/> for its ending. Looked for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    public Texture2D? LoadFrontOf(string path)
    {
        return FrontOf(path) is { } front ? LoadTexture(front) : null;
    }

    /// <summary>
    /// The path of the part of the picture at <paramref name="path"/> that lies in front of the things standing in a
    /// room (<see cref="LoadFrontOf"/>), or null for a picture with none. Looked for once.
    /// </summary>
    /// <param name="path">The picture's path in the tree; a front part itself has none.</param>
    public string? FrontOf(string path)
    {
        path = ForSet(path);
        if (_textures.Fronts.TryGetValue(path, out string? known))
            return known;
        string front = Path.ChangeExtension(path, null) + FrontEnding;
        return _textures.Fronts[path] = !path.EndsWith(FrontEnding, StringComparison.Ordinal) && Has(front) ? front : null;
    }

    /// <summary>
    /// The picture named <paramref name="path"/>, read as an image: its file read and turned as the name shows it
    /// (<see cref="PictureNames.TurnOf"/>), or one drawn from its parts (<see cref="DrawnFromParts"/>).
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    /// <returns>A new image, as large as its file is.</returns>
    private Image ReadImage(string path)
    {
        if (PartsOf(path) is { } parts)
            return DrawnFromParts(path, parts);
        var image = new Image();
        if (image.LoadPngFromBuffer(ReadFile(path)) != Error.Ok)
            throw new ContentException(path, "is not a picture the game can read.");
        PictureTurns.Turn(image, TurnOf(path));
        return image;
    }

    /// <summary>
    /// The picture the game lays from <paramref name="pieces"/>, all of it turned by <paramref name="about"/> about the
    /// place the pieces' corners are measured from: its name, which every member here takes as it takes any picture's
    /// (<see cref="PictureNames.Laid"/>), and where its top left corner then lies from that place. One picture shown
    /// turned is one piece; several shown together are lit, coloured and seen as the one picture they make.
    /// </summary>
    /// <param name="pieces">Each piece: a picture's path in the tree, where its corner lies, and the turn it has in itself.</param>
    /// <param name="about">The turn of the whole about the place its pieces are measured from.</param>
    /// <exception cref="ContentException">A piece is no picture of the tree, or has no size.</exception>
    public (string Name, Vector2I At) Laid(IReadOnlyList<PicturePart> pieces, PictureTurn about)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        (PicturePart Piece, Rect2I Lies)[] turned = [.. pieces.Select(piece =>
        {
            string name = ForSet(piece.Picture);
            Vector2I size = piece.From?.Size ?? Pictures.SizeOf(name) ?? throw new ContentException(piece.Picture, "is a piece of a picture the game lays, and has no size.");
            if (piece.Turn.HasFlag(PictureTurn.SwapAxes))
                size = new Vector2I(size.Y, size.X);
            return (piece with { Picture = name, Turn = PictureTurns.Then(piece.Turn, about) }, PictureTurns.About(about, new Rect2I(piece.At, size)));
        })];
        Rect2I whole = turned.Select(each => each.Lies).Aggregate((all, lies) => all.Merge(lies));
        return (Pictures.Laid([.. turned.Select(each => each.Piece with { At = each.Lies.Position - whole.Position })], whole.Size), whole.Position);
    }

    /// <summary>The parts the picture named <paramref name="path"/> is drawn from; null for one in a file.</summary>
    /// <param name="path">The picture's path in the tree; one a mod lays a file over is in that file.</param>
    private IReadOnlyList<PicturePart>? PartsOf(string path) =>
        Replacement(path) is null && IsPicture(path) ? Pictures.PartsOf(ForSet(path)) ?? LaidBeside(path) : null;

    /// <summary>
    /// The parts of the picture named <paramref name="path"/> where it lies beside a picture the game lays from pieces
    /// (its part in front, a map of it): the picture each piece has beside it by that name, laid as the piece is, from
    /// the pieces that have one, in the tree or in a folder laid over it. Null for any other name, and where no piece
    /// has one.
    /// </summary>
    /// <param name="path">A picture's path in the tree.</param>
    /// <exception cref="ContentException">Some pieces have a map of regions and some none.</exception>
    private IReadOnlyList<PicturePart>? LaidBeside(string path)
    {
        if (Pictures.LaidFrom(ForSet(path)) is not { Between: { Length: > 0 } between } laid)
            return null;
        PicturePart[] having = [.. laid.Pieces.Select(piece => piece with { Picture = $"{piece.Picture[..^".png".Length]}.{between}.png" }).Where(piece => Has(piece.Picture))];
        if (having.Length > 0 && having.Length != laid.Pieces.Count && (between + ".png").EndsWith(RegionMapEnding, StringComparison.Ordinal))
            throw new ContentException(laid.Pieces[0].Picture, "is laid with pieces of which some have a map of regions and some none.");
        return having.Length > 0 ? having : null;
    }

    /// <summary>
    /// How large the picture named <paramref name="name"/> is in the game's pixels: what the list of names says, or,
    /// for one beside a picture that the list does not name (a map in a folder laid over the tree), that picture's size,
    /// which a picture beside one has. Null where neither says.
    /// </summary>
    /// <param name="name">A picture's path in the tree.</param>
    private Vector2I? GameSizeOf(string name)
    {
        string named = ForSet(name);
        if (Pictures.SizeOf(named) is { } size)
            return size;
        int dot = named.LastIndexOf('.', named.Length - ".png".Length - 1);
        return dot > named.LastIndexOf('/') ? GameSizeOf(named[..dot] + ".png") : null;
    }

    /// <summary>
    /// The picture named <paramref name="path"/> drawn from its parts: each, or the piece of it that is the part, turned by
    /// its turn and laid over those before it where it lies, clear where none is: a picture of no parts is clear all over. It is drawn as many pixels to a game
    /// pixel as the largest of their files has, so that one a player has redrawn larger (#4812) is shown as large as it is.
    /// A map of regions is not clear outside its picture's shape but white, the region that is none: so each part of one
    /// is laid only where the picture it is the map of is drawn, and the whole is white where none is.
    /// </summary>
    /// <param name="path">The picture's path in the tree, whose size in the game's pixels the list of names gives.</param>
    /// <param name="parts">Its parts, the first the furthest beneath.</param>
    private Image DrawnFromParts(string path, IReadOnlyList<PicturePart> parts)
    {
        Vector2I SizeOf(string name) => GameSizeOf(name) ?? throw new ContentException(name, "is drawn from parts, or one of them, but has no size.");
        (PicturePart Part, Image Read, Vector2I Size)[] drawn = [.. parts.Select(part => (part, PartRead(part.Picture), SizeOf(part.Picture)))];
        int scale = drawn.Select(each => Mathf.CeilToInt(Math.Max(each.Read.GetWidth() / (float)each.Size.X, each.Read.GetHeight() / (float)each.Size.Y))).DefaultIfEmpty(1).Max();
        Vector2I size = SizeOf(path) * scale;
        Image whole = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgba8);
        bool regions = path.EndsWith(RegionMapEnding, StringComparison.Ordinal);
        if (regions)
            whole.Fill(Colors.White);
        Image Laid(PicturePart part, Image read, Vector2I own)
        {
            var scaled = (Image)read.Duplicate();
            if (scaled.GetSize() != own * scale)
                scaled.Resize(own.X * scale, own.Y * scale, Image.Interpolation.Nearest);
            Image piece = part.From is { } from ? scaled.GetRegion(new Rect2I(from.Position * scale, from.Size * scale)) : scaled;
            PictureTurns.Turn(piece, part.Turn);
            return piece;
        }

        foreach ((PicturePart part, Image read, Vector2I own) in drawn)
        {
            Image piece = Laid(part, read, own);
            var all = new Rect2I(Vector2I.Zero, piece.GetSize());
            if (regions)
                whole.BlitRectMask(piece, Laid(part, PartRead(part.Picture[..^RegionMapEnding.Length] + ".png"), own), all, part.At * scale);
            else
                whole.BlendRect(piece, all, part.At * scale);
        }

        return whole;
    }

    /// <summary>The picture named <paramref name="path"/>, which others are drawn from, read once.</summary>
    /// <param name="path">The part's path in the tree.</param>
    /// <returns>The image kept, which the caller changes nothing of.</returns>
    private Image PartRead(string path)
    {
        string name = ForSet(path);
        if (!_textures.Parts.TryGetValue(name, out Image? read))
        {
            read = ReadImage(path);
            read.Convert(Image.Format.Rgba8);
            _textures.Parts[name] = read;
        }

        return read;
    }

    /// <summary>
    /// What tells the picture named <paramref name="path"/> from others: its file and the turn it is read by, or its
    /// name where it is drawn from parts.
    /// </summary>
    /// <param name="path">The picture's path in the tree.</param>
    private string Stored(string path) =>
        PartsOf(path) is null ? $"{RequireFile(path)}#{TurnOf(path)}" : $"parts:{ForSet(path)}";

    /// <summary>How steep a picture's surface is made from the change in its height from pixel to pixel.</summary>
    private const float SurfaceSteepness = 3f;

    /// <summary>
    /// The map of how a picture's surface faces, as a normal map in Godot's convention (right, up and toward the
    /// viewer as red, green and blue). The surface is taken to stand as high as each pixel is opaque, lifted a little
    /// more where it is bright, so a picture's outline and its lighter parts stand up from what is around them. Past its
    /// edge it is read as its mirror within, so its edge rises or falls no more than the picture does there: read as its
    /// edge pixel again, a dithered sheet that goes on into the next tile (falling sand) rose steeply at every tile's edge,
    /// and light showed every tile's edge, a grid (#4416).
    /// </summary>
    /// <param name="picture">The picture, which is not changed.</param>
    private static Image SurfaceOf(Image picture)
    {
        // Read as it is where it is already four bytes a pixel, as a picture read from its file is; otherwise a copy is.
        Image image = picture;
        if (image.IsCompressed() || image.GetFormat() != Image.Format.Rgba8)
        {
            image = (Image)picture.Duplicate();
            if (image.IsCompressed())
                image.Decompress();
            image.Convert(Image.Format.Rgba8);
        }

        int width = image.GetWidth(), height = image.GetHeight();
        byte[] colours = image.GetData();
        var heights = new float[width * height];
        for (int at = 0; at < heights.Length; at++)
        {
            int i = at * 4;
            float bright = (0.299f * colours[i] + 0.587f * colours[i + 1] + 0.114f * colours[i + 2]) / 255f;
            heights[at] = colours[i + 3] / 255f * (0.55f + 0.45f * bright);
        }

        // Worked out in plain arithmetic, a picture's every pixel, as Godot's own normalising works it. Each pixel's
        // neighbours either side are found once for the picture, and its rows are worked out side by side, each only
        // writing its own: a backdrop's map was most of the time its room took to come in (#4439).
        var normals = new byte[width * height * 4];
        int[] lefts = new int[width], rights = new int[width];
        for (int x = 0; x < width; x++)
            (lefts[x], rights[x]) = (Mirrored(x - 1, width), Mirrored(x + 1, width));
        System.Threading.Tasks.Parallel.For(0, height, y => SurfaceRow(heights, normals, lefts, rights, y, width, height));
        return Image.CreateFromData(width, height, false, Image.Format.Rgba8, normals);
    }

    /// <summary>Works out one row, <paramref name="y"/>, of a picture's map of how its surface faces (<see cref="SurfaceOf"/>).</summary>
    /// <param name="heights">How high the surface stands at each pixel, from 0 to 1, row by row.</param>
    /// <param name="normals">Where the row is written: four bytes a pixel, row by row.</param>
    /// <param name="lefts">For each column, the column to its left, mirrored at the edge.</param>
    /// <param name="rights">For each column, the column to its right, mirrored at the edge.</param>
    /// <param name="y">Which row is worked out, 0 being the top; the rows above and below it are read too, mirrored at the edge.</param>
    /// <param name="width">The picture's width, in pixels.</param>
    /// <param name="height">The picture's height, in pixels.</param>
    private static void SurfaceRow(float[] heights, byte[] normals, int[] lefts, int[] rights, int y, int width, int height)
    {
        int row = y * width, above = Mirrored(y - 1, height) * width, below = Mirrored(y + 1, height) * width;
        for (int x = 0; x < width; x++)
        {
            float across = (heights[row + rights[x]] - heights[row + lefts[x]]) * SurfaceSteepness;
            float down = (heights[below + x] - heights[above + x]) * SurfaceSteepness;
            float length = MathF.Sqrt(across * across + down * down + 1);
            int i = (row + x) * 4;
            normals[i] = (byte)Math.Round((-across / length * 0.5f + 0.5f) * 255);
            normals[i + 1] = (byte)Math.Round((down / length * 0.5f + 0.5f) * 255);
            normals[i + 2] = (byte)Math.Round((1 / length * 0.5f + 0.5f) * 255);
            normals[i + 3] = 255;
        }
    }

    /// <summary>A place along a picture <paramref name="length"/> pixels long, one past its edge read as its mirror within.</summary>
    /// <param name="at">The place, which may lie past either edge.</param>
    /// <param name="length">How many pixels there are along it.</param>
    private static int Mirrored(int at, int length) =>
        at < 0 ? Math.Min(-at, length - 1) : at >= length ? Math.Max(2 * length - 2 - at, 0) : at;

    /// <summary>A path as this library reads it: with its set of graphics put where the path leaves the set to be named.</summary>
    /// <param name="path">A path in the tree, <see cref="GraphicsPlaceholder"/> in it or not.</param>
    public string Named(string path) => ForSet(path);

    /// <summary>What a list of a sound's layers' files is named: the sound's own name with this in place of its ending.</summary>
    public const string SoundLayersEnding = ".layers.json";

    /// <summary>What a piece of music written as its notes is named: the piece's own name with this in place of its ending.</summary>
    public const string MusicNotesEnding = ".notes.json";

    /// <summary>The folder of the instruments music written as its notes is played on, each a WAV file by its name, with what else is told of it (<see cref="InstrumentData"/>) beside it.</summary>
    public const string InstrumentFolder = "instruments";

    /// <summary>The ending of a player's own track for a piece of music given as a WAV file.</summary>
    public const string WavEnding = ".wav";

    /// <summary>
    /// The forms a player's own track for a piece of music may be in beside a WAV file, as the game gives them
    /// (<see cref="Core.GameDefinition.PlayersTrackForms"/>); none until the game's session gives them.
    /// </summary>
    public IReadOnlyList<PlayersTrackForm> PlayersTrackForms { get; set; } = [];

    /// <summary>The endings a player's own track for a piece of music is found by, beside it (<see cref="LoadMusic"/>).</summary>
    private IEnumerable<string> PlayersTrackEndings => [.. PlayersTrackForms.Select(form => form.Ending), WavEnding, MusicNotesEnding];

    /// <summary>Whether a player's own track lies beside the music at <paramref name="path"/>, played in its place (<see cref="LoadMusic"/>).</summary>
    /// <param name="path">The music's path in the tree, by its own file's name.</param>
    public bool HasPlayersTrack(string path) => PlayersTrackEndings.Any(ending => Has(Path.ChangeExtension(path, ending)));

    /// <summary>Whether an Ogg Vorbis file is read as looping.</summary>
    private enum OggLoop
    {
        /// <summary>From the frame its comments give, and not at all where they give none: a sound effect's own file says.</summary>
        AsItsFileSays,

        /// <summary>From the frame its comments give, or from its start where they give none.</summary>
        Always,

        /// <summary>Not at all, whatever its comments give.</summary>
        Never,
    }

    /// <summary>
    /// How Godot's loader reads a player's WAV file: its frames as they are, uncompressed and untouched, and its loop
    /// as its loop marker gives it, none where it has none. The keys are those of Godot's importer of WAV files.
    /// </summary>
    private static readonly Godot.Collections.Dictionary WavAsItIs = new()
    {
        ["compress/mode"] = 0,
        ["edit/loop_mode"] = 0,
        ["edit/trim"] = false,
        ["edit/normalize"] = false,
        ["force/8_bit"] = false,
        ["force/mono"] = false,
        ["force/max_rate"] = false,
    };

    /// <summary>
    /// The sound at <paramref name="path"/>, an Ogg Vorbis file. One that says in its comments where it loops from
    /// (<see cref="OggVorbisHeaders.LoopStart"/>) plays to its end and goes on from there, over and over. A sound of
    /// several layers, each looping on its own (an old game's channels), is played as all of them together: its first
    /// layer is the file at the path and the rest lie beside it numbered before its ending, or, where the sound shares
    /// layers with another, it is a list of its layers' files in place of the file (<see cref="SoundLayersEnding"/>),
    /// so that each layer is kept once however many sounds play it.
    /// </summary>
    /// <param name="path">The sound's path in the tree, ending ".ogg" though it is a list of layers.</param>
    /// <returns>A new stream; the library keeps none.</returns>
    public AudioStream LoadSound(string path)
    {
        IReadOnlyList<string> files = LayersOf(path);
        if (files.Count == 1)
            return ReadOggVorbis(files[0], OggLoop.AsItsFileSays);
        AudioStream[] layers = [.. files.Select(file => ReadOggVorbis(file, OggLoop.AsItsFileSays))];
        var together = new AudioStreamSynchronized { StreamCount = layers.Length };
        for (int layer = 0; layer < layers.Length; layer++)
        {
            together.SetSyncStream(layer, layers[layer]);
            together.SetSyncStreamVolume(layer, 0);
        }

        return together;
    }

    /// <summary>
    /// The music at <paramref name="path"/>, an Ogg Vorbis file, looping where <paramref name="loops"/> says: the game
    /// says whether a piece loops, never its file, which a player may put their own in place of (#4781). Looping, it
    /// goes back from its end to the frame its comments give (<see cref="OggVorbisHeaders.LoopStart"/>), or to its
    /// start where they give none; played once, any loop its comments give is not read.
    /// <para>
    /// A player's own track for the piece, beside it and named as it is with another ending, is played in its place:
    /// a WAV file (<see cref="WavEnding"/>), the piece's notes (<see cref="MusicNotesEnding"/>) or a file of a form the
    /// game gives (<see cref="PlayersTrackForms"/>), the one that lies over the rest where several mods give one. Looping,
    /// a WAV file goes back to its loop marker, or its start where it has none, and notes to their start; played once, no
    /// loop is read. A form of the game's reads its own.
    /// </para>
    /// </summary>
    /// <param name="path">The music's path in the tree, by its own file's name.</param>
    /// <param name="loops">Whether it goes back from its end.</param>
    /// <returns>A new stream. The library keeps none, only the frames of a piece played from its notes, until what is laid over the tree changes.</returns>
    public AudioStream LoadMusic(string path, bool loops)
    {
        if (PlayersTrackOf(Path.ChangeExtension(path, null)) is not { } track)
            return ReadOggVorbis(path, loops ? OggLoop.Always : OggLoop.Never);
        if (track.EndsWith(MusicNotesEnding, StringComparison.Ordinal))
            return PlayNotes(track, loops);
        return PlayersTrackForms.FirstOrDefault(form => form.Ending == Path.GetExtension(track)) is { } form
            ? form.Read(track, ReadFile(track), loops)
            : ReadWav(track, loops);
    }

    /// <summary>
    /// The player's own track for the piece at <paramref name="stem"/>, its path with no ending; null where there is none.
    /// Where several mods give one, each of a form of its own, it is that of the one laid over the rest, as with any file.
    /// </summary>
    /// <param name="stem">The piece's path in the tree, with no ending.</param>
    /// <exception cref="ContentException">One mod gives two, over any other's: its own file is the one said to be wrong.</exception>
    private string? PlayersTrackOf(string stem)
    {
        string[] tracks = [.. PlayersTrackEndings.Select(ending => stem + ending).Where(Has).OrderBy(RankOf)];
        return tracks.Length > 1 && RankOf(tracks[0]) == RankOf(tracks[1])
            ? throw new ContentException(tracks[0], $"is one of two tracks its mod gives a piece of music, with {tracks[1]}; it is played from one.")
            : tracks.FirstOrDefault();
    }

    /// <summary>
    /// Plays every piece of music there is as its notes in the folder at <paramref name="folder"/> into its frames, which are
    /// kept (<see cref="LoadMusic"/>): so none is waited for as it is first heard, and one that cannot be played fails now.
    /// </summary>
    /// <param name="folder">The folder of the music.</param>
    /// <exception cref="ContentException">One cannot be played as it is written, or is one of two tracks its mod gives the piece.</exception>
    internal void PlayAllNotes(string folder)
    {
        foreach (string file in FilesWithin(folder).Where(file => file.EndsWith(MusicNotesEnding, StringComparison.Ordinal)))
        {
            string notes = $"{folder}/{file}";
            PlayersTrackOf(notes[..^MusicNotesEnding.Length]);
            PlayNotes(notes, loops: false).Dispose();
        }
    }

    /// <summary>
    /// The piece of music whose notes the file at <paramref name="file"/> gives, played on its instruments (<see
    /// cref="MusicNotes"/>): the file of the mod laid over the rest is read whole, as an audio file is, since one tune's notes
    /// on another's voices are neither.
    /// </summary>
    /// <param name="file">The file's path in the tree.</param>
    /// <param name="loops">Whether it goes back from its end to its start.</param>
    private AudioStreamWav PlayNotes(string file, bool loops)
    {
        string set = ForSet(file);
        if (!_textures.PlayedNotes.TryGetValue(set, out byte[]? heard))
        {
            (string text, string? folder) = _textures.Assets.LayersOf(set).Last();
            ContentException Wrong(Exception wrong, int line) => new(set, wrong.Message, wrong) { InMod = folder is null ? null : new ModPlace(folder, set, line) };
            try
            {
                var piece = new MusicNotesData();
                piece.Deserialize(text);
                heard = MusicNotes.Play(piece, ReadInstrument);
            }
            catch (Engine.Json.JsonReadException wrong)
            {
                throw Wrong(wrong, wrong.Line);
            }
            catch (MusicNotes.WrongException wrong)
            {
                throw Wrong(wrong, AssetTree.Reached(text, wrong.At).Line);
            }

            _textures.PlayedNotes[set] = heard;
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = MusicNotes.Rate,
            Stereo = true,
            Data = heard,
            LoopMode = loops ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopEnd = heard.Length / (2 * sizeof(short)),
        };
    }

    /// <summary>The sample of the instrument named <paramref name="name"/>, held by its loop marker where it has one; null where there is none.</summary>
    /// <param name="name">The instrument's name, its file's in the folder of them.</param>
    private MusicNotes.Sample? ReadInstrument(string name)
    {
        string file = $"{InstrumentFolder}/{name}{WavEnding}", told = $"{InstrumentFolder}/{name}.json";
        if (!Has(file))
            return null;
        double decay = Has(told) ? Data<InstrumentData>(told).Decay ?? 0 : 0;
        if (decay is not (>= 0 and <= MusicNotes.Longest))
            throw _textures.Assets.Wrong(ForSet(told), "decay", $"has {decay} as \"decay\", which is from 0 to {MusicNotes.Longest}.");
        AudioStreamWav sound = AudioStreamWav.LoadFromBuffer(ReadFile(file), WavAsItIs)
            ?? throw new ContentException(file, "is not a WAV file the game can read.");
        if (sound.Format != AudioStreamWav.FormatEnum.Format16Bits || sound.Stereo)
            throw new ContentException(file, "is an instrument's sample, which is one channel of 16 bits.");
        float[] frames = [.. System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(sound.Data).ToArray().Select(value => value / 32768f)];
        if (sound.LoopMode == AudioStreamWav.LoopModeEnum.Disabled)
            return new MusicNotes.Sample(frames, sound.MixRate, null, decay);
        if (sound.LoopMode != AudioStreamWav.LoopModeEnum.Forward)
            throw new ContentException(file, "loops backward or back and forth, where an instrument's sample is held by a loop that goes forward.");
        // The marker names the loop's last frame, and Godot's loader gives it as the file does.
        int end = Math.Min(sound.LoopEnd + 1, frames.Length);
        if (sound.LoopBegin < 0 || sound.LoopBegin >= end)
            throw new ContentException(file, $"loops from frame {sound.LoopBegin}, which is not before its loop's end, {end}.");
        return new MusicNotes.Sample(frames[..end], sound.MixRate, sound.LoopBegin, decay);
    }

    /// <summary>
    /// The files of the sound at <paramref name="path"/>, one for each of its layers: those of its list of layers, or
    /// else its own file and those numbered beside it.
    /// </summary>
    /// <param name="path">The sound's path in the tree.</param>
    private IReadOnlyList<string> LayersOf(string path)
    {
        string stem = Path.ChangeExtension(path, null);
        string list = stem + SoundLayersEnding;
        if (Has(list))
        {
            if (Has(path))
                throw new ContentException(path, $"is both a sound and the list of layers {list}; a sound is one or the other.");
            SoundLayersData layers = Data<SoundLayersData>(list);
            if (layers.Layers.Count == 0)
                throw new ContentException(list, "lists no layers.");
            return layers.Layers;
        }

        var files = new List<string> { path };
        for (int layer = 1; Has($"{stem}.{layer}{Path.GetExtension(path)}"); layer++)
            files.Add($"{stem}.{layer}{Path.GetExtension(path)}");
        return files;
    }

    /// <summary>The Ogg Vorbis file at <paramref name="file"/>, its bytes and what its headers say of it.</summary>
    /// <param name="file">The file's path in the tree.</param>
    /// <returns>The whole file, how many frames a second it plays, and the frame its comments loop it from, or null for none.</returns>
    private (byte[] Bytes, int SampleRate, long? LoopStart) OggVorbisOf(string file)
    {
        byte[] bytes = ReadFile(file);
        try
        {
            OggVorbisHeaders headers = OggVorbisHeaders.Read(bytes);
            return (bytes, headers.SampleRate, headers.LoopStart);
        }
        catch (InvalidDataException problem)
        {
            throw new ContentException(file, problem.Message);
        }
    }

    /// <summary>The Ogg Vorbis sound at <paramref name="file"/>, looping as <paramref name="loop"/> says.</summary>
    /// <param name="file">The file's path in the tree.</param>
    /// <param name="loop">Whether it loops, and whether its comments have a say.</param>
    private AudioStreamOggVorbis ReadOggVorbis(string file, OggLoop loop)
    {
        (byte[] bytes, int sampleRate, long? loopStart) = OggVorbisOf(file);
        AudioStreamOggVorbis sound = AudioStreamOggVorbis.LoadFromBuffer(bytes)
            ?? throw new ContentException(file, "is not a sound the game can read.");
        if (loop == OggLoop.Never)
            return sound;
        if (loopStart is null && loop == OggLoop.Always)
        {
            sound.Loop = true;
            sound.LoopOffset = 0;
        }
        else if (loopStart is { } frame)
        {
            if (frame >= (long)Math.Round(sound.GetLength() * sampleRate))
                throw new ContentException(file, $"loops from frame {frame}, past its end.");
            sound.Loop = true;
            // Godot's player takes the loop's start in seconds and goes back to the frame that many seconds make,
            // rounded down: half a frame on, it is that frame whatever the rounding of the division.
            sound.LoopOffset = (frame + 0.5) / sampleRate;
        }

        return sound;
    }

    /// <summary>
    /// The WAV file at <paramref name="file"/>, where <paramref name="loops"/> going back from its loop marker's end to
    /// its start, or from its last frame to its first where it has no marker, and otherwise played once.
    /// </summary>
    /// <param name="file">The file's path in the tree.</param>
    /// <param name="loops">Whether it goes back from its end.</param>
    private AudioStreamWav ReadWav(string file, bool loops)
    {
        AudioStreamWav sound = AudioStreamWav.LoadFromBuffer(ReadFile(file), WavAsItIs)
            ?? throw new ContentException(file, "is not a WAV file the game can read.");
        if (!loops)
        {
            sound.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
            return sound;
        }

        if (sound.LoopMode != AudioStreamWav.LoopModeEnum.Disabled)
            return sound;
        int sampleBytes = sound.Format switch
        {
            AudioStreamWav.FormatEnum.Format8Bits => 1,
            AudioStreamWav.FormatEnum.Format16Bits => 2,
            _ => throw new ContentException(file, $"is read as {sound.Format}, not as the 8- or 16-bit frames a loop is counted in."),
        };
        sound.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        sound.LoopBegin = 0;
        // Godot's player goes back to the loop's start on reaching its end, a count of frames: the file's last.
        sound.LoopEnd = sound.Data.Length / (sampleBytes * (sound.Stereo ? 2 : 1));
        return sound;
    }

    /// <summary>
    /// Where the file at <paramref name="path"/> is, which must exist: the one laid over the tree for it, or for a
    /// picture, the file its name is stored in. It tells what is loaded from one file from what is loaded from another.
    /// </summary>
    /// <param name="path">A path in the tree.</param>
    /// <returns>The absolute path of a file laid over the tree, or where the assets say theirs is.</returns>
    /// <exception cref="ContentException">There is no such file or picture.</exception>
    private string RequireFile(string path) =>
        Replacement(path) ?? (_textures.Assets.TryGetFile(StoredAt(path), out AssetTree.Entry entry)
            ? entry.File
            : throw new ContentException(path, "does not exist in the assets."));

    /// <summary>What the file at <paramref name="path"/> holds, which must exist (<see cref="RequireFile"/>).</summary>
    /// <param name="path">A path in the tree.</param>
    /// <exception cref="ContentException">There is no such file or picture.</exception>
    private byte[] ReadFile(string path)
    {
        if (Replacement(path) is { } replaced)
            return File.ReadAllBytes(replaced);
        string stored = StoredAt(path);
        return _textures.Assets.TryGetFile(stored, out _)
            ? _textures.Assets.ReadBytes(stored)
            : throw new ContentException(path, "does not exist in the assets.");
    }

    /// <summary>The path in the tree of the file <paramref name="path"/> is read from: its own, or for a picture, that of the file its name is stored in.</summary>
    /// <param name="path">A path in the tree.</param>
    /// <exception cref="ContentException">It is a picture no name is stored for.</exception>
    private string StoredAt(string path)
    {
        string read = ForSet(path);
        return IsPicture(path)
            ? Pictures.FileOf(read) ?? throw new ContentException(path, $"is not a picture of the assets: {PictureNames.File} names none so.")
            : read;
    }

    /// <summary>A path with this library's set of graphics put where the path leaves the set to be named.</summary>
    /// <param name="path">A path in the tree; one that leaves the set to be named is an error for a library that has none.</param>
    private string ForSet(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        bool set = path.Contains(GraphicsPlaceholder, StringComparison.Ordinal);
        int opens = path.IndexOf(ColouringOpening, StringComparison.Ordinal);
        if (!set && opens < 0)
            return path;
        if (_graphics.Length == 0)
            throw new ContentException(path, "is a file for a set of graphics, asked for where no set of graphics is known.");
        string named = path.Replace(GraphicsPlaceholder, _graphics, StringComparison.Ordinal);
        for (opens = named.IndexOf(ColouringOpening, StringComparison.Ordinal); opens >= 0; opens = named.IndexOf(ColouringOpening, StringComparison.Ordinal))
        {
            int closes = named.IndexOf('}', opens);
            if (closes < 0)
                throw new ContentException(path, "opens the name of a thing whose colouring the set of graphics says, and does not close it.");
            string thing = named[(opens + ColouringOpening.Length)..closes];
            string file = ColouringsFile.Replace(GraphicsPlaceholder, _graphics, StringComparison.Ordinal);
            if (!Data<Engine.Values.GraphicsColouringsData>(file).Colourings.TryGetValue(thing, out string? colouring))
                throw new ContentException(path, $"is a picture of the colouring of {thing} that the set of graphics {_graphics} shows, and {file} gives it none.");
            named = string.Concat(named.AsSpan(0, opens), colouring, named.AsSpan(closes + 1));
        }

        return named;
    }

}
