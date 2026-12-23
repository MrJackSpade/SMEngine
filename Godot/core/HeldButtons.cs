using Engine.Input;

namespace Engine.Core;

/// <summary>
/// Which of the buttons held on a screen count as repeating: those held, and not newly pressed, once what is held so
/// has stayed the same for more updates than a delay, and on every update after until it changes. It is the game's
/// and not one screen's: what was held when the screen was last left is still what it remembers when it is next
/// brought up, and it starts afresh only when the game does.
/// </summary>
/// <param name="actions">The buttons it goes by.</param>
public class HeldButtons(IEnumerable<GameAction> actions) : ISessionService
{
    /// <summary>The buttons it goes by.</summary>
    private readonly GameAction[] _actions = [.. actions];

    /// <summary>What was held, and not newly pressed, on the last update taken.</summary>
    private HashSet<GameAction> _heldBefore = [];

    /// <summary>What <see cref="Repeating"/> gives.</summary>
    private HashSet<GameAction> _repeating = [];

    /// <summary>How many updates what is held has still to stay the same before it repeats, 0 while it does; null just after it has changed.</summary>
    private int? _wait;

    /// <summary>The buttons that repeat on this update; none until the delay has passed.</summary>
    public IReadOnlySet<GameAction> Repeating => _repeating;

    /// <summary>Takes one update's input and works out what repeats on it.</summary>
    /// <param name="input">The update's input.</param>
    /// <param name="delay">How many updates the held buttons wait through unchanged; they repeat from the next.</param>
    public void Take(GameInput input, int delay)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfNegative(delay);
        HashSet<GameAction> held = [.. _actions.Where(action => input.IsHeld(action) && !input.WasPressed(action))];
        bool unchanged = held.SetEquals(_heldBefore);
        _heldBefore = held;
        if (!unchanged)
            _wait = null;
        else if ((_wait ??= delay + 1) > 0)
            _wait--;
        _repeating = _wait == 0 ? held : [];
    }

    /// <inheritdoc/>
    public void BeginAgain() => (_heldBefore, _repeating, _wait) = ([], [], null);
}
