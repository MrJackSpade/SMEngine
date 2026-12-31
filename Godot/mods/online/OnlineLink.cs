using Engine.Content;

namespace Engine.Mods;

/// <summary>
/// What a mod's online code (<see cref="Online"/>) reaches through the game, apart from what its code may read and set: the
/// mod, its connection to its host, its store and what it shares with its looks. A connection and a store are made as the
/// code first uses them, and only once the player has allowed the mod them (#5922).
/// </summary>
public abstract class OnlineLink
{
    /// <summary>The mod.</summary>
    private readonly InstalledMod _mod;

    /// <summary>The online code of all the mods, which holds what the player has allowed them and where words are typed.</summary>
    private readonly ModsOnline _online;

    /// <summary>What the mod shares between its online code and its looks, by key.</summary>
    private readonly Dictionary<string, string> _shared;

    /// <summary>The connection, once the code first reaches its host; none before.</summary>
    private ModConnection? _connection;

    /// <summary>The store, once the code first uses it; none before.</summary>
    private ModStore? _store;

    /// <summary>The words the code has asked the player to type, while they are typed; none otherwise.</summary>
    private OnlineTyping? _typing;

    /// <summary>What the online code of <paramref name="mod"/> reaches.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="online">The online code of all the mods.</param>
    /// <param name="shared">What the mod shares between its online code and its looks.</param>
    protected OnlineLink(InstalledMod mod, ModsOnline online, Dictionary<string, string> shared)
    {
        ArgumentNullException.ThrowIfNull(mod);
        ArgumentNullException.ThrowIfNull(online);
        ArgumentNullException.ThrowIfNull(shared);
        (_mod, _online, _shared) = (mod, online, shared);
    }

    /// <summary>The mod's connection to its host, made as it is first asked for.</summary>
    /// <exception cref="ArgumentException">Its manifest gives no host, or the player has not allowed it its host.</exception>
    private protected ModConnection ToHost
    {
        get
        {
            if (_connection is not null)
                return _connection;
            if (_mod.Manifest is not { Host: { } host, Caps: { } caps })
                throw new ArgumentException("The mod's manifest gives no host to reach.");
            Allowed();
            return _connection = new ModConnection(_mod.Folder, host, caps);
        }
    }

    /// <summary>The mod's store, read as it is first asked for.</summary>
    /// <exception cref="ArgumentException">Its manifest gives no storage, or the player has not allowed it its storage.</exception>
    private protected ModStore Kept
    {
        get
        {
            if (_store is not null)
                return _store;
            if (_mod.Manifest.Storage is not { } most)
                throw new ArgumentException("The mod's manifest gives no storage.");
            Allowed();
            return _store = new ModStore(_mod.Id, most);
        }
    }

    /// <summary>What the mod shares between its online code and its looks, by key.</summary>
    private protected Dictionary<string, string> SharedValues => _shared;

    /// <summary>The game the code is stepped in.</summary>
    private protected Core.GameSession Session => _online.Session;

    /// <summary>The facts recorded in the game's progress as the code was last stepped; none before it first was.</summary>
    private HashSet<string>? _factsSeen;

    /// <summary>The room in play as the code was last stepped, and each of its enemies' health then, by id.</summary>
    private (World.Room? Room, Dictionary<long, int> Health) _enemiesSeen = (null, []);

    /// <summary>The facts recorded since the code was last stepped, in no order; none the first time it is, which only notes them.</summary>
    internal IReadOnlyList<string> FactsRecorded()
    {
        IReadOnlyCollection<string> facts = Session.Progress.Facts;
        if (_factsSeen is null)
        {
            _factsSeen = [.. facts];
            return [];
        }

        string[] recorded = [.. facts.Where(fact => !_factsSeen.Contains(fact))];
        _factsSeen = [.. facts];
        return recorded;
    }

    /// <summary>
    /// The enemies of the room in play hurt since the code was last stepped, each by its id with how much health it lost; none
    /// in a room come into since, whose enemies are only noted.
    /// </summary>
    internal IReadOnlyList<(long Id, int Damage)> EnemiesHurt()
    {
        World.Room? room = Session.RoomInPlay;
        var health = new Dictionary<long, int>();
        var hurt = new List<(long Id, int Damage)>();
        foreach (Actors.Enemy enemy in room?.Enemies ?? [])
        {
            if (enemy.Id == World.WorldIds.None || room!.IsLeaving(enemy))
                continue;
            int now = enemy.Health.Current;
            health[enemy.Id] = now;
            if (ReferenceEquals(room, _enemiesSeen.Room) && _enemiesSeen.Health.TryGetValue(enemy.Id, out int before) && now < before)
                hurt.Add((enemy.Id, before - now));
        }

        _enemiesSeen = (room, health);
        return hurt;
    }

    /// <summary>Moves the connection on, where there is one, and gives what came of it since.</summary>
    internal IReadOnlyList<ModConnection.Heard> PollConnection() => _connection?.Poll() ?? [];

    /// <summary>Has the player type words, beginning with <paramref name="typed"/>, in place of any being typed.</summary>
    /// <param name="typed">The words there to begin with.</param>
    private protected void BeginTyping(string typed)
    {
        _typing?.Close();
        _typing = _online.Typing(typed);
    }

    /// <summary>Has the player moved to <paramref name="room"/> as <paramref name="entry"/> says, as the update ends (#5939).</summary>
    /// <param name="room">The room's file.</param>
    /// <param name="entry">Where in it she arrives.</param>
    private protected void MoveTo(string room, World.RoomEntry entry) => _online.Move(room, entry);

    /// <summary>Puts away the words being typed, where there are any, untold.</summary>
    private protected void EndTyping()
    {
        _typing?.Close();
        _typing = null;
    }

    /// <summary>Whether the code's mod waits for the player's answer to what it asks for, while which the code is not run (#5941).</summary>
    internal bool WaitsForAnswer => _online.Approvals.Waits(_mod);

    /// <summary>Whether the player is typing words the code asked for.</summary>
    internal bool IsTyping => _typing is not null;

    /// <summary>What changed of the words being typed since the update before, the typing put away where it ended; nothing where none are typed.</summary>
    /// <param name="input">The update's input.</param>
    internal (string? Changed, string? Entered, bool Cancelled) StepTyping(Input.GameInput input)
    {
        if (_typing is null)
            return (null, null, false);
        (string? changed, string? entered, bool cancelled) = _typing.Step(input);
        if (entered is not null || cancelled)
            EndTyping();
        return (changed, entered, cancelled);
    }

    /// <summary>Lets go of the connection and of any typing, untold, as the code is let go of.</summary>
    internal void LetGoOfConnection()
    {
        EndTyping();
        _connection?.LetGo();
        _connection = null;
    }

    /// <summary>Throws where the player has not allowed the mod what its manifest asks for, as it is now.</summary>
    /// <exception cref="ArgumentException">The player has not.</exception>
    private void Allowed()
    {
        if (!_online.Approvals.Allows(_mod))
            throw new ArgumentException("The player has not allowed the mod what its manifest asks for: its host, its caps and its storage.");
    }
}
