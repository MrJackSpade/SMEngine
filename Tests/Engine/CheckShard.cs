namespace Engine.Tests;

/// <summary>
/// The share of the checks this process runs when they are run in several processes, one after another or side by side
/// (<c>--shard=index/count</c>): each check is run by one of them.
/// </summary>
/// <param name="Index">This process's share, counted from nought.</param>
/// <param name="Count">How many processes share the checks.</param>
public readonly record struct CheckShard(int Index, int Count)
{
    /// <summary>The share of a process that runs them all.</summary>
    public static CheckShard Whole { get; } = new(0, 1);

    /// <summary>The share <paramref name="text"/> writes, as "2/8" is the third of eight.</summary>
    /// <param name="text">Which share, counted from nought, a stroke, and how many there are.</param>
    /// <exception cref="ArgumentException">It writes no share of the count.</exception>
    public static CheckShard Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string[] parts = text.Split('/');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int index) || !int.TryParse(parts[1], out int count) || index < 0 || index >= count)
            throw new ArgumentException($"\"{text}\" is no share of the checks, as \"2/8\" is the third of eight.", nameof(text));
        return new(index, count);
    }

    /// <summary>Whether the check at <paramref name="at"/> among them all is this process's.</summary>
    /// <param name="at">The check's place in the order every process finds them in.</param>
    public bool Holds(int at) => at % Count == Index;
}
