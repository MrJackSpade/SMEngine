using Engine.Actors;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World;

/// <content>What mods' code is offered of a room that is no member as it stands.</content>
public partial class Room
{
    /// <summary>
    /// Shows the cue <paramref name="cue"/> at <paramref name="at"/> to the room's looks (#5311), which answer it with
    /// <c>on_cue</c> after this update: for a look alone, as nothing of play follows it. With no look in the room it does
    /// nothing.
    /// </summary>
    /// <param name="cue">The cue's name: begin your own with your mod's name, so that no other mod's is the same.</param>
    /// <param name="at">Where in the room it is shown.</param>
    [ForMods]
    public void Shows(string cue, PixelPosition at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cue);
        if (TellsLooks)
            Looks!.Tell(new Engine.Looks.LookSignal(cue, at.X.ToNumber(), at.Y.ToNumber(), Facts: null, IsCue: true));
    }

    /// <summary>
    /// Shows the cue <paramref name="cue"/> at <paramref name="at"/> to the room's looks, as <see cref="Shows(string, PixelPosition)"/>
    /// does, of a thing as it is now (<paramref name="thing"/>), which a look is told with it, as the thing may be gone or
    /// changed by the time it is told. Asked only where the room's looks are told what happens (<see cref="TellsLooks"/>),
    /// so that nothing is worked out for it where none is.
    /// </summary>
    /// <param name="cue">The cue's name, which a look's code answers it by.</param>
    /// <param name="at">Where in the room it is shown.</param>
    /// <param name="thing">What the thing was as the cue was shown: its body and its colours, fixed then.</param>
    internal void Shows(string cue, PixelPosition at, Engine.Looks.ThingFacts thing)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cue);
        ArgumentNullException.ThrowIfNull(thing);
        Looks!.Tell(new Engine.Looks.LookSignal(cue, at.X.ToNumber(), at.Y.ToNumber(), thing, IsCue: true));
    }

    /// <summary>Whether <paramref name="fact"/> is recorded in the game's progress.</summary>
    /// <param name="fact">The fact, by its name: the game's own or one of your own.</param>
    /// <returns>Whether it is recorded.</returns>
    [ForMods]
    private bool HasFact(string fact) => Session.Progress.Has(fact);

    /// <summary>Records <paramref name="fact"/> in the game's progress, which the saved game keeps.</summary>
    /// <param name="fact">The fact, by its name. Begin your own with your mod's name, so that no other mod's is the same.</param>
    [ForMods]
    private void RecordFact(string fact) => Session.Progress.Record(fact);

    /// <summary>A whole number from 0 up to, and not, <paramref name="count"/>, by the game's own chance: a recording played again draws the same.</summary>
    /// <param name="count">How many numbers there are to draw from, 1 or more.</param>
    /// <returns>The number drawn.</returns>
    [ForMods]
    private int RandomBelow(int count) => Session.Random.NextBelow(count);

    /// <summary>Brings in an enemy made from <paramref name="definition"/> at <paramref name="at"/>, named <paramref name="name"/> in the room.</summary>
    /// <param name="definition">The enemy's definition, by its path, as "enemies/flyer.json".</param>
    /// <param name="name">What the room knows it by; no other thing in the room has it.</param>
    /// <param name="at">Where in the room it comes in.</param>
    /// <returns>The enemy.</returns>
    [ForMods]
    private Enemy Spawn(string definition, string name, PixelPosition at)
    {
        Enemy enemy = Content.MakeEnemy(definition);
        enemy.Name = name;
        enemy.Position = at;
        Spawn(enemy);
        return enemy;
    }

    /// <summary>The enemy named <paramref name="name"/> in the room; nil where none is there any more.</summary>
    /// <param name="name">Its name in the room's file, or the one it was brought in by.</param>
    /// <returns>The enemy, or nil.</returns>
    [ForMods("enemy")]
    private Enemy? EnemyNamed(string name) => _enemies.FirstOrDefault(enemy => enemy.Name == name && !enemy.IsDead);

    /// <summary>The enemies alive in the room now, in the order they take their turns: a list of your own, made as you ask for it.</summary>
    [ForMods("enemies")]
    private IReadOnlyList<Enemy> EnemiesNow => [.. _enemies.Where(enemy => !enemy.IsDead && !IsLeaving(enemy))];

    /// <summary>The shots in the room now, the player's and the enemies', in the order they were launched: a list of your own, made as you ask for it.</summary>
    [ForMods("shots")]
    private IReadOnlyList<Projectile> ShotsNow => [.. _projectiles.Where(shot => !IsLeaving(shot))];

    /// <summary>The room's objects there now, as a gate or an item, in the order they came into it: a list of your own, made as you ask for it.</summary>
    [ForMods("objects")]
    private IReadOnlyList<RoomObject> ObjectsNow => [.. _objects.Where(thing => !IsLeaving(thing))];

    /// <summary>The drops lying in the room now, in the order they were left: a list of your own, made as you ask for it.</summary>
    [ForMods("pickups")]
    private IReadOnlyList<Pickup> PickupsNow => [.. _pickups.Where(pickup => !IsLeaving(pickup))];

    /// <summary>The enemy of the room whose id is <paramref name="id"/> (#5936), while it is in play; nil where none is.</summary>
    /// <param name="id">The enemy's id, as <c>enemy:id</c> gives it in this game or another played with the same mods.</param>
    /// <returns>The enemy.</returns>
    [ForMods]
    private Enemy? EnemyWithId(long id) => WithId(id) as Enemy;

    /// <summary>The thing of the room that is no enemy whose id is <paramref name="id"/> (#5936), as a door; nil where none is.</summary>
    /// <param name="id">The thing's id.</param>
    /// <returns>The thing.</returns>
    [ForMods]
    private RoomObject? ObjectWithId(long id) => WithId(id) as RoomObject;

    /// <summary>The drop lying in the room whose id is <paramref name="id"/> (#5936); nil where none is.</summary>
    /// <param name="id">The drop's id.</param>
    /// <returns>The drop.</returns>
    [ForMods]
    private Pickup? PickupWithId(long id) => WithId(id) as Pickup;

    /// <summary>The id of the block at the pixel <paramref name="x"/>, <paramref name="y"/> of the room (#5937): its terrain's and its tile's; -1 in a room of no world.</summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room it is.</param>
    /// <returns>The id.</returns>
    [ForMods]
    private long BlockId(int x, int y) => BlockIdOfPixel(x, y);

    /// <summary>
    /// Breaks every intact block of the tile whose id is <paramref name="id"/> (#5937), whatever breaks it, as one broken in another
    /// game played online with this one; nothing where the id is of another room's tile. Gives how many were broken.
    /// </summary>
    /// <param name="id">The block's id, as <c>block_id</c> gives it.</param>
    /// <returns>How many blocks broke.</returns>
    [ForMods]
    private int BreakBlock(long id) => BreakBlockWithId(id);

    /// <summary>The thing named <paramref name="name"/> in the room that is no enemy; nil where none is.</summary>
    /// <param name="name">Its name in the room's file.</param>
    /// <returns>The thing, or nil.</returns>
    [ForMods("object")]
    private RoomObject? ObjectNamed(string name) => _objects.FirstOrDefault(thing => thing.Name == name);

    /// <summary>The sequence named <paramref name="name"/> of the room; nil where it has none.</summary>
    /// <param name="name">Its name in the room's file.</param>
    /// <returns>The sequence, or nil.</returns>
    [ForMods("sequence")]
    private RoomSequence? SequenceNamed(string name) => GetNodeOrNull(name) as RoomSequence;

    /// <summary>Tells the thing named <paramref name="name"/> in the room <paramref name="what"/>, as a trigger does: a gate to "open", a sequence to "start".</summary>
    /// <param name="name">The name of what is told, in the room's file. It is an error where the room has no such thing that can be told.</param>
    /// <param name="what">The word it is told.</param>
    [ForMods]
    private void Tell(string name, string what) =>
        Telling.Tell(this, name, what);

    /// <summary>Puts the patch <paramref name="name"/> of the room's layout in place.</summary>
    /// <param name="name">The patch, by its name in the room's layout.</param>
    [ForMods]
    private void ApplyPatch(string name) => Terrain.ApplyPatch(name);

    /// <summary>Has the sound <paramref name="name"/> heard.</summary>
    /// <param name="name">The sound, by its name: its file is <c>sounds/</c>, the name, and <c>.ogg</c>.</param>
    [ForMods]
    private void PlaySound(string name) => Session.Sounds.Request(name);

    /// <summary>Has the message <paramref name="name"/>, one of the game's words, shown as soon as none is.</summary>
    /// <param name="name">The message, by its name among the words of <c>languages/</c>.</param>
    [ForMods]
    private void ShowMessage(string name) => Session.RequestMessage(name);

    /// <summary>The width and height of the room.</summary>
    [ForMods]
    private PixelOffset Size => PixelOffset.FromWhole(Terrain.WidthInPixels, Terrain.HeightInPixels);

    /// <summary>The corner of the view at the top left, and what of the room is seen is right of it and below.</summary>
    [ForMods]
    private PixelPosition View => PixelPosition.FromWhole(Session.Camera.View.Left, Session.Camera.View.Top);
}
