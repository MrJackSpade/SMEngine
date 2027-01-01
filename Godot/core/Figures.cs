using System.Globalization;

namespace Engine.Core;

/// <summary>
/// The figures of the game so far that the words of a screen may write, each by its name in braces where it goes
/// (<c>"{play_hours}:{play_minutes}"</c>): how much of what there is to find has been found, and the time played. A
/// game adds its own (<see cref="GameDefinition.AddFigures"/>).
/// </summary>
[Engine.Mods.ModNames("Figures")]
public static class Figures
{
    /// <summary>The share of the places items lie in the world whose items the player has found, out of a hundred, as
    /// three figures, a stop and a tenth: <c>045.0</c>.</summary>
    public const string ItemsFoundPercent = "items_found_percent";

    /// <summary>The hours of the time, in two figures, held at 99: of the time played, or on the ending of the time it shows.</summary>
    public const string PlayHours = "play_hours";

    /// <summary>The minutes of the time past its hours, in two figures.</summary>
    public const string PlayMinutes = "play_minutes";

    /// <summary>The seconds of the time past its minutes, in two figures.</summary>
    public const string PlaySeconds = "play_seconds";

    /// <summary>Each figure of <paramref name="session"/>'s game as it stands, by its name, the time being the time played.</summary>
    /// <param name="session">The session being played.</param>
    public static IReadOnlyDictionary<string, string> Of(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Of(session, Played(session));
    }

    /// <summary>Each figure of <paramref name="session"/>'s game as it stands, by its name, the time being <paramref name="time"/>.</summary>
    /// <param name="session">The session, whose places for the items that are counted and what has been found are counted.</param>
    /// <param name="time">The time its hours, minutes and seconds are written from.</param>
    public static IReadOnlyDictionary<string, string> Of(GameSession session, TimeSpan time)
    {
        ArgumentNullException.ThrowIfNull(session);
        IReadOnlyCollection<string> places = [.. session.Layout.Items.Where(place => World.Objects.ItemType.Read(session.Content, place.Value).IsCounted).Select(place => place.Key)];
        var figures = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ItemsFoundPercent] = Share(places.Count(session.Progress.Has), places.Count),
            [PlayHours] = Two(Math.Min(99, (int)time.TotalHours)),
            [PlayMinutes] = Two(time.Minutes),
            [PlaySeconds] = Two(time.Seconds),
        };
        session.Definition.AddFigures(session, time, figures);
        return figures;
    }

    /// <summary>The time <paramref name="session"/>'s game has been played for, at sixty updates a second, to the second.</summary>
    /// <param name="session">The session being played.</param>
    public static TimeSpan Played(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return TimeSpan.FromSeconds(session.Progress.PlayUpdates / 60);
    }

    /// <summary><paramref name="found"/> out of <paramref name="places"/>, out of a hundred, its tenths cut off and not rounded.</summary>
    /// <param name="found">How many of the places have had their item found.</param>
    /// <param name="places">How many places there are; with none the share is nothing.</param>
    internal static string Share(int found, int places)
    {
        int tenths = places == 0 ? 0 : found * 1000 / places;
        return string.Create(CultureInfo.InvariantCulture, $"{tenths / 10:000}.{tenths % 10}");
    }

    /// <summary>A number written in two figures at least, a nought before one below ten.</summary>
    /// <param name="figures">The hours, minutes or seconds of play to write.</param>
    private static string Two(int figures) => figures.ToString("00", CultureInfo.InvariantCulture);
}
