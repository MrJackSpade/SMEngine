namespace Engine.Shared;

/// <summary>Stepping among a few choices kept in a row, round again past either end: a setting's, a menu's, a scheme's.</summary>
public static class Choices
{
    /// <summary>The place <paramref name="by"/> steps on from <paramref name="at"/> among <paramref name="count"/>, round again past either end; fewer than none steps back.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There are none to step among.</exception>
    public static int SteppedAt(int at, int by, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return (((at + by) % count) + count) % count;
    }

    /// <summary>
    /// The choice of <paramref name="choices"/> <paramref name="by"/> steps on from <paramref name="now"/>, round again past
    /// either end. One that is none of them is counted as standing before the first.
    /// </summary>
    public static T Stepped<T>(T now, IReadOnlyList<T> choices, int by)
    {
        ArgumentNullException.ThrowIfNull(choices);
        int at = -1;
        for (int each = 0; each < choices.Count && at < 0; each++)
        {
            if (EqualityComparer<T>.Default.Equals(choices[each], now))
                at = each;
        }

        return choices[SteppedAt(at, by, choices.Count)];
    }

    /// <summary><paramref name="value"/>, which must be one of <paramref name="choices"/>.</summary>
    /// <param name="value">What the setting is set to.</param>
    /// <param name="choices">Every value it may have.</param>
    /// <param name="setting">The setting's name, for the error.</param>
    /// <exception cref="InvalidDataException">It is none of them.</exception>
    public static T Of<T>(T value, IReadOnlyList<T> choices, string setting)
    {
        ArgumentNullException.ThrowIfNull(choices);
        return choices.Contains(value) ? value : throw new InvalidDataException($"The setting \"{setting}\" is \"{value}\", which is none of {string.Join(", ", choices)}.");
    }
}
