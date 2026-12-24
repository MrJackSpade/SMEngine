using Engine.Configuration;
using Engine.Ui;
using Engine.Actors;
using Engine.Content;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Engine.World.Objects;
using Godot;

namespace Engine.Core;

/// <summary>
/// The game the engine is running. It is the one thing the engine is pointed at, by the project setting
/// "engine/game_definition", and everything the engine knows about a particular game it learns from here.
/// </summary>
/// <remarks>
/// A game must say only where it starts (<see cref="CreateFirstMode"/>, <see cref="CreateModeForNewGame"/>). To every
/// other question the engine has a plain answer, the one a new game would want, which a game overrides where its own
/// differs: each member says what its plain answer is.
/// </remarks>
[Tool]
[GlobalClass]
public abstract partial class GameDefinition : Resource
{
    /// <summary>The names of the intents this game adds to the engine's own (<see cref="Engine.Input.GameAction"/>).</summary>
    [Export]
    public string[] Actions { get; set; } = [];

    /// <summary>
    /// The buttons this game's own controls are bound to until the player chooses otherwise, by the control's name
    /// and written as <see cref="Options"/> writes bindings. A control is a button of the game's own controller; an
    /// action the game puts on none of them is on its own, of the action's name. Plainly none, every action on its own.
    /// </summary>
    public virtual Dictionary<string, List<string>> StandardBindings => [];

    /// <summary>
    /// This game's intents that say how it is played and are pressed by no one, as that its player runs unasked: a scheme
    /// may answer them held for as long as they hold. Play reads them as any other; they are not among what the player
    /// holds or presses (<see cref="Engine.Input.GameInput.AnyHeld"/>, <see cref="Engine.Input.GameInput.AnyPressed"/>).
    /// </summary>
    public IReadOnlySet<Engine.Input.GameAction> Manners { get; protected init; } = new HashSet<Engine.Input.GameAction>();

    /// <summary>Every intent there is: the engine's own and this game's.</summary>
    public IReadOnlyList<Engine.Input.GameAction> AllActions =>
        [.. Engine.Input.GameAction.Standard, .. Actions.Select(name => new Engine.Input.GameAction(name))];

    /// <summary>The plain control scheme: each of the game's intents answered by an input of its own name.</summary>
    private Engine.Input.ControlScheme PlainScheme => _plainScheme ??= new Engine.Input.DirectScheme(
        "plain", [.. AllActions.Select(action => new Engine.Input.SchemeInput(action.Name, action.Name, []))]);

    private Engine.Input.ControlScheme? _plainScheme;

    /// <summary>The scenes of a game that tells none by its scene.</summary>
    private static readonly IReadOnlySet<string> NoScenes = new HashSet<string>();

    /// <summary>
    /// The control scheme <paramref name="session"/> is played with until the player chooses another, which is the game's
    /// own and on its own controls. Plainly one that answers each intent by an input of its own name, as the scheme of
    /// play and the menus' plainly are too.
    /// </summary>
    public virtual Engine.Input.ControlScheme FirstScheme(GameSession session) => PlainScheme;

    /// <summary>The control scheme play goes by now, as the player chose it: asked each update.</summary>
    public virtual Engine.Input.ControlScheme SchemeOfPlay(GameSession session) => PlainScheme;

    /// <summary>The menus' own control scheme, which is read beside the one of play.</summary>
    public virtual Engine.Input.ControlScheme MenuScheme => PlainScheme;

    /// <summary>Makes the mode a new session starts in: the screen the game starts on.</summary>
    public abstract GameMode CreateFirstMode();

    /// <summary>The scene of the player. Its root is a <see cref="Player"/>.</summary>
    [Export]
    public PackedScene? PlayerScene { get; set; }

    /// <summary>The data file that says what each piece of equipment lets the player do; empty for a game in which each is an ability of its own (<see cref="EquipmentAbilities"/>).</summary>
    [Export]
    [ModFile(typeof(EquipmentListData))]
    public string EquipmentFile { get; set; } = "";

    /// <summary>The data file of the difficulties a file may be played on (<see cref="Difficulty"/>); empty for a game with none.</summary>
    [Export]
    [ModFile(typeof(Engine.Values.DifficultiesValues))]
    public string DifficultiesFile { get; set; } = "";

    private ContentLibrary? _difficultiesFrom;
    private IReadOnlyList<Difficulty> _difficulties = [];

    /// <summary>
    /// The difficulty <paramref name="session"/>'s game is on: the first of the game's whose fact it has recorded, or
    /// none. A game in which something sets its difficulty aside says so here.
    /// </summary>
    public virtual Difficulty? DifficultyOf(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (DifficultiesFile.Length == 0)
            return null;
        if (!ReferenceEquals(_difficultiesFrom, session.Content))
            (_difficulties, _difficultiesFrom) = (Difficulty.Read(session.Content, DifficultiesFile), session.Content);
        foreach (Difficulty difficulty in _difficulties)
        {
            if (session.Progress.Has(difficulty.Fact))
                return difficulty;
        }

        return null;
    }

    /// <summary>
    /// Adds the game's own figures to <paramref name="figures"/>, the common ones being there already
    /// (<see cref="Figures"/>): each by the name a screen's words write it by. Plainly none.
    /// </summary>
    /// <param name="session">The game.</param>
    /// <param name="time">The time the figures of time are of.</param>
    /// <param name="figures">The figures, by name.</param>
    public virtual void AddFigures(GameSession session, TimeSpan time, IDictionary<string, string> figures)
    {
    }

    /// <summary>
    /// The data file in which mods answer the game's decisions, each by its name: <c>true</c> or <c>false</c>; an answer that
    /// holds under a condition, <c>{ "when": { ... }, "answer": true }</c>; or a file of code that answers,
    /// <c>{ "code": "code/rules.luau" }</c> (<see cref="DecisionAnswers"/>). Empty for a game with none.
    /// </summary>
    [Export]
    [ModFile(null)]
    public string DecisionsFile { get; set; } = "";

    /// <summary>The data file in which mods say what follows the moments of every room: rules, each by a name of its own. Empty for a game with none.</summary>
    [Export]
    [ModFile(typeof(MomentRule))]
    public string RulesFile { get; set; } = "";

    /// <summary>The decisions of play that are this game's own, beside the engine's of any player's (<see cref="PlayerDecisions"/>).</summary>
    public virtual IReadOnlyList<Decision> Decisions => [];

    /// <summary>The moments that are this game's own, beside the engine's of any room (<see cref="RoomMoments"/>).</summary>
    public virtual IReadOnlyList<Moment> Moments => [];

    /// <summary>
    /// The game's own answers to decisions, the engine's of any player's and its own alike; a mod's answer lies over
    /// the game's. One it does not answer is answered the plain way (<see cref="Decision.Plainly"/>).
    /// </summary>
    public virtual IReadOnlyDictionary<Decision, bool> OwnAnswers => new Dictionary<Decision, bool>();

    /// <summary>The answers <paramref name="content"/> gives the decisions of play.</summary>
    internal DecisionAnswers ReadDecisions(ContentLibrary content) =>
        DecisionAnswers.Read(content, DecisionsFile, [.. PlayerDecisions.All, .. Decisions], OwnAnswers);

    /// <summary>What <paramref name="content"/> says follows the moments of every room.</summary>
    /// <param name="content">The library, the mods played with laid over the game's own assets.</param>
    /// <exception cref="ContentException">A rule is on what is no moment of the engine's or of this game's.</exception>
    internal IReadOnlyList<MomentRule> ReadRules(ContentLibrary content)
    {
        List<MomentRule> rules = RulesFile.Length > 0 && content.Has(RulesFile)
            ? content.Read(RulesFile, static text => PlacedSettings.Named<MomentRule>(Engine.Json.JsonValue.Parse(text), ""))
            : [];
        string[] moments = [.. RoomMoments.All.Concat(Moments).Select(moment => moment.Name)];
        if (rules.FirstOrDefault(rule => !moments.Contains(rule.On)) is { } wrong)
            throw new ContentException(RulesFile, $"has a rule on \"{wrong.On}\", which is none of the game's moments: {string.Join(", ", moments)}.");
        return rules;
    }

    /// <summary>What <paramref name="content"/> says each piece of equipment lets the player do.</summary>
    /// <param name="content">The library, the mods played with laid over the game's own assets.</param>
    internal EquipmentAbilities ReadAbilities(ContentLibrary content) =>
        EquipmentFile.Length == 0 ? EquipmentAbilities.ByName : EquipmentAbilities.Read(content, EquipmentFile);

    /// <summary>
    /// Every room of the game as <paramref name="content"/> gives them, those of the mods laid over it among them.
    /// </summary>
    /// <param name="content">The library the rooms are read from.</param>
    /// <returns>Each room by its file's path in the assets tree.</returns>
    public virtual IReadOnlyList<string> RoomsIn(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Rooms;
    }

    /// <summary>The kinds of thing of this game's own that its rooms place by name, beside the engine's (<see cref="PlacedKind.Engine"/>).</summary>
    public virtual IReadOnlyList<PlacedKind> PlacedKinds => [];

    /// <summary>Every kind of thing a room of this game is made of: the engine's and this game's.</summary>
    public IReadOnlyList<PlacedKind> AllPlacedKinds => [.. PlacedKind.Engine, .. PlacedKinds];

    /// <summary>
    /// The parts of this game's own that a look's shader may take in, by name, beside the engine's (<see cref="Looks.LookPieces"/>): the
    /// text of each, which may take in the engine's and others of the game's.
    /// </summary>
    public abstract IReadOnlyDictionary<string, string> LookPieces { get; }

    /// <summary>Every part a look's shader of this game may take in: the engine's and this game's, put together once.</summary>
    /// <exception cref="ContentException">This game offers a part by the name of one of the engine's.</exception>
    public IReadOnlyDictionary<string, string> AllLookPieces => _allLookPieces ??= Looks.LookPieces.With(LookPieces);

    private IReadOnlyDictionary<string, string>? _allLookPieces;

    /// <summary>The scenes items are made from, by which one is told in a room's file with nothing made (<see cref="RoomOutline.Read"/>).</summary>
    public virtual IReadOnlySet<string> ItemScenes => NoScenes;

    /// <summary>The scenes barriers are made from, by which one is told in a room's file with nothing made (<see cref="RoomOutline.Read"/>).</summary>
    public virtual IReadOnlySet<string> BarrierScenes => NoScenes;

    /// <summary>How many save slots the game has.</summary>
    [Export]
    public int SaveSlots { get; set; } = 3;

    /// <summary>
    /// The game's own repository on GitHub, as <c>owner/name</c>: where its releases are looked for
    /// (<see cref="ReleaseCheck"/>) and its base mods are listed (<see cref="Engine.Content.ModRepository"/>). Empty for a game with none.
    /// </summary>
    [Export]
    public string Repository { get; set; } = "";

    /// <summary>What the game calls itself to the servers it asks (<see cref="GitHub"/>).</summary>
    [Export]
    public string UserAgent { get; set; } = "";

    /// <summary>
    /// The folder, within the assets tree, of the areas' maps as play reads them: a file for each area, named for it.
    /// A room goes by them to mark the map explored where a cell explores the one above it (<see cref="World.AreaCell"/>).
    /// Empty for a game whose cells explore themselves alone.
    /// </summary>
    [Export]
    public string AreasFolder { get; set; } = "";

    /// <summary>The names the game's maps are put together by where its world is laid out anew (<see cref="World.AreaMaps"/>).</summary>
    public virtual World.AreaMapNames MapNames { get; } = new();

    /// <summary>
    /// The folder, within the assets tree, of the game's words: one file per language, named for it, and nothing else.
    /// The languages the game offers are the files there (#4834): a language is added by adding its file.
    /// </summary>
    [Export]
    [ModFile(null, "/*.json")]
    public string LanguagesFolder { get; set; } = "languages";

    /// <summary>
    /// The language the game's words are in under the player's <paramref name="configuration"/>, by the name of its file
    /// in the <see cref="LanguagesFolder"/>: a session's (<see cref="GameSession.Configuration"/>), or before one begins,
    /// the options' (<see cref="ConfigurationOf"/>). Plainly <c>english</c>, for a game of one language.
    /// </summary>
    public virtual string Language(IConfiguration configuration) => "english";

    /// <summary>
    /// A setting kept as <paramref name="key"/>, <paramref name="value"/> before the configuration was (#5253), as the
    /// configuration keeps it: where it is now, none to take it away, or as it is. Plainly as it is.
    /// </summary>
    public virtual (string Key, string Value)? SettingNow(string key, string value) => (key, value);

    /// <summary>
    /// A file of the player's as this version of the game reads it, <paramref name="text"/> being the file as it is kept:
    /// one an earlier version of the game wrote is rewritten as this one has it. Asked of every saved game, and of every
    /// line of a recording, as it is read. Plainly as it is: a game with no earlier version has nothing to rewrite.
    /// </summary>
    public virtual string FromEarlierVersion(PlayerFile file, string text) => text;

    /// <summary>The save slots kept in <paramref name="folder"/>, read as this version of the game reads them (<see cref="FromEarlierVersion"/>).</summary>
    public SaveFile SavesIn(string folder) => new(folder, SaveSlots) { FromEarlier = text => FromEarlierVersion(PlayerFile.Save, text) };

    /// <summary>The player's configuration <paramref name="options"/> keep, as the game reads it.</summary>
    /// <param name="options">The options, which keep what is written to it.</param>
    public IConfiguration ConfigurationOf(Options options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.ConfigurationOf(SettingNow);
    }

    /// <summary>
    /// The language whose layouts <paramref name="words"/> are laid out on the game's screens with, by the name of its
    /// file in the <see cref="LanguagesFolder"/>: another's (<see cref="GameText.Layout"/>, #4834), or none for their
    /// own, as it plainly is.
    /// </summary>
    public virtual string? LayoutLanguage(GameText words) => null;

    /// <summary>The data file, within the assets tree, of the font the game's words are drawn in; empty for a game that draws no words.</summary>
    [Export]
    public string FontFile { get; set; } = "";

    /// <summary>
    /// The data file, within the assets tree, of how the game's messages are shown: each in a window that opens and
    /// closes (<see cref="Ui.MessageBoxStyle"/>). A message asked for with none named is refused.
    /// </summary>
    [Export]
    public string MessageBoxFile { get; set; } = "";

    /// <summary>
    /// The data file, within the assets tree, of how the game's conversations are shown: the box, where the one
    /// speaking is pictured, and how the words are typed (<see cref="ConversationMode"/>). A conversation asked for with
    /// none named is refused; a game with no conversations names none.
    /// </summary>
    [Export]
    public string ConversationFile { get; set; } = "";

    /// <summary>
    /// The message named <paramref name="message"/> written out, in the lettering of the game's messages
    /// (<paramref name="lettering"/>), as <paramref name="session"/> shows it now; null for a message shown as its picture.
    /// </summary>
    public virtual Ui.WrittenMessage? WritesMessage(GameSession session, string message, Ui.MessageLettering lettering) => null;

    /// <summary>
    /// What shows the message named <paramref name="message"/>, a question where it <paramref name="asks"/>, where that is
    /// something of the game's own, as <paramref name="session"/> shows it now; null for a message shown in a box as
    /// <paramref name="style"/> says.
    /// </summary>
    public virtual Ui.ShownMessage? ShowsMessage(GameSession session, string message, bool asks, Ui.MessageBoxStyle style) => null;

    /// <summary>
    /// Whether a station whose work is done shows <paramref name="message"/>, its message that says so, as
    /// <paramref name="session"/> stands now: not where the game tells of it some other way.
    /// </summary>
    public virtual bool ShowsDoneMessage(GameSession session, string message) => true;

    /// <summary>How the stations that save ease their saves, as <paramref name="session"/> stands now.</summary>
    public virtual World.Objects.SaveEase SaveEaseOf(GameSession session) => default;

    /// <summary>The folder, within the assets tree, of the game's sounds: one file per sound, named for it.</summary>
    [Export]
    public string SoundFolder { get; set; } = "sounds";

    /// <summary>The folder, within the assets tree, of the game's music: one file per piece, named for it.</summary>
    [Export]
    public string MusicFolder { get; set; } = "music";

    /// <summary>
    /// Makes the mode laid over play for a pause: one the player asked for by their input, or one something of the
    /// room asked for (<see cref="GameSession.RequestPause"/>), as <paramref name="askedBy"/> says. Plainly a
    /// <see cref="PausedMode"/>, which holds play until the pause is pressed again.
    /// </summary>
    public virtual GameMode CreatePauseMode(PlayingMode playing, PauseAsker askedBy) => new PausedMode(playing);

    /// <summary>
    /// Whether the pause may be asked for on this update of play in <paramref name="room"/>, over and above what play
    /// itself asks of the player.
    /// </summary>
    public virtual bool PauseMayBeAsked(GameSession session, World.Room room) => true;

    /// <summary>
    /// Makes the mode a new game begins in, for <paramref name="session"/>: play in the first room, or whatever the game
    /// shows first.
    /// </summary>
    /// <param name="session">The session, its progress and its player begun afresh.</param>
    public abstract GameMode CreateModeForNewGame(GameSession session);

    /// <summary>
    /// Whether the game is shown finely: a thing whose place has a part of a pixel is drawn there, between the pixels
    /// of the standard screen, on a window that shows each of them as several of its own; the room scrolls so too; and
    /// where the screen is drawn more often than play is updated, what is in the room is drawn between its places of
    /// the last two updates. Tiles keep to whole pixels of the room, and the HUD and the screens to whole pixels of
    /// the display. Plainly not: everything is shown at the whole pixel its place lies in, once an update. It is
    /// presentation alone: play is updated as often, and to the same places, either way, and reads nothing shown.
    /// </summary>
    public virtual bool ShowsFinely => false;

    /// <summary>
    /// Whether play goes by all the display shows, not the camera's view alone (<see cref="GameSession.PlayView"/>):
    /// asked each time the view of play is, so it holds from the very update it changes.
    /// </summary>
    public virtual bool PlaysByDisplay(GameSession session) => false;

    /// <summary>
    /// The forms a player's own track for a piece of music may be in, beside a WAV file, which the library reads
    /// itself (<see cref="PlayersTrackForm"/>). Plainly none.
    /// </summary>
    public virtual IReadOnlyList<PlayersTrackForm> PlayersTrackForms => [];

    /// <summary>
    /// A folder something outside the game gave it to keep all of the player's files in, as a launcher that moves,
    /// backs up and uninstalls the game with what is in it does; null, plainly, for the game's own places
    /// (<see cref="PlayerFiles"/>). Asked once, as the game starts.
    /// </summary>
    public virtual string? PlayerFilesFolder => null;

    /// <summary>
    /// What the game does in place of play when <paramref name="arguments"/>, those it was started with, ask for a
    /// step of its own, as a launcher may of a game it installs: the program's exit code, or null, plainly, to play.
    /// </summary>
    /// <param name="arguments">The game's own arguments, without Godot's.</param>
    /// <param name="settings">The player's settings, as kept from an earlier time.</param>
    public virtual int? StepInPlaceOfPlay(IReadOnlyList<string> arguments, IConfiguration settings) => null;

    /// <summary>The project's setting that names the folder a game's assets are built into, where the game says nothing else (<see cref="Assets"/>).</summary>
    public const string AssetsFolderSetting = "engine/assets_folder";

    /// <summary>The assets built into the game, read the first time they are asked for (<see cref="Assets"/>).</summary>
    private IAssetResolver? _builtIn;

    /// <summary>
    /// Where the game's assets are, through which the engine reads every one of them. Plainly they are built into the
    /// game: every file of the folder the project's setting <see cref="AssetsFolderSetting"/> names, <c>res://assets</c>
    /// where it names none, read into memory once. A game whose assets are elsewhere, as files on the disk are, gives
    /// its own.
    /// </summary>
    public virtual IAssetResolver Assets() =>
        _builtIn ??= MemoryAssets.OfFolder(Godot.ProjectSettings.GetSetting(AssetsFolderSetting, "res://assets").AsString());

    /// <summary>The definition of the game the project is, which its setting <see cref="GameLoop.GameDefinitionSetting"/> names.</summary>
    /// <exception cref="InvalidOperationException">The setting names none, or what it names is no definition.</exception>
    public static GameDefinition OfProject()
    {
        string path = Godot.ProjectSettings.GetSetting(GameLoop.GameDefinitionSetting, "").AsString();
        if (path.Length == 0)
            throw new InvalidOperationException($"The project setting \"{GameLoop.GameDefinitionSetting}\" names no game definition.");
        return Godot.ResourceLoader.Load<GameDefinition>(path) ?? throw new InvalidOperationException($"\"{path}\" is not a game definition.");
    }

    /// <summary>
    /// What the game shows before it is prepared to be played, where it has something of its own to do first: the loop
    /// adds the node it gives, and the node calls <paramref name="then"/>, once, on the main thread, when it is done and
    /// has taken itself away. Plainly none, and the start goes on at once.
    /// </summary>
    /// <param name="settings">The player's settings, as kept from an earlier time.</param>
    /// <param name="then">Goes on with the start. It is called only by a node given, never where there is none.</param>
    public virtual Godot.Node? SetupBeforePlay(IConfiguration settings, Action then) => null;

    /// <summary>
    /// The small rules of play that could go another way than the plain one (<see cref="Core.PlayRules"/>): plainly
    /// the plain ones. A game that plays some of them another way gives its own.
    /// </summary>
    public virtual PlayRules PlayRules => PlayRules.Plain;

    /// <summary>
    /// The part of the room things are in view within (<see cref="GameSession.ThingsView"/>,
    /// <see cref="World.Room.IsInView(int, int, int)"/>): what is made again once it has left, sounds only while seen, or ends
    /// off screen, goes by it. Plainly the view of play (<see cref="GameSession.PlayView"/>); a game whose things are in
    /// view by another measure than its camera's gives that here.
    /// </summary>
    public virtual PixelRect ThingsView(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.PlayView;
    }

    /// <summary>How loud the music and the sounds play, each a share of full, from none to one: asked each update. Plainly as the player's volumes have them.</summary>
    public virtual (float Music, float Sounds) Volumes(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Settings.AudioSettings audio = session.Configuration.Get<Settings.AudioSettings>();
        return (audio.MusicShare, audio.SoundShare);
    }

    /// <summary>
    /// Whether the rumbles gameplay asks for are felt (<see cref="SoundRequests.RequestRumble"/>): asked each update, as one
    /// starts. One that starts while they are not is not felt at all. Plainly as the player's HAPTICS has it.
    /// </summary>
    public virtual bool FeelsRumbles(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Configuration.Get<Settings.ControlSettings>().Haptics;
    }

    /// <summary>
    /// Whether a sound made by something in the room is heard from its side of the display (<see cref="Audio.AudioDirector"/>),
    /// or every sound as it is: asked each update. Plainly as the player's STEREO has it.
    /// </summary>
    public virtual bool PlacesSounds(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Configuration.Get<Settings.AudioSettings>().Stereo;
    }

    /// <summary>
    /// Whether the file at <paramref name="path"/> in a mod, by its place in the assets tree, is only look or sound: a mod
    /// of nothing else is laid over the assets even while play is held to the game's own (<see cref="HoldsPlayToItsOwn"/>,
    /// #4860). Plainly no file is: a game that holds play to its own says which are.
    /// </summary>
    public virtual bool IsLookOrSound(string path) => false;

    /// <summary>
    /// Whether the display is as the condition named <paramref name="condition"/> asks, as the player has it now: what a look
    /// is shown by (#5311), of the game's own names for what the player chooses of the display (its lighting, its effects in
    /// depth, its motion, its HUD).
    /// </summary>
    /// <param name="session">The session shown, whose configuration holds the player's choices.</param>
    /// <param name="condition">The condition, by the game's name for it.</param>
    /// <exception cref="ArgumentException">The game has no such condition.</exception>
    public abstract bool DisplayShows(GameSession session, string condition);

    /// <summary>
    /// Whether play is held to the game's own now: the mods that change play are not laid over the assets while it is
    /// (#4860). Asked as the session begins, before its first mode, and whenever the mods are laid again.
    /// </summary>
    public virtual bool HoldsPlayToItsOwn(GameSession session) => false;

    /// <summary>
    /// The window the game is shown in on a computer: its size, and whether it fills the screen in place of it, the
    /// picture then the one a window of that size shows, at the largest whole scale the screen holds it. Asked
    /// each update by the game's own start alone (<see cref="GameLoop"/>), which sets the window as it changes; a
    /// handheld's screen is the device's own, and a renderer or a check sizes its window itself. Plainly a window of the
    /// standard screen's size, filling the screen as the player's FULL SCREEN has it.
    /// </summary>
    public virtual (Vector2I Size, bool FullScreen) DisplayWindow(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return (GameSession.StandardScreen, session.Configuration.Get<Settings.DisplaySettings>().FullScreen);
    }

    /// <summary>
    /// Switches between filling the screen and a window, as the player asks by F11 or Alt+Enter on a computer (#4920):
    /// <see cref="DisplayWindow"/> then answers the other, kept for the next start. Plainly the player's FULL SCREEN is
    /// switched and kept.
    /// </summary>
    public virtual void SwitchFullScreen(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.Configuration.Update<Settings.DisplaySettings>(group => group with { FullScreen = !group.FullScreen });
        session.Options.Save();
    }

    /// <summary>
    /// The renderer the game is drawn with, as <paramref name="configuration"/> chooses it: one of
    /// <see cref="Renderer.Offered"/>, or none for the machine's own (<see cref="Renderer.ForMachine"/>). Asked by the
    /// game's own start alone, where the renderer is chosen in the game (<see cref="Renderer.AreChosen"/>): as it starts,
    /// when it starts again with a renderer that has changed, and each update, the game being drawn with one chosen
    /// then from its next start. Plainly the player's RENDERER.
    /// </summary>
    public virtual Renderer? ChosenRenderer(IConfiguration configuration) => configuration.Get<Settings.DisplaySettings>().ChosenRenderer;

    /// <summary>The filter the game's picture is shown through, or none to show it as it is: asked each update.</summary>
    public virtual PictureFilter? FiltersPicture(GameSession session) => null;

    /// <summary>
    /// The picture shown over the game's picture as it is, after its filter (<see cref="GamePicture.Over"/>), or none:
    /// asked each update. Plainly, the picture of its own that the HUD of the play under way is drawn in, where it has one
    /// (<see cref="Ui.GameHud.OwnPicture"/>).
    /// </summary>
    public virtual Texture2D? ShownOverPicture(GameSession session) => session.HudOfPlay?.OwnPicture;

    /// <summary>
    /// Called as Godot's rendering context was lost, with everything in it, drawing the session's picture, just before
    /// the program starts again (#4934): the game keeps what it needs so as not to draw the same again.
    /// </summary>
    public virtual void ContextLost(GameSession session)
    {
    }

    /// <summary>How the collection of an item of <paramref name="type"/> is heard and how long its message holds: asked as each is collected.</summary>
    public virtual ItemAnnouncement AnnouncesItem(GameSession session, ItemType type) => ItemAnnouncement.Of(type);

    /// <summary>
    /// What the control schemes are given of the player of <paramref name="session"/> as they stand now (#5254): asked as
    /// each update's input is read, and as the player's update begins.
    /// </summary>
    public virtual Engine.Input.SchemeSituation SituationOf(GameSession session) => Engine.Input.SchemeSituation.None;

    /// <summary>Whether a message box whose style cuts off the sounds playing as it opens does so: asked as each opens.</summary>
    public virtual bool MessagesCutSoundsOff(GameSession session) => true;

    /// <summary>
    /// Makes the mode that plays the player's death. It takes control on the update the player begins to die, and is
    /// given the play it takes over from, which it may go on playing beneath itself. Plainly a <see cref="LoadingMode"/>:
    /// play is taken up from what is saved, or from the beginning.
    /// </summary>
    public virtual GameMode CreateDeathMode(PlayingMode playing) => new LoadingMode();

    /// <summary>The scene of what is shown over play. Its root is a <see cref="GameHud"/>. None for a game that shows nothing.</summary>
    [Export]
    public PackedScene? Hud { get; set; }

    /// <summary>Makes what is shown over play, or null when the game shows nothing.</summary>
    /// <exception cref="InvalidOperationException">The scene's root is not a HUD.</exception>
    public virtual GameHud? CreateHud()
    {
        if (Hud is null)
            return null;
        Node root = Hud.Instantiate();
        return root as GameHud
            ?? throw new InvalidOperationException($"The HUD scene's root is a {root.GetType().Name}, not a GameHud.");
    }

    /// <summary>
    /// The width and height of one screen of a room, in pixels: the grid a room's screens are opened and closed to the
    /// view by (<see cref="World.Camera"/>).
    /// </summary>
    public virtual int ScreenSize => World.Camera.PlainScreen;

    /// <summary>
    /// How many pixels short of a screen's bottom the view's bottom comes to rest in a screen that does not align the
    /// view to its top. None, plainly.
    /// </summary>
    [Export]
    public int ViewRestsShortBy { get; set; }

    /// <summary>How many pixels more than its speed the view drifts each update out of, or back from, a screen closed to it.</summary>
    [Export]
    public int ClosedScreenDrift { get; set; } = 2;

    /// <summary>How many levels the screen beneath play goes from fully lit to black in (<see cref="Ui.ScreenDarkness"/>).</summary>
    [Export]
    public int ScreenDarknessLevels { get; set; } = 15;

    /// <summary>
    /// How an enemy's moves are tried against the room's blocks, where the enemy does not say (<see cref="Actors.Enemy.Moves"/>):
    /// plainly as anything's that is not the player (<see cref="Collision.MoveOptions.AmongBlocks"/>). A game whose
    /// enemies meet sloped ground or try their way otherwise gives that here, once for them all.
    /// </summary>
    public virtual Collision.MoveOptions EnemyMoves => Collision.MoveOptions.AmongBlocks;

    /// <summary>How an enemy's moves across are tried, where the enemy does not say: plainly as its other moves are.</summary>
    public virtual Collision.MoveOptions EnemyMovesAcross => EnemyMoves;

    /// <summary>
    /// How far to either side of the view an enemy's middle may lie, beyond the enemy's own half-width, and the
    /// enemy still take its turn, in pixels.
    /// </summary>
    [Export]
    public int EnemyTurnMarginAcross { get; set; } = 64;

    /// <summary>How far above the view an enemy's middle may lie and the enemy still take its turn, in pixels.</summary>
    [Export]
    public int EnemyTurnMarginAbove { get; set; } = 64;

    /// <summary>How far below the view an enemy's middle may lie and the enemy still take its turn, in pixels.</summary>
    [Export]
    public int EnemyTurnMarginBelow { get; set; } = 64;

    /// <summary>
    /// What the game says of how <paramref name="room"/> is shown on a display larger than the camera's view
    /// (<see cref="World.IShownRules"/>), asked as the room is set up: plainly nothing, for a game drawn for its
    /// display.
    /// </summary>
    public virtual World.IShownRules? ShownRulesOf(World.Room room) => null;

    /// <summary>
    /// How dark the lighting makes the world, as a share taken from every colour (<see cref="World.WorldLight.WorldDark"/>);
    /// none for a world as bright as it is drawn.
    /// </summary>
    [ExportGroup("Lighting")]
    [Export]
    public float WorldDark { get; set; }

    /// <summary>How dark the lighting makes a room that is lit, as a share taken from every colour (<see cref="World.WorldLight.LitRoomDark"/>).</summary>
    [Export]
    public float LitRoomDark { get; set; }

    /// <summary>
    /// How strongly every enemy glows faintly all over, so it can be made out in the dark
    /// (<see cref="Actors.Components.SurfaceEmission.AddFaintTo"/>); none for enemies that glow only where they are given a glow.
    /// </summary>
    [Export]
    public float EnemyGlow { get; set; }

    /// <summary>How strongly what an enemy launches glows faintly all over, as <see cref="EnemyGlow"/>; none for none.</summary>
    [Export]
    public float LaunchedGlow { get; set; }

    /// <summary>How strongly a creature of a room glows faintly all over, as <see cref="EnemyGlow"/>; none for none.</summary>
    [Export]
    public float CreatureGlow { get; set; }

    /// <summary>How strongly an item glows faintly all over, as <see cref="EnemyGlow"/>; none for none.</summary>
    [Export]
    public float ItemGlow { get; set; }

    /// <summary>
    /// How a room's terrain tells which of its tiles are rock, as light meets them: plainly by each tile's kind, or
    /// from how the room shows its pictures, for tiles drawn without regard to what they are.
    /// </summary>
    [Export]
    public World.RockTold RockToldBy { get; set; }

    /// <summary>
    /// The most a room may have at once of what its enemies launch and leave behind, their shots, the remains of the
    /// destroyed and the pickups dropped: each counts one, and with none free a thing is not made. Nothing for a room
    /// that keeps no count of them.
    /// </summary>
    [ExportGroup("")]
    [Export]
    public int MostLaunched { get; set; }

    /// <summary>How long, in minutes of real time, each spell of weather lasts before it is decided again (<see cref="World.Weather"/>).</summary>
    [Export]
    public float WeatherSpellMinutes { get; set; } = 15;

    /// <summary>How likely each spell of weather is to be rain, from never (0) to always (1).</summary>
    [Export]
    public float ChanceOfRain { get; set; }

    /// <summary>
    /// The keeping of what a room's enemies launch and leave behind, made as each room is set up: plainly a count of
    /// at most <see cref="MostLaunched"/>, taking turns in the order of making (<see cref="World.PlainLaunched"/>).
    /// </summary>
    public virtual World.LaunchedThings LaunchedIn(GameSession session) => new World.PlainLaunched(MostLaunched);

    /// <summary>
    /// How many places a room's objects share (<see cref="World.RoomObjectPlaces"/>): a block's reaction and what else
    /// raises a room object takes one, and none is raised when all are held. Nothing for a room that keeps no count.
    /// </summary>
    [Export]
    public int RoomObjectPlaces { get; set; }

    /// <summary>
    /// The most updates of play the play time counts, where it stops and stays; nothing for a play time that counts
    /// on without end.
    /// </summary>
    [Export]
    public long MostPlayUpdates { get; set; }

    /// <summary>
    /// Whether <paramref name="remains"/> in <paramref name="room"/> leave the drop they have rolled. Plainly they do.
    /// </summary>
    public virtual bool RemainsLeaveDrop(World.Room room, Actors.Remains remains) => true;

    /// <summary>
    /// What a drop rolled as <paramref name="rolled"/> leaves in <paramref name="session"/>: that drop, another, or
    /// none, which leaves what a roll of nothing leaves. Plainly what the game's difficulty leaves of it.
    /// </summary>
    public virtual PickupType? DropLeft(GameSession session, PickupType rolled) =>
        DifficultyOf(session) is { } difficulty ? difficulty.Left(rolled) : rolled;

    /// <summary>
    /// The damage <paramref name="hit"/> brings to an enemy in <paramref name="session"/>, before the enemy's answer to
    /// it lessens or adds to it. Plainly the hit's own, as the game's difficulty scales it.
    /// </summary>
    public virtual int DamageToEnemies(GameSession session, Hit hit) =>
        DifficultyOf(session) is { } difficulty ? difficulty.Dealt(hit) : hit.Damage;

    /// <summary>How many updates the session's clock counts before it comes round to zero; nothing for a clock that never does.</summary>
    [Export]
    public int ClockPeriod { get; set; }

    /// <summary>How many updates the clock's short count counts before it comes round to zero; nothing for one that never does.</summary>
    [Export]
    public int ShortClockPeriod { get; set; }

    /// <summary>
    /// How many updates of an enemy's hurt flash are still to come when the hurt stops holding its behaviour. None:
    /// the hurt lasts as long as the flash.
    /// </summary>
    [Export]
    public int EnemyHurtEndsAtFlashLeft { get; set; }

    /// <summary>
    /// The side, in pixels, of the squares of a room, counted from its top left corner, in which a shot of the
    /// player's and a shot of the enemies' must both stand to meet, whatever their sizes.
    /// </summary>
    [Export]
    public int ShotMeetingSquare { get; set; }

    /// <summary>
    /// How many updates the place of a spent drop goes on being held, by something that shows nothing: a pickup
    /// taken or run out, a drop that came to nothing. What takes a destroyed thing's place arrives as it ends.
    /// </summary>
    [Export]
    public int SpentDropUpdates { get; set; }

    /// <summary>
    /// For how many updates in turn a hurt enemy shows its flash and then its own look, by the enemies' passes
    /// counted with the one it is drawn after, which every enemy shares. None: the flash shows on every update it runs.
    /// </summary>
    [Export]
    public int EnemyFlashUpdatesEachWay { get; set; }

    /// <summary>
    /// How many updates of a freeze are left when a frozen enemy's look stops showing steadily and begins to blink,
    /// and for how many updates in turn it then shows its frozen look and its own. No updates each way: it never
    /// blinks.
    /// </summary>
    [Export]
    public int FrozenLookSteadyUpdates { get; set; }

    /// <inheritdoc cref="FrozenLookSteadyUpdates"/>
    [Export]
    public int FrozenLookBlinkUpdatesEachWay { get; set; }

    /// <summary>
    /// For how many updates an enemy is shown shaken (<see cref="Engine.Actors.Enemy.ShakeFor"/>) by a shake of the
    /// room that reaches what its enemies have launched (<see cref="Engine.World.Earthquake.ThrowsThings"/>): each
    /// update such a shake throws the room, every enemy that took its turn has its own shake started over at this
    /// length, once it has been shown. The enemies themselves are never thrown by the shake's own distance.
    /// </summary>
    [Export]
    public int ShakenEnemyShows { get; set; }

    /// <summary>
    /// Whether a status an enemy is in still lasts, apart from its time: a game may have something that ends a
    /// status early. Each enemy in a status asks on its turn. Plainly it lasts its time.
    /// </summary>
    public virtual bool StatusLasts(GameSession session, string status) => true;

    /// <summary>
    /// Makes what keeps how each screen of the room being played lets the view in, for <paramref name="session"/>.
    /// Plainly a <see cref="RoomScrollCells"/>, which keeps the room's own screens and nothing else.
    /// </summary>
    public virtual IScrollCells CreateScrollCells(GameSession session) => new RoomScrollCells();

    /// <summary>
    /// Makes what decides how the sounds and music asked for come to be heard, which may read the game's data from
    /// <paramref name="content"/>. Plainly an <see cref="ImmediateSoundFlow"/>, which lets every sound in at once.
    /// </summary>
    public virtual ISoundFlow CreateSoundFlow(ContentLibrary content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new ImmediateSoundFlow(SoundRulesFile.Length == 0 ? null : content.Data<SoundRulesValues>(SoundRulesFile));
    }

    /// <summary>
    /// The data file of the rules the plain way with sound goes by (<see cref="SoundRulesValues"/>): which sounds hold
    /// their channel, and each area's music. Plainly none: no sound holds its channel, and a room with no music is silent.
    /// A game with a flow of its own has no use for it.
    /// </summary>
    [Export]
    [ModFile(typeof(SoundRulesValues))]
    public string SoundRulesFile { get; set; } = "";

    /// <summary>
    /// Makes the mode that takes the player from the room being played through <paramref name="exit"/> to the room it
    /// leads to, and hands play back there. The engine notices the player in a way out and knows where it leads and
    /// where they arrive; how a game passes between its rooms is the game's own. Plainly a <see cref="RoomPassageMode"/>:
    /// a cut to the room it leads to. The engine has two more a game may make here: a fade
    /// (<see cref="FadePassageMode"/>) and a scroll from the one room into the other (<see cref="ScrollPassageMode"/>).
    /// </summary>
    public virtual GameMode CreateRoomTransition(PlayingMode playing, RoomExit exit) => new RoomPassageMode(playing, exit);

    /// <summary>Other mods were laid over the assets: what the game keeps of its own that it read from them is taken up again, and what is shown is shown from them.</summary>
    public virtual void TakeUpMods(GameSession session)
    {
    }

    /// <summary>
    /// Makes the mode that tells the player of <paramref name="failure"/>, which stopped play, and goes on to the title or
    /// the mods from there (#4974). Plainly the game has no screen for it, and ends with the failure.
    /// </summary>
    /// <exception cref="ModException">The game has no screen that tells of a mod's failure.</exception>
    public virtual GameMode CreateModFailureMode(ModFailure failure) => throw new ModException(failure);

    /// <summary>Makes the session-long services this game adds, one of each.</summary>
    public virtual IReadOnlyList<ISessionService> CreateServices() => [];

    /// <summary>Makes the session's player.</summary>
    /// <exception cref="InvalidOperationException">No player scene is set, or its root is not a player.</exception>
    public virtual Player CreatePlayer()
    {
        PackedScene scene = PlayerScene ?? throw new InvalidOperationException("The game definition names no player scene.");
        Node root = scene.Instantiate();
        return root as Player
            ?? throw new InvalidOperationException($"The player scene's root is a {root.GetType().Name}, not a Player.");
    }

    /// <summary>
    /// Makes the room whose file is <paramref name="path"/>, as <paramref name="content"/> gives it (<see cref="RoomBuilder"/>).
    /// </summary>
    /// <param name="path">The room's file, by its path in the assets tree.</param>
    /// <param name="content">The library its file and all it names are read from.</param>
    /// <returns>The room, set up from its file and entered by nobody yet.</returns>
    /// <exception cref="ContentException">There is no such file, or it cannot be built.</exception>
    public virtual Room CreateRoom(string path, ContentLibrary content)
    {
        return new RoomBuilder(content, AllPlacedKinds).Build(path);
    }

    /// <summary>What the world's index takes of the room whose file is <paramref name="path"/>, read from the file as <paramref name="content"/> gives it.</summary>
    /// <param name="path">The room's file, by its path in the assets tree; nothing in the room is made.</param>
    /// <param name="content">The library its file is read from.</param>
    /// <exception cref="ContentException">There is no such file, or it cannot be read.</exception>
    public virtual RoomOutline OutlineOf(string path, ContentLibrary content) => RoomOutline.Read(path, content, this);

    /// <summary>
    /// Makes the sequence a new session's random numbers come from. Plainly a <see cref="PlainRandomSequence"/>, the
    /// same numbers every session.
    /// </summary>
    public virtual IRandomSequence CreateRandomSequence() => new PlainRandomSequence(1);

    /// <summary>
    /// Makes the way the player's speed is read against its limits. Plainly one number compared with another
    /// (<see cref="PlainSpeedReadings"/>).
    /// </summary>
    public virtual ISpeedReadings CreateSpeedReadings() => new PlainSpeedReadings();

    /// <summary>
    /// Makes the way the player's body is read for the blocks it is in. Plainly its feet, its middle and its head
    /// (<see cref="PlainBodyReadings"/>).
    /// </summary>
    public virtual IBodyReadings CreateBodyReadings() => new PlainBodyReadings();

    /// <summary>
    /// How the player's body is moved through a room on this update of <paramref name="session"/>, given
    /// <paramref name="plain"/>, the engine's plain moves: those, or the same with the game's own way of trying or
    /// stopping its player's moves.
    /// </summary>
    public virtual Collision.MoveOptions BodyMoves(GameSession session, Collision.MoveOptions plain) => plain;
}
