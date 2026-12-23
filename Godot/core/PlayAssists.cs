using Engine.Actors;

namespace Engine.Core;

/// <summary>
/// What makes a game easier to try, for whoever tests it: a player who cannot run out of energy, and ammunition that
/// never runs out. A game's own assists are built on it: they say when each holds, and add what is theirs.
/// </summary>
/// <param name="ammunition">The amounts of the player's inventory that are ammunition, kept from running out.</param>
public abstract class PlayAssists(IReadOnlyList<string> ammunition) : ISessionService
{
    /// <summary>The kinds of ammunition lent one more for the update under way, each to be taken back as it ends.</summary>
    private readonly List<string> _lent = [];

    /// <summary>Whether ammunition is kept from running out in the update under way, from its beginning to its end.</summary>
    private bool _lending;

    /// <summary>Whether energy that would be gone is left at one, in the game played now.</summary>
    /// <param name="session">The session played.</param>
    protected abstract bool KeepsEnergy(GameSession session);

    /// <summary>Whether each kind of ammunition the player can hold any of never stays at none, in the game played now.</summary>
    /// <param name="session">The session played.</param>
    protected abstract bool KeepsAmmo(GameSession session);

    /// <summary>
    /// As the player's update begins, keeps their ammunition from being found at none within it: a kind they can hold
    /// that stands at none is put at one, and a kind at one is lent a second, so that firing the last does not put the
    /// item away. What was lent is taken back as the update ends (<see cref="TakeAmmoBack"/>).
    /// </summary>
    /// <param name="session">The session whose player's ammunition is kept from running out.</param>
    public void LendAmmo(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        // Whatever an update that did not end as usual left lent is taken back first.
        TakeAmmoBack(session);
        _lending = KeepsAmmo(session);
        if (!_lending)
            return;
        Inventory inventory = session.Player.Inventory;
        foreach (string ammo in ammunition)
        {
            if (inventory.Capacity(ammo) == 0)
                continue;
            if (inventory.Amount(ammo) == 0)
            {
                inventory.Restore(ammo, 1);
            }
            else if (inventory.Amount(ammo) == 1)
            {
                inventory.Restore(ammo, 2);
                _lent.Add(ammo);
            }
        }
    }

    /// <summary>As the player's update ends, takes back what was lent as it began, and leaves no kind they can hold at none.</summary>
    /// <param name="session">The session whose player was lent it.</param>
    public void TakeAmmoBack(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!_lending)
            return;
        _lending = false;
        Inventory inventory = session.Player.Inventory;
        foreach (string ammo in _lent)
            inventory.Lose(ammo, 1);
        _lent.Clear();
        foreach (string ammo in ammunition)
        {
            if (inventory.Capacity(ammo) > 0 && inventory.Amount(ammo) == 0)
                inventory.Restore(ammo, 1);
        }
    }

    /// <summary>What is asked for lasts the program: nothing of it begins again with a game.</summary>
    public virtual void BeginAgain()
    {
    }

    /// <summary>
    /// Where energy is kept, energy that the update has taken to nothing is left at one, before it is asked whether
    /// the player is saved or dies.
    /// </summary>
    /// <param name="session">The session played, whose player's energy is looked at.</param>
    public virtual void Step(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!KeepsEnergy(session))
            return;
        Player player = session.Player;
        if (!player.IsDying && player.Inventory.Amount(Inventory.Energy) == 0)
            player.Inventory.Restore(Inventory.Energy, 1);
    }
}
