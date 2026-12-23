using Engine.Actors;
using Engine.Collision;
using Engine.Shared;

namespace Engine.World;

/// <summary>
/// Who stands on a solid, and taking them along when it moves. A solid that moves asks whether it is ridden, moves, and
/// gives its rider the whole pixels it went: an enemy that is stood on and a <see cref="Objects.Platform"/> carry this
/// one way.
/// </summary>
public static class Riders
{
    /// <summary>
    /// Whether <paramref name="player"/> stands on <paramref name="solid"/>: the two overlap across, the player's feet
    /// are no more than <paramref name="feetAbove"/> pixels over its top, and the middle of the player, reckoned that
    /// many pixels lower, lies above the solid's own. So a rider sunk into the top rides still, until their middle
    /// passes the solid's, and one that close over it rides already. A solid switched off is ridden by no one.
    /// </summary>
    public static bool IsRidden(Collider solid, Player player, int feetAbove)
    {
        ArgumentNullException.ThrowIfNull(solid);
        ArgumentNullException.ThrowIfNull(player);
        if (!solid.Enabled)
            return false;
        PixelRect top = solid.RoomRect, rider = player.BodyRect;
        if (rider.Left >= top.Right || rider.Right <= top.Left)
            return false;
        return top.Top - rider.Bottom <= feetAbove && rider.Top + rider.Bottom + 2 * feetAbove < top.Top + top.Bottom;
    }

    /// <summary>
    /// Gives <paramref name="player"/> <paramref name="offset"/> to move by, as what carries or pushes them does. Given
    /// in the turn of something that acts before the player has moved, it becomes part of the player's own move of that
    /// update (<see cref="Player.MoveFromOutside"/>), so what takes its turn after meets the player where they were;
    /// given at any other time it moves them at once, as far as terrain lets them go, and into a way out of the room as
    /// by their own move.
    /// </summary>
    public static void Carry(Player player, PixelOffset offset)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.MoveFromOutside(offset, MoveOptions.AmongBlocks with { Slopes = SlopeTreatment.Wall, StoppedByWaysOut = false });
    }
}
