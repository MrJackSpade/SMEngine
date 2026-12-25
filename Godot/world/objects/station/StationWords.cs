namespace Engine.World.Objects;

/// <summary>What stations are written by: the facts they record, and the names their messages may hold.</summary>
public static partial class StationWords
{
    /// <summary>The fact recorded when an area's map is revealed, for <paramref name="area"/>.</summary>
    /// <param name="area">The area's name, as the world's layout gives it to a room.</param>
    public static string MapRevealedFact(string area) => $"map revealed: {area}";

    /// <summary>How an amount's name is written: lower-case words joined by underscores.</summary>
    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9]+(_[a-z0-9]+)*$")]
    internal static partial System.Text.RegularExpressions.Regex AmountName();
}
