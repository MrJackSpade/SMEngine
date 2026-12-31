using Engine.Actors.Components;
using Engine.Collision;
using Engine.Configuration;
using Engine.Content;
using Engine.Input;
using Engine.Mods;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Actors;

public abstract partial class Player
{
    /// <summary>Gives the player a body power, not yet active.</summary>
    /// <param name="power">The power, which the game keeps hold of to make it active.</param>
    public virtual void AddBodyPower(BodyPower power)
    {
        ArgumentNullException.ThrowIfNull(power);
        _bodyPowers.Add(power);
    }

    /// <summary>
    /// Whether an active body power saves the player from the touch of <paramref name="toucher"/>: the power's hit is
    /// delivered to it there and then. An enemy's touch is then the player's attack on the enemy and never the
    /// enemy's on the player, whatever the enemy makes of the hit: one the power cannot harm does not harm them
    /// either. Anything else that touches them does nothing only when the hit hurt or destroyed it. A hit that hurts or
    /// destroys what it lands on ends the safety a hurt left the player.
    /// </summary>
    /// <param name="toucher">What touches the player, struck on its first enabled hurtbox if it has one.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool BodyPowerStops(IHittable toucher)
    {
        if (!_bodyPowers.Any(power => power.IsActive))
            return false;
        bool harmed = false;
        if (toucher is Node node && toucher.IsHitBy(HitSide.Player)
            && EntityNode.CollidersOf(node).FirstOrDefault(collider => collider.Enabled && collider.Role == ColliderRole.Hurtbox) is { } hurtbox)
        {
            foreach (BodyPower power in _bodyPowers)
            {
                if (!power.IsActive)
                    continue;
                HitResult result = toucher.TakeHit(power.Hit with { Source = this }, hurtbox);
                OnBodyPowerLanded(power, toucher, result);
                if (result is HitResult.Hurt or HitResult.Destroyed)
                {
                    // An attack that lands ends whatever safety a hurt left the player, as the cartridge's body hurting an
                    // enemy does ($A0:A546), where the safety otherwise outlasts the attack too.
                    BeInvincibleFor(0);
                    harmed = true;
                    break;
                }
            }
        }

        return harmed || toucher is ITouchesPlayer { TouchIsPlayersAttack: true };
    }

    /// <summary>
    /// Delivers each active body power's hit to whatever the body touches that is no enemy and nothing an enemy has
    /// launched. An enemy is struck in its own turn, as its touch is tried against the player
    /// (<see cref="BodyPowerStops"/>), and nowhere else: one the player's move has just brought them against is struck
    /// on the next update, when its turn comes. The enemies' shots are not struck at all, as none of them lands on a
    /// body that is an attack.
    /// </summary>
    protected virtual void DeliverBodyPowers()
    {
        foreach (BodyPower power in _bodyPowers)
        {
            if (!power.IsActive)
                continue;
            PixelRect body = BodyRect;
            var reach = new PixelRect(body.Left - 1, body.Top - 1, body.Width + 2, body.Height + 2);
            Hit hit = power.Hit with { Source = this };
            foreach ((IHittable target, Collider _, HitResult result) in Room.DeliverHit(hit, reach, from: this, landsOn: target => target is not ITouchesPlayer))
                OnBodyPowerLanded(power, target, result);

            Room.Terrain.TakeHit(hit, reach, atOnce: true, breaks: type => BodyBreaks(power, type));
        }
    }

    /// <summary>
    /// Whether the hit of <paramref name="power"/>, delivered by the body to the terrain, breaks a block of
    /// <paramref name="type"/> that its kinds break. The engine's player breaks every one; a game's may spare some by
    /// how the body is as it meets them.
    /// </summary>
    /// <param name="power">The body power whose hit it is.</param>
    /// <param name="type">The type of the block the hit's kinds break.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool BodyBreaks(BodyPower power, BlockType type) => true;

    /// <summary>Called each time an active body power's hit has been delivered to something, with what became of it. The engine's player does nothing.</summary>
    /// <param name="power">The power whose hit it was.</param>
    /// <param name="target">What it was delivered to.</param>
    /// <param name="result">What became of the hit.</param>
    protected virtual void OnBodyPowerLanded(BodyPower power, IHittable target, HitResult result)
    {
    }
}
