using Engine.Input;
using Engine.Shared;

namespace Engine.Actors.Components;

/// <summary>
/// A hold something has on the player: taking them, keeping them at a place on the holder, counting their struggle
/// against it, draining them while it lasts, and letting them go.
/// </summary>
/// <remarks>
/// The holder takes the player (<see cref="Take"/>, <see cref="TakeAsTheyAre"/>), and while it holds keeps them where it
/// means to (<see cref="Keep"/>) and moves the hold on each update (<see cref="Step"/>): a struggle is counted where
/// the hold can be struggled out of, and the drain is taken where it drains. It is let go by its holder
/// (<see cref="LetGo"/>), by the struggle, and, for an enemy's (<see cref="Enemy.NewHold"/>), by the enemy's dying,
/// being frozen or leaving the room, so that no holder has to remember to. A player who is dying is not given back
/// control as they are let go; and one taken as they were is given it back only while they are still held, since
/// whatever has since taken them over gives it back itself.
/// </remarks>
public sealed class Hold
{
    private int _struggles;
    private int _held;
    private bool _asTheyAre;

    /// <summary>How many struggles break it; nothing for a hold that cannot be struggled out of.</summary>
    public int StrugglesToBreak { get; init; }

    /// <summary>The hit it saps the player with as it drains them; none for a hold that does not drain.</summary>
    public Hit? Drain { get; init; }

    /// <summary>How many updates pass from one drain to the next.</summary>
    public int DrainEvery { get; init; } = 1;

    /// <summary>The player it holds; null while it holds no one.</summary>
    public Player? Held { get; private set; }

    /// <summary>Whether it holds the player.</summary>
    public bool Holds => Held is not null;

    /// <summary>Raised as it lets go, however it came to.</summary>
    public event Action? LetGoOf;

    /// <summary>Takes hold of <paramref name="player"/>: they stay where they are put until let go, and are then at rest.</summary>
    public void Take(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.Hold();
        Begin(player);
    }

    /// <summary>
    /// Takes hold of <paramref name="player"/> as they are (<see cref="Player.HoldAsTheyAre"/>): what they were doing is
    /// kept beneath the hold, and they go on in it as they are let go.
    /// </summary>
    public void TakeAsTheyAre(Player player, bool shownStill)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.HoldAsTheyAre(shownStill);
        Begin(player);
        _asTheyAre = true;
    }

    /// <summary>Takes hold of <paramref name="player"/>, whom the holder has already put in the state it holds them in.</summary>
    public void TakeHeldAlready(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        Begin(player);
    }

    /// <summary>Puts whoever it holds at <paramref name="at"/>; nothing while it holds no one.</summary>
    public void Keep(PixelPosition at)
    {
        if (Held is { } player)
            player.Position = at;
    }

    /// <summary>
    /// Moves the hold on by one update: counts a struggle, where it can be struggled out of and one of the four ways
    /// is newly pressed in <paramref name="input"/>, and lets go once the struggles break it; and saps the player on
    /// every <see cref="DrainEvery"/>th update of the hold, where it drains. Returns whether it still holds.
    /// </summary>
    public bool Step(GameInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (Held is not { } player)
            return false;
        if (StrugglesToBreak > 0 && (input.WasPressed(GameAction.Left) || input.WasPressed(GameAction.Right)
            || input.WasPressed(GameAction.Up) || input.WasPressed(GameAction.Down)) && ++_struggles >= StrugglesToBreak)
        {
            LetGo();
            return false;
        }

        _held++;
        if (Drain is { } drain && _held % DrainEvery == 0)
            player.Sap(drain);
        return true;
    }

    /// <summary>
    /// Lets go of whoever it holds, giving them back control unless they are dying, or, taken as they were
    /// (<see cref="TakeAsTheyAre"/>), are no longer held; nothing while it holds no one.
    /// </summary>
    public void LetGo()
    {
        if (Held is not { } player)
            return;
        Held = null;
        if (_asTheyAre ? player.State is HeldState : !player.IsDying)
            player.Release();
        LetGoOf?.Invoke();
    }

    private void Begin(Player player)
    {
        if (Held is not null)
            throw new InvalidOperationException("A hold that holds the player cannot take them again.");
        (Held, _struggles, _held, _asTheyAre) = (player, 0, 0, false);
    }
}
