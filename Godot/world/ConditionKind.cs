namespace Engine.World;

/// <summary>The questions a <see cref="Condition"/> can ask.</summary>
[Engine.Mods.ModNames("Conditions")]
public enum ConditionKind
{
    /// <summary>Has the named fact been recorded in progress?</summary>
    FactRecorded,

    /// <summary>Does this room have no live enemies?</summary>
    RoomHasNoEnemies,

    /// <summary>
    /// Has the world given the player the named piece of equipment? What they carried over from another world does not
    /// count (<see cref="Engine.Actors.Inventory.CarryOver"/>).
    /// </summary>
    PlayerCollected,

    /// <summary>Is the named thing placed in this room gone: dead, or opened?</summary>
    PlacedThingGone,

    /// <summary>Are all of the listed conditions true?</summary>
    All,

    /// <summary>Is any of the listed conditions true?</summary>
    Any,

    /// <summary>Is none of the listed conditions true?</summary>
    None,

    /// <summary>
    /// The player can carry some of a named amount that the world has given: they have found at least one of what holds
    /// it in this world, whatever they carried over from another.
    /// </summary>
    PlayerCarries,

    /// <summary>Have at least so many enemies been killed in this room since it was set up? The number is what the condition is about.</summary>
    EnemiesKilled,

    /// <summary>Was this room entered at the named entry point?</summary>
    EnteredAt,

    /// <summary>Is the player's middle above a height in this room? The height, in pixels from the room's top, is what the condition is about.</summary>
    PlayerIsAbove,

    /// <summary>Has the named enemy been hurt in this room since it was set up, whether or not the hurt cost it health?</summary>
    EnemyHurt,

    /// <summary>Has the player taken an item in this room since it was set up? It is about nothing named.</summary>
    ItemTaken,

    /// <summary>
    /// Is the block at a place in this room broken, nothing solid there now? The place, "x,y" in pixels from the room's
    /// top left, is what the condition is about: a part of a room hidden until the block that opens the way to it is
    /// broken (#5355).
    /// </summary>
    BlockBroken,

    /// <summary>Is the named layer of this room on (<see cref="RoomLayer"/>)? One asked to be switched during an update is as it was until the update ends.</summary>
    LayerOn,

    /// <summary>
    /// Has the conversation of the named file been had to its end since the game was started, whether or not the game played
    /// has begun again since, as after a death? What is said to one who comes back may so be other than what was said first.
    /// </summary>
    ConversationHad,

    /// <summary>
    /// Are the rooms held to the cartridge the game is made after (<see cref="Core.GameDefinition.HoldsRoomsToTheCartridge"/>), as
    /// wherever play is held to the game's own? It is about nothing named: for what a room has beyond the game it is made after.
    /// </summary>
    PlayIsHeld,
}
