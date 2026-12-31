using Engine.Actors;
using Engine.Actors.Components;
using Engine.Configuration;
using Engine.Content;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World;

/// <summary>
/// A placed, interactive fixture of a room that is not an enemy. It owns its place, its colliders, its own state and
/// its settings, and manages its own reaction to the player, to hits and to progress. It changes nothing else except
/// through that thing's own methods.
/// </summary>
/// <remarks>
/// Its data may give "picture_offset": where the top-left corner of its pictures lies from each of its visuals, as an
/// enemy's does.
/// <code>
/// "picture_offset": { "x": -8, "y": -8 }
/// </code>
/// </remarks>
[ModKind("object")]
[ModOverridable]
public abstract partial class RoomObject : Node2D, IRoomEntity, IPlaced, IReadsDefinition, Core.ISoundSource, IHasModCode, IGivesLight
{
    /// <summary>The pixels the light it carries reaches, about its place (<see cref="RoomObjectValues.Light"/>); null for one that carries none. A kind whose light is put out and lit says when.</summary>
    public virtual PixelRect? Lit => _values?.Light is { } light ? IGivesLight.Box(Position, light) : null;

    /// <inheritdoc/>
    (ContentLibrary Content, string File)? IHasModCode.ModCode => _room is null ? null : (_room.Content, Code.Length > 0 ? Code : _room.Content.CodeOfDefinition(DataFile));

    /// <inheritdoc/>
    public override void _ExitTree() => (this as IModded)?.LetGoOfCode();

    /// <summary>The holds it has on the player, each let go as it leaves its room.</summary>
    private readonly List<Hold> _holdsOnPlayer = [];

    /// <summary>Lets go of every hold it has on the player, as it is taken out of its room (<see cref="Room.Remove"/>).</summary>
    protected internal virtual void LetGoOfAll()
    {
        foreach (Hold hold in _holdsOnPlayer)
            hold.LetGo();
        foreach (Tether tether in _tethersOnPlayer)
            tether.End();
    }

    /// <summary>The tethers it has on the player, each ended as it leaves its room.</summary>
    private readonly List<Tether> _tethersOnPlayer = [];

    /// <summary>
    /// Keeps <paramref name="tether"/> as a tether of this object's on the player, as an enemy keeps one
    /// (<see cref="Enemy.NewTether"/>): it is ended, if it ties, as the object leaves its room, and as the player does.
    /// A hit that lands on the object is the object's to give it (<see cref="Tether.TakeHit"/>). Returns the tether.
    /// </summary>
    /// <param name="tether">The tether, which ties no one yet.</param>
    /// <returns>The same tether, kept.</returns>
    protected virtual Tether NewTether(Tether tether)
    {
        ArgumentNullException.ThrowIfNull(tether);
        _tethersOnPlayer.Add(tether);
        return tether;
    }

    /// <summary>
    /// Keeps <paramref name="hold"/> as a hold of this object's on the player, as an enemy keeps one
    /// (<see cref="Enemy.NewHold"/>): it is let go, if it holds, as the object leaves its room, and as the player does.
    /// Returns the hold.
    /// </summary>
    /// <param name="hold">The hold, which has not begun.</param>
    /// <returns>The same hold, kept.</returns>
    protected virtual Hold NewHold(Hold hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        _holdsOnPlayer.Add(hold);
        return hold;
    }

    /// <summary>
    /// The data file its values are read from (<see cref="Values"/>); none for a kind that takes nothing from one, as
    /// an item, which reads its item type, and a map station do: it keeps its kind's own values and reads nothing.
    /// </summary>
    [Export(PropertyHint.File)]
    public virtual string DataFile { get; set; } = "";

    /// <summary>
    /// The file of a mod's code whose functions take the place of its own, by its path in the mod, given where it is placed:
    /// for this one alone, in place of what its data file names. Empty for what its data file names.
    /// </summary>
    [Export]
    public virtual string Code { get; set; } = "";

    /// <summary>Its values, read as it enters its room; null before.</summary>
    private RoomObjectValues? _values;

    /// <summary>The values its data file gives it, of the class its own kind reads (<see cref="NewValues"/>).</summary>
    public virtual RoomObjectValues Values => _values ?? throw new InvalidOperationException($"{Name} has not read its data file.");

    /// <summary>A set of values of the class its kind reads its data file as: a kind with values of its own makes its own.</summary>
    /// <returns>The values, all as they are where the data file gives none.</returns>
    protected virtual RoomObjectValues NewValues() => new();

    /// <summary>The condition it is in its room by, asked as the room is set up; none for a thing that is always there.</summary>
    [Export]
    public virtual Condition? PresentWhen { get; set; }

    /// <summary>
    /// The name this thing is remembered by in progress, when what happens to it must outlast the room; empty when
    /// nothing about it is remembered. Unique across the whole game.
    /// </summary>
    [Export]
    public virtual string RememberedAs { get; set; } = "";

    /// <summary>The room it has entered; null before.</summary>
    private Room? _room;

    /// <summary>Where it is, exactly.</summary>
    public new virtual PixelPosition Position { get; set; }

    /// <summary>
    /// Its id (#5936): 32 bits, the same in every game played with the same mods, so that one game can name it to another. The low
    /// 16 bits are the thing placed in the world it is, or was made from in play; the high 16 which thing made from that it is, 0
    /// for the placed thing itself. -1 while it is in no room, or one of no world.
    /// </summary>
    public virtual long Id => _room?.IdOf(this) ?? WorldIds.None;

    /// <summary>The room it is in.</summary>
    public virtual Room Room => _room ?? throw new InvalidOperationException($"The room object \"{Name}\" is not in a room.");

    /// <summary>What the settings it reads are read from (<see cref="ConfigurationAttribute"/>): the configuration of the game it is in.</summary>
    protected virtual IConfiguration Configuration => Room.Configuration;

    /// <summary>Whether progress remembers this thing's fact.</summary>
    protected virtual bool IsRemembered => RememberedAs.Length > 0 && Room.Progress.Has(RememberedAs);

    /// <summary>Reads its values from its data file, as <paramref name="content"/> gives it.</summary>
    /// <param name="content">The files as its room reads them, with any mods laid over them.</param>
    protected virtual void ReadDefinition(ContentLibrary content)
    {
        RoomObjectValues values = content.Data(DataFile, NewValues);
        _values = values;
        ContentLibrary.Made(DataFile, () => ReadValues(content));
    }

    /// <summary>Takes its place in a room: it reads its data and gives its pictures theirs.</summary>
    /// <param name="room">The room it enters, which it is a child of already.</param>
    public virtual void EnterRoom(Room room)
    {
        _room = room;
        Position = EntityNode.StartingPlace(this, Position);
        if (DataFile.Length > 0)
            ReadDefinition(room.Content);
        else
            _values = NewValues();

        foreach (ActorVisual visual in GetChildren().OfType<ActorVisual>())
        {
            visual.Bind(room.Content);
            if (GlowsFaintly)
                SurfaceEmission.AddFaintTo(visual, room.Definition.CreatureGlow);
        }

        OnEnterRoom();
    }

    /// <summary>
    /// Whether its visuals glow faintly all over, but for what glows of them already (<see
    /// cref="SurfaceEmission.AddFaintTo"/>), as an enemy's do: a creature's.
    /// </summary>
    protected virtual bool GlowsFaintly => false;

    /// <summary>
    /// Takes from its values, once they are read, what it keeps of them in forms of its own. A kind that keeps more of
    /// its own values takes them here too, after its base.
    /// </summary>
    /// <param name="content">The files as its room reads them, for what its values name by a path.</param>
    /// <exception cref="InvalidDataException">The values cannot be used.</exception>
    protected virtual void ReadValues(ContentLibrary content)
    {
        EntityNode.SizeColliders(this, Values.Colliders);
        if (Values.PictureOffset is not { } offset)
            return;
        foreach (ActorVisual visual in GetChildren().OfType<ActorVisual>())
            visual.PictureOffset = new Vector2I(offset.X, offset.Y);
    }

    /// <summary>Called once as the object enters its room, after its values are loaded: it asks progress about itself and sets itself up.</summary>
    protected virtual void OnEnterRoom()
    {
    }

    /// <summary>Whether this one takes its turn among the enemies, as where it is placed says.</summary>
    [Export]
    public virtual bool TurnsWithEnemies { get; set; }

    /// <summary>
    /// Whether, taking its turn among the enemies, it takes one only while its place lies within the window the
    /// room's enemies take their turns in (the view widened as the game's definition says, and to either side by
    /// <see cref="TurnHalfWidth"/>), as an enemy that is not always active does: outside it, it stands as it was.
    /// </summary>
    [Export]
    public virtual bool TurnsOnlyInView { get; set; }

    /// <summary>For one that takes its turn only in view: how far to either side of its place the window is widened for it.</summary>
    [Export]
    public virtual int TurnHalfWidth { get; set; }

    /// <summary>
    /// Whether it takes its turn among the enemies, in the order all joined the room: before the player moves, and
    /// held still with the enemies. Every other object takes its turn with the room's objects, after the player and
    /// the projectiles. A kind that always does says so itself; any other does where its placing says so.
    /// </summary>
    public virtual bool ActsWithEnemies => TurnsWithEnemies;

    /// <summary>Plays one update of the object.</summary>
    [ModName("take_turn")]
    internal virtual void Step() => OnStep();

    /// <summary>
    /// Finds what the player has done to the object on this update, as the room's objects are about to take their
    /// turns, whether or not they are held still (<see cref="Stopped.Objects"/>): a touch is found in their movement at
    /// once, though what follows from it waits for the object's own turn.
    /// </summary>
    internal virtual void MeetPlayer() => OnMeetPlayer();

    /// <summary>What this object finds of the player on this update (<see cref="MeetPlayer"/>): nothing, unless a kind says so.</summary>
    protected virtual void OnMeetPlayer()
    {
    }

    /// <summary>This object's own behaviour for one update.</summary>
    protected virtual void OnStep()
    {
    }

    /// <summary>Asks for a sound from where it stands; nothing for no name.</summary>
    /// <param name="sound">The sound, by its name: its file is <c>sounds/</c>, the name, and <c>.ogg</c>.</param>
    /// <param name="channel">The channel it is heard on; the room objects' own when not given.</param>
    protected virtual void Sound(string sound, string channel = "objects")
    {
        ArgumentNullException.ThrowIfNull(sound);
        if (sound.Length > 0)
            Room.Sounds.Request(sound, channel: channel, from: this);
    }

    /// <summary>Records this thing's fact in progress, if it is remembered.</summary>
    protected virtual void Remember()
    {
        if (RememberedAs.Length > 0)
            Room.Progress.Record(RememberedAs);
    }

    /// <summary>What plays the look it shows on its visuals (<see cref="ShowLook"/>); null while it plays none.</summary>
    protected virtual TimelinePlayer? ShownLook { get; private set; }

    /// <summary>Starts <paramref name="timeline"/> as the look it shows, from its first picture, and shows that on each of its visuals.</summary>
    /// <param name="timeline">The timeline to show.</param>
    protected virtual void ShowLook(FrameTimeline timeline)
    {
        ShownLook = new TimelinePlayer(timeline);
        ShowLookNow();
    }

    /// <summary>Plays no look from here on. Its visuals stay as they are.</summary>
    protected virtual void ShowNoLook() => ShownLook = null;

    /// <summary>
    /// Moves the look it shows on by one update and shows where it has come to. Returns the cues reached, for the
    /// kind to act on; none where it plays no look.
    /// </summary>
    /// <returns>The cues reached, in order.</returns>
    protected virtual IReadOnlyList<string> StepShownLook()
    {
        if (ShownLook is not { } look)
            return [];
        IReadOnlyList<string> cues = look.Step();
        ShowLookNow();
        return cues;
    }

    /// <summary>Moves the look it shows on by one update, as <see cref="StepShownLook"/> does, for a kind that knows no cue: one reached is an error.</summary>
    protected virtual void StepLookWithNoCues()
    {
        foreach (string cue in StepShownLook())
            throw Cue.Unknown(cue, $"The object \"{Name}\"");
    }

    /// <summary>Shows on each of its visuals the picture its look has come to.</summary>
    protected virtual void ShowLookNow()
    {
        if (ShownLook is not { } look)
            return;
        foreach (ActorVisual visual in EntityNode.ChildrenOf<ActorVisual>(this))
            visual.Show(look.Shown);
    }

    /// <summary>Puts its node where it is, so that it is drawn there.</summary>
    public virtual void ShowPosition() => EntityNode.Show(this, Position);
}
