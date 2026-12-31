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
    /// <summary>What the enemy leaves when it is destroyed, as its data file gives it.</summary>
    protected virtual DropTable Drops => _drops;

    /// <summary>
    /// Destroys the enemy: it is recorded as gone and taken out of its room, and it leaves its <see cref="Remains"/>,
    /// which play its death and then leave its drop. One with no death to play leaves its drop at once. The death is
    /// the one its data gives for what destroyed it.
    /// </summary>
    public virtual void Die() => DieOf(DeathEffectFor(_destroyedBy), _destroyedBy);

    /// <summary>
    /// Destroys the enemy in the death its data gives when no hit decides it, whatever hit last emptied its health: for
    /// an end that does not strike it, as a boss whose form ends takes the small enemies it formed with it, one of
    /// which a hit emptied before and which formed again whole since.
    /// </summary>
    protected virtual void DieUnstruck() => DieOf(DeathEffectFor(null), null);

    /// <summary>
    /// Destroys the enemy as <see cref="Die()"/> does, in the death it names itself: <paramref name="death"/>, the
    /// data file of the timeline its remains play, in place of the one its data gives for what destroyed it; empty
    /// for no death to play. For an enemy whose death is settled by something of its own as it dies.
    /// </summary>
    /// <param name="death">The data file of the death's timeline; empty for a death that shows nothing.</param>
    [ModName("die_playing")]
    protected virtual void Die(string death) => DieOf(death, _destroyedBy);

    /// <summary>Destroys the enemy in <paramref name="death"/>, as <see cref="Die(string)"/> does, struck by <paramref name="by"/>, the hit that emptied its health; null for none.</summary>
    /// <param name="death">The data file of the timeline its remains play; empty to leave its drop at once.</param>
    /// <param name="by">The hit that emptied its health, which only the room's looks are told of here; null for none.</param>
    protected virtual void DieOf(string death, Hit? by)
    {
        ArgumentNullException.ThrowIfNull(death);
        if (IsDead)
            return;
        IsDead = true;

        // Dead, it stands in nobody's way from this moment: what moves later on the update it died on, as the
        // player does who stood on it frozen, does not meet it.
        DropFrozenSolid();
        if (Solid is not null)
            Solid.Enabled = false;
        if (CountsAmongKilled)
            Room.CountKilled();
        if (!RespawnsWhenKilled)
            Room.MarkGone(Name);
        Sound(_deathSound);
        // One that no longer comes back leaves its copy unused, and the copy goes with it as it leaves the room.
        Enemy? replacement = RespawnsWhenKilled ? _replacement : null;
        if (replacement is not null)
        {
            _replacement = null;
            // What comes back in its place takes its turns where it took them.
            Room.GiveTurnOf(this, replacement);
            OnReplacedBy(replacement);
        }
        if (death.Length > 0)
        {
            var remains = Remains.Of(FrameTimeline.Read(Room.Content, death), Position, _drops);
            LeftRemains = remains;
            if (replacement is not null)
                remains.ReplaceWith(replacement, Room.Definition.PlayRules.SpentDropUpdates);
            Room.Spawn(remains, from: this);
        }
        else
        {
            Pickup? pickup = Drop(_drops, Position);
            if (replacement is not null)
                Room.SpawnLater(replacement, pickup is null ? [] : [pickup], Room.Definition.PlayRules.SpentDropUpdates, from: this);
        }

        LetGoOfAll();
        OnDied();
        TellGroupOfDeath(sharedHealthSpent: SharesGroupHealth && Health.IsEmpty);
        if (Room.AnswersMoments)
            Room.Happens(RoomMoments.EnemyDied, Name, DataFile);
        if (Room.TellsLooks)
        {
            Room.Signal(Engine.Looks.LookSignals.EnemyDied, Position, DeathFacts(death, by));
            // The drop its remains leave is told as its own.
            if (LeftRemains is { } left)
                Room.Looks!.KeepRemainsOf(left, Room.Looks.SeenOf(this));
        }

        Room.Remove(this);
    }

    /// <summary>
    /// Its death as a look is told of it (#5311), in <paramref name="death"/>, struck by <paramref name="by"/>, as it is now: its
    /// body, its colours, the handle the room's looks know it by, whether it is frozen, the hit, and each picture it shows.
    /// </summary>
    /// <param name="death">The data file of the death's timeline; empty where it plays none.</param>
    /// <param name="by">The hit that emptied its health; null for a death nothing struck.</param>
    /// <returns>What a look is told of the death.</returns>
    protected virtual Engine.Looks.DeathFacts DeathFacts(string death, Hit? by)
    {
        Engine.Looks.KillingHit? hit = null;
        if (by is not null)
        {
            // Whoever caused it, where that is something with a place that is still there.
            PixelPosition? stood = by.Source is GodotObject gone && !IsInstanceValid(gone) ? null : (by.Source as ICollisionOwner)?.Position;
            hit = new Engine.Looks.KillingHit(by.Direction.X.ToNumber(), by.Direction.Y.ToNumber(), [.. by.Kinds.Select(kind => kind.Name)],
                stood?.X.ToNumber(), stood?.Y.ToNumber());
        }

        Engine.Looks.SeenEnemy seen = Room.Looks!.SeenOf(this);
        return new Engine.Looks.DeathFacts(OwnRect is { } own ? Engine.Looks.LookRect.Of(own) : null, DataFile, death, Engine.Looks.LookColour.OfShown(Visuals),
            seen, IsFrozen, hit, seen.Pictures);
    }

    /// <summary>What it left where it died, for what shows its death another way; none before it dies, or where its death leaves none.</summary>
    internal virtual Remains? LeftRemains { get; private set; }

    /// <summary>The sound of its death, by name, as its data gives it ("death", "sound"); empty when it has none.</summary>
    protected virtual string SoundOfDeath => _deathSound;

    /// <summary>The timeline of its death by <paramref name="hit"/>; of its death by nothing in particular when that is null.</summary>
    /// <param name="hit">The hit that emptied its health; null for none.</param>
    /// <returns>The timeline's data file; empty for a death that shows nothing.</returns>
    protected virtual string DeathEffectFor(Hit? hit)
    {
        if (hit is { } by)
        {
            foreach ((HitKind kind, string effect) in _deathEffectsByKind)
            {
                if (by.Carries(kind))
                    return effect;
            }
        }

        return _deathEffect;
    }

    /// <summary>
    /// Leaves an effect in the room at <paramref name="at"/>, by the data file of its timeline; standing where
    /// <paramref name="standing"/> says, or where what is launched and left lies.
    /// </summary>
    /// <param name="file">The timeline's data file, as "effects/dud_shot.json".</param>
    /// <param name="at">Where in the room it is left.</param>
    /// <param name="standing">Where it stands against the player; null for where what is launched and left lies.</param>
    /// <returns>The effect left.</returns>
    [ModName("leave_effect_standing")]
    protected virtual Effect LeaveEffect(string file, PixelPosition at, Standing? standing = null)
    {
        Effect effect = Effect.Of(FrameTimeline.Read(Room.Content, file), at, standing: standing);
        Room.Spawn(effect, from: this);
        return effect;
    }

    /// <summary>
    /// Takes the enemy out of its room at another's word, with no death: for a kind whose destroyed part deletes
    /// another enemy outright.
    /// </summary>
    public virtual void BeTakenOut() => Vanish();

    /// <summary>Takes the enemy out of its room with no death: no effect, no drop, and not recorded as gone.</summary>
    protected virtual void Vanish()
    {
        if (IsDead)
            return;
        IsDead = true;
        LetGoOfAll();
        Room.Remove(this);
    }

    /// <summary>Rolls a drop table and leaves what it gives at <paramref name="at"/>. Returns the pickup left, if any.</summary>
    /// <param name="table">The table rolled: its own (<see cref="Drops"/>), or another a kind scatters by.</param>
    /// <param name="at">Where in the room the pickup is left.</param>
    /// <returns>The pickup; none where the roll came to nothing or the room has no place for it.</returns>
    protected virtual Pickup? Drop(DropTable table, PixelPosition at)
    {
        return Pickups.Dropped(Room, table, at, this);
    }

    /// <summary>
    /// Rolls a drop table <paramref name="count"/> times, each drop left where one draw of the play's generator puts it
    /// in <paramref name="about"/>, laid from <paramref name="from"/>: a place is drawn, then that drop is rolled, and
    /// so on in turn.
    /// </summary>
    /// <param name="table">The chances of each pickup and of nothing.</param>
    /// <param name="count">How many times it is rolled.</param>
    /// <param name="about">Where about the middle each may lie.</param>
    /// <param name="from">The middle they are scattered from, in the room.</param>
    protected virtual void DropScattered(DropTable table, int count, Scatter about, PixelPosition from)
    {
        for (int drop = 0; drop < count; drop++)
            Drop(table, from + about.Place(Random.Draw()));
    }

    /// <summary>Called as the enemy is destroyed, before it leaves its room.</summary>
    protected virtual void OnDied()
    {
    }

    /// <summary>
    /// Called as an enemy that is replaced when killed dies, with the copy that will take its place, which has not
    /// yet entered the room. A kind something of which is not set afresh by its setup, and so is found by the next
    /// of its place as the last one left it, hands that on here.
    /// </summary>
    /// <param name="replacement">The copy that will take its place, of the same class as it, in no room yet.</param>
    protected virtual void OnReplacedBy(Enemy replacement)
    {
    }

    /// <summary>
    /// Whether its death counts it among the room's killed (<see cref="World.Room.EnemiesKilled"/>), which what opens
    /// on so many kills reads. Every enemy's does, but a kind whose death the game leaves out of that count.
    /// </summary>
    protected virtual bool CountsAmongKilled => true;

    /// <summary>
    /// Counts the enemy among the room's killed (<see cref="World.Room.EnemiesKilled"/>) as its death does, for one
    /// that is taken away without dying.
    /// </summary>
    protected virtual void CountAsKilled() => Room.CountKilled();
}
