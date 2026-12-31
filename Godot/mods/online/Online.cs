using Engine.Content;

namespace Engine.Mods;

/// <summary>
/// A mod's online code (#5927): the file <c>code/online/</c> and the mod's id, <c>.luau</c>, run because the mod is on, one for
/// each such mod. It is stepped once each update on the game's own clock, in every mode, in the menus, on the pause screen
/// and between rooms as much as in play, so that it may keep a connection alive; it is told what came over its connection
/// as it is stepped, before <c>step</c>. Its code takes the place of any member it has a function for. It reaches its host
/// and its store only once the player has allowed the mod them (#5922), and it shares text with the mod's looks, which see
/// the game, by key (<c>share</c>, <c>shared</c>), so that what a look sees may be sent, and what is received drawn. Nothing
/// of play is reached from it, and it is not run while play is held to the game's own, nor while a recording is played.
/// </summary>
[ModOverridable]
public partial class Online : OnlineLink
{
    /// <summary>The online code of <paramref name="mod"/>.</summary>
    /// <param name="mod">The mod.</param>
    /// <param name="online">The online code of all the mods.</param>
    /// <param name="shared">What the mod shares between its online code and its looks.</param>
    public Online(InstalledMod mod, ModsOnline online, Dictionary<string, string> shared)
        : base(mod, online, shared)
    {
    }

    /// <summary>One update has been played, whatever mode it was played in: what keeps going, keeps going.</summary>
    public virtual void Step()
    {
    }

    /// <summary>The socket opened by <c>open</c> is open, and may be sent messages.</summary>
    public virtual void OnOpened()
    {
    }

    /// <summary>A message came over the socket.</summary>
    /// <param name="text">The message.</param>
    public virtual void OnMessage(string text)
    {
    }

    /// <summary>The answer to a request came.</summary>
    /// <param name="request">The request's number, as <c>request</c> gave it.</param>
    /// <param name="status">The answer's HTTP status, a redirect's among them, which is not followed; 0 where the host could not be reached.</param>
    /// <param name="text">The answer's body, or why there is none.</param>
    public virtual void OnReply(int request, int status, string text)
    {
    }

    /// <summary>The socket closed, or could not be opened.</summary>
    /// <param name="reason">Why, as the host or the game says.</param>
    public virtual void OnClosed(string reason)
    {
    }

    /// <summary>The words the player types, as <c>ask_text</c> asked, changed: given as they are now, for the mod's looks to draw.</summary>
    /// <param name="text">The words as they are now.</param>
    public virtual void OnTyping(string text)
    {
    }

    /// <summary>The player entered the words <c>ask_text</c> asked for.</summary>
    /// <param name="text">The words.</param>
    public virtual void OnText(string text)
    {
    }

    /// <summary>The player put away the typing <c>ask_text</c> asked for, without entering the words.</summary>
    public virtual void OnTextCancelled()
    {
    }

    /// <summary>
    /// Asks the player to type words, as a line of chat, over whatever is shown (#5931): the keys or a touch screen's keyboard go
    /// to them, and play and the menus are given no input until they are entered or put away. They are not drawn by the game:
    /// <c>on_typing</c> is told them as they change, for the mod's looks to draw, and <c>on_text</c> or <c>on_text_cancelled</c>
    /// how it ended.
    /// </summary>
    /// <param name="typed">The words there to begin with; none for none.</param>
    public virtual void AskText(string? typed = null) => BeginTyping(typed ?? "");

    /// <summary>Puts away the typing <c>ask_text</c> asked for, where the player is typing, with nothing told.</summary>
    public virtual void StopText() => EndTyping();

    /// <summary>
    /// A fact was recorded in the game's progress since the code was last stepped (#5938): an item taken, a door opened, a boss
    /// beaten, a block broken that is remembered, as the game records them, or one the code recorded itself. Told after the
    /// update it was recorded in, never within it.
    /// </summary>
    /// <param name="fact">The fact.</param>
    public virtual void OnFactRecorded(string fact)
    {
    }

    /// <summary>An enemy of the room in play lost health since the code was last stepped (#5938), however it was hurt.</summary>
    /// <param name="id">The enemy's id.</param>
    /// <param name="damage">How much health it lost.</param>
    public virtual void OnEnemyHurt(long id, int damage)
    {
    }

    /// <summary>The room play is in now, as code that plays is given it, with its enemies and its things by their ids (#5938); none while no room is in play.</summary>
    public virtual World.Room? RoomInPlay => Session.RoomInPlay;

    /// <summary>The facts recorded in the game's progress, which the saved game keeps: the items taken, the doors opened, the bosses beaten and the rest.</summary>
    public virtual IReadOnlyList<string> Facts => [.. Session.Progress.Facts];

    /// <summary>Whether <paramref name="fact"/> is recorded in the game's progress.</summary>
    /// <param name="fact">The fact.</param>
    /// <returns>Whether it is.</returns>
    public virtual bool HasFact(string fact) => Session.Progress.Has(fact);

    /// <summary>
    /// Records <paramref name="fact"/> in the game's progress, which the saved game keeps (#5938), as what another game played with
    /// this one recorded: what goes by the fact goes by it from now on.
    /// </summary>
    /// <param name="fact">The fact.</param>
    public virtual void RecordFact(string fact) => Session.Progress.Record(fact);

    /// <summary>Whether the cell <paramref name="column"/>, <paramref name="row"/> of <paramref name="area"/>'s map has been explored.</summary>
    /// <param name="area">The area, by its name.</param>
    /// <param name="column">The cell's column.</param>
    /// <param name="row">The cell's row.</param>
    /// <returns>Whether it has.</returns>
    public virtual bool IsExplored(string area, int column, int row) => Session.Progress.IsExplored(area, column, row);

    /// <summary>Gives the player the piece of equipment <paramref name="equipment"/> (#5938), as one taken in another game played with this one is.</summary>
    /// <param name="equipment">The equipment, by its name.</param>
    public virtual void GiveItem(string equipment) => Session.Player.Inventory.Collect(equipment);

    /// <summary>
    /// Takes <paramref name="damage"/> from the health of the enemy of the room in play whose id is <paramref name="id"/> (#5938), as
    /// another game played with this one hurt it, and has it die where that empties it. Gives whether it was there to be hurt.
    /// </summary>
    /// <param name="id">The enemy's id.</param>
    /// <param name="damage">How much health it loses, 0 or more.</param>
    /// <returns>Whether the enemy is in the room in play.</returns>
    public virtual bool DamageEnemy(long id, int damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);
        if (Session.RoomInPlay?.WithId(id) is not Actors.Enemy { IsDead: false } enemy)
            return false;
        enemy.Health.Take(Math.Min(damage, enemy.Health.Current));
        if (enemy.Health.IsEmpty)
            enemy.Die();
        return true;
    }

    /// <summary>
    /// Tells the thing of the room in play whose id is <paramref name="id"/> <paramref name="what"/>, as a trigger does (#5938): a
    /// gate or a door to "open". Gives whether it was there to be told.
    /// </summary>
    /// <param name="id">The thing's id.</param>
    /// <param name="what">What it is told.</param>
    /// <returns>Whether the thing is in the room in play.</returns>
    public virtual bool Tell(long id, string what)
    {
        if (Session.RoomInPlay is not { } room || room.WithId(id) is not Godot.Node thing)
            return false;
        World.Telling.Tell(room, thing.Name.ToString(), what);
        return true;
    }

    /// <summary>Breaks every intact block of the tile whose id is <paramref name="id"/> in the room in play (#5938), as one broken in another game played with this one; gives how many broke.</summary>
    /// <param name="id">The block's id.</param>
    /// <returns>How many blocks broke; none where no room is in play, or the id is of another room's tile.</returns>
    public virtual int BreakBlock(long id) => Session.RoomInPlay?.BreakBlockWithId(id) ?? 0;

    /// <summary>
    /// Moves the player to <paramref name="room"/> at once, with no passage between (#5939), for an event shared by players: given
    /// one value more, to the entry point of that name, any thing the room's file places; given two, to that place in the room's
    /// pixels, the middle of her body. Done as the update ends, whatever is shown then: when is the mod's to say. She arrives at
    /// rest, in the pose at rest, facing as she faced, and the cell she comes to is explored. It fails only where it cannot be
    /// done: no such room, no such thing in it, or a place outside it.
    /// </summary>
    /// <param name="room">The room's file, by its path, as a room's own <c>scene</c> names it.</param>
    /// <param name="at">The entry point's name, given alone; or how far across the room, given with how far down.</param>
    /// <param name="down">How far down the room, given with how far across; none for an entry point.</param>
    public virtual void MovePlayer(string room, Scripting.ModValue at, int? down = null)
    {
        World.WorldIndex world = Session.WorldIndex;
        if (!world.Rooms.Contains(room))
            throw new ArgumentException($"There is no room \"{room}\" in the world.");
        var entry = new World.RoomEntry("", Engine.Shared.PixelVelocity.Zero, Session.Player.Facing);
        if (down is null)
        {
            if (at.Kind != Scripting.ModValueKind.Text)
                throw new ArgumentException("A move given one value after the room is to the entry point of that name: text is wanted.");
            if (!world.ThingNamesOf(room).Contains(at.Text))
                throw new ArgumentException($"The room \"{room}\" places nothing named \"{at.Text}\" to arrive at.");
            entry = entry with { EntryPoint = at.Text };
        }
        else
        {
            if (at.Kind != Scripting.ModValueKind.Number)
                throw new ArgumentException("A move given two values after the room is to a place across and down: a number is wanted.");
            int x = ModValues.WholeNumber(at), y = down.Value;
            Godot.Vector2I size = world.SizeOf(room);
            if (x < 0 || y < 0 || x >= size.X || y >= size.Y)
                throw new ArgumentException($"The place {x}, {y} is outside the room \"{room}\", which is {size.X} by {size.Y}.");
            entry = entry with { At = Engine.Shared.PixelPosition.FromWhole(x, y) };
        }

        MoveTo(room, entry);
    }

    /// <summary>
    /// Opens a socket to the mod's host at <paramref name="path"/>, over <c>wss</c>, in place of any open: <c>on_opened</c> is
    /// called as it opens, and <c>on_closed</c> if it cannot be.
    /// </summary>
    /// <param name="path">The path on the host, beginning with '/'.</param>
    public virtual void Open(string path) => ToHost.Open(path);

    /// <summary>Sends <paramref name="text"/> over the open socket: no more bytes, nor more a second, than the mod's caps allow.</summary>
    /// <param name="text">The message.</param>
    public virtual void Send(string text) => ToHost.Send(text);

    /// <summary>Closes the socket; <c>on_closed</c> is called.</summary>
    public virtual void Close() => ToHost.Close("closed by the mod");

    /// <summary>
    /// Asks the mod's host <paramref name="method"/> <paramref name="path"/> over <c>https</c>: <c>on_reply</c> is called with its
    /// answer, by the number given here.
    /// </summary>
    /// <param name="method">GET, POST, PUT, PATCH or DELETE.</param>
    /// <param name="path">The path on the host, beginning with '/'.</param>
    /// <param name="body">What is sent, as JSON text; none to send none.</param>
    /// <returns>The request's number.</returns>
    public virtual int Request(string method, string path, string? body = null) => ToHost.Ask(method, path, body);

    /// <summary>What the mod's store holds under <paramref name="key"/>; none for nothing.</summary>
    /// <param name="key">The key.</param>
    /// <returns>What is kept.</returns>
    public virtual string? Stored(string key) => Kept.Read(key);

    /// <summary>Keeps <paramref name="value"/> under <paramref name="key"/> in the mod's store, which is written at once: no more bytes in all than its manifest gives it.</summary>
    /// <param name="key">The key, not empty.</param>
    /// <param name="value">What is kept; none to keep nothing under it.</param>
    public virtual void Store(string key, string? value) => Kept.Write(key, value);

    /// <summary>Shares <paramref name="value"/> under <paramref name="key"/> with the mod's looks, which read it by <c>shared</c>.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">What is shared; none to share nothing under it.</param>
    public virtual void Share(string key, string? value)
    {
        if (value is null)
            SharedValues.Remove(key);
        else
            SharedValues[key] = value;
    }

    /// <summary>What the mod's online code or one of its looks shares under <paramref name="key"/>; none for nothing.</summary>
    /// <param name="key">The key.</param>
    /// <returns>What is shared.</returns>
    public virtual string? Shared(string key) => SharedValues.GetValueOrDefault(key);
}
