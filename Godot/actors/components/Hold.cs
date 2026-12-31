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
/// being frozen or leaving the room, so that no holder has to remember to; and every hold is let go as the player
/// leaves the room it took them in. Several may hold the player at once: they struggle against one at a time, the
/// first that took them and can be struggled out of, so that the struggles needed are those of all together, and
/// they are given back control as the last lets go. Each keeps them where it means to, and the last to do so on an
/// update has them there. A player who is dying is not given back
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

    /// <summary>
    /// The actions a new press of any of which is a struggle against it; none for the four ways, left, right, up and
    /// down. One update counts one struggle, however many of them are pressed in it.
    /// </summary>
    public IReadOnlyList<GameAction>? StruggleActions { get; init; }

    /// <summary>The hit it saps the player with as it drains them; none for a hold that does not drain.</summary>
    public Hit? Drain { get; init; }

    /// <summary>
    /// Whether it only locks the player out of their controls, as the cartridge's Yapping Maw turns her input off
    /// ($A8:A7B6) and leaves the rest of her to run: their input is locked from their state as it takes them
    /// (<see cref="Player.LockInputFromState"/>), and given back as it lets go ($A8:A6A3); a hurt while only such holds
    /// have them knocks them back out of being held (<see cref="Player.IsOnlyLockedOut"/>), their input still locked
    /// until the knockback's throw runs out, and the holder goes on keeping them where it means to until it lets go.
    /// </summary>
    public bool OnlyLocksOut { get; init; }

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
            player.BeMovedTo(at);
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
        if (StrugglesToBreak > 0 && player.StrugglesAgainst(this) && IsStruggle(input) && ++_struggles >= StrugglesToBreak)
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

        // One whom another hold still has stays held: the last hold to let go gives them back control, only while they
        // are still held, since whatever has since taken them over, as a knockback out of a hold that only locks them
        // out, gives it back itself.
        bool stillHeld = player.NoteLetGoBy(this);
        if (!stillHeld && OnlyLocksOut)
            player.UnlockInputToState();
        if (!stillHeld && player.State is HeldState && (_asTheyAre || !player.IsDying))
            player.Release();
        LetGoOf?.Invoke();
    }

    /// <summary>Whether <paramref name="input"/> holds a new press that is a struggle against it (<see cref="StruggleActions"/>).</summary>
    private bool IsStruggle(GameInput input)
    {
        if (StruggleActions is not { } actions)
            return input.WasPressed(GameAction.Left) || input.WasPressed(GameAction.Right) || input.WasPressed(GameAction.Up) || input.WasPressed(GameAction.Down);
        foreach (GameAction action in actions)
        {
            if (input.WasPressed(action))
                return true;
        }

        return false;
    }

    private void Begin(Player player)
    {
        if (Held is not null)
            throw new InvalidOperationException("A hold that holds the player cannot take them again.");
        (Held, _struggles, _held, _asTheyAre) = (player, 0, 0, false);
        player.NoteHeldBy(this);
        if (OnlyLocksOut)
            player.LockInputFromState();
    }
}
