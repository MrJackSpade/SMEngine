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
    /// <summary>The tethers that tie the player now, in the order they tied them (<see cref="Components.Tether"/>).</summary>
    private readonly List<Tether> _tiedBy = [];

    /// <summary>How many tethers tie the player now.</summary>
    public virtual int TethersOnThem => _tiedBy.Count;

    /// <summary>Notes that <paramref name="tether"/> has tied the player.</summary>
    /// <param name="tether">The tether, which has just tied them.</param>
    internal virtual void NoteTiedBy(Tether tether) => _tiedBy.Add(tether);

    /// <summary>Notes that <paramref name="tether"/> ties the player no longer.</summary>
    /// <param name="tether">The tether, which has ended.</param>
    internal virtual void NoteUntiedBy(Tether tether) => _tiedBy.Remove(tether);

    /// <summary>
    /// The pixels the player's place is kept within by the tethers that tie them: what is within every one's limit,
    /// which is nothing where two leave nothing between them; null while none ties them.
    /// </summary>
    public virtual PixelRect? TetherLimit
    {
        get
        {
            if (_tiedBy.Count == 0)
                return null;
            PixelRect within = _tiedBy[0].Limit;
            for (int index = 1; index < _tiedBy.Count; index++)
            {
                PixelRect limit = _tiedBy[index].Limit;
                int left = Math.Max(within.Left, limit.Left), top = Math.Max(within.Top, limit.Top);
                within = new PixelRect(left, top, Math.Max(0, Math.Min(within.Right, limit.Right) - left), Math.Max(0, Math.Min(within.Bottom, limit.Bottom) - top));
            }

            return within;
        }
    }

    /// <summary>A move's options with what the player's tethers keep them within, for a move of their body.</summary>
    /// <param name="options">How the move meets terrain and solids.</param>
    /// <returns>The same options while nothing ties them; otherwise those kept within the tethers' limit.</returns>
    protected virtual MoveOptions Tied(MoveOptions options) => TetherLimit is { } limit ? options with { KeptWithin = limit } : options;

    /// <summary>The throw carrying the player, while a hit has thrown them; null otherwise.</summary>
    public virtual Throw? Thrown { get; private set; }

    /// <summary>
    /// Throws the player by a blast of their own at <paramref name="blast"/>, plainly: where their values give such a
    /// throw a length (<see cref="PlayerValues.OwnBlastThrowUpdates"/>) and nothing throws them already, they are
    /// knocked back away from it for that long, unhurt; one right over it is thrown the way behind them.
    /// </summary>
    /// <param name="blast">Where the blast is, in the room.</param>
    /// <returns>Whether a throw was asked for.</returns>
    public virtual bool BeThrownByOwnBlast(PixelPosition blast)
    {
        if (Values.OwnBlastThrowUpdates is not { } updates || updates <= 0 || Thrown is not null)
            return false;
        int away = Position.X.Whole - blast.X.Whole;
        Interrupt(KnockedBackState.Of(this, away > 0 ? Facing.Right : away < 0 ? Facing.Left : Facing.Opposite(), updates));
        return true;
    }

    /// <summary>The grip that holds the player until they break free or it lets them go; none when nothing grips them.</summary>
    public virtual Grip? Grip { get; private set; }

    /// <summary>Seizes the player in <paramref name="grip"/>: they are held (<see cref="SeizedIn"/>), once the game's player has been told (<see cref="OnSeized"/>).</summary>
    /// <param name="grip">The grip, which says how many struggles free them.</param>
    public virtual void Seize(Grip grip)
    {
        ArgumentNullException.ThrowIfNull(grip);
        Grip = grip;
        OnSeized(grip);
        ChangeState(SeizedIn(grip));
    }

    /// <summary>Called as a grip takes hold of the player, before they are put in the state they are held in.</summary>
    /// <param name="grip">The grip.</param>
    protected virtual void OnSeized(Grip grip)
    {
    }

    /// <summary>The state the player is held in by <paramref name="grip"/>: plainly one in which they can do nothing (<see cref="GrippedState"/>).</summary>
    /// <param name="grip">The grip that has taken hold of them.</param>
    /// <returns>The state.</returns>
    protected internal virtual PlayerState SeizedIn(Grip grip) => GrippedState.Of(this);

    /// <summary>What the player's struggles against a grip are counted on, where the game keeps that count itself; null for the grip's own.</summary>
    protected virtual IStruggleCount? StruggleCount => null;

    /// <summary>
    /// Lets the player go from <paramref name="grip"/>, by their struggle or by what held them: they stand, on the
    /// ground or not, aiming ahead, with no speed of their own across and at rest up and down, whatever they were
    /// doing in it. A dash's speed is left them. A grip that no longer holds them lets nothing go.
    /// </summary>
    /// <param name="grip">The grip that lets go or was broken.</param>
    public virtual void LetGoOf(Grip grip)
    {
        ArgumentNullException.ThrowIfNull(grip);
        if (!ReferenceEquals(Grip, grip))
            return;
        Grip = null;
        ChangeState(StandingState.Of(this));
        Aim = Aim.Forward;
        Velocity = Velocity.WithX(Pixels.Zero);
        Drift();
    }

    /// <summary>
    /// Frees the player from <paramref name="grip"/> and does nothing else: what lets them go so puts them in whatever it
    /// has them do itself, as a release that sets a pose of its own does. A grip that no longer holds them frees nothing.
    /// </summary>
    /// <param name="grip">The grip that lets go.</param>
    public virtual void EndGrip(Grip grip)
    {
        ArgumentNullException.ThrowIfNull(grip);
        if (ReferenceEquals(Grip, grip))
            Grip = null;
    }

    /// <summary>Tries the player's struggle against the grip that holds them, once they have moved on an update, whatever they do in it: free, they stand.</summary>
    protected virtual void StruggleInGrip()
    {
        if (Grip is { } grip && grip.Struggle(Input, StruggleCount))
            LetGoOf(grip);
    }

    /// <summary>
    /// What of a game's moves the player in place of the state they are in (<see cref="IMovesInStead"/>), while the game
    /// has it do so; null otherwise. A throw moves them ahead of it. Being put into a state from outside
    /// (<see cref="ChangeState"/>) ends it, as it ends a throw.
    /// </summary>
    public virtual IMovesInStead? MovedInsteadBy { get; set; }

    /// <summary>
    /// Begins a throw: from now it moves the player in place of the state they are in, and they rise by the medium's
    /// knockback speed. The state they are in and the game's player are told.
    /// </summary>
    /// <param name="thrown">The throw, its way and its time set.</param>
    internal virtual void BeThrown(Throw thrown)
    {
        ArgumentNullException.ThrowIfNull(thrown);
        Thrown = thrown;
        Rise(Medium.KnockbackUpSpeed);
        State.OnThrown(this);
        OnThrown();
    }

    /// <summary>Ends the throw carrying the player, if one is.</summary>
    public virtual void EndThrow() => Thrown = null;

    /// <summary>
    /// Whether the throw that carried the player ran out of time on this update: it moved them, and is over. A game
    /// whose player takes up something on that very update that a knockback's end bears on asks it here.
    /// </summary>
    public virtual bool ThrowRanOut { get; private set; }

    /// <summary>
    /// Ends the throw carrying the player because its time is up, which gives their input back to their state
    /// (<see cref="UnlockInputToState"/>).
    /// </summary>
    internal virtual void EndThrowRunOut()
    {
        (Thrown, ThrowRanOut) = (null, true);
        UnlockInputToState();
    }

    /// <summary>Lets a throw that was carrying the player go on carrying them, as it stands, into the state they have just been put in.</summary>
    /// <param name="thrown">The throw, with the time it has left; nothing is told of it and the rise it gave is left alone.</param>
    internal virtual void GoOnThrown(Throw thrown) => Thrown = thrown;

    /// <summary>Called as a throw takes the player. A game whose player does something of its own as a knockback begins does it here.</summary>
    protected virtual void OnThrown()
    {
    }

    /// <summary>Knocks the player back, away from <paramref name="from"/>, once they have next moved.</summary>
    /// <param name="from">The side what struck them is on.</param>
    public virtual void KnockBack(Facing from) => Interrupt(KnockedBackState.Of(this, from.Opposite()));

    /// <summary>
    /// Knocks the player back, away from <paramref name="from"/>, for <paramref name="updates"/> updates, once they have
    /// next moved. A throw already carrying them is renewed with this one's way and time at once, whatever they are
    /// doing: a knockback asked for outright renews the one under way. Its time is counted as a
    /// fresh one's is, from after their next movement: that movement is a carry of the renewed throw, so the throw is
    /// given an update more for it. A knockback the player still carries with no throw is renewed as the game says
    /// (<see cref="RenewsKnockbackCarried"/>), and none is begun.
    /// </summary>
    /// <param name="from">The side what struck them is on.</param>
    /// <param name="updates">How long the throw lasts, in place of what knockbacks usually last.</param>
    [ModName("knock_back_for")]
    public virtual void KnockBack(Facing from, int updates)
    {
        if (Thrown is { } under)
            under.Renew(from.Opposite(), updates + 1);
        else if (!RenewsKnockbackCarried(updates))
            Interrupt(KnockedBackState.Of(this, from.Opposite(), updates));
    }

    /// <summary>
    /// Renews, for <paramref name="updates"/> updates, a knockback the player is still in though no throw carries them,
    /// one whose movement went back to their pose before its time ran out, and says whether there was one. A
    /// knockback asked for meanwhile begins none of its own.
    /// </summary>
    /// <param name="updates">How long the knockback lasts from now.</param>
    /// <returns>Whether there was one, and it was renewed.</returns>
    /// <remarks>Plainly there is none: a knockback's movement is always its throw's.</remarks>
    protected virtual bool RenewsKnockbackCarried(int updates) => false;

    /// <summary>
    /// Whether a knockback is waiting to begin (<see cref="KnockBack(Facing)"/>): what a game's player would ask of
    /// their own on the same update, a knockback outranks, as bombs may not throw the player as one begins.
    /// </summary>
    public virtual bool KnockbackWaits => _interruption is KnockedBackState;

    /// <summary>
    /// Cuts a knockback short: one still waiting to begin is called off, and a throw carrying the player is left no
    /// more than <paramref name="updates"/> of their movements still to come.
    /// </summary>
    /// <param name="updates">The most movements the throw may still make; one with fewer left keeps those.</param>
    public virtual void EndKnockbackWithin(int updates)
    {
        if (_interruption is KnockedBackState)
            _interruption = null;
        Thrown?.EndWithin(updates);
    }

    /// <summary>The state a runner is in once a wall has stopped them, which the game names.</summary>
    /// <returns>The state.</returns>
    /// <remarks>Plainly standing.</remarks>
    protected internal virtual PlayerState StoppedByWall() => StandingState.Of(this);

    /// <summary>
    /// Whether the player moved through the latest update as one who has run into a wall: the game says, by the state
    /// it has for it. What is used by being run against asks this.
    /// </summary>
    /// <remarks>Plainly one who moved as a runner.</remarks>
    public virtual bool MovedAgainstWall => MovedAs is RunningState;

    /// <summary>The holds that have the player now, in the order they took them (<see cref="Components.Hold"/>).</summary>
    private readonly List<Hold> _heldBy = [];

    /// <summary>How many holds have the player now.</summary>
    public virtual int HoldsOnThem => _heldBy.Count;

    /// <summary>
    /// Whether the player is held only by holds that lock them out of their controls (<see cref="Hold.OnlyLocksOut"/>):
    /// a hurt knocks them back as though nothing held them.
    /// </summary>
    public virtual bool IsOnlyLockedOut => State is HeldState && _heldBy.Count > 0 && _heldBy.TrueForAll(hold => hold.OnlyLocksOut);

    /// <summary>Notes that <paramref name="hold"/> has taken the player.</summary>
    /// <param name="hold">The hold, which has just begun.</param>
    internal virtual void NoteHeldBy(Hold hold) => _heldBy.Add(hold);

    /// <summary>Notes that <paramref name="hold"/> has let the player go. Returns whether another hold still has them.</summary>
    /// <param name="hold">The hold, which holds them no longer.</param>
    /// <returns>True while a hold other than that one has them.</returns>
    internal virtual bool NoteLetGoBy(Hold hold)
    {
        _heldBy.Remove(hold);
        return _heldBy.Count > 0;
    }

    /// <summary>
    /// Whether the player's struggles count against <paramref name="hold"/> now: it is the first of the holds on them
    /// that can be struggled out of. They struggle against one hold at a time.
    /// </summary>
    /// <param name="hold">One of the holds on them.</param>
    /// <returns>True for the hold their struggles are counted by.</returns>
    internal virtual bool StrugglesAgainst(Hold hold)
    {
        foreach (Hold held in _heldBy)
        {
            if (held.StrugglesToBreak > 0)
                return ReferenceEquals(held, hold);
        }

        return false;
    }

    /// <summary>Has every hold on the player let them go, as the room they were taken in is left.</summary>
    protected internal virtual void BeLetGoByAll()
    {
        foreach (Hold hold in _heldBy.ToArray())
            hold.LetGo();
        foreach (Tether tether in _tiedBy.ToArray())
            tether.End();
    }

    /// <summary>
    /// Takes hold of the player as they are: what they were doing is kept beneath the hold, neither left nor played,
    /// with the speed they had, and letting go (<see cref="Release"/>) has them go on in it as though nothing had
    /// happened. A player already held stays held as they are.
    /// </summary>
    /// <param name="shownStill">Whether they are shown still while held (<see cref="HeldState.ShownStill"/>).</param>
    public virtual void HoldAsTheyAre(bool shownStill)
    {
        if (State is HeldState)
            return;
        _interruption = null;
        States.Cover(HeldState.Of(this, State, keepsSpeed: true, shownStill));
    }

    /// <summary>
    /// Puts the player in <paramref name="over"/> on top of what they are doing, which is kept as it is beneath it,
    /// neither left nor played, as a hold that keeps them as they are does (<see cref="HoldAsTheyAre"/>): for a state
    /// of a game's that stops the player where they are and has them go on from there. <see cref="Release"/> takes it
    /// away again. A player whose state already keeps another beneath it is simply put in the state given.
    /// </summary>
    /// <param name="over">The covering state; laid over what they do, it is entered with no form fitted for it.</param>
    public virtual void CoverWith(PlayerState over)
    {
        ArgumentNullException.ThrowIfNull(over);
        if (States.Covers)
        {
            ChangeState(over);
            return;
        }

        _interruption = null;
        States.Cover(over);
    }
}
