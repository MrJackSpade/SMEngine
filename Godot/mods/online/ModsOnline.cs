using Engine.Content;

namespace Engine.Mods;

/// <summary>
/// The online code of the mods played with (#5927, <see cref="Online"/>), and what they share with their looks: made again
/// whenever what is laid over the assets changes, their connections let go of then, and stepped once each update, after the
/// mode has played it, in every mode (#5925), but for a mod whose question the player has not answered yet (#5941). Where play is held to the game's own the mods' code is not laid, and so none
/// of it runs; nor does any while a recording is played, which the session started from (#5933).
/// </summary>
public sealed class ModsOnline
{
    /// <summary>The folder a mod's online code is in, in the mod.</summary>
    public const string Folder = "code/online";

    /// <summary>The file of the online code of the mod <paramref name="id"/> (<see cref="Online"/>), by its path in the mod.</summary>
    /// <param name="id">The mod's id.</param>
    public static string FileOf(string id) => $"{Folder}/{id}.luau";

    /// <summary>What the player has allowed mods, as kept on the device.</summary>
    public ModApprovals Approvals { get; } = new();

    /// <summary>Whether a recording is played, in which no mod's online code runs.</summary>
    private readonly bool _playsRecording;

    /// <summary>Whether a recording is played, in which no mod's online code runs and no mod is asked about.</summary>
    public bool PlaysRecording => _playsRecording;

    /// <summary>The online code of each mod played with that has one, in the order the mods are listed.</summary>
    private readonly List<Online> _code = [];

    /// <summary>What each mod shares between its online code and its looks, by the mod's id; kept while the mod is laid again.</summary>
    private readonly Dictionary<string, Dictionary<string, string>> _shared = new(StringComparer.Ordinal);

    /// <summary>The laying of the assets the code was made for; -1 before it first is.</summary>
    private int _madeAt = -1;

    /// <summary>What words a mod's code asks for are typed in: the game's picture, once the code is first stepped.</summary>
    private Godot.Node? _holder;

    /// <summary>The game the code is stepped in, once it first is.</summary>
    internal Core.GameSession Session => _session ?? throw new InvalidOperationException("The online code has not been stepped.");
    private Core.GameSession? _session;

    /// <summary>Where a mod's online code has moved the player, to be done as the update ends (#5939); none while it has not.</summary>
    private (string Room, World.RoomEntry Entry)? _move;

    /// <summary>Has the player moved to <paramref name="room"/> as <paramref name="entry"/> says, as the update ends, in place of any move asked before in it.</summary>
    /// <param name="room">The room's file.</param>
    /// <param name="entry">Where in it she arrives, at rest.</param>
    internal void Move(string room, World.RoomEntry entry) => _move = (room, entry);

    /// <summary>The move a mod's online code asked for in this update, taken so that it is done once; none where none was.</summary>
    public (string Room, World.RoomEntry Entry)? TakeMove()
    {
        (string Room, World.RoomEntry Entry)? move = _move;
        _move = null;
        return move;
    }

    /// <summary>Whether the player is typing words a mod's online code asked for, while which play and the menus are given no input.</summary>
    public bool IsTyping => _code.Exists(static code => code.IsTyping);

    /// <summary>Begins words typed for a mod's code, beginning with <paramref name="typed"/>.</summary>
    /// <param name="typed">The words there to begin with.</param>
    internal OnlineTyping Typing(string typed) => new(_holder ?? throw new InvalidOperationException("Words are asked for before the online code is stepped."), typed);

    /// <summary>The online code of the mods, none of it made yet.</summary>
    /// <param name="playsRecording">Whether the session plays a recording, in which none of it runs.</param>
    public ModsOnline(bool playsRecording) => _playsRecording = playsRecording;

    /// <summary>
    /// What the mod laid from <paramref name="folder"/> shares between its online code and its looks, by key: the same
    /// whichever of them asks.
    /// </summary>
    /// <param name="mods">The mods installed.</param>
    /// <param name="folder">The folder a look's code was laid from, the mod's own or one of its options'.</param>
    /// <exception cref="ArgumentException">No mod installed was laid from it.</exception>
    public Dictionary<string, string> SharedBy(InstalledMods mods, string folder)
    {
        ArgumentNullException.ThrowIfNull(mods);
        string id = mods.HolderOf(folder)?.Mod.Id ?? throw new ArgumentException($"No mod installed is laid from {folder}.");
        return SharedOf(id);
    }

    /// <summary>What the mod <paramref name="id"/> shares, made as it is first asked for.</summary>
    /// <param name="id">The mod's id.</param>
    private Dictionary<string, string> SharedOf(string id)
    {
        if (!_shared.TryGetValue(id, out Dictionary<string, string>? shared))
            _shared[id] = shared = new(StringComparer.Ordinal);
        return shared;
    }

    /// <summary>
    /// Steps the online code of the mods laid over <paramref name="content"/> once, each first told what came over its
    /// connection: made again first where what is laid has changed since it was made.
    /// </summary>
    /// <param name="session">The game, with the mods laid over its assets.</param>
    /// <param name="input">The update's input, as the schemes read it, which words being typed are put away by.</param>
    /// <param name="holder">What words a mod's code asks for are typed in: the game's picture.</param>
    /// <exception cref="Engine.Scripting.ModCodeException">A mod's code failed, or its host sent more than it may be sent: that mod's code is let go of first.</exception>
    public void Step(Core.GameSession session, Input.GameInput input, Godot.Node holder)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(input);
        (_session, _holder) = (session, holder);
        ContentLibrary content = session.Content;
        InstalledMods mods = session.Mods;
        if (_playsRecording)
            return;
        if (_madeAt != content.Layings)
            Make(content, mods);
        foreach (Online code in _code.ToArray())
        {
            // A mod the player has not yet answered about is not run: what it asks for would fail before the question is answered.
            if (code.WaitsForAnswer)
                continue;
            try
            {
                foreach (ModConnection.Heard heard in code.PollConnection())
                {
                    switch (heard)
                    {
                        case ModConnection.Opened:
                            code.OnOpened();
                            break;
                        case ModConnection.Message message:
                            code.OnMessage(message.Text);
                            break;
                        case ModConnection.Reply reply:
                            code.OnReply(reply.Request, reply.Status, reply.Text);
                            break;
                        case ModConnection.Closed closed:
                            code.OnClosed(closed.Reason);
                            break;
                    }
                }

                foreach (string fact in code.FactsRecorded())
                    code.OnFactRecorded(fact);
                foreach ((long id, int damage) in code.EnemiesHurt())
                    code.OnEnemyHurt(id, damage);
                (string? changed, string? entered, bool cancelled) = code.StepTyping(input);
                if (changed is not null)
                    code.OnTyping(changed);
                if (entered is not null)
                    code.OnText(entered);
                else if (cancelled)
                    code.OnTextCancelled();
                code.Step();
            }
            catch
            {
                LetGo(code);
                _code.Remove(code);
                throw;
            }
        }
    }

    /// <summary>Lets go of all the online code, its connections closed: as the session ends.</summary>
    public void LetGo()
    {
        foreach (Online code in _code)
            LetGo(code);
        _code.Clear();
        _madeAt = -1;
    }

    /// <summary>Makes the online code of each mod laid over <paramref name="content"/> that has its own, in place of what there was.</summary>
    /// <param name="content">The library, with the mods laid over it.</param>
    /// <param name="mods">The mods installed.</param>
    private void Make(ContentLibrary content, InstalledMods mods)
    {
        LetGo();
        _madeAt = content.Layings;
        foreach (InstalledMod mod in mods.All.Where(mods.IsPlayedWith))
        {
            string file = FileOf(mod.Id);

            // Its own file alone, from its own folder: one of another mod's at that path is not its code.
            if (!content.Has(file) || !string.Equals(content.LaidFolderOf(file), Path.GetFullPath(mod.Folder), StringComparison.OrdinalIgnoreCase))
                continue;
            _code.Add(Online.Of(new Owner(content, file), mod, this, SharedOf(mod.Id)));
        }
    }

    /// <summary>Lets go of <paramref name="code"/>'s connection and of its side of the mod's code.</summary>
    /// <param name="code">A mod's online code.</param>
    private static void LetGo(Online code)
    {
        code.LetGoOfConnection();
        (code as IModded)?.LetGoOfCode();
    }

    /// <summary>What names the online code of one mod, for its <see cref="Online"/> to be made with it.</summary>
    /// <param name="content">The library the code is read from.</param>
    /// <param name="file">The file of the code.</param>
    private sealed class Owner(ContentLibrary content, string file) : INamesModCode
    {
        /// <inheritdoc/>
        public (ContentLibrary Content, string File)? CodeFor(string kind) => kind == "online" ? (content, file) : null;
    }
}
