using Engine.Input;

namespace Engine.Actors;

/// <summary>What a grip's struggles are counted on, where a game keeps the count somewhere of its own.</summary>
public interface IStruggleCount
{
    /// <summary>Counts one struggle.</summary>
    void CountStruggle();

    /// <summary>Whether the struggles counted have reached <paramref name="target"/>.</summary>
    /// <param name="target">How many struggles free the one held.</param>
    bool StrugglesReach(int target);
}

/// <summary>
/// A grip on the player that they can struggle out of. It holds them whatever they are doing in it, until they break
/// free or what holds them lets go. A struggle is a press of the pad's ways that differs from the last one counted;
/// they are free once the struggles reach what frees them, as they are tested on a struggle counted.
/// </summary>
/// <param name="strugglesToEscape">How many struggles free them.</param>
public sealed class Grip(int strugglesToEscape)
{
    /// <summary>The ways pressed at the last struggle counted.</summary>
    private int _lastWays;

    /// <summary>The struggles counted, where no count of a game's is given to count them on.</summary>
    private int _struggles;

    /// <summary>Whether the one held has struggled free of it, which whatever held them sees as it next carries them.</summary>
    public bool IsBroken { get; private set; }

    /// <summary>
    /// Counts what <paramref name="input"/> presses of the pad's ways as a struggle, after the player's movement on an
    /// update, and says whether they break free on it.
    /// </summary>
    /// <param name="input">What is pressed on this update; the ways alone are looked at.</param>
    /// <param name="count">A count of the game's that the struggles are counted on; null for the grip's own, from none.</param>
    public bool Struggle(GameInput input, IStruggleCount? count = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        int ways = (input.WasPressed(GameAction.Left) ? 1 : 0) | (input.WasPressed(GameAction.Right) ? 2 : 0) |
            (input.WasPressed(GameAction.Up) ? 4 : 0) | (input.WasPressed(GameAction.Down) ? 8 : 0);
        if (ways == 0 || ways == _lastWays)
            return false;
        _lastWays = ways;
        bool reached;
        if (count is null)
        {
            _struggles++;
            reached = _struggles >= strugglesToEscape;
        }
        else
        {
            count.CountStruggle();
            reached = count.StrugglesReach(strugglesToEscape);
        }

        if (!reached)
            return false;
        IsBroken = true;
        return true;
    }
}
