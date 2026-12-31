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
    /// <summary>
    /// Adds to the ongoing damage the player takes this update, from something that is touching them. It is taken with
    /// the room's own, unless the player's equipment cancels its source.
    /// </summary>
    /// <param name="source">What does it, by the name the player's values cancel it by.</param>
    /// <param name="hundredths">How much it does on this update, in hundredths of a point of energy, 0 or more.</param>
    public virtual void AddOngoingDamage(string source, int hundredths)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentOutOfRangeException.ThrowIfNegative(hundredths);
        if (!IsCancelled(source))
            _addedOngoing += hundredths;
    }

    /// <summary>
    /// How far a player standing still is taken down by a block's pull on one update: the pull and one pixel more, as a
    /// standing player is pressed to the ground by one pixel more than they go; held to the limit of whatever block
    /// the bottom row of their body would then lie in, where one gives a limit (<see cref="BlockType.StandingLimit"/>),
    /// as sand's surface lets one who stands on it sink only a little at a time. An upward pull is as it is.
    /// </summary>
    /// <param name="pull">What the block gave them to go down by, upward when less than nothing.</param>
    /// <returns>How far down.</returns>
    protected virtual Pixels StandingSink(Pixels pull)
    {
        if (pull.IsNegative)
            return pull;
        Pixels pressed = pull + Pixels.FromWhole(1);
        PixelRect body = BodyRect;
        // The bottom row of the body they have, as far down as the press would carry it in whole pixels.
        int row = body.Bottom - 1 + ((Position.Y + pressed).Whole - Position.Y.Whole);
        // Only one standing still is held to the limit: one falling from rest, or on the way up or down as a knockback
        // keeps one, goes down by the whole press.
        foreach (Block under in IsFalling || IsRising ? [] : Room.Terrain.BlocksIn(new PixelRect(body.Left, row, body.Width, 1)))
        {
            Pixels limit = under.Type.StandingLimit;
            if (under.Type.Contact == BlockContact.PullsDown && limit > Pixels.Zero && pressed > limit && ActsNow(under))
                pressed = limit;
        }

        return pressed;
    }

    /// <summary>
    /// Takes this update's ongoing damage: what the room does where the player is, and what blocks they touch do, less
    /// whatever their equipment cancels. Parts of a point carry over to later updates. The room's liquid harms them
    /// by where their feet are: while the lowest row of their body is under its surface. A block that hurts whoever
    /// is in it hurts by where they stood as the update began; a solid one, by having stopped a move of theirs on it.
    /// The hit of one they stood in has already landed (<see cref="TakeHitOfBlocksStoodIn"/>); one that stopped a move
    /// lands its hit here.
    /// </summary>
    protected virtual void TakeOngoingDamage()
    {
        int hundredths = _addedOngoing;
        _addedOngoing = 0;
        bool tellsLooks = Room.TellsLooks;
        string? burnedBy = null;
        foreach ((string source, int amount) in Room.OngoingDamageAt(Feet, Stops))
        {
            if (Room.Liquid is { } liquid && source == liquid.Type.Name)
            {
                if (!State.HarmedByLiquid || Inventory.CanAny(liquid.Type.DamageCancelledBy) || IsCancelled(source))
                    continue;

                // What the liquid adds is the game's to say, by what the update has gathered before it.
                hundredths += LiquidDamageAdded(hundredths, amount);
            }
            else
            {
                if (IsCancelled(source))
                    continue;
                hundredths += amount;
            }

            if (amount > 0)
            {
                OnRoomDamage(source);
                if (tellsLooks)
                    burnedBy = source;
            }
        }

        if (burnedBy is not null)
        {
            PixelRect body = BodyRect;
            Room.Signal(Engine.Looks.LookSignals.PlayerBurned, PixelPosition.FromWhole(body.Left + body.Width / 2, body.Top + body.Height / 2), new Engine.Looks.BurnFacts(burnedBy));
        }

        int blockHit = 0;
        // The blocks they were in as the update began, and the solid ones that stopped a move of theirs on it.
        foreach (Block block in _stoodIn.Concat(BlocksMet()).Distinct())
        {
            if (!Harms(block))
                continue;
            hundredths += block.Type.ContactDamageHundredths;
            if (!_stoodIn.Contains(block))
                blockHit = Math.Max(blockHit, block.Type.ContactHit);
        }

        // A block that hits, as a spike does, lands the hardest hit of those touched.
        if (blockHit > 0)
            TakeHit(new Hit(blockHit, HitSide.Neutral, HitKind.Hazard), Hurtbox);

        // A state that holds ongoing damage gathers it; the first update out of one takes all it gathered.
        if (State.HoldsOngoingDamage)
        {
            _heldOngoing += hundredths;
            return;
        }

        hundredths += _heldOngoing;
        _heldOngoing = 0;
        int points = OngoingPointsTaken(hundredths);
        if (points > 0)
            Inventory.Lose(Inventory.Energy, points);
    }

    /// <summary>
    /// Lands the hit of the blocks the player stands in as the update begins, the hardest of them, before they attack,
    /// the enemies act or they move: the blocks the player is in are looked at with their input, and a spike's air
    /// there makes them unhittable at once, so what touches them later in the update finds them so. Its knockback is
    /// taken as any hurt's is, once they have moved.
    /// </summary>
    protected virtual void TakeHitOfBlocksStoodIn()
    {
        int blockHit = _stoodIn.Where(Harms).Select(block => block.Type.ContactHit).DefaultIfEmpty(0).Max();
        if (blockHit > 0)
            TakeHit(new Hit(blockHit, HitSide.Neutral, HitKind.Hazard), Hurtbox);
    }

    /// <summary>
    /// Whether a block hurts the player who touches it: it is one that hurts, the player's equipment does not cancel
    /// what blocks do, and it does not spare a body that is an attack while theirs is one.
    /// </summary>
    /// <param name="block">A block the player stands in or has met.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool Harms(Block block) =>
        Hurts(block.Type) && !(block.Type.SparesBodyPowers && _bodyPowers.Any(power => power.IsActive));

    /// <summary>
    /// Whether a block of <paramref name="type"/> hurts the player now: it is one that hurts, under a rule of the game
    /// that holds where it names one, and the player's equipment does not cancel what blocks do.
    /// </summary>
    /// <param name="type">The block's type.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool Hurts(BlockType type) =>
        type.Contact == BlockContact.Hurts && (type.HurtsOnlyUnder.Length == 0 || Room.Decisions.To(type.HurtsOnlyUnder, Room)) && !IsCancelled("blocks");

    /// <summary>
    /// Lands the hit of the blocks a form's fitting was stopped by, those met since there were
    /// <paramref name="metBefore"/>: a block that hits whoever meets it, as a spike does, hits a body fitted against
    /// it as it hits one whose move it stopped. It lands as the fitting is done and not with the update's moves: of
    /// a state entered as an update ends, the knockback it asks for waits for the player's next move, since a form is
    /// fitted only once a knockback has been looked for. What such a block does a little every update is taken with the
    /// next ongoing damage.
    /// </summary>
    /// <param name="metBefore">How many tiles the body had met before the fitting; those after are the fitting's, and are taken off the list.</param>
    protected virtual void TakeHitOfBlocksFittedAgainst(int metBefore)
    {
        List<PixelRect> tiles = _met.GetRange(metBefore, _met.Count - metBefore);
        _met.RemoveRange(metBefore, tiles.Count);
        int blockHit = 0;
        foreach (Block block in tiles.SelectMany(Room.Terrain.BlocksIn).Distinct())
        {
            if (!Hurts(block.Type))
                continue;
            _addedOngoing += block.Type.ContactDamageHundredths;
            blockHit = Math.Max(blockHit, block.Type.ContactHit);
        }

        if (blockHit > 0)
            TakeHit(new Hit(blockHit, HitSide.Neutral, HitKind.Hazard), Hurtbox);
    }

    /// <summary>
    /// How many whole points this update's ongoing damage takes, of the hundredths of a point that reached the
    /// player. The game says: what it keeps of a part of a point, what its equipment lessens, and when a point is taken.
    /// </summary>
    /// <param name="hundredths">What reached the player on this update, in hundredths of a point.</param>
    /// <returns>How many whole points.</returns>
    /// <remarks>Plainly the hundredths, divided by the player's armour (<see cref="ArmourDivisor"/>), are kept until they make a point.</remarks>
    protected virtual int OngoingPointsTaken(int hundredths)
    {
        _ongoingHundredths += hundredths / ArmourDivisor;
        int points = _ongoingHundredths / 100;
        _ongoingHundredths %= 100;
        return points;
    }

    /// <summary>The hundredths of a point of ongoing damage kept toward the next whole one, as the plain <see cref="OngoingPointsTaken"/> keeps them.</summary>
    private int _ongoingHundredths;

    /// <summary>
    /// What the room's liquid adds to this update's ongoing damage, in hundredths of a point: it does
    /// <paramref name="hundredths"/>, and the update has gathered <paramref name="gathered"/> before it. The game says.
    /// </summary>
    /// <param name="gathered">What the update has gathered before it, in hundredths of a point.</param>
    /// <param name="hundredths">What the liquid does, in hundredths of a point.</param>
    /// <returns>What it adds, in hundredths of a point.</returns>
    /// <remarks>Plainly what the liquid does.</remarks>
    protected virtual int LiquidDamageAdded(int gathered, int hundredths) => hundredths;

    /// <summary>
    /// Called on each update for each thing of the room itself that does the player ongoing damage, its heat or its
    /// liquid, in the order the room names them. The engine's player does nothing.
    /// </summary>
    /// <param name="source">What does the damage, by the name it is cancelled by.</param>
    protected virtual void OnRoomDamage(string source)
    {
    }

    /// <summary>Whether switched-on equipment cancels ongoing damage from a source.</summary>
    /// <param name="source">The source, by its name, as a liquid's or "blocks"; one the values say nothing of is never cancelled.</param>
    /// <returns>Whether it does.</returns>
    protected virtual bool IsCancelled(string source) =>
        _ongoingCancelledBy.TryGetValue(source, out IReadOnlyList<string>? abilities) && Inventory.CanAny(abilities);
}
