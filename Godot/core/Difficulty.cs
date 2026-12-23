using Engine.Actors;
using Engine.Content;
using Engine.Shared;
using Engine.Values;

namespace Engine.Core;

/// <summary>
/// A difficulty a file may be played on: a fact the game records as it begins, kept with its save, and what holds
/// while it does. The damage the player takes, the damage their hits do and what a drop gives are each scaled by it
/// (<see cref="GameDefinition.DifficultyOf"/>). A game's difficulties are a data file's
/// (<see cref="GameDefinition.DifficultiesFile"/>).
/// </summary>
public sealed class Difficulty
{
    /// <summary>Its name in the data file.</summary>
    public required string Name { get; init; }

    /// <summary>The fact a game on it records.</summary>
    public required string Fact { get; init; }

    /// <summary>What the damage of a hit on the player is scaled by, before anything of the player's lessens it.</summary>
    public Scaling DamageTaken { get; init; } = Scaling.AsItIs;

    /// <summary>What the damage of a hit of the player's on an enemy is scaled by.</summary>
    public Scaling DamageDealt { get; init; } = Scaling.AsItIs;

    /// <summary>The kinds of hit whose damage on an enemy is scaled; empty for every kind.</summary>
    public IReadOnlyList<HitKind> DamageDealtBy { get; init; } = [];

    /// <summary>What a drop's quantity is scaled by, by the amount it adds to; one scaled by nothing is not left.</summary>
    public IReadOnlyDictionary<string, Scaling> Drops { get; init; } = new Dictionary<string, Scaling>();

    /// <summary>The difficulties the data file <paramref name="file"/> gives, in its order.</summary>
    public static IReadOnlyList<Difficulty> Read(ContentLibrary content, string file)
    {
        ArgumentNullException.ThrowIfNull(content);
        var read = new List<Difficulty>();
        foreach ((string name, DifficultyData data) in content.Data<DifficultiesValues>(file).Difficulties)
        {
            if (data.Fact.Length == 0)
                throw new ContentException(file, $"gives the difficulty \"{name}\" no fact for a game on it to record.");
            read.Add(new Difficulty
            {
                Name = name,
                Fact = data.Fact,
                DamageTaken = Scaling.Of(file, data.DamageTaken),
                DamageDealt = Scaling.Of(file, data.DamageDealt),
                DamageDealtBy = [.. (data.DamageDealtBy ?? []).Select(kind => new HitKind(kind))],
                Drops = (data.Drops ?? []).ToDictionary(drop => drop.Key, drop => Scaling.Of(file, drop.Value)),
            });
        }

        return read;
    }

    /// <summary>The damage a hit of <paramref name="damage"/> does the player on this difficulty.</summary>
    public int Taken(int damage) => DamageTaken.Of(damage);

    /// <summary>The damage <paramref name="hit"/> brings to an enemy on this difficulty: scaled where it is the player's and of a kind this scales.</summary>
    public int Dealt(Hit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        return hit.Side == HitSide.Player && (DamageDealtBy.Count == 0 || hit.CarriesAny(DamageDealtBy)) ? DamageDealt.Of(hit.Damage) : hit.Damage;
    }

    /// <summary>What a drop rolled as <paramref name="rolled"/> leaves on this difficulty: itself, one of a scaled quantity, or none.</summary>
    public PickupType? Left(PickupType rolled)
    {
        ArgumentNullException.ThrowIfNull(rolled);
        if (!Drops.TryGetValue(rolled.AddsTo, out Scaling scaling))
            return rolled;
        return scaling.Times == 0 ? null : rolled.WithQuantity(scaling.Of(rolled.Quantity));
    }
}

/// <summary>A scaling of a whole amount: so many times it, over so many, what is left over cut off or rounding it up.</summary>
public readonly record struct Scaling(int Times, int Over, bool RoundsUp = false)
{
    /// <summary>The scaling that leaves an amount as it is.</summary>
    public static Scaling AsItIs { get; } = new(1, 1);

    /// <summary>The scaling <paramref name="data"/> gives in <paramref name="file"/>; none for as it is.</summary>
    internal static Scaling Of(string file, ScalingData? data)
    {
        if (data is null)
            return AsItIs;
        int over = data.Over ?? 1;
        if (data.Times < 0 || over <= 0)
            throw new ContentException(file, $"scales an amount by {data.Times} over {over}, which is no scaling.");
        return new Scaling(data.Times, over, data.RoundsUp ?? false);
    }

    /// <summary><paramref name="amount"/> scaled.</summary>
    public int Of(int amount) => checked(RoundsUp ? (amount * Times + Over - 1) / Over : amount * Times / Over);
}
