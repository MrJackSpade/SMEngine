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
    /// <summary>Starts the player dying. Play hands over to the game's death on the update the room settles it (<see cref="Core.GameDefinition.CreateDeathMode"/>).</summary>
    public virtual void Die()
    {
        if (State is DyingState)
            return;
        PlayerState from = State;
        Conditions.EndAll();
        OnDying(from);

        // A state whose movement goes on is kept beneath the death, not left, and goes on moving the player; any
        // other is left, a throw that was carrying them going on.
        if (Thrown is null && from is not HeldState && from.MovesOnWhileDying)
            States.Cover(DyingState.Of(this, null, from));
        else
            ChangeState(DyingState.Of(this, Thrown));
    }

    /// <summary>
    /// Called as the player begins to die, still in <paramref name="from"/>, the state they were in. A game whose
    /// player keeps something of what they were doing through their death notes it here.
    /// </summary>
    /// <param name="from">The state they are in as their energy is found gone.</param>
    protected virtual void OnDying(PlayerState from)
    {
    }

    /// <summary>Whether a hit of <paramref name="side"/> is the player's to take.</summary>
    /// <param name="side">Whose hit it is.</param>
    /// <returns>Whether it is: any but the player's own.</returns>
    public virtual bool IsHitBy(HitSide side) => side != HitSide.Player;

    /// <summary>
    /// The update a hit last hurt the player on. Energy lost any other way (a room's heat, a drain, a move that costs
    /// it) leaves it, so what shows a hit (the visor's shake, the energy readout's flash) shows hits alone.
    /// </summary>
    public virtual long HurtAt { get; private set; } = long.MinValue / 2;

    /// <summary>A hit has reached the player, who is hurt by it and knocked back unless something of theirs keeps it off.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="part">What of the player it reached.</param>
    /// <returns>What came of it.</returns>
    public virtual HitResult TakeHit(Hit hit, Collider part)
    {
        if (IsDying)
            return HitResult.Ignored;

        // What the enemies have launched does not meet a body that is an attack at all: a hit a shot delivers
        // (one with a place of its own) lands on nothing, and the body's attack reaches neither the shot nor whoever
        // launched it.
        if (hit.At is not null && _bodyPowers.Any(power => power.IsActive))
            return HitResult.Ignored;

        // A body that is an attack strikes whatever touches it, whether or not hits land on the player just now, safe from
        // a hurt or not: this is where an enemy is struck by it.
        if (hit.Carries(HitKind.Contact) && hit.Source is IHittable toucher && BodyPowerStops(toucher))
            return HitResult.Ignored;
        if (ShrugsOff(hit))
            return HitResult.Ignored;
        if (!AcceptsHit(hit))
            return HitResult.Ignored;
        // A hit that takes the last of the player's energy is a hit like any other: what follows from having none is
        // settled once, as the update ends (SettleEmptyEnergy).
        LoseToHit(hit, DamageFrom(hit));
        _invincible = Countdown.Of(Values.InvincibleUpdates);
        HurtAt = Room.Clock.Updates;
        TakeConditionsOf(hit);
        OnHurt(hit, SideOf(hit));
        if (Room.AnswersMoments)
            Room.Happens(RoomMoments.PlayerHurt, hit.SourceName);
        return HitResult.Hurt;
    }

    /// <summary>
    /// Called on each update that any of the player's own shots meets them (<see cref="Projectile.TurnOnLauncher"/>),
    /// once the player's shots have moved and before the enemies act. The first of them that lies on the player's
    /// hurtbox lands as a hit from where it is, and is gone on its next update with nothing left behind; no more than
    /// one lands on an update.
    /// </summary>
    /// <param name="shots">The shots that meet the player this update, in the room's order.</param>
    protected internal virtual void MeetOwnShots(IReadOnlyList<Projectile> shots)
    {
        ArgumentNullException.ThrowIfNull(shots);
        if (OwnShotOn(shots) is not { } shot)
            return;
        shot.GoLeavingNothing();
        TakeHit(shot.Hit with { At = shot.Position }, Hurtbox);
    }

    /// <summary>The first of <paramref name="shots"/> whose area lies on the player's hurtbox, by whole pixels; none where none does.</summary>
    /// <param name="shots">Shots of the player's own that meet them.</param>
    /// <returns>The shot; null for none.</returns>
    protected virtual Projectile? OwnShotOn(IReadOnlyList<Projectile> shots)
    {
        ArgumentNullException.ThrowIfNull(shots);
        PixelRect body = Hurtbox.RoomRect;
        return shots.FirstOrDefault(shot => shot.Area.Overlaps(body));
    }

    /// <summary>
    /// The side a hit comes from, which the player is knocked away from. A hit that says where it is, as a shot's
    /// does, comes from the side of that place, by whole pixels, one level with the player's own counting as from
    /// their left; one that does not comes from behind the way it was travelling; and one with neither, as a spike's,
    /// from the side the player's pose is on (<see cref="PoseFacing"/>).
    /// </summary>
    /// <param name="hit">The hit that landed.</param>
    /// <returns>The side.</returns>
    protected virtual Facing SideOf(Hit hit)
    {
        if (hit.At is { } at)
            return Position.X.Whole >= at.X.Whole ? Facing.Left : Facing.Right;
        return hit.Direction.X.IsZero ? PoseFacing : hit.Direction.X.IsNegative ? Facing.Right : Facing.Left;
    }

    /// <summary>
    /// The side the player's pose is on, as the game has its poses: the way the player faces, but in a pose that
    /// looks one way and goes the other, the way it goes. A hit that says neither where it is nor which way it goes
    /// comes from that side, and others that ask which way the player faces may ask it.
    /// </summary>
    /// <remarks>Plainly the way the player faces.</remarks>
    public virtual Facing PoseFacing => Facing;

    /// <summary>
    /// Takes a hit's energy from the player and nothing more: they are not knocked back and not made invincible. For
    /// something that feeds on the player while it clings to them.
    /// </summary>
    /// <param name="hit">The hit, whose damage the player's equipment lessens as any hit's; it lands though they are invincible.</param>
    public virtual void Sap(Hit hit)
    {
        if (IsDying)
            return;
        LoseToHit(hit, DamageFrom(hit));
    }

    /// <summary>Takes the energy a hit or a sap costs the player: at most what they have.</summary>
    /// <param name="hit">The hit.</param>
    /// <param name="energy">What it costs.</param>
    protected virtual void LoseToHit(Hit hit, int energy) => Inventory.Lose(Inventory.Energy, energy);

    /// <summary>
    /// Settles what follows from the player having no energy left. The room asks once in each update, when its
    /// sequences have played: until then a player whose energy is gone plays the update on like any other, is hit
    /// again, and may be given energy back. With none left they are saved if what they are saves them
    /// (<see cref="SurvivesEmptyEnergy"/>), and otherwise die, unless <paramref name="mayDie"/> is false, as when the
    /// update has also taken them into an exit: then they go on with none, to be asked again on a later update.
    /// </summary>
    /// <param name="mayDie">Whether the player may begin to die on this update.</param>
    /// <param name="mayBeSaved">Whether what the player is may save them on this update.</param>
    /// <returns>What was settled.</returns>
    internal virtual EmptyEnergy SettleEmptyEnergy(bool mayDie, bool mayBeSaved = true)
    {
        if (IsDying || Inventory.Amount(Inventory.Energy) > 0)
            return EmptyEnergy.NotGone;
        if (mayBeSaved && SurvivesEmptyEnergy())
            return EmptyEnergy.Saved;
        if (!mayDie)
            return EmptyEnergy.Withheld;
        Die();
        return EmptyEnergy.Dying;
    }

    /// <summary>The energy <paramref name="hit"/> would take from the player as they are equipped now.</summary>
    /// <param name="hit">The hit asked about, which is not delivered.</param>
    /// <returns>How much energy.</returns>
    public virtual int EnergyLostTo(Hit hit) => DamageFrom(hit);

    /// <summary>
    /// Whether the enemies' shots are tried against the player on this update. The room asks once, when all the
    /// shots have moved and its objects have played, before any is tried; none is, once the player is dead or dying.
    /// A game with times at which no shot can reach the player says so here.
    /// </summary>
    /// <returns>Whether they are.</returns>
    protected internal virtual bool BeginEnemyShots() => !IsDying;

    /// <summary>Called when the enemies' shots have all been tried against the player on this update.</summary>
    protected internal virtual void EndEnemyShots()
    {
    }

    /// <summary>
    /// Whether a hit is shrugged off because the player was hurt a moment ago. It is while they are invincible,
    /// unless the game says otherwise.
    /// </summary>
    /// <param name="hit">The hit about to land.</param>
    /// <returns>Whether it is.</returns>
    protected virtual bool ShrugsOff(Hit hit) => IsInvincible;

    /// <summary>Whether a hit can land on the player at the moment: plainly, in any state but one in which they cannot be touched (<see cref="IUntouchable"/>).</summary>
    /// <param name="hit">The hit about to land, which no active body power has met.</param>
    /// <returns>Whether it can.</returns>
    protected virtual bool AcceptsHit(Hit hit) => State is not IUntouchable;

    /// <summary>The energy a hit takes from the player, which the game says: its equipment may lessen a hit.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>How much energy.</returns>
    /// <remarks>Plainly the damage the hit says, as the game's difficulty scales it, divided by the player's armour (<see cref="ArmourDivisor"/>).</remarks>
    protected virtual int DamageFrom(Hit hit) =>
        (Room.Definition.DifficultyOf(Room.Session) is { } difficulty ? difficulty.Taken(hit.Damage) : hit.Damage) / ArmourDivisor;

    /// <summary>
    /// What the player's armour divides damage by: that of the first of their armours whose ability they have
    /// (<see cref="PlayerValues.Armours"/>), and 1 with none.
    /// </summary>
    public virtual int ArmourDivisor => Values.Armours?.FirstOrDefault(armour => Inventory.Can(armour.Ability))?.DividesBy ?? 1;

    /// <summary>Whether the player is low on energy: at or below what their values say (<see cref="PlayerValues.LowEnergy"/>).</summary>
    public virtual bool IsLowOnEnergy => Inventory.Amount(Inventory.Energy) <= Values.LowEnergy;

    /// <summary>Whether the player was low on energy, and not dying, as it was last looked at (<see cref="NoteLowEnergy"/>).</summary>
    private bool _warnedOfLowEnergy;

    /// <summary>
    /// Looks at whether the player is low on energy, once an update, and tells of it as that begins and as it ends
    /// (<see cref="OnLowEnergyChanged"/>). One who is dying is not low.
    /// </summary>
    protected virtual void NoteLowEnergy()
    {
        bool low = IsLowOnEnergy && State is not DyingState;
        if (low == _warnedOfLowEnergy)
            return;
        _warnedOfLowEnergy = low;
        OnLowEnergyChanged(low);
    }

    /// <summary>Forgets that the player was low on energy: one who still is, is told of it again as it is next looked at.</summary>
    protected virtual void ForgetLowEnergy() => _warnedOfLowEnergy = false;

    /// <summary>Called as the player's energy falls low, and as it recovers: a game that warns of it starts and stops its warning here.</summary>
    /// <param name="low">Whether it is low now.</param>
    protected virtual void OnLowEnergyChanged(bool low)
    {
    }

    /// <summary>
    /// Called when the player's energy has run out, before they die. A game that has something to fall back on, such
    /// as a reserve, uses it here and returns true.
    /// </summary>
    /// <returns>Whether they live on.</returns>
    /// <remarks>Plainly, what is left of the player's reserve (<see cref="PlayerValues.ReserveAmount"/>) is poured into their energy at once.</remarks>
    protected virtual bool SurvivesEmptyEnergy()
    {
        if (Values.ReserveAmount is not { Length: > 0 } reserve || Inventory.Amount(reserve) <= 0)
            return false;
        Inventory.Lose(reserve, Inventory.Add(Inventory.Energy, Inventory.Amount(reserve)));
        return true;
    }

    /// <summary>
    /// Called when a hit has hurt the player without killing them: whether it knocks them back, and for how long it
    /// leaves them safe if not the usual, is the game's to say.
    /// </summary>
    /// <param name="hit">The hit.</param>
    /// <param name="from">The side the hit came from.</param>
    /// <remarks>Plainly a hurt knocks the player back while they are in control, or held only by what locks them out of it (<see cref="IsOnlyLockedOut"/>).</remarks>
    protected virtual void OnHurt(Hit hit, Facing from)
    {
        if (State.InControl || IsOnlyLockedOut)
            KnockBack(from);
    }

    /// <summary>Makes the player unable to be hurt for <paramref name="updates"/> updates, as after a hit.</summary>
    /// <param name="updates">For how many updates, sixty to a second; 0 ends it.</param>
    public virtual void BeInvincibleFor(int updates) => _invincible = Countdown.Of(updates);

    /// <summary>
    /// Gives the player, asked as an update begins (<see cref="PlayerState.AsUpdateBegins"/>), one update more of being
    /// unable to be hurt, added after the update's count: what is left of it stays as it was over the update, and one
    /// already over runs for that update alone, since the count is raised by one before an update's end takes one off.
    /// </summary>
    public virtual void HoldInvincibleAnUpdate() => _invincibleHeld = true;
}
