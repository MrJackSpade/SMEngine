using Engine.Configuration;
using Engine.Actors;
using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Godot;

namespace Engine.Core;

/// <summary>
/// One running game: the things that last for as long as it is played, built from the <see cref="GameDefinition"/> and
/// handed to whatever needs them. It holds no rules of play and names nothing of a particular game.
/// </summary>
public sealed partial class GameSession
{
    /// <summary>The picture the mode in control is shown in.</summary>
    private readonly GamePicture _host;

    /// <summary>The player, once one has been asked for.</summary>
    private Player? _player;

    /// <summary>
    /// Starts a session of <paramref name="definition"/>'s game, showing its modes in <paramref name="host"/> and
    /// loading its assets through <paramref name="content"/>, the switched-on <paramref name="mods"/> laid over them before
    /// anything is read (#4860); and reading the world as <paramref name="world"/>, another session's index of the same
    /// game's, where it is given, in place of making its own.
    /// </summary>
    /// <param name="definition">The game to be played, from which everything of its own is made.</param>
    /// <param name="host">The picture its modes are drawn in.</param>
    /// <param name="content">The library the assets are loaded through, which the mods are laid over.</param>
    /// <param name="mods">The mods installed.</param>
    /// <param name="saves">The save slots.</param>
    /// <param name="options">The player's bindings, and their configuration as it is kept.</param>
    /// <param name="world">Another session's index of the same game's world; null to make its own.</param>
    public GameSession(GameDefinition definition, GamePicture host, ContentLibrary content, InstalledMods mods, SaveFile saves, Options options, WorldIndex? world = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(mods);
        ArgumentNullException.ThrowIfNull(saves);
        ArgumentNullException.ThrowIfNull(options);
        _host = host;
        Definition = definition;
        Content = content;
        Content.PlayersTrackForms = definition.PlayersTrackForms;
        Mods = mods;
        Saves = saves;
        Options = options;
        _worldIndex = world;
        Configuration = definition.ConfigurationOf(options);
        Schemes = new ControlSchemes(this);
        LayMods();
        Random = new GameRandom(definition.CreateRandomSequence());
        // The engine's own services come before the game's: a ride that outlasts a room is every game's.
        Services.Add(Rides);
        definition.AddServices(Services);
        foreach (ISessionService service in Services.All)
            Hand(service);
        ScrollCells = definition.CreateScrollCells(this);
        Clock = new GameClock(definition.PlayRules.ClockPeriod, definition.PlayRules.ShortClockPeriod);
        Sounds = new SoundRequests(definition.CreateSoundFlow(content));
        Vector2I standard = StandardScreen;
        int screen = definition.ScreenSize;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(screen);
        PlayRules rules = definition.PlayRules;
        Camera = new Camera(standard.X, standard.Y)
        {
            Screen = screen,
            LowerRest = screen - standard.Y - definition.PlayRules.ViewRestsShortBy,
            ClosedScreenDrift = definition.PlayRules.ClosedScreenDrift,
            CheckedAcrossIn = rules.ViewChecksScreensHalfAScreenIn ? screen / 2 : standard.X / 2,
            CheckedDownIn = rules.ViewChecksScreensHalfAScreenIn ? screen / 2 : standard.Y / 2,
            BelowNothingIsPastEveryBoundary = rules.ViewBelowNothingIsPastEveryBoundary,
        };
        Shown = new ShownView(standard) { Screen = screen, CheckedAcrossIn = Camera.CheckedAcrossIn };
        Darkness = new ScreenDarkness(host, definition.ScreenDarknessLevels);
        Light = new WorldLight(host) { WorldDark = definition.WorldDark, LitRoomDark = definition.LitRoomDark };
        _begun = true;
        Mode = TellOfMod() ?? definition.CreateFirstMode();
        ShowWithKept([.. Kept(Mode)]);
        Darkness.DrawWhile(KeepsPlay(Mode));
        Light.DrawWhile(KeepsPlay(Mode));
    }

    /// <summary>Whether <paramref name="mode"/> is play, or keeps play beneath it.</summary>
    /// <param name="mode">The mode, in control or about to be.</param>
    private static bool KeepsPlay(GameMode mode) => Kept(mode).Any(kept => kept is PlayingMode);

    /// <summary>The game being played.</summary>
    public GameDefinition Definition { get; }

    /// <summary>The session-long services: the engine's own and those the game adds.</summary>
    public SessionServices Services { get; } = new();

    /// <summary>The rides that outlast a room, which every game has.</summary>
    public World.Objects.CarriedRide Rides { get; } = new();

    /// <summary>
    /// Hands <paramref name="made"/> each of the session's services it takes (<see cref="ITakes{TService}"/>). The
    /// session hands a mode as it takes control and the player as they are made, and a room each thing that joins it;
    /// what is made with the session is handed by it as it is made; and whatever makes anything else that takes one
    /// hands it so, before it does any of its work.
    /// </summary>
    /// <param name="made">Something just made.</param>
    public void Hand(object made) => Services.HandTo(made);

    /// <summary>Where the game's assets are loaded from.</summary>
    public ContentLibrary Content { get; }

    /// <summary>The mods installed, whose switched-on ones are laid over the assets (<see cref="LayMods()"/>).</summary>
    public InstalledMods Mods { get; }

    /// <summary>What the mods were last laid for: their changes till then, and whether play was held. Null before they were.</summary>
    private (int Changes, bool Held)? _laidFor;

    /// <summary>The ids of the world's things (#5936), the same in every game played with the same mods: what is made from each counted from the session's start.</summary>
    public Engine.World.WorldIds Ids { get; } = new();

    /// <summary>
    /// The online code of the mods played with (#5927), stepped once each update after the mode has played it, in every mode, and
    /// what the player has allowed mods to reach and keep (#5922). None of it runs while a recording is played.
    /// </summary>
    public Engine.Mods.ModsOnline Online { get; } = new(Engine.Input.InputPlayback.AskedFile([.. OS.GetCmdlineArgs(), .. OS.GetCmdlineUserArgs()]) is not null);

    /// <summary>The save slots.</summary>
    public SaveFile Saves { get; }

    /// <summary>The player's settings.</summary>
    public Options Options { get; }

    /// <summary>The control schemes the session is played with, which turn the player's inputs into what they want.</summary>
    public ControlSchemes Schemes { get; }

    /// <summary>
    /// The save slot this session's game is saved to, numbered from 1: the slot last chosen, which the saves keep
    /// (<see cref="SaveFile.ChosenSlot"/>), so a game started again begins on the slot it was last played in.
    /// </summary>
    public int Slot
    {
        get => Saves.ChosenSlot;
        set => Saves.ChosenSlot = value;
    }

    /// <summary>The game's words in the language they were last asked for in.</summary>
    private GameText? _text;

    /// <summary>The language <see cref="_text"/> is in.</summary>
    private string _textLanguage = "";

    /// <summary>The game's words in the player's language, read from the language's file in the game's text folder.</summary>
    public GameText Text
    {
        get
        {
            string language = Definition.Language(Configuration);
            if (_text is null || _textLanguage != language)
            {
                GameText words = GameText.Read(Content, $"{Definition.LanguagesFolder}/{language}.json");
                string layout = Definition.LayoutLanguage(words) ?? language;
                _text = layout == language ? words : words.LaidOutAs(GameText.Read(Content, $"{Definition.LanguagesFolder}/{layout}.json"));
                _textLanguage = language;
            }

            return _text;
        }
    }

    /// <summary>The languages the game's words are in, each by the name of its file in the game's languages folder, in order of their names.</summary>
    public IReadOnlyList<string> Languages => Content.DataNamesIn(Definition.LanguagesFolder);

    /// <summary>The font the game's words are drawn in, once it has been asked for.</summary>
    private LetterFont? _font;

    /// <summary>
    /// The font the game's words are drawn in where nothing says otherwise: the one the game definition names, or
    /// none for a game that names none, whose words cannot be drawn.
    /// </summary>
    public LetterFont? Font => Definition.FontFile.Length == 0 ? null : _font ??= LetterFont.Read(Content, Definition.FontFile);

    /// <summary>The player's configuration: the options', one shared by every game (#5253).</summary>
    public IConfiguration Configuration { get; }

    /// <summary>The world as the game's rooms give it, read from them once when it is first asked for, and again once other mods are laid.</summary>
    public WorldIndex WorldIndex => _worldIndex ??= WorldIndex.Of(Definition, Content);

    /// <summary>The world as it was last read; null until it is asked for, and again once other mods are laid.</summary>
    private WorldIndex? _worldIndex;

    /// <summary>
    /// The map of an area in the file at <paramref name="path"/> (<see cref="Area"/>): read from its file once, the first time
    /// it is asked for, and kept until other mods are laid, as the world is. The HUD and the maps of what is explored
    /// ask for theirs every update as the player moves, and reading the file each time cost most of an update at a
    /// boost (#5247).
    /// </summary>
    /// <param name="path">The file's path in the assets tree.</param>
    public Area AreaAt(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (_areas)
        {
            if (!_areas.TryGetValue(path, out Area? map))
                _areas[path] = map = Area.Read(Content, path);
            return map;
        }
    }

    /// <summary>The areas' maps read so far, by their files' paths (<see cref="AreaAt"/>).</summary>
    private readonly Dictionary<string, Area> _areas = new(StringComparer.Ordinal);

    /// <summary>
    /// Reads the world now (<see cref="WorldIndex"/>), before the first update, so that the first thing that needs it does
    /// not stop the game while every room is read: for the start of the game a player plays. Where a mod's room cannot be
    /// read, the player is told of it as in play.
    /// </summary>
    public void ReadWorld()
    {
        try
        {
            _ = WorldIndex;
        }
        catch (Exception exception) when (ModFailure.Of(exception, Mods, Content) is { } failure)
        {
            GiveControl(Stop(failure, exception));
        }
    }

    /// <summary>The answers the mods laid over the assets give the game's decisions, worked out as they are laid.</summary>
    public DecisionAnswers Decisions => _decisions ??= Definition.ReadDecisions(Content);

    /// <summary>The answers as they were last read; null until they are asked for, and again once other mods are laid.</summary>
    private DecisionAnswers? _decisions;

    /// <summary>What follows the moments of every room (<see cref="World.MomentRule"/>), as the mods laid over the assets have it.</summary>
    public IReadOnlyList<MomentRule> Rules => _rules ??= Definition.ReadRules(Content);

    /// <summary>The rules as they were last read; null until they are asked for, and again once other mods are laid.</summary>
    private IReadOnlyList<MomentRule>? _rules;

    /// <summary>
    /// How the world of the game being played is put together: where its exits lead and what lies where. It is the
    /// authored world until a game says otherwise: one loaded takes its file's (<see cref="SaveData.ApplyTo"/>), a new
    /// one is given its own as it begins, a demo plays the authored world. Beginning again keeps it, as a death does
    /// to the game whose world it is.
    /// </summary>
    public WorldLayout Layout => _layout ??= WorldIndex.Authored;

    /// <summary>The layout given or last asked for; null for the authored world until it is asked for, and once other mods are laid over it.</summary>
    private WorldLayout? _layout;

    /// <summary>Has the game being played, and those it begins again, played in the world <paramref name="layout"/> lays out.</summary>
    /// <param name="layout">The layout, authored or another's.</param>
    public void UseLayout(WorldLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _layout = layout;
    }

    /// <summary>
    /// Starts the session's game afresh, as after a death or on loading a save: what has happened is forgotten, and the
    /// player is a new one.
    /// </summary>
    public void BeginAgain()
    {
        Progress = new Progress();
        EnemyPasses = 0;
        LetPlayerGo();

        // The view's measure of how far the player last moved across starts again with the new player.
        Camera.TakePlayerAsNew();

        // The screen is fully lit again, its fade at no pace, whatever the game before left it.
        Darkness.Restart(0, 0);
        _messages.Clear();
        _conversation = null;
        (_pauseAskedBy, _whenPauseOver) = (null, null);
        SaveRequested = null;
        NoticeAsked = null;
        foreach (ISessionService service in Services.All)
            service.BeginAgain();
    }

    /// <summary>
    /// Makes the player anew within the game being played: a new one as the game definition makes it, carrying only
    /// what the one before carried (<see cref="Inventory.TakeAllOf"/>). Whatever else the one before was doing, held
    /// or had left of a hurt goes with it, and what has happened in the game stays. For a game that sets its player
    /// up afresh partway through, between rooms.
    /// </summary>
    public void RenewPlayer()
    {
        Player before = Player;
        Player made = NewPlayer();
        made.Inventory.TakeAllOf(before.Inventory);

        // As when the game begins again: a player left in a room goes with the room; one in no room is done with here.
        if (before.GetParent() is null)
            before.Free();
        _player = made;

        // The view's measure of how far the player last moved across starts again with the new player.
        Camera.TakePlayerAsNew();
    }

    /// <summary>
    /// Starts the session's game afresh and, when the session's save slot holds a save, puts the saved game into it.
    /// Returns the save, which says where play resumes, or null when the slot holds none.
    /// </summary>
    public SaveData? LoadSlot()
    {
        BeginAgain();
        if (!Saves.Has(Slot))
            return null;
        SaveData save = Saves.Read(Slot);
        save.ApplyTo(this);
        return save;
    }

    /// <summary>The view onto the room being played.</summary>
    public Camera Camera { get; }

    /// <summary>
    /// The part of the room on the display, about the camera's view, which play goes by only as <see cref="PlayView"/> says.
    /// The host tells it the display's size.
    /// </summary>
    public ShownView Shown { get; }

    /// <summary>
    /// The part of the room things are in view within, as the game's definition has it
    /// (<see cref="GameDefinition.ThingsView"/>): plainly <see cref="PlayView"/>. A room answers whether a place or a
    /// rectangle is in it (<see cref="World.Room.IsInView(int, int, int)"/>).
    /// </summary>
    public PixelRect ThingsView => Definition.ThingsView(this);

    /// <summary>
    /// A window measured about the camera's view (<paramref name="window"/>, in the room's pixels), grown on each side
    /// by as far as the view of play reaches past the camera's there (<see cref="PlayView"/>): itself where play goes
    /// by the camera's view alone, and taking in all the display shows besides where play goes by the display, so that
    /// what a wide display shows acts in it as what the camera's view shows does.
    /// </summary>
    public PixelRect AboutPlay(PixelRect window)
    {
        PixelRect camera = Camera.View, play = PlayView;
        int left = window.Left - (camera.Left - play.Left), top = window.Top - (camera.Top - play.Top);
        int right = window.Right + (play.Right - camera.Right), bottom = window.Bottom + (play.Bottom - camera.Bottom);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// The part of the room play goes by: where enemies take their turns and how far shots go before they are gone.
    /// The camera's view; or, where the game lets play go by the display
    /// (<see cref="GameDefinition.PlaysByDisplay"/>), the camera's view and all the display shows besides.
    /// </summary>
    public PixelRect PlayView
    {
        get
        {
            PixelRect view = Camera.View;
            if (!Definition.PlaysByDisplay(this))
                return view;
            PixelRect shown = Shown.RectOf(Camera);
            int left = Math.Min(view.Left, shown.Left), top = Math.Min(view.Top, shown.Top);
            return new PixelRect(left, top, Math.Max(view.Right, shown.Right) - left, Math.Max(view.Bottom, shown.Bottom) - top);
        }
    }

    /// <summary>
    /// The size of the standard screen, which every screen of the game is laid out on and which the camera sees of a
    /// room: the project's viewport size. A display may be wider or taller (<see cref="ShownView"/>).
    /// </summary>
    public static Vector2I StandardScreen => new(
        ProjectSettings.GetSetting("display/window/size/viewport_width").AsInt32(),
        ProjectSettings.GetSetting("display/window/size/viewport_height").AsInt32());

    /// <summary>
    /// How dark the screen is beneath whatever shows play. It is the session's, so it outlasts whichever mode set it;
    /// it is drawn only while play is on screen or kept beneath the mode in control.
    /// </summary>
    public ScreenDarkness Darkness { get; }

    /// <summary>How lit the world is while play is on screen.</summary>
    public WorldLight Light { get; }

    /// <summary>Whether it rains out of doors, for show alone, decided anew every spell of real time.</summary>
    public Weather Weather => _weather ??= new Weather(TimeSpan.FromMinutes(Definition.WeatherSpellMinutes), Definition.ChanceOfRain);

    private Weather? _weather;

    /// <summary>
    /// Opens an update: each session service that opens one plays its part (<see cref="IUpdateOpener"/>). A room opens
    /// its own updates with this; a mode whose update is no room's calls it where its update opens as one does.
    /// </summary>
    public void OpenUpdate()
    {
        foreach (IUpdateOpener opener in Services.All.OfType<IUpdateOpener>())
            opener.OpenUpdate(this);
    }

    /// <summary>How each screen of the room being played lets the view in.</summary>
    public IScrollCells ScrollCells { get; }

    /// <summary>What gameplay has asked to hear.</summary>
    public SoundRequests Sounds { get; }

    /// <summary>
    /// Is done with the player, as the session begins again or ends: one left in a room goes with the room; one in no
    /// room (taken out of the last and put in no other) is freed here, or nothing would free them. Left alive to the
    /// end of the program, their 3D scenes outlived the meshes they draw, and Godot's engine freed memory twice as it
    /// quit (#4821).
    /// </summary>
    internal void LetPlayerGo()
    {
        if (_player is not null && GodotObject.IsInstanceValid(_player) && _player.GetParent() is null)
            _player.Free();
        _player = null;
    }

    /// <summary>The player. One lasts the whole session, going from room to room.</summary>
    public Player Player => _player ??= NewPlayer();

    /// <summary>A player as the game's definition makes one, of the class a mod's code may answer for, as one may be switched on while they are played, whose equipment lets them do what the assets now say it does.</summary>
    private Player NewPlayer()
    {
        Player made = Definition.CreatePlayer();
        if (Engine.Mods.ModApi.ClassFor(made.GetType()) is not null)
            made = (Player)Engine.Mods.ModClass.Over(made);
        Hand(made);
        made.Inventory.GoBy(Definition.ReadAbilities(Content));
        return made;
    }

    /// <summary>The room the player stands in, or null while the player is in none (a screen of menus, or none made yet).</summary>
    public Room? RoomInPlay =>
        _player is not null && GodotObject.IsInstanceValid(_player) && _player.GetParent() is Room room ? room : null;

    /// <summary>The messages asked for and not yet shown, by name, in the order they were asked for.</summary>
    private readonly Queue<(string Message, string Fanfare, int HoldUpdates)> _messages = new();

    /// <summary>Takes the next message waiting to be shown, with its fanfare and how long it is held, or null when none is.</summary>
    public (string Message, string Fanfare, int HoldUpdates)? TakeMessage() => _messages.Count > 0 ? _messages.Dequeue() : null;

    /// <summary>The question asked and not yet shown, with who is to be given its answer.</summary>
    private (string Message, Action<bool> Answered, MessageAfterYes? AfterYes)? _question;

    /// <summary>Takes the question waiting to be shown, with what follows a yes to it, or null when none is.</summary>
    public (string Message, Action<bool> Answered, MessageAfterYes? AfterYes)? TakeQuestion()
    {
        (string, Action<bool>, MessageAfterYes?)? question = _question;
        _question = null;
        return question;
    }

    /// <summary>Where the game was last asked to be saved: the room's scene and the entry point in it. Null until it is asked.</summary>
    public (string Room, string EntryPoint)? SaveRequested { get; private set; }

    /// <summary>Takes the request to save, if there is one.</summary>
    public (string Room, string EntryPoint)? TakeSaveRequest()
    {
        (string, string)? request = SaveRequested;
        SaveRequested = null;
        return request;
    }

    /// <summary>The count of updates played.</summary>
    public GameClock Clock { get; }

    /// <summary>The gameplay random generator.</summary>
    public GameRandom Random { get; }

    /// <summary>What has happened that must not be forgotten.</summary>
    public Progress Progress { get; private set; } = new();

    /// <summary>The mode in control.</summary>
    public GameMode Mode { get; private set; }

    /// <summary>
    /// The first mode of a kind, from the one in control down through each mode that one keeps beneath it
    /// (<see cref="GameMode.Keeps"/>); none while no such mode is there.
    /// </summary>
    /// <typeparam name="T">The kind of mode looked for.</typeparam>
    public T? ModeOver<T>() where T : GameMode
    {
        for (GameMode? mode = Mode; mode is not null; mode = mode.Keeps)
        {
            if (mode is T found)
                return found;
        }

        return null;
    }

    /// <summary>The HUD of the play under way, whatever modes lie over play now; none while there is no play, or it has none.</summary>
    public Ui.GameHud? HudOfPlay => ModeOver<PlayingMode>()?.Hud;

    /// <summary>
    /// How many passes the rooms' enemies have had since the game was last begun: one for each update of a room, and
    /// one for each update of a passage between rooms on which the enemies take their turns. It is kept from room to
    /// room, and read by what is timed by the enemies' passes and not by the clock. Play begun where another left off
    /// takes up its count.
    /// </summary>
    public long EnemyPasses { get; internal set; }

    /// <summary>Counts an enemies' pass that has just ended. The room does this.</summary>
    internal void CountEnemyPass() => EnemyPasses++;

    /// <summary>A room the player came into: the room, by its scene, and the entry point they came in by ("" for a place given).</summary>
    /// <param name="Room">The room's file, by its path in the assets tree.</param>
    /// <param name="EntryPoint">The entry point's name; empty for a place given.</param>
    public sealed record RoomArrival(string Room, string EntryPoint);

    /// <summary>The player's last coming into a room, none before the first: a recording of the session writes each (<see cref="Input.InputRecording"/>).</summary>
    public RoomArrival? LastArrival { get; private set; }

    /// <summary>The player comes into <paramref name="room"/> by <paramref name="entryPoint"/>.</summary>
    /// <param name="room">The room's file, by its path in the assets tree.</param>
    /// <param name="entryPoint">The entry point's name; empty for a place given.</param>
    public void EnteredRoom(string room, string entryPoint) => LastArrival = new RoomArrival(room, entryPoint);

    /// <summary>
    /// The number of the update being played, counted from the session's start whatever the clock counts: for telling
    /// one update from another, not for timing anything.
    /// </summary>
    public long UpdateNumber { get; private set; }

    /// <summary>
    /// Moves on to the next update's number without playing an update, for a room played outside <see cref="Step"/> as a
    /// check's stand-in world plays one: so that an update of it is told from the one before, as play's are.
    /// </summary>
    internal void MoveToNextUpdate() => UpdateNumber++;

    /// <summary>
    /// The look clock (#5311): the updates of play so far, counted from the session's start, by which every look moves. It
    /// counts every update but those that hold play: an update on which the room in play is kept on screen and not played
    /// (beneath a pause, a message or a passage through a door), or is played with its surroundings held still
    /// (<see cref="Stopped.Surroundings"/>). With no room in play, as at the title and in the menus, it runs on. It never
    /// comes round to nought, and runs no faster on a faster display, as it counts updates.
    /// </summary>
    public long PlayedUpdates { get; private set; }

    /// <summary>
    /// The look clock in seconds (<see cref="PlayedUpdates"/>), coming round to nought every four hours so that it stays
    /// exact as a phone's shader holds it: what every shader is given as the global uniform <c>game_time</c>
    /// (<see cref="GiveLookClock"/>), in place of Godot's <c>TIME</c>, which runs on while play is held and comes round every hour.
    /// </summary>
    public float PlaySeconds => PlayedUpdates % LookClockRound / 60f;

    /// <summary>
    /// The controllers the player has, as the input of the update last played told of them (<see cref="GameInput.Devices"/>): what
    /// a menu or a message marks its buttons by, so that nothing past the device source asks which controllers there are. None
    /// before the first update.
    /// </summary>
    public DevicesUsed Devices { get; private set; }

    /// <summary>
    /// Plays one update by what the player did in it, which the control schemes turn into what they want. One whose code
    /// fails is set aside with its mod, so that it does not fail again on the next, and play stops to tell of it.
    /// </summary>
    /// <param name="sample">The buttons, the sticks and the pointer as the update's input was read.</param>
    public void Step(InputSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        GameInput input;
        try
        {
            input = Schemes.IntentsOf(sample);
        }
        catch (Exception exception) when (ModFailure.Of(exception, Mods, Content) is { } failure)
        {
            SetSchemeAside(failure, exception);
            input = GameInput.None.With(sample.Devices);
        }

        Step(input);
    }

    /// <summary>
    /// Plays one update by what the player wants in it: the mode in control runs, the mode it names takes over if it is a
    /// different one, and the clock moves on.
    /// </summary>
    /// <param name="input">What the player wants, as the control schemes or a check gives it.</param>
    public void Step(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Devices = input.Devices;

        // The scheme play is in this update, which settles its commands: one read with the update's input, or else read
        // now. A mod's scheme that fails as it is read is set aside, and the scheme play is in then read again.
        while (true)
        {
            try
            {
                Schemes.BeginUpdate();
                break;
            }
            catch (Exception exception) when (ModFailure.Of(exception, Mods, Content) is { } failure)
            {
                SetSchemeAside(failure, exception);
            }
        }

        // What of the sounds' own work the update does is the mode's to say: the music's turn as it begins, and
        // what closes it once the mode has played it.
        Sounds.OpenUpdate(Mode.GivesMusicItsTurn);
        Darkness.OpenUpdate();
        _host.Filter = Definition.FiltersPicture(this);
        _host.Over = Definition.ShownOverPicture(this);
        // While the player types words a mod's online code asked for, the keys are theirs, and play and the menus are given nothing (#5931).
        GameInput given = Online.IsTyping ? GameInput.None.With(input.Devices) : input;
        GameMode next;
        try
        {
            next = Mode.Step(given)
                ?? throw new InvalidOperationException($"{Mode.GetType().Name} named no mode to be in control next.");
        }
        catch (Exception exception) when (ModFailure.Of(exception, Mods, Content) is { } failure)
        {
            next = Stop(failure, exception);
        }

        next = TellOfMod() ?? next;
        ClosingSoundWork closing = Mode.SoundWorkAtClose;
        bool counts = Mode.CountsOnClock;
        if (KeepsPlay(Mode))
            Progress.CountGameUpdate();
        if (!ReferenceEquals(next, Mode))
        {
            try
            {
                GiveControl(next);
            }
            catch (Exception exception) when (ModFailure.Of(exception, Mods, Content) is { } failure)
            {
                GiveControl(Stop(failure, exception));
            }
        }

        // The mods' online code goes on in whatever mode is in control, on the game's own clock (#5925).
        try
        {
            Online.Step(this, input, _host);

            // A move a mod's online code asked for is made now, at once (#5939): she comes to it at rest, in the pose at rest.
            if (Online.TakeMove() is ({ } room, { } entry))
            {
                Player.ChangeState(Player.StateAtRest());
                GiveControl(new PlayingMode(room, entry));
            }
        }
        catch (Exception exception) when (ModFailure.Of(exception, Mods, Content) is { } failure)
        {
            GiveControl(Stop(failure, exception));
        }

        Sounds.CloseUpdate(closing);
        if (counts)
            Clock.Advance();
        Schemes.EndUpdate();
        bool played = PlaysLooks();
        if (played)
            PlayedUpdates++;

        if (RoomInPlay is not null)
            GiveLookClock();
        InLooks(played ? static looks => looks.AfterUpdate(played: true) : static looks => looks.AfterUpdate(played: false));
        UpdateNumber++;
    }

    /// <summary>The mode that tells the player of <paramref name="failure"/>, which <paramref name="exception"/> is: play stops at it (#4974).</summary>
    /// <param name="failure">What is wrong, and with which mod.</param>
    /// <param name="exception">What was thrown, which is logged whole.</param>
    private GameMode Stop(ModFailure failure, Exception exception)
    {
        GD.PrintErr($"[update {UpdateNumber}] play stops at a failure of the mod \"{failure.Mod}\": {exception}");
        return Definition.CreateModFailureMode(this, failure);
    }

    /// <summary>Puts <paramref name="next"/> in control, with what it is laid over, and lets go of what it is not.</summary>
    /// <param name="next">The mode, new or one that was kept beneath the mode that finished.</param>
    private void GiveControl(GameMode next)
    {
        // A mode the next one is laid over is kept, on screen, to be handed back to. The mode that finished, and
        // anything it was laid over, is done with unless the next mode is it or keeps it.
        List<GameMode> kept = [.. Kept(next)];
        List<GameMode> done = [.. Kept(Mode).Where(mode => !kept.Contains(mode))];

        // The player lasts the session. One standing in a room that goes with a mode done with is taken out of
        // it first, as on leaving any room, to go on to whatever room comes next; a player the session has already
        // replaced goes with its room.
        if (_player is not null && GodotObject.IsInstanceValid(_player) && _player.GetParent() is Room left
            && done.Any(mode => mode.IsAncestorOf(left)))
        {
            left.Teardown();
        }

        foreach (GameMode mode in done)
        {
            _host.RemoveChild(mode);
            mode.Free();
        }

        Mode = next;
        if (next.HasTakenControl)
            next.Resume();
        else
            ShowWithKept(kept);

        Darkness.DrawWhile(KeepsPlay(Mode));
        Light.DrawWhile(KeepsPlay(Mode));
    }

    /// <summary><paramref name="mode"/>, and every mode it keeps beneath it, the first the mode itself.</summary>
    /// <param name="mode">The mode at the top.</param>
    private static IEnumerable<GameMode> Kept(GameMode mode)
    {
        for (GameMode? kept = mode; kept is not null; kept = kept.Keeps)
            yield return kept;
    }

    /// <summary>
    /// Puts a new mode on screen (the first of <paramref name="kept"/>, which lists it and the modes it keeps). Laid over
    /// modes that have not had control either, it brings them with it: each is put on screen and enters, from the one
    /// at the bottom up, and the new mode last.
    /// </summary>
    /// <param name="kept">The modes from the top down; one that has had control is on screen already, and is left as it is.</param>
    private void ShowWithKept(IReadOnlyList<GameMode> kept)
    {
        for (int index = kept.Count - 1; index >= 0; index--)
        {
            if (!kept[index].HasTakenControl)
                Show(kept[index]);
        }
    }

    /// <summary>Puts a mode on screen and gives it control.</summary>
    /// <param name="mode">The mode, which has not had control before.</param>
    private void Show(GameMode mode)
    {
        _host.AddChild(mode);
        mode.TakeControl(this);

        // Said on the console, so that whoever plays can name where they were when they report something.
        GD.Print($"[update {UpdateNumber}] in control: {mode.GetType().Name}");
    }
}
