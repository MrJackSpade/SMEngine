using Engine.Content;
using Engine.Shared;

namespace Engine.Actors;

/// <summary>
/// What something leaves behind when it is destroyed: the chance of each kind of pickup, and of nothing. What it
/// offers follows the player's need. A pickup the player has no use for is not offered. The pickups come in two
/// groups: the major ones keep exactly the chances the table gives them, and the minor ones, with "nothing" among
/// them, share out whatever the offered major ones leave, each in proportion to its chance. And a table may name a
/// need: while the player is short of an amount, only the pickups the need lists are offered.
/// </summary>
/// <remarks>
/// <code>
/// {
///   "out_of": 255, "nothing": 20,
///   "minor": [ { "pickup": "pickups/small_energy.json", "chance": 60 }, { "pickup": "pickups/rocket.json", "chance": 50 } ],
///   "major": [ { "pickup": "pickups/big_rocket.json", "chance": 5 } ],
///   "need": { "name": "energy", "amounts": ["energy", "reserve_energy"], "below": 30, "until": 50,
///             "only": ["pickups/small_energy.json"] }
/// }
/// </code>
/// "out_of" is what every chance is out of; when not given it is the sum of the chances. The need begins when the
/// amounts together fall below "below" and lasts until they reach "until". A plain table lists its pickups under
/// "minor" and nothing else.
/// </remarks>
public sealed class DropTable
{
    /// <summary>What every chance is out of: the highest number a roll can draw, at least 1.</summary>
    private readonly int _outOf;

    /// <summary>The chance of nothing, which shares what the major pickups leave with the minor ones.</summary>
    private readonly int _nothing;

    /// <summary>The minor pickups, by their data files, in the order a roll goes through them.</summary>
    private readonly IReadOnlyList<(string Pickup, int Chance)> _minor;

    /// <summary>The major pickups, by their data files, each of which keeps exactly its chance.</summary>
    private readonly IReadOnlyList<(string Pickup, int Chance)> _major;

    /// <summary>The need that narrows what is offered; null for a table that names none.</summary>
    private readonly Need? _need;

    /// <summary>A table of chances already checked (<see cref="From"/>).</summary>
    /// <param name="outOf">What every chance is out of, at least 1.</param>
    /// <param name="nothing">The chance of nothing.</param>
    /// <param name="minor">The minor pickups' data files and chances.</param>
    /// <param name="major">The major pickups' data files and chances.</param>
    /// <param name="need">The need it follows; null for none.</param>
    private DropTable(int outOf, int nothing, IReadOnlyList<(string, int)> minor, IReadOnlyList<(string, int)> major, Need? need)
    {
        _outOf = outOf;
        _nothing = nothing;
        _minor = minor;
        _major = major;
        _need = need;
    }

    /// <summary>A table that never drops anything.</summary>
    public static DropTable Nothing { get; } = new(1, 1, [], [], null);

    /// <summary>The drop table <paramref name="data"/> writes.</summary>
    /// <param name="data">The table as an enemy's data file holds it; a group or number left out counts as none.</param>
    /// <exception cref="InvalidDataException">A chance is below zero, or the chances sum past what they are out of.</exception>
    public static DropTable From(DropTableData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        IReadOnlyList<(string Pickup, int Chance)> minor = [.. (data.Minor ?? []).Select(drop => (drop.Key, drop.Value))];
        IReadOnlyList<(string Pickup, int Chance)> major = [.. (data.Major ?? []).Select(drop => (drop.Key, drop.Value))];
        int nothing = data.Nothing ?? 0;
        if (nothing < 0 || minor.Concat(major).Any(drop => drop.Chance < 0))
            throw new InvalidDataException("A drop table gives a chance below zero.");
        int sum = nothing + minor.Sum(drop => drop.Chance) + major.Sum(drop => drop.Chance);
        int outOf = data.OutOf ?? sum;
        if (outOf < sum)
            throw new InvalidDataException($"A drop table gives chances that sum to {sum}, past the {outOf} they are out of.");
        Need? need = data.Need is { } group ? new Need(group.Name, group.Amounts, group.Below, group.Until, group.Only) : null;
        return new DropTable(Math.Max(1, outOf), nothing, minor, major, need);
    }

    /// <summary>
    /// Rolls the table for a player with <paramref name="inventory"/>, and returns the data file of the pickup dropped,
    /// or null for nothing. One number is drawn from <paramref name="random"/>, unless nothing is drawn again.
    /// </summary>
    /// <param name="random">The gameplay random generator.</param>
    /// <param name="inventory">The player's inventory, which decides what is useful and what is needed.</param>
    /// <param name="isUseful">Says whether the player has a use for a pickup, named by its data file.</param>
    /// <param name="noneDrawnAgain">Whether the number is drawn from nothing up, nothing drawn again (<see cref="Core.PlayRules.DropRollOfNoneDrawnAgain"/>).</param>
    public string? Roll(GameRandom random, Inventory inventory, Func<string, bool> isUseful, bool noneDrawnAgain = false)
    {
        if (_minor.Count == 0 && _major.Count == 0)
            return null;

        // The number drawn is 1 through what the chances are out of.
        int drawn = noneDrawnAgain ? 0 : random.NextBelow(_outOf) + 1;
        while (drawn == 0)
            drawn = random.NextBelow(_outOf + 1);

        bool inNeed = false;
        if (_need is { } need)
        {
            int held = need.Amounts.Sum(inventory.Amount);
            if (held < need.Below)
                inventory.SetInNeed(need.Name, true);
            else if (held >= need.Until)
                inventory.SetInNeed(need.Name, false);
            inNeed = inventory.IsInNeed(need.Name);
        }

        var offeredMinor = new List<(string? Pickup, int Chance)>();
        int leftByMajor = _outOf;
        var offeredMajor = new List<(string Pickup, int Chance)>();
        if (inNeed)
        {
            offeredMinor.AddRange(_minor.Where(drop => _need!.Only.Contains(drop.Pickup)).Select(drop => ((string?)drop.Pickup, drop.Chance)));
        }
        else
        {
            offeredMinor.AddRange(_minor.Where(drop => isUseful(drop.Pickup)).Select(drop => ((string?)drop.Pickup, drop.Chance)));
            offeredMinor.Add((null, _nothing));
            foreach ((string pickup, int chance) in _major)
            {
                if (!isUseful(pickup))
                    continue;
                offeredMajor.Add((pickup, chance));
                leftByMajor -= chance;
            }
        }

        int pooled = offeredMinor.Sum(drop => drop.Chance);
        int reached = 0;
        if (pooled != 0)
        {
            foreach ((string? pickup, int chance) in offeredMinor)
            {
                reached += leftByMajor * chance / pooled;
                if (reached >= drawn)
                    return pickup;
            }
        }

        foreach ((string pickup, int chance) in offeredMajor)
        {
            reached += chance;
            if (reached >= drawn)
                return pickup;
        }

        return null;
    }

    /// <summary>A need a table follows: while the amounts together are short, only the listed pickups are offered.</summary>
    /// <param name="Name">What the player's inventory remembers the need by from one roll to the next.</param>
    /// <param name="Amounts">The amounts counted together, as energy and what the reserves hold.</param>
    /// <param name="Below">The need begins when they come to less than this.</param>
    /// <param name="Until">The need ends when they come to this or more.</param>
    /// <param name="Only">The data files of the minor pickups still offered during the need.</param>
    private sealed record Need(string Name, IReadOnlyList<string> Amounts, int Below, int Until, IReadOnlyList<string> Only);
}
