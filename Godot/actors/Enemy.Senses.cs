using Engine.Collision;
using Engine.Shared;

namespace Engine.Actors;

/// <content>
/// What an enemy can ask about the player: how far off, on which side, whether watching, whether a shot is near, and
/// whether the terrain lets one see the other. Every distance is by whole pixels, between its place and the player's:
/// the parts of a pixel are left out. A distance is within a reach when it is less than
/// the reach, so exactly the reach away is not within.
/// </content>
public abstract partial class Enemy
{
    /// <summary>How far right of it the player is, in whole pixels; less than nothing for left.</summary>
    protected virtual int PlayerAcross => Room.Player.Position.X.Whole - Position.X.Whole;

    /// <summary>How far below it the player is, in whole pixels; less than nothing for above.</summary>
    protected virtual int PlayerDown => Room.Player.Position.Y.Whole - Position.Y.Whole;

    /// <summary>Whether the player is less than <paramref name="reach"/> pixels from it across, to either side.</summary>
    /// <param name="reach">How near, in pixels; one exactly so far off is not within.</param>
    /// <returns>True while the player is nearer than that across.</returns>
    protected virtual bool PlayerWithinAcross(int reach) => Math.Abs(PlayerAcross) < reach;

    /// <summary>Whether the player is less than <paramref name="reach"/> pixels from it up or down: level with it, within that band.</summary>
    /// <param name="reach">How near, in pixels; one exactly so far off is not within.</param>
    /// <returns>True while the player is nearer than that up or down.</returns>
    protected virtual bool PlayerWithinDown(int reach) => Math.Abs(PlayerDown) < reach;

    /// <summary>Whether the player is within a box about it: less than <paramref name="across"/> pixels to either side and less than <paramref name="down"/> up or down.</summary>
    /// <param name="across">How near across, in pixels.</param>
    /// <param name="down">How near up or down, in pixels.</param>
    /// <returns>True while the player is nearer than both.</returns>
    protected virtual bool PlayerWithin(int across, int down) => PlayerWithinAcross(across) && PlayerWithinDown(down);

    /// <summary>
    /// Whether the player is on the side it faces (<see cref="TowardPlayer"/>): a player in its own pixel column counts
    /// as to its right.
    /// </summary>
    protected virtual bool PlayerIsAhead => TowardPlayer == Facing;

    /// <summary>Whether the player is on the side it faces and less than <paramref name="reach"/> pixels off across.</summary>
    /// <param name="reach">How near across, in pixels.</param>
    /// <returns>True while the player is ahead of it and nearer than that.</returns>
    protected virtual bool PlayerAheadWithin(int reach) => PlayerIsAhead && PlayerWithinAcross(reach);

    /// <summary>Whether the player is above it, by a pixel or more.</summary>
    protected virtual bool PlayerIsAbove => PlayerDown < 0;

    /// <summary>Whether the player is below it, by a pixel or more.</summary>
    protected virtual bool PlayerIsBelow => PlayerDown > 0;

    /// <summary>Whether the player is above it and less than <paramref name="reach"/> pixels up.</summary>
    /// <param name="reach">How near, in pixels up.</param>
    /// <returns>True while the player is above it and nearer than that.</returns>
    protected virtual bool PlayerAboveWithin(int reach) => PlayerIsAbove && PlayerWithinDown(reach);

    /// <summary>Whether the player is below it and less than <paramref name="reach"/> pixels down.</summary>
    /// <param name="reach">How near, in pixels down.</param>
    /// <returns>True while the player is below it and nearer than that.</returns>
    protected virtual bool PlayerBelowWithin(int reach) => PlayerIsBelow && PlayerWithinDown(reach);

    /// <summary>
    /// Whether the player faces it: faces left while it lies to the player's left, right otherwise, so a player in its
    /// own pixel column faces it when facing right.
    /// </summary>
    protected virtual bool PlayerFacesIt => Position.X.Whole < Room.Player.Position.X.Whole ? Room.Player.Facing == Facing.Left : Room.Player.Facing == Facing.Right;

    /// <summary>
    /// Whether a shot of the player's is within a box about it: less than <paramref name="reach"/> pixels from it both
    /// across and down. Every shot of the player's in the room is asked.
    /// </summary>
    /// <param name="reach">How near a shot must be, in pixels, both across and down.</param>
    /// <returns>True while one of the player's shots is that near.</returns>
    protected virtual bool PlayerShotWithin(int reach)
    {
        foreach (Projectile shot in Room.Projectiles)
        {
            if (shot.Side == HitSide.Player && Math.Abs(shot.Position.X.Whole - Position.X.Whole) < reach && Math.Abs(shot.Position.Y.Whole - Position.Y.Whole) < reach)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the terrain leaves a clear line between its place and the player's: no pixel of the straight line from
    /// the one to the other lies in solid terrain, sloped ground counted as solid only where its shape is. The two
    /// ends are tried with the rest, so one standing inside terrain sees nothing. Solids that are no part of the room
    /// do not block it.
    /// </summary>
    /// <returns>True while nothing solid of the room lies between them.</returns>
    protected virtual bool HasClearLineToPlayer() => Room.HasClearLine(Position, Room.Player.Position);
}
