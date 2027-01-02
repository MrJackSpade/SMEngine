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
    /// <summary>
    /// Tells the room's looks that it was frozen or thawed, where that is what <paramref name="wasFrozen"/> says has just
    /// happened and it lives on, and any look is told what happens.
    /// </summary>
    /// <param name="wasFrozen">Whether it was frozen before the status it is in now began, or the last one ended.</param>
    protected virtual void TellFreeze(bool wasFrozen)
    {
        if (IsFrozen != wasFrozen && !IsDead && Room.TellsLooks)
            Room.Signal(IsFrozen ? Engine.Looks.LookSignals.EnemyFrozen : Engine.Looks.LookSignals.EnemyThawed, Position, LookFacts);
    }

    /// <summary>
    /// Whether the enemy is solid when it is not frozen, as a platform is: one that is not blocks only while frozen.
    /// </summary>
    public virtual bool IsSolidWhenNotFrozen => _solidWhenNotFrozen;

    /// <summary>
    /// Runs a freeze's time out: the enemy is let go of it on its next turn, as a freeze whose time has run out is.
    /// An enemy that is not frozen is left as it is.
    /// </summary>
    public virtual void Thaw()
    {
        if (IsFrozen)
            (_condition?.Current as Affected)?.RunOut();
    }

    /// <summary>
    /// Puts the enemy in a status for a number of updates. Frozen, it stops and blocks and carries: by its solid
    /// collider, or, having none, by one the shape of its body.
    /// </summary>
    /// <param name="status">The status, by its name, as "frozen".</param>
    /// <param name="updates">For how many updates, sixty to a second.</param>
    public virtual void BeginStatus(string status, int updates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        bool wasFrozen = IsFrozen;
        _condition ??= new StateMachine<Enemy>(this, new Unaffected());
        _condition.ChangeTo(new Affected(status, Countdown.Of(updates)));
        if (IsFrozen && Solid is not null)
            Solid.Enabled = true;
        if (IsFrozen && Solid is null && OwnSize is { } own)
        {
            if (_frozenSolid is null)
            {
                _frozenSolid = new Collider { Name = "FrozenSolid", Role = ColliderRole.Solid };
                AddChild(_frozenSolid);
                // It is met where the enemy is among the room's, not after every enemy frozen before it: the cartridge
                // asks its enemies in their order whether one stops a move of Samus's ($A0:A9CA).
                Room.Collision.RegisterWithOwner(_frozenSolid);
            }

            _frozenSolid.Rect = own.Rect;
        }
        else if (!IsFrozen)
        {
            DropFrozenSolid();
        }
        if (IsFrozen != wasFrozen || !wasFrozen)
            Sound(_statusSounds.GetValueOrDefault(status, ""));
        if (IsFrozen)
            LetGoOfAll();
        TellFreeze(wasFrozen);
        OnStatusBegan(status);
        GiveGroupStatus(status, updates);
    }

    /// <summary>Called as the enemy is put in a status.</summary>
    /// <param name="status">The status, by its name.</param>
    protected virtual void OnStatusBegan(string status)
    {
    }

    /// <summary>Called as a status the enemy was in ends.</summary>
    /// <param name="status">The status, by its name.</param>
    protected virtual void OnStatusEnded(string status)
    {
    }

    /// <summary>
    /// Takes away the solid the engine made for the enemy's freeze, if it has one. Its freeze goes on: an enemy that no
    /// longer meets the player while it stands frozen, as one that has hidden, gives up the solid it stood as.
    /// </summary>
    protected virtual void DropFrozenSolid()
    {
        if (_frozenSolid is null)
            return;
        Room.Collision.Unregister(_frozenSolid);
        RemoveChild(_frozenSolid);
        _frozenSolid.QueueFree();
        _frozenSolid = null;
    }

    /// <summary>
    /// Called in its behaviour's place on each turn that begins with it frozen and no hurt holding it, as
    /// <see cref="WhileHurt"/> is on a turn a hurt holds it: what of the enemy goes on while its body stands frozen.
    /// The turn that finds the freeze's time run out is one of them: the freeze has ended by the time this is called
    /// on it (<see cref="IsFrozen"/> is false), and its behaviour comes back on the turn after. Nothing, unless the
    /// enemy says otherwise.
    /// </summary>
    protected virtual void WhileFrozen()
    {
    }

    /// <summary>Ends its being frozen at once, as the freeze's time running out does. Nothing for an enemy that is not frozen.</summary>
    protected virtual void EndFreeze()
    {
        if (IsFrozen)
            EndStatus();
    }

    /// <summary>
    /// Whether a freeze holds the enemy's body: it is frozen with time of its freeze left. While it does the enemy
    /// blocks and is carried on, and touches no one; once the time has run out it stands still until the freeze ends
    /// on its next turn, but is no block and touches again.
    /// </summary>
    protected virtual bool FreezeHolds => IsFrozen && StatusLeft.IsRunning;

    /// <summary>Lets go of the solid a freeze gave the enemy's body: its own solid goes back to how it is when not frozen.</summary>
    protected virtual void LetGoOfFrozenBody()
    {
        if (Solid is not null)
            Solid.Enabled = _solidWhenNotFrozen;
        DropFrozenSolid();
    }

    /// <summary>Ends the enemy's status.</summary>
    protected virtual void EndStatus()
    {
        bool wasFrozen = IsFrozen;
        if (wasFrozen)
            LetGoOfFrozenBody();
        else
            DropFrozenSolid();
        string ended = Status;
        _condition?.ChangeTo(new Unaffected());
        TellFreeze(wasFrozen);
        OnStatusEnded(ended);
    }

    /// <summary>Whether the enemy's solid collider is on when it is not frozen.</summary>
    private bool _solidWhenNotFrozen;
}
