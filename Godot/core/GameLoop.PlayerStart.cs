using Engine.Configuration;
using Engine.Content;
using Engine.Input;
using Engine.Shared;
using Godot;

namespace Engine.Core;

/// <summary>
/// The player's start of the loop, which a game has unless its build gives another: what the game does first of its own,
/// the renderer settled and the shaders drawn, the folder of the player's files chosen, and play from the player's
/// devices, or from a recording the game was started with (<c>--play</c>), and recorded where it was started with
/// <c>--record</c>.
/// </summary>
/// <remarks>
/// It names nothing of any one game: what it asks of the game, it asks its <see cref="GameDefinition"/>. A build that
/// starts another way (one that plays unattended, one that runs checks) leaves this file out of what it compiles and gives
/// its own part, or none.
/// </remarks>
public partial class GameLoop
{
    /// <summary>The recording of the session the player asked for by starting the game with --record; none otherwise.</summary>
    private InputRecording? _recording;

    /// <summary>The recording played in place of the player's devices, asked for by starting the game with --play; none otherwise.</summary>
    private InputPlayback? _playback;

    /// <summary>What the game has settled by the time it can be played: what <see cref="PlayGame"/> begins it with.</summary>
    /// <param name="Definition">The game to play.</param>
    /// <param name="Options">The player's options, read from the folder their files are kept in.</param>
    /// <param name="Content">The game's assets, with no mod laid over them yet.</param>
    /// <param name="Saves">The player's saved games.</param>
    /// <param name="Mods">The mods installed, with the one the command line names.</param>
    private sealed record Started(GameDefinition Definition, Options Options, ContentLibrary Content, SaveFile Saves, InstalledMods Mods);

    /// <summary>
    /// Begins the exported or edited game: takes in what earlier versions kept on the device, shows what the game does
    /// first of its own, where it has anything (<see cref="GameDefinition.SetupBeforePlay"/>), and prepares play
    /// (<see cref="Prepare"/>). An exported game started for a step of its own in place of play does it and ends.
    /// </summary>
    /// <param name="definition">The game the project setting names.</param>
    partial void Begin(GameDefinition definition)
    {
        // Where something outside the game names the folder for the player's files, they are all kept there, from
        // before any of them is read.
        if (definition.PlayerFilesFolder is { } given)
            PlayerFiles.KeepAllIn(given);

        // What earlier versions kept on the device is taken in before anything of it is read. A recording played
        // writes nothing of the player's.
        if (InputPlayback.AskedFile([.. OS.GetCmdlineArgs(), .. OS.GetCmdlineUserArgs()]) is null)
            PlayerFiles.TakeIntoGame();

        // Whatever the game does of its own before play goes by the player's settings, as kept from an earlier time (#4834).
        IConfiguration settings = definition.ConfigurationOf(OptionsBeforePlay(definition));

#if !TOOLS
        // An exported game may have a step of its own done in place of play, as a launcher asks for one (#4672).
        if (definition.StepInPlaceOfPlay(OS.GetCmdlineUserArgs(), settings) is { } code)
        {
            GetTree().Quit(code);
            return;
        }
#endif

        if (definition.SetupBeforePlay(settings, () => Prepare(definition)) is { } setup)
            AddChild(setup);
        else
            Prepare(definition);
    }

    /// <summary>
    /// Prepares the game the project names to be played: settles the renderer and has the game's
    /// shaders drawn, and then opens it (<see cref="Open"/>).
    /// </summary>
    /// <param name="definition">The game to prepare.</param>
    private void Prepare(GameDefinition definition)
    {
        try
        {
            // An exported game takes arguments it does not know of among its own; one started from the editor, after "--".
            string[] arguments = [.. OS.GetCmdlineArgs(), .. OS.GetCmdlineUserArgs()];

            // The renderer is settled before anything is drawn, from the player's options as they can be read before the
            // folder they are kept in is chosen, which is then asked for just before the title (#5169); where the options in
            // the folder chosen name another, the game starts again with it as it opens. A recording's options are its own,
            // read as it opens, which settles the renderer from them.
            Options before = OptionsBeforePlay(definition);
            if (InputPlayback.AskedFile(arguments) is null && SettleRenderer(definition, before, startsAgain: true))
                return;

            ContentLibrary content = ContentLibrary.ForProject();
            if (!DrawsShaders(definition, before, content, asksAfterCrash: true, () => Open(definition, arguments, content)))
                Open(definition, arguments, content);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>
    /// Opens the game once its renderer is settled and its shaders drawn: asks where the player's files are kept, where it
    /// has to, reads them, and plays.
    /// </summary>
    /// <param name="definition">The game to open.</param>
    /// <param name="arguments">Every argument the program was started with, Godot's own among them, which may ask for a recording to be played or made.</param>
    /// <param name="content">The game's assets, from which the words shown before play are read.</param>
    private void Open(GameDefinition definition, string[] arguments, ContentLibrary content)
    {
        try
        {
            // The player is asked where to keep the saves, the mods and the options before play opens any (#5091), just
            // before the title (#5169). A recording has a folder of its own.
            if (InputPlayback.AskedFile(arguments) is null && AsksFolder(definition, () => Open(definition, arguments, content)))
                return;

            string recordings = PlayerFiles.PathOf("recordings");

            // Started with --play, a recording is played: from the player's files it started from, put in a folder of
            // their own, which the game then keeps its files in.
            if (InputPlayback.AskedFile(arguments) is { } played)
            {
                _playback = InputPlayback.Read(played, line => definition.FromEarlierVersion(PlayerFile.RecordingLine, line));
                PlayerFiles.PlayFrom(_playback.Unpack(PlayerFiles.PathOf("playback"), ModsOf(definition)));
                GD.Print($"Playing the recording {_playback.File}, {_playback.Updates} updates, from the player's files in {PlayerFiles.Folder}");
            }

            SaveFile saves = SavesOf(definition);
            InstalledMods mods = ModsOf(definition);

            // A start that ended drawing a mod's shader says so first, whether or not the game's own are to be drawn again, and
            // offers to go on with that mod off (#5733): the files are then read again as the player left them. A recording is
            // played with the mods it was made with.
            if (_playback is null && Renderer.Draws && ShaderCrash.OfLooks.Left() is not null)
            {
                AddChild(ShaderCrashScreen.Of(WordsBeforePlay(definition, OptionsOf(definition), content), ShaderCrash.OfLooks,
                    () => Open(definition, arguments, content), mods));
                return;
            }

            // Started with --record, the session is recorded from the player's files it starts with, as they stand
            // before anything of the game reads or writes them.
            if (InputRecording.AskedFile(arguments, recordings) is { } file)
            {
                _recording = InputRecording.Begin(file, PlayerFiles.Folder, PlayerFiles.PathOfPlay(PlayerFiles.OptionsFile),
                    PlayerFiles.PathOfPlay(PlayerFiles.SavesFolder), ProjectSettings.GetSetting(NuGetVersion.VersionSetting, "").AsString(), mods.ForRecording());
                GD.Print($"Recording the inputs to {_recording.File}");
            }

            Options options = OptionsOf(definition);
            if (SettleRenderer(definition, options, startsAgain: true))
                return;

            // The shaders of the looks of the mods switched on are drawn before play too, once the mods are known, where what
            // this computer has compiled of them is not what is used now (#5311).
            var started = new Started(definition, options, content, saves, mods);
            IReadOnlyList<Engine.Looks.LookShader> looks = Engine.Looks.LookShaders.In(mods.Layers(playHeld: false), definition.AllLookPieces);
            if (ShaderSetup.LooksNeeded(looks))
            {
                AddChild(ShaderSetup.ForLooks(WordsBeforePlay(definition, options, content), looks, () => PlayGame(started), Fail));
                return;
            }

            PlayGame(started);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    /// <summary>The mods installed with the game, and the one the command line names.</summary>
    /// <param name="definition">The game, which says which of a mod's files are only look or sound.</param>
    private static InstalledMods ModsOf(GameDefinition definition)
    {
        InstalledMods mods = InstalledModsOf(definition);
        if (InstalledMods.AskedFolder([.. OS.GetCmdlineArgs(), .. OS.GetCmdlineUserArgs()]) is { } folder)
            mods.PlayWith(folder);
        return mods;
    }

    /// <summary>Begins play of the game its start has settled: from the player's devices, or the recording it plays.</summary>
    /// <param name="started">What the start has settled: the game, its assets and the player's files.</param>
    private void PlayGame(Started started)
    {
        try
        {
            (GameDefinition definition, Options options, ContentLibrary content, SaveFile saves, InstalledMods mods) = started;
            DeviceInputSource? devices = _playback is null ? Devices(options) : null;
            IInputSource source = devices is not null ? new MappedDevices(devices) : _playback!;
            Play(definition, source, content, mods, saves, options);

            // F11 and Alt+Enter switch between filling the screen and a window where the loop sets the window, the keys
            // reaching nothing of play (#4920).
            if (_setsWindow && devices is not null)
                devices.WindowShortcut += () => Session.Definition.SwitchFullScreen(Session);
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
    }

    partial void Updating(long update)
    {
        // A recording played has the picture the size it was as each update was played.
        if (_playback is not null && _playback.ScreenChangesOn(update))
            FitScreen();
        if (_playback is not null && update == _playback.Updates + 1)
            GD.Print($"[update {update}] the recording {_playback.File} is over: nothing is held from now on");
    }

    /// <summary>Writes the update's input to the recording being made, if there is one.</summary>
    /// <param name="update">The number of the update the input is for.</param>
    /// <param name="sampled">What the player's devices gave for it.</param>
    partial void Sampled(long update, InputSample sampled) => _recording?.Played(update, sampled);

    /// <summary>Tells the recording being made, if there is one, of the player's last arrival in a room, once each update is played.</summary>
    partial void Played() => _recording?.Arrived(Session.UpdateNumber, Session.LastArrival);

    /// <summary>Has the picture be the size a recording was made at, while one is played.</summary>
    /// <param name="screen">Set to the recording's size in pixels and the whole scale it is shown at; left as it is while none is played.</param>
    partial void ScreenAsked(ref (Vector2I Size, int Scale)? screen)
    {
        // A recording played has the picture of the size it was, at the largest whole scale the window holds it.
        if (_playback is null)
            return;
        (int width, int height) = _playback.ScreenFor(Session.UpdateNumber + 1);
        var size = new Vector2I(width, height);
        screen = (size, ScaleFor(GetWindow().Size, size));
    }

    /// <summary>Writes the picture's new size to the recording being made, if there is one, as of the next update.</summary>
    /// <param name="size">The picture's size, in the game's own pixels.</param>
    partial void ScreenFitted(Vector2I size) => _recording?.Screen(Session.UpdateNumber + 1, size.X, size.Y);

    /// <summary>Closes the recording, if there is one, once every line asked for is written.</summary>
    partial void Leaving()
    {
        _recording?.Dispose();
        _recording = null;
    }
}
