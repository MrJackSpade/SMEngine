using Engine.Actors.Components;
using Engine.Collision;
using Engine.Content;
using Engine.Core;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

public abstract partial class Enemy
{
    /// <summary>The holds it has on the player, each let go as it dies, is frozen or leaves its room.</summary>
    private readonly List<Hold> _holdsOnPlayer = [];

    /// <summary>
    /// Keeps <paramref name="hold"/> as a hold of this enemy's on the player: it is let go, if it holds, as the enemy
    /// dies, is frozen or leaves its room, so that the enemy does not have to remember to. Returns the hold.
    /// </summary>
    /// <param name="hold">The hold, which has not begun.</param>
    /// <returns>The same hold, kept.</returns>
    protected virtual Hold NewHold(Hold hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        _holdsOnPlayer.Add(hold);
        return hold;
    }

    /// <summary>The tethers it has on the player, each ended as it dies, is frozen or leaves its room.</summary>
    private readonly List<Tether> _tethersOnPlayer = [];

    /// <summary>
    /// Keeps <paramref name="tether"/> as a tether of this enemy's on the player: it is ended, if it ties, as the enemy
    /// dies, is frozen or leaves its room, and by a hit that lands on the enemy of a kind the tether says severs it.
    /// Returns the tether.
    /// </summary>
    /// <param name="tether">The tether, which ties no one yet.</param>
    /// <returns>The same tether, kept.</returns>
    protected virtual Tether NewTether(Tether tether)
    {
        ArgumentNullException.ThrowIfNull(tether);
        _tethersOnPlayer.Add(tether);
        return tether;
    }

    /// <summary>Lets go of every hold it has on the player, and ends every tether.</summary>
    protected virtual void LetGoOfAll()
    {
        foreach (Hold hold in _holdsOnPlayer)
            hold.LetGo();
        foreach (Tether tether in _tethersOnPlayer)
            tether.End();
    }

    /// <summary>
    /// Whether the player is safe from being taken by it now. A player still safe from their last hurt is, unless their
    /// body is itself an attack, and that meeting ends their safety. What takes hold of the player on touching them asks
    /// this once, in place of testing it itself.
    /// </summary>
    /// <returns>True while it may not take hold of them.</returns>
    protected virtual bool PlayerIsSafeFromBeingTaken()
    {
        Player player = Room.Player;
        bool bodyIsWeapon = player.BodyPowers.Any(power => power.IsActive);
        if (player.IsInvincible && !bodyIsWeapon)
            return true;
        if (bodyIsWeapon)
            player.BeInvincibleFor(0);
        return false;
    }

    /// <summary>
    /// Lets the enemy touch the player if a part of it overlaps the player's body. A player whose body is itself an
    /// attack is kept safe from no enemy by an earlier hurt: as an enemy takes its turn to touch, whatever safety a
    /// hurt left the player ends, whether or not the two then meet; where the game's rules say so, one that shows no
    /// picture leaves it (<see cref="PlayRules.UnseenEnemyLeavesSafety"/>). Where their safety outlasts the attack
    /// (<see cref="PlayerDecisions.SafetyOutlastsAttack"/>) it is kept, and the touch is looked for all the same, so that the
    /// attack strikes. A player still safe from a hurt, whose body is no attack, is not touched at all: the touch is not
    /// looked for, and nothing the enemy does on touching them happens.
    /// </summary>
    protected virtual void TouchPlayer()
    {
        bool endsSafety = _animation is { Shown.Picture.Length: > 0 } || !Room.Definition.PlayRules.UnseenEnemyLeavesSafety;
        bool attacks = Room.Player.BodyPowers.Any(power => power.IsActive);
        bool outlasts = Room.Player.Decides(PlayerDecisions.SafetyOutlastsAttack);
        if (endsSafety && !outlasts && attacks)
            Room.Player.BeInvincibleFor(0);
        if (Room.Player.IsInvincible && !(attacks && outlasts))
            return;
        if (PartTouchingPlayer() is { } part)
            Touch(part);
    }

    /// <summary>
    /// The collider that is the enemy's own size: the one it moves through the room by, whatever shape its pose gives
    /// what can be hit of it; failing one, as for an enemy that never meets terrain, the solid it stands in the way
    /// by; failing that, its first hurtbox; failing any, its first hitbox. Null where it has none of the four.
    /// </summary>
    protected virtual Collider? OwnSize
    {
        get
        {
            var parts = EntityNode.CollidersOf(this).ToList();
            return parts.FirstOrDefault(collider => collider.Role == ColliderRole.Body)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Solid)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Hurtbox)
                ?? parts.FirstOrDefault(collider => collider.Role == ColliderRole.Hitbox);
        }
    }

    /// <summary>Half the width of the enemy's own size (<see cref="OwnSize"/>); nothing where it has none.</summary>
    public virtual int BodyHalfWidth => OwnSize is { } own ? own.RoomRect.Width / 2 : 0;

    /// <summary>
    /// The enemy's own size where it stands, in room pixels (<see cref="OwnSize"/>); null where it has none. What
    /// measures itself against the enemy and not against what its pose gives of it to be hit, as a game's grappling
    /// line may, asks this.
    /// </summary>
    public virtual PixelRect? OwnRect => OwnSize?.RoomRect;

    /// <summary>Whether no hit can land on it for the moment, as for the updates a hit whose reaction says so leaves it so.</summary>
    public virtual bool IsSafeFromHits => _unhittable.IsRunning;

    /// <summary>The part of the enemy that overlaps the player's body, if one does: a hitbox, or failing any hitboxes a hurtbox.</summary>
    /// <returns>The part; none while they do not touch.</returns>
    protected virtual Collider? PartTouchingPlayer()
    {
        // Its hitboxes touch, if it has any enabled; failing them, its hurtboxes do.
        PixelRect player = Room.Player.BodyRect;
        (Collider? hit, bool hasHitbox) = Touching(ColliderRole.Hitbox, player);
        return hasHitbox ? hit : Touching(ColliderRole.Hurtbox, player).Part;
    }

    /// <summary>Whether the player is standing on the enemy's solid or pressed against it.</summary>
    /// <returns>True while they stand on it or press against it.</returns>
    protected virtual bool PlayerRestsAgainstIt()
    {
        if (Solid is not { Enabled: true } solid)
            return false;
        PixelRect body = Room.Player.BodyRect;
        var reach = new PixelRect(body.Left - 1, body.Top - 1, body.Width + 2, body.Height + 2);
        return reach.Overlaps(solid.RoomRect);
    }

    /// <summary>
    /// Whether the enemy's touch is a hit on the player though it does no damage: it takes no energy, and leaves them
    /// safe for a while and knocked back as any hit does. An enemy with no contact damage otherwise does nothing by
    /// touching.
    /// </summary>
    protected virtual bool TouchesWithoutDamage => false;

    /// <summary>
    /// Called each update that a part of the enemy touches the player. The engine's enemy hurts the player with its
    /// contact damage; an enemy that does something else to whoever it touches says so here.
    /// </summary>
    /// <param name="part">The collider of the enemy's that touches the player, by its name.</param>
    [ModName("on_touching_player")]
    protected virtual void Touch(Collider part)
    {
        if (Values.ContactDamage > 0 || TouchesWithoutDamage)
            StrikePlayer(Values.ContactDamage);
    }

    /// <summary>
    /// Strikes the player with the enemy's body for <paramref name="damage"/>, as its touch does: they are knocked away
    /// from it, unless they are safe from hits or their own body is an attack, which strikes the enemy. Returns whether
    /// it hurt them.
    /// </summary>
    /// <param name="damage">The energy it takes before the player's suits lessen it, a whole number from 0 up.</param>
    /// <returns>Whether it hurt the player: false where they were safe from hits, or struck the enemy instead.</returns>
    protected virtual bool StrikePlayer(int damage) => StrikePlayerFrom(damage, Position);

    /// <summary>
    /// Strikes the player as <see cref="StrikePlayer"/> does, from <paramref name="from"/>: they are knocked away from that place,
    /// as from a part of the enemy that stands apart from it, as the cartridge's enemies of many parts are each an enemy.
    /// </summary>
    /// <param name="damage">The energy it takes before the player's suits lessen it, a whole number from 0 up.</param>
    /// <param name="from">Where in the room the strike comes from.</param>
    /// <returns>Whether it hurt the player: false where they were safe from hits, or struck the enemy instead.</returns>
    protected virtual bool StrikePlayerFrom(int damage, PixelPosition from)
    {
        // The player is knocked away from the enemy by where the two stand in whole pixels, to the right when level.
        var direction = new PixelOffset(Pixels.FromWhole(Room.Player.Position.X.Whole >= from.X.Whole ? 1 : -1), Pixels.Zero);
        Collider hurtbox = Room.Player.Hurtbox;
        HitResult result = Room.Player.TakeHit(
            new Hit(damage, HitSide.Enemies, HitKind.Contact) { Direction = direction, Source = this }, hurtbox);
        if (result is not (HitResult.Hurt or HitResult.Destroyed))
            return false;
        OnTouchedPlayer();
        return true;
    }

    /// <summary>Called when the enemy's touch has hurt the player.</summary>
    protected virtual void OnTouchedPlayer()
    {
    }
}
