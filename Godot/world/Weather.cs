using System.Diagnostics;

namespace Engine.World;

/// <summary>
/// Whether it rains out of doors, for show alone (#4331): decided at random as the session begins and again
/// every <see cref="Lasts"/> of real time, by the clock and not by the game's updates, for as long as the game runs.
/// How long a spell lasts and how likely each is to be rain are the game's to say
/// (<see cref="Core.GameDefinition.WeatherSpellMinutes"/>, <see cref="Core.GameDefinition.ChanceOfRain"/>).
/// It draws from a generator of its own, never the game's random number, and nothing of play reads it: a room's rain
/// asks it whether to fall, where the room does not say it always falls or never does. The session holds it, so it
/// outlasts the rooms that ask it.
/// </summary>
public sealed class Weather
{
    /// <summary>The weather whose spells last <paramref name="lasts"/> each, each one rain with the chance <paramref name="chanceOfRain"/>, from none (0) to always (1).</summary>
    public Weather(TimeSpan lasts, float chanceOfRain)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lasts, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegative(chanceOfRain);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(chanceOfRain, 1f);
        Lasts = lasts;
        _chanceOfRain = chanceOfRain;
    }

    /// <summary>How long, in real time, each spell of weather lasts before it is decided again.</summary>
    public TimeSpan Lasts { get; }

    private readonly float _chanceOfRain;

    /// <summary>What each spell is decided by, apart from the game's own chance and different each time the game runs.</summary>
    private readonly Random _chance = new();

    /// <summary>How long the session has gone on, in real time, which says how many spells have passed.</summary>
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>How many spells have been decided: the one in force is the last.</summary>
    private long _spells;

    /// <summary>Whether it rains in the spell last decided, which may be out of date until <see cref="Raining"/> is asked.</summary>
    private bool _raining;

    /// <summary>Whether it rains now.</summary>
    public bool Raining
    {
        get
        {
            long spell = _clock.Elapsed.Ticks / Lasts.Ticks + 1;
            while (_spells < spell)
            {
                _raining = _chance.NextSingle() < _chanceOfRain;
                _spells++;
            }

            return _raining;
        }
    }
}
