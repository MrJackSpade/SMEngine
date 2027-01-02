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
public sealed partial class ContentLibrary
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

        /// <summary>The font files asked for so far, by their paths and how each is drawn (<see cref="LoadFont(string, FontDrawing)"/>); none before one is.</summary>
        public Dictionary<(string Path, FontDrawing Drawing), FontFile>? Fonts { get; set; }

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
    public ContentLibrary WithNothingLaid() => new(this, new LoadedPictures { Assets = _textures.Assets.Beside() });

    /// <summary>
    /// A library of the same tree with the data files <paramref name="added"/> among its own and nothing laid over it, which
    /// keeps what it loads to itself: for a room or a definition no file has, as a check makes one.
    /// </summary>
    /// <param name="added">The text of each file added, by its path in the tree.</param>
    /// <exception cref="ContentException">A file is made from one there is not.</exception>
    public ContentLibrary With(IReadOnlyDictionary<string, string> added)
    {
        ArgumentNullException.ThrowIfNull(added);
        return new(this, new LoadedPictures { Assets = _textures.Assets.With(added) });
    }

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

    /// <summary>The names of the pictures in the folder at <paramref name="folder"/> and in those within it, as the folders laid over the tree leave them, in no order.</summary>
    /// <param name="folder">The folder's path in the tree.</param>
    public IEnumerable<string> PicturesWithin(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        string within = folder.TrimEnd('/') + "/";
        return Pictures.Listed.Where(name => name.StartsWith(within, StringComparison.Ordinal));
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
    /// The names the data file at <paramref name="path"/> gives in the tree alone, with no mod laid over it; null where the
    /// tree has no such file, as for a language only a mod gives (<see cref="Shared.GameText.OfLanguage"/>).
    /// </summary>
    /// <param name="path">The data file's path in the tree.</param>
    /// <exception cref="ContentException">The tree's file is not an object.</exception>
    internal IReadOnlySet<string>? OwnNamesOf(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        foreach ((string text, string? folder) in _textures.Assets.LayersOf(path))
        {
            // The tree's own comes first, where it has one.
            if (folder is not null)
                return null;
            Engine.Json.JsonObject given = Engine.Json.JsonValue.Parse(text) as Engine.Json.JsonObject ?? throw new ContentException(path, "is not an object.");
            return given.Members.Select(member => member.Key).ToHashSet(StringComparer.Ordinal);
        }

        return null;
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
    /// The font file at <paramref name="path"/>, a TrueType or OpenType font, as a mod's look writes in one (#5471): read once and kept until
    /// the mods are laid again. It is drawn with hard edges and never helped out by a font of the system's, so that one drawn on a grid of
    /// pixels stays on it.
    /// </summary>
    /// <exception cref="ContentException">There is no such file, or it is no font.</exception>
    public FontFile LoadFont(string path) => LoadFont(path, FontDrawing.Hard);

    /// <summary>
    /// The font file at <paramref name="path"/>, a TrueType or OpenType font, drawn as <paramref name="drawing"/> says (#5866): read once
    /// for each way it is drawn, and kept until the mods are laid again.
    /// </summary>
    /// <param name="path">The font's path in the tree.</param>
    /// <param name="drawing">How its letters are drawn.</param>
    /// <exception cref="ContentException">There is no such file, or it is no font.</exception>
    public FontFile LoadFont(string path, FontDrawing drawing)
    {
        path = ForSet(path);
        Dictionary<(string Path, FontDrawing Drawing), FontFile> fonts = _textures.Fonts ??= [];
        if (fonts.TryGetValue((path, drawing), out FontFile? loaded))
            return loaded;
        (TextServer.FontAntialiasing antialiasing, TextServer.Hinting hinting, TextServer.SubpixelPositioning placing, bool pictures, bool helped) = drawing switch
        {
            FontDrawing.Hard => (TextServer.FontAntialiasing.None, TextServer.Hinting.None, TextServer.SubpixelPositioning.Disabled, false, false),
            FontDrawing.Smooth => (TextServer.FontAntialiasing.Gray, TextServer.Hinting.Light, TextServer.SubpixelPositioning.Auto, false, true),
            FontDrawing.Pictures => (TextServer.FontAntialiasing.Gray, TextServer.Hinting.None, TextServer.SubpixelPositioning.Disabled, true, true),
            _ => throw new ArgumentOutOfRangeException(nameof(drawing), drawing, "is no way a font is drawn."),
        };
        var font = new FontFile
        {
            Data = ReadFile(path),
            Antialiasing = antialiasing,
            Hinting = hinting,
            SubpixelPositioning = placing,
            DisableEmbeddedBitmaps = !pictures,
            AllowSystemFallback = helped,
        };
        if (font.GetFaceCount() < 1)
            throw new ContentException(path, "is no font: a TrueType or OpenType font file is wanted.");
        return fonts[(path, drawing)] = font;
    }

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

    /// <summary>A path as this library reads it: with its set of graphics put where the path leaves the set to be named.</summary>
    /// <param name="path">A path in the tree, <see cref="GraphicsPlaceholder"/> in it or not.</param>
    public string Named(string path) => ForSet(path);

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
