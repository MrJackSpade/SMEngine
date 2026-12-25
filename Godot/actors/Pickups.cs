using Engine.Mods;
using Engine.Shared;
using Engine.World;

namespace Engine.Actors;

/// <summary>How drops come to lie in a room: one made of a kind of pickup, and one rolled for by a table's chances.</summary>
public static class Pickups
{
    /// <summary>A pickup of <paramref name="type"/> lying centred on <paramref name="at"/>.</summary>
    /// <param name="type">What it gives, how long it lies and how it looks.</param>
    /// <param name="at">Its middle, in the room.</param>
    public static Pickup Of(PickupType type, PixelPosition at)
    {
        ArgumentNullException.ThrowIfNull(type);
        Pickup pickup = type.Code.Length > 0 ? (Pickup)ModClass.For(typeof(Pickup)).Make() : new Pickup();
        pickup.Name = "Pickup";
        pickup.LieAs(type, at);
        return pickup;
    }

    /// <summary>
    /// Rolls <paramref name="table"/> for the player of <paramref name="room"/> and leaves what it gives at
    /// <paramref name="at"/>, as <paramref name="from"/> leaves it where an enemy does. Returns the pickup left, if any.
    /// </summary>
    /// <param name="room">The room it is left in; with none of its places free, nothing is rolled or left.</param>
    /// <param name="table">The chances of each pickup and of nothing.</param>
    /// <param name="at">Where its middle lies in the room.</param>
    /// <param name="from">The enemy that leaves it, which only the room's looks are told of; null where none does.</param>
    public static Pickup? Dropped(Room room, DropTable table, PixelPosition at, Enemy? from = null)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(table);

        // With no place free for it the drop is not made, and not rolled either.
        if (!room.HasFreePlace)
            return null;
        PickupType? drop = Roll(room, table);
        if (drop is null)
        {
            // A drop that comes to nothing still holds the place found for it, for the pause of a spent drop.
            if (room.Session.Definition.SpentDropUpdates > 0)
                room.Spawn(Effect.HoldingPlace(at, room.Session.Definition.SpentDropUpdates));
            return null;
        }

        Pickup pickup = Of(drop, at);
        if (room.Spawn(pickup) && room.TellsLooks)
            pickup.TellMade(room, from is null ? null : room.Looks!.SeenOf(from));
        return pickup;
    }

    /// <summary>
    /// Rolls <paramref name="table"/> for the player of <paramref name="room"/>: the drop it gives, as the game leaves
    /// it (<see cref="Engine.Core.GameDefinition.DropLeft"/>), or none for a roll of nothing.
    /// </summary>
    /// <param name="room">The room, whose session's random numbers are drawn and whose player's needs are gone by.</param>
    /// <param name="table">The chances of each pickup and of nothing.</param>
    public static PickupType? Roll(Room room, DropTable table)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(table);
        Inventory inventory = room.Player.Inventory;
        string? drop = table.Roll(room.Session.Random, inventory, file => PickupType.Read(room.Content, file).IsUsefulTo(inventory),
            room.Session.Definition.PlayRules.DropRollOfNoneDrawnAgain);
        return drop is null ? null : room.Session.Definition.DropLeft(room.Session, PickupType.Read(room.Content, drop));
    }
}
