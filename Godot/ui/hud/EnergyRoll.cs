namespace Engine.Ui;

/// <summary>
/// The roll of the player's energy from one value to the next, as a counter's wheels turn, by the updates the HUD is
/// shown for, whatever the display's speed. A change of a few points or more rolls; a smaller one, as heat's steady
/// drain, shows at once, or during a roll turns it without starting it over, since rolling all the while the figures
/// would never read. A new change during a roll carries on from where the roll is.
/// </summary>
internal sealed class EnergyRoll
{
    /// <summary>The least change that rolls; and how many updates a roll takes, at least and at most.</summary>
    private const int From = 3, Least = 6, Most = 26;

    /// <summary>How many updates a roll takes for each point of the change.</summary>
    private const double PerPoint = 1.3;

    private double _from;
    private int? _to;
    private long _start;
    private int _lasts;

    /// <summary>The value shown on update <paramref name="now"/> with the player's energy at <paramref name="energy"/>:
    /// a whole one at rest, and between two while it rolls. The first shows at once.</summary>
    public double Step(int energy, long now)
    {
        if (_to is not { } to)
        {
            _to = energy;
        }
        else if (energy != to)
        {
            if (Math.Abs(energy - to) >= From)
            {
                double shown = At(to, now);
                // To the nearest update, one just between two to the even one.
                (_from, _start, _lasts) = (shown, now, (int)Math.Clamp(Math.Round(Math.Abs(energy - Math.Truncate(shown)) * PerPoint), Least, Most));
            }

            _to = energy;
        }

        return At(energy, now);
    }

    private double At(int to, long now)
    {
        long gone = now - _start;
        if (gone >= _lasts)
            return to;
        double come = gone / (double)_lasts;
        return _from + (to - _from) * come * come * (3 - 2 * come);
    }
}
