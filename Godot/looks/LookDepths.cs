using Engine.Mods;
using Engine.World;

namespace Engine.Looks;

/// <summary>
/// Where a look's pen draws among a room's pictures (#5311), by name: just in front of what lies at that depth of the room
/// (<see cref="RoomDepth"/>) as the room's looks begin, and behind whatever lies at the next. A thing that comes into the room
/// later, as a shot, is drawn over a pen at its own depth, as it is drawn over whatever else came there before it.
/// </summary>
[ModNames("Look depths")]
public static class LookDepths
{
    /// <summary>In front of the picture behind the room, and behind its tiles.</summary>
    public const string Backdrop = "backdrop";

    /// <summary>
    /// In front of the room's mid-ground, its open tiles with pictures that the player walks in front of, and behind its wall
    /// tiles: a pen here that reads beneath reads all that lies behind the room's wall tiles, the picture behind the room among it.
    /// </summary>
    public const string MidGround = "mid_ground";

    /// <summary>In front of the room's wall tiles, and behind everything standing in the room.</summary>
    public const string Tiles = "tiles";

    /// <summary>In front of everything standing in the room but the player, who is in front of it.</summary>
    public const string Things = "things";

    /// <summary>In front of everything standing in the room at its own depth, and just behind the player.</summary>
    public const string JustBehindPlayer = "just_behind_player";

    /// <summary>In front of the player and of what stands in front of them, and behind what is launched and left.</summary>
    public const string InFrontOfThings = "in_front_of_things";

    /// <summary>
    /// Where what is launched and left in the room in play lies (shots, and what a shot or a death leaves, as the big dust
    /// cloud): in front of everything standing in the room, behind what comes there after the looks begin, and behind the
    /// room's own front.
    /// </summary>
    public const string Launched = "launched";

    /// <summary>
    /// In front of everything launched and standing in the room, and behind the part of the room's tiles that lies in front of
    /// it: a pen here that reads beneath reads the room without its tiles in front, as what is in sand that is drawn
    /// over it, and so does a pen at <see cref="TilesInFront"/> that reads beneath at this depth
    /// (<c>reads_beneath_at</c>).
    /// </summary>
    public const string BehindTilesInFront = "behind_tiles_in_front";

    /// <summary>In front of the part of the room's tiles that lies in front of the things standing in it.</summary>
    public const string TilesInFront = "tiles_in_front";

    /// <summary>Where a weapon's blast lies, over every tile, those in front of the room's things too: behind a blast that comes after the looks begin.</summary>
    public const string Blasts = "blasts";

    /// <summary>
    /// In front of what lies in front of every tile of the room and of a weapon's blast, as a drop left to be taken, whether it was
    /// there as the room was entered or came since, and behind the room's liquid.
    /// </summary>
    public const string InFrontOfRoom = "in_front_of_room";

    /// <summary>In front of the room's liquid, which lies over the room and all in it.</summary>
    public const string Liquid = "liquid";

    /// <summary>In front of what is laid over the whole room.</summary>
    public const string Overlay = "overlay";

    /// <summary>
    /// Just under the fog laid over the room, in front of all the room has drawn and what is laid over it: where the game's
    /// own heat shimmer bends all the room has drawn.
    /// </summary>
    public const string UnderFog = "under_fog";

    /// <summary>
    /// In front of everything the room draws, its fog and the covers of its hidden areas among it, and behind everything that
    /// is not the room's: what changes how the whole room is seen, as a scope's darkening, and all that lies over the room.
    /// </summary>
    public const string OverRoom = "over_room";

    /// <summary>The room's depth a pen of the depth named <paramref name="name"/> draws at.</summary>
    /// <param name="name">The name, as a look's data gives it.</param>
    /// <returns>The depth, by the numbers of <see cref="RoomDepth"/>: more is further in front.</returns>
    /// <exception cref="ArgumentException">There is no such depth.</exception>
    public static int Of(string name) => name switch
    {
        Backdrop => RoomDepth.Backdrop,
        MidGround => RoomDepth.MidGround,
        Tiles => RoomDepth.Tiles,
        Things => RoomDepth.Things,
        JustBehindPlayer => RoomDepth.JustBehindPlayer,
        InFrontOfThings => RoomDepth.InFrontOfThings,
        Launched => RoomDepth.Launched,
        BehindTilesInFront => RoomDepth.TilesInFront - 1,
        TilesInFront => RoomDepth.TilesInFront,
        Blasts => RoomDepth.Blasts,
        // What lies there comes into the room in play, after the looks: a depth of its own over it, and not its place among it.
        InFrontOfRoom => RoomDepth.InFrontOfRoom + 1,
        Liquid => RoomDepth.Liquid,
        Overlay => RoomDepth.Overlay,
        UnderFog => RoomDepth.Fog - 2,
        OverRoom => RoomDepth.HiddenUnderRock + 1,
        _ => throw new ArgumentException($"\"{name}\" is no depth a look draws at: one of {Backdrop}, {MidGround}, {Tiles}, {Things}, {JustBehindPlayer}, {InFrontOfThings}, {Launched}, {BehindTilesInFront}, {TilesInFront}, {Blasts}, {InFrontOfRoom}, {Liquid}, {Overlay}, {UnderFog} or {OverRoom} is."),
    };
}
