using Godot;

namespace Engine.Actors;

/// <content>
/// The link between enemies that belong together: a group, by its name, which the room's placements share or the
/// enemy that makes another gives it. Through it a member finds the others still alive, and each member says what it
/// shares with them: their end, their being frozen, one pool of health, or waiting until all are ready.
/// </content>
public abstract partial class Enemy
{
    /// <summary>What a member of a group does when another member of it is destroyed.</summary>
    public enum GroupEnd
    {
        /// <summary>It goes on.</summary>
        GoesOn,

        /// <summary>It is taken out of the room with no death: no effect and no drop.</summary>
        Vanishes,

        /// <summary>It is destroyed too, with its own death and drop.</summary>
        Dies,
    }

    /// <summary>The group it belongs to, by its name, which the others of the group in its room share; empty for none.</summary>
    [Export]
    public virtual string Group { get; set; } = "";

    /// <summary>What it does when another member of its group is destroyed.</summary>
    [Export]
    public virtual GroupEnd WhenGroupMemberDies { get; set; } = GroupEnd.GoesOn;

    /// <summary>Whether it is put in a status, as frozen, when another member of its group is, for as long.</summary>
    [Export]
    public virtual bool TakesGroupStatus { get; set; }

    /// <summary>
    /// Whether its health is one pool with the other members' that say so: a hit that takes health from one takes it
    /// from each, and when the one struck is destroyed by it they are destroyed too.
    /// </summary>
    [Export]
    public virtual bool SharesGroupHealth { get; set; }

    /// <summary>
    /// Whether it is ready for what its group waits to do together: it says so itself, and
    /// <see cref="GroupIsReady"/> answers for them all.
    /// </summary>
    public virtual bool IsReadyForGroup { get; protected set; }

    /// <summary>
    /// The other members of its group that are in its room and alive, in the order they take their turns; none for an
    /// enemy in no group.
    /// </summary>
    protected virtual IEnumerable<Enemy> GroupMembers => Room.EnemiesInGroup(Group).Where(other => other != this);

    /// <summary>Whether it and every other live member of its group are ready (<see cref="IsReadyForGroup"/>).</summary>
    protected virtual bool GroupIsReady => IsReadyForGroup && GroupMembers.All(member => member.IsReadyForGroup);

    /// <summary>Whether it is being given a status by its group now, so that it does not give the status back to the group in its turn.</summary>
    private bool _takingGroupStatus;

    /// <summary>Its destruction, told to its group: each member does what it says it does then.</summary>
    /// <param name="sharedHealthSpent">Whether it died because the health it shares with its group ran out, which the others that share it die of too.</param>
    protected virtual void TellGroupOfDeath(bool sharedHealthSpent)
    {
        foreach (Enemy member in GroupMembers.ToList())
        {
            if (member.IsDead)
                continue;
            if (member.WhenGroupMemberDies == GroupEnd.Dies || (sharedHealthSpent && member.SharesGroupHealth))
                member.Die();
            else if (member.WhenGroupMemberDies == GroupEnd.Vanishes)
                member.Vanish();
        }
    }

    /// <summary>A status it was put in, given to the members of its group that take the group's.</summary>
    /// <param name="status">The status's name, as "frozen".</param>
    /// <param name="updates">How many updates the status lasts.</param>
    protected virtual void GiveGroupStatus(string status, int updates)
    {
        if (_takingGroupStatus)
            return;
        foreach (Enemy member in GroupMembers.Where(member => member.TakesGroupStatus).ToList())
        {
            member._takingGroupStatus = true;
            member.BeginStatus(status, updates);
            member._takingGroupStatus = false;
        }
    }

    /// <summary>Health a hit took from it, taken from the pool it shares.</summary>
    /// <param name="damage">How much energy the hit took from it.</param>
    protected virtual void TakeFromGroupHealth(int damage)
    {
        if (!SharesGroupHealth)
            return;
        foreach (Enemy member in GroupMembers.Where(member => member.SharesGroupHealth))
            member.Health.Take(damage);
    }
}
