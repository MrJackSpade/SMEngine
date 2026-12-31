using Engine.Input;

namespace Engine.Core;

/// <summary>
/// Which of the buttons held on a screen count as repeating: those held, and not newly pressed, once what is held so
/// has stayed the same for more updates than a delay, on the update they come to repeat and not after, unless they
/// were repeating already as what was held last came to repeat. It is the game's and not one screen's: what was held,
/// and what was repeating, when the screen was last left is still what it remembers when it is next brought up, and
/// it starts afresh only when the game does.
/// </summary>
public class HeldButtons : ISessionService
{
    /// <summary>What was held, and not newly pressed, on the last update taken.</summary>
    private HashSet<GameAction> _heldBefore = [];

    /// <summary>What is held so as to repeat now; none while the delay runs.</summary>
    private HashSet<GameAction> _held = [];

    /// <summary>What was held so as to repeat when that last came to be.</summary>
    private HashSet<GameAction> _heldOnce = [];

    /// <summary>What <see cref="Repeating"/> gives.</summary>
    private HashSet<GameAction> _repeating = [];

    /// <summary>How many more updates what is held has to stay the same before it repeats.</summary>
    private int _wait;

    /// <summary>The buttons that come to repeat on this update; none until the delay has passed, and none after.</summary>
    public IReadOnlySet<GameAction> Repeating => _repeating;

    /// <summary>Takes one update's input and works out what repeats on it.</summary>
    /// <param name="input">The update's input.</param>
    /// <param name="delay">How many updates the held buttons wait through unchanged; they repeat from the next.</param>
    public void Take(GameInput input, int delay)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfNegative(delay);
        HashSet<GameAction> held = [.. input.Held.Where(action => !input.WasPressed(action))];
        if (!held.SetEquals(_heldBefore))
        {
            (_wait, _held) = (delay, []);
        }
        else if (--_wait >= 0)
        {
            _held = [];
        }
        else
        {
            (_wait, _heldOnce, _held) = (0, _held, held);
        }

        _heldBefore = held;
        _repeating = [.. _held.Where(action => !_heldOnce.Contains(action))];
    }

    /// <inheritdoc/>
    public void BeginAgain() => (_heldBefore, _held, _heldOnce, _repeating, _wait) = ([], [], [], [], 0);
}
