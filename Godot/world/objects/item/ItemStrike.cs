using Engine.Actors;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>How a blast reaches the items lying in the room it goes off in.</summary>
public static class ItemStrike
{
    /// <summary>
    /// Strikes the items of <paramref name="room"/> that lie, uncovered, in <paramref name="square"/> with
    /// <paramref name="hit"/>, as what strikes the room's blocks there strikes the block an item lies in: one whose type
    /// is struck by a kind the hit carries (<see cref="ItemType.StruckBy"/>) raises a room object, which takes one of
    /// the room's object places for one turn and does nothing more, as players see a bombed item fill them while the
    /// room's objects are held still (#4108).
    /// </summary>
    /// <param name="room">The room struck, whose object places the items struck take.</param>
    /// <param name="hit">What strikes, of which only the kinds count.</param>
    /// <param name="square">Where it strikes, in the room's pixels; an item it overlaps at all is struck.</param>
    public static void In(Room room, Hit hit, PixelRect square)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(hit);
        foreach (Item item in room.Objects.OfType<Item>())
        {
            if (item.LiesUntaken && item.Area.Overlaps(square) && !item.IsCovered && hit.CarriesAny(item.Type.StruckBy))
                room.ObjectPlaces.TakeForOneTurn();
        }
    }
}
