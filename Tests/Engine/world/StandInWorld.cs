using Engine.Actors;
using Engine.Collision;
using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.Collision;
using Engine.Tests.Content;
using Engine.Tests.Core;
using Engine.Tests.Input;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Tests.World;

/// <summary>
/// A whole stand-in game for the engine's own checks: a session, a player, and one hand-written room built from a grid
/// of letters (the letters are <see cref="StandInRoom"/>'s). Things are added to the room before it is set up, as a
/// scene would place them, or spawned afterwards.
/// </summary>
public sealed class StandInWorld : IDisposable
{
    /// <summary>The game's own loop, which holds the session and, once that is started, the room.</summary>
    private readonly GameLoop _loop = new();

    /// <summary>Whether the room has been set up (<see cref="Setup"/>).</summary>
    private bool _setUp;

    /// <summary>Whether the session has been started, by being asked for (<see cref="Session"/>).</summary>
    private bool _started;

    /// <summary>A world whose room's terrain is the given rows of letters. The player starts at "Start", placed by <see cref="StartAt"/>.</summary>
    /// <param name="rows">The room's rows from the top, a letter to a tile, all as long as each other.</param>
    public StandInWorld(params string[] rows)
    {
        StandInRoom.WriteAssets(Assets, rows);
        Room = new Room { Name = "Room" };
        Room.AddChild(new Terrain { Name = "Terrain", LayoutFile = "room.json" });
        StartAt(24, 32);
    }

    /// <summary>The stand-in game the world is of, which a check may change before the session is first asked for.</summary>
    public StandInDefinition Definition { get; } = new() { UpdatesBeforeHandOver = 0 };

    /// <summary>The world's assets, to which a check may add files before the room is set up.</summary>
    public TempAssets Assets { get; } = new();

    /// <summary>
    /// The session, started the first time it is asked for, with the assets as the check has written them by then: a
    /// library reads its folder as it is when made (<see cref="Engine.Content.AssetTree"/>).
    /// </summary>
    public GameSession Session
    {
        get
        {
            if (!_started)
            {
                _started = true;
                _loop.Start(
                    Definition,
                    new ScriptedInputSource(),
                    Assets.Library,
                    Engine.Content.InstalledMods.None,
                    new SaveFile(Path.Combine(Assets.Folder, "saves"), 3),
                    new Options());
                _loop.AddChild(Room);
            }

            return _loop.Session;
        }
    }

    /// <summary>The room.</summary>
    public Room Room { get; }

    /// <summary>The player.</summary>
    public Player Player => Session.Player;

    /// <summary>
    /// Places the point the player starts at, given as the middle of their feet: the point itself is where their
    /// middle is put, half their standing height above.
    /// </summary>
    /// <param name="x">How far across the room their middle is, in pixels.</param>
    /// <param name="feetY">How far down the room the soles of their feet are, in pixels.</param>
    public StandInWorld StartAt(int x, int feetY)
    {
        Node? old = Room.GetNodeOrNull("Start");
        if (old is not null)
        {
            Room.RemoveChild(old);
            old.Free();
        }

        // The player reads their values as they enter the room, after this: their standing height is read here from
        // the file they will read.
        PlayerValues values = Assets.Library.Data<PlayerValues>(StandInPlayer.ValuesFile);
        Room.AddChild(new Marker2D { Name = "Start", Position = new Vector2(x, feetY - values.Forms[Player.Standing]) });
        return this;
    }

    /// <summary>Places something in the room as a scene would, before the room is set up.</summary>
    /// <typeparam name="T">What is placed, so that the check gets it back as itself.</typeparam>
    /// <param name="node">The thing, already told its data and its name.</param>
    /// <param name="x">Its place across the room, in pixels.</param>
    /// <param name="y">Its place down the room, in pixels.</param>
    /// <returns><paramref name="node"/>.</returns>
    public T Place<T>(T node, int x, int y) where T : Node2D
    {
        node.Position = new Vector2(x, y);
        Room.AddChild(node);
        return node;
    }

    /// <summary>The world of the room as it stands, what is placed in it now included, read afresh each time.</summary>
    public WorldIndex Index => WorldIndex.Of([BuiltRooms.OutlineOf(Room.Name.ToString(), Room)], Assets.Library);

    /// <summary>Has the room set up in the world <paramref name="laying"/> lays out of its index, in place of the authored one.</summary>
    /// <param name="laying">Makes the layout from the index, which it is given as the room is set up.</param>
    public StandInWorld LayOut(Func<WorldIndex, WorldLayout> laying)
    {
        _laying = laying;
        return this;
    }

    /// <summary>Makes the world's layout from its index: the authored one until <see cref="LayOut"/> gives another.</summary>
    private Func<WorldIndex, WorldLayout> _laying = index => index.Authored;

    /// <summary>
    /// Sets the room up, if it has not been, with the player arriving at "Start": its world is the room as it stands,
    /// what is placed in it now included, laid out as <see cref="LayOut"/> was told or as authored.
    /// </summary>
    public StandInWorld Setup()
    {
        if (!_setUp)
        {
            _setUp = true;
            Session.UseLayout(_laying(Index));
            Room.Setup(Session, Player, new RoomEntry("Start", PixelVelocity.Zero, Facing.Right));
        }

        return this;
    }

    /// <summary>Plays <paramref name="updates"/> updates of the room with the given actions held throughout.</summary>
    /// <param name="updates">How many are played; the room is set up first if it has not been, even for none.</param>
    /// <param name="held">What the player holds, never counted as newly pressed.</param>
    public void Step(int updates, params GameAction[] held)
    {
        Setup();
        for (int update = 0; update < updates; update++)
        {
            CheckTime.ThrowIfOver();
            Play(new GameInput(held, []));
        }
    }

    /// <summary>
    /// Plays one update of the room as play does: an update a message stopped part-way is finished at once, the
    /// message left waiting in the session for the check to take.
    /// </summary>
    /// <param name="input">What the player holds and has newly pressed in that update.</param>
    private void Play(GameInput input)
    {
        BeginRoomUpdate();
        Session.Schemes.BeginUpdate();
        Room.Step(input);
        if (Room.UpdateIsSuspended)
            Room.FinishSuspendedUpdate();
        Session.Schemes.EndUpdate();
    }

    /// <summary>
    /// Plays one update of the room alone with <paramref name="stopped"/> held still, as play's update of it does: within an
    /// update of the session's control schemes, which settle the player's commands (#5254).
    /// </summary>
    /// <param name="input">What the player holds and has newly pressed in that update.</param>
    /// <param name="stopped">Which of the room's things do not move in it.</param>
    public void StepRoom(GameInput input, Engine.World.Stopped stopped = Engine.World.Stopped.Nothing)
    {
        BeginRoomUpdate();
        Session.Schemes.BeginUpdate();
        Room.Step(input, stopped);
        Session.Schemes.EndUpdate();
    }

    /// <summary>
    /// Begins an update of the room on the session's next update number where the room was already played on the one it
    /// stands at: play's session moves on as each of its updates closes, and a room played alone is told from its update
    /// before as play's is, so that what was left during one takes its next turn on the next. A check that closes an update
    /// through the session itself has it moved on already.
    /// </summary>
    private void BeginRoomUpdate()
    {
        if (Room.WasPlayedOn(Session.UpdateNumber))
            Session.MoveToNextUpdate();
    }

    /// <summary>Plays one update of the room in which the given actions are newly pressed, and held.</summary>
    /// <param name="pressed">What the player presses; nothing else is held.</param>
    public void Press(params GameAction[] pressed)
    {
        Setup();
        Play(new GameInput(pressed, pressed));
    }

    /// <summary>Plays updates, with the given actions held, until the player stands on the ground or a limit is reached.</summary>
    /// <param name="held">What the player holds all the way down, never counted as newly pressed.</param>
    /// <exception cref="CheckFailedException">They stood on no ground within 600 updates.</exception>
    public void StepUntilLanded(params GameAction[] held)
    {
        Setup();
        for (int update = 0; update < 600; update++)
        {
            Play(new GameInput(held, []));
            if (Player.IsOnGround)
                return;
        }

        throw new CheckFailedException("The player did not land.");
    }

    /// <summary>Adds a collider of <paramref name="role"/> to <paramref name="owner"/>, covering <paramref name="rect"/> from its origin.</summary>
    /// <param name="owner">The node it is a child of, and whose place it moves with.</param>
    /// <param name="role">What it is for: what it hits, or what may hit it.</param>
    /// <param name="rect">Its box in pixels, from the owner's own place.</param>
    /// <param name="name">Its node's name; empty for the role's.</param>
    /// <returns>The collider added.</returns>
    public static Collider AddCollider(Node owner, ColliderRole role, PixelRect rect, string name = "")
    {
        var collider = new Collider { Role = role, Rect = rect, Name = name.Length > 0 ? name : role.ToString() };
        owner.AddChild(collider);
        return collider;
    }

    /// <summary>Frees the world's nodes and deletes its assets.</summary>
    public void Dispose()
    {
        if (!_started)
            Room.Free();
        _loop.Free();
        Assets.Dispose();
    }
}
