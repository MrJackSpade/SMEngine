using Engine.Core;
using Engine.Input;
using Engine.Tests.Collision;
using Engine.Tests.Content;
using Engine.Tests.Input;

namespace Engine.Tests.Core;

/// <summary>
/// A whole stand-in game played through the loop, for checks of the engine's modes. It has two rooms, "a" and "b",
/// each an open floor: "a" has the entry point "Start" and an exit "East" leading to "b"'s exit "West", which leads
/// back. Its words are "hello" and "ask".
/// </summary>
public sealed class StandInGame : IDisposable
{
    /// <summary>The terrain of both rooms: a floor whose top is at pixel 80, and nothing else.</summary>
    private static readonly string[] OpenRoom =
    [
        "................", "................", "................", "................", "................", "################",
    ];

    /// <summary>The loop, whether or not the game has been started in it.</summary>
    private readonly GameLoop _loop = new();

    /// <summary>The game played in it.</summary>
    private readonly TwoRoomDefinition _definition;

    /// <summary>Whether it has been started, as the loop is first asked for.</summary>
    private bool _started;

    /// <summary>A game whose first mode is made by <paramref name="firstMode"/>; play itself when none is given.</summary>
    /// <param name="firstMode">Makes the mode the game starts in; null for play in room "a" at "Start".</param>
    public StandInGame(Func<GameMode>? firstMode = null)
    {
        StandInRoom.WriteAssets(Assets, OpenRoom);
        Assets.With("languages/english.json", """{ "hello": "HELLO", "ask": "REALLY?" }""");
        Saves = new SaveFile(Path.Combine(Assets.Folder, "saves"), 3);
        _definition = new TwoRoomDefinition
        {
            First = firstMode ?? (() => new PlayingMode("a", "Start")),
        };
    }

    /// <summary>The game's definition, for a check that sets something of it before the game starts.</summary>
    public TwoRoomDefinition Definition => _definition;

    /// <summary>The game's assets.</summary>
    public TempAssets Assets { get; } = new();

    /// <summary>The game's save slots.</summary>
    public SaveFile Saves { get; }

    /// <summary>What is down on the controls.</summary>
    public SteeredInputSource Input { get; } = new();

    /// <summary>
    /// The loop, started the first time it is asked for, with the assets as the check has written them by then: a library
    /// reads its folder as it is when made (<see cref="Engine.Content.AssetTree"/>).
    /// </summary>
    public GameLoop Loop
    {
        get
        {
            if (!_started)
            {
                _started = true;
                _loop.Start(_definition, Input, Assets.Library, Engine.Content.InstalledMods.None, Saves, new Options());
            }

            return _loop;
        }
    }

    /// <summary>The session.</summary>
    public GameSession Session => Loop.Session;

    /// <summary>The mode in control.</summary>
    public GameMode Mode => Session.Mode;

    /// <summary>Plays <paramref name="updates"/> updates with the given actions down throughout, and nothing down afterwards.</summary>
    /// <param name="updates">How many updates are played.</param>
    /// <param name="down">The actions down, in place of any that were.</param>
    public void Step(int updates, params GameAction[] down)
    {
        Input.Down.Clear();
        Input.Down.UnionWith(down);
        for (int update = 0; update < updates; update++)
        {
            CheckTime.ThrowIfOver();
            Loop.Step();
        }
        Input.Down.Clear();
    }

    /// <summary>Plays one update in which the given actions are newly pressed, having first played one with nothing down.</summary>
    /// <param name="pressed">The actions, all pressed on the one update and let go after it.</param>
    public void Press(params GameAction[] pressed)
    {
        Step(1);
        Step(1, pressed);
    }

    /// <summary>Plays updates, with the given actions down, until <paramref name="reached"/> holds or a limit is passed.</summary>
    /// <param name="reached">What is waited for, asked before each update.</param>
    /// <param name="down">The actions down throughout.</param>
    /// <exception cref="CheckFailedException">It does not hold within six hundred updates.</exception>
    public void StepUntil(Func<bool> reached, params GameAction[] down)
    {
        for (int update = 0; update < 600; update++)
        {
            if (reached())
                return;
            Step(1, down);
        }

        throw new CheckFailedException("What the check was waiting for did not happen.");
    }

    /// <summary>Frees the game's nodes and deletes its assets.</summary>
    public void Dispose()
    {
        _loop.Free();
        Assets.Dispose();
    }
}
