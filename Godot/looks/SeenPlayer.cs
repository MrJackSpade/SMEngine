using Engine.Actors;
using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.World;

namespace Engine.Looks;

/// <summary>The player as a look sees them (#5311): where they are and how they move, and nothing to change.</summary>
/// <param name="room">The room the look is shown in, whose player is seen.</param>
[ModKind("seen_player", ForLooks = true)]
public sealed partial class SeenPlayer(Room room) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => room.Player;

    /// <summary>Where the player is in the room.</summary>
    [ForMods]
    private PixelPosition Position => room.Player.Position;

    /// <summary>The rectangle of the player's body in the room.</summary>
    [ForMods]
    private LookRect Body => LookRect.Of(room.Player.BodyRect);

    /// <summary>How fast the player is moving, in pixels an update.</summary>
    [ForMods]
    private PixelVelocity Speed => room.Player.Velocity;

    /// <summary>Whether the player is on the ground.</summary>
    [ForMods]
    private bool OnGround => room.Player.IsOnGround;

    /// <summary>Which way the player faces.</summary>
    [ForMods]
    private Facing Facing => room.Player.Facing;

    /// <summary>Whether the player is doing what one of [the game's names](names.md#what-the-player-is-doing) says, as running or boosting.</summary>
    /// <param name="doing">What they may be doing, by its name.</param>
    /// <returns>Whether they are.</returns>
    [ForMods]
    private bool Does(string doing) => room.Player.IsSeenDoing(doing);

    /// <summary>
    /// The picture of the charge the player's weapon gathers, as it shows at the weapon's muzzle now, the one in front of those it
    /// shows, as a picture a look is handed (<c>seen_picture</c>), fixed as it is now; nil while no charge shows.
    /// </summary>
    [ForMods]
    private SeenPicture? ChargeShown => room.Player.ChargeShown is { } shown ? SeenPicture.Of(shown, room) : null;

    /// <summary>The pictures of the player's body and of the charge at the weapon's muzzle shown now, in the order they are drawn; none while none shows.</summary>
    [ForMods]
    internal IReadOnlyList<SeenPicture> Pictures => [.. room.Player.Visuals.Select(visual => SeenPicture.Of(visual, room)).OfType<SeenPicture>()];

    /// <summary>Whether the player's feet are in the room's liquid.</summary>
    [ForMods]
    private bool FeetInLiquid => room.Player.FeetAreInLiquid;

    /// <summary>The rectangle of a block about the player's feet that pulls them down, as quicksand does; nil where none is.</summary>
    [ForMods]
    private LookRect? PullingBlock
    {
        get
        {
            PixelRect body = room.Player.BodyRect;
            foreach (Block block in room.Terrain.BlocksIn(new PixelRect(body.Left, body.Bottom - 2, body.Width, 3)))
            {
                if (block.Type.Contact == BlockContact.PullsDown)
                    return LookRect.Of(block.Rect);
            }

            return null;
        }
    }
}
