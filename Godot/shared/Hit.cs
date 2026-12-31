using System.Collections.Immutable;

namespace Engine.Shared;

/// <summary>
/// One hit being delivered. It carries every kind that is true of it, general and particular together, so one shot
/// can be several things at once. Whatever it lands on decides what it does.
/// </summary>
public sealed record Hit
{
    /// <summary>A hit of <paramref name="damage"/> carrying <paramref name="kinds"/>.</summary>
    /// <param name="damage">How much damage it does before its target's reaction; 0 for none.</param>
    /// <param name="side">Whose hit it is.</param>
    /// <param name="kinds">Every kind true of it, general and particular, one at least.</param>
    /// <exception cref="ArgumentOutOfRangeException">The damage is negative.</exception>
    /// <exception cref="ArgumentException">The hit carries no kind.</exception>
    public Hit(int damage, HitSide side, params HitKind[] kinds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);
        if (kinds.Length == 0)
            throw new ArgumentException("A hit carries at least one kind.", nameof(kinds));
        Damage = damage;
        Side = side;
        Kinds = [.. kinds];
    }

    /// <summary>How much damage it does before its target's reaction.</summary>
    public int Damage { get; init; }

    /// <summary>Whose hit it is.</summary>
    public HitSide Side { get; init; }

    /// <summary>Every kind the hit carries.</summary>
    public ImmutableHashSet<HitKind> Kinds { get; init; }

    /// <summary>Which way the hit was travelling, for knocking its target back; zero when it has no direction.</summary>
    public PixelOffset Direction { get; init; }

    /// <summary>How what it hurts is pushed back, where it pushes: the way it was travelling, or away from where it came from. Null for a hit that pushes nothing.</summary>
    public HitKnockback? Knockback { get; init; }

    /// <summary>Whether what it harms makes no cry of its own, as under a blast or a blow that has its own sound.</summary>
    public bool Quiet { get; init; }

    /// <summary>How many updates fewer than for any other hit what it harms shows that it was hurt: a blow that shows for less.</summary>
    public int FlashFewer { get; init; }

    /// <summary>
    /// Where what delivers the hit is as it lands, when that is something with a place of its own, as a shot is: for
    /// whatever shows where it was struck or reckons from there. Null for a hit that comes of nothing with a place.
    /// </summary>
    public PixelPosition? At { get; init; }

    /// <summary>
    /// What delivers the hit covers as it lands, in the room's pixels, as a shot's body does: for a target whose parts take a
    /// hit by where it reaches them. Null for a hit not delivered over an area.
    /// </summary>
    public PixelRect? Area { get; init; }

    /// <summary>
    /// Whoever caused the hit, when its target needs to know: the launcher of a shot, not the shot. A shot outlives
    /// its launcher, as a diver's debris goes on after the diver has gone, so the launcher may have left the game by
    /// the time the hit lands; its name is taken as it is given (<see cref="SourceName"/>).
    /// </summary>
    public object? Source
    {
        get => _source;
        init
        {
            _source = value;
            SourceName = value is Godot.Node node ? node.Name : "";
        }
    }

    /// <summary>What <see cref="Source"/> gives.</summary>
    private readonly object? _source;

    /// <summary>The name in the game of whoever caused the hit, as it was when the hit was given it; empty for none, or one that is no node.</summary>
    public string SourceName { get; private init; } = "";

    /// <summary>Where it came from: the place of what delivered it (<see cref="At"/>) or, for a blow of a body, of whoever struck (<see cref="Source"/>); null where neither has one.</summary>
    public PixelPosition? From => At ?? (Source as Collision.ICollisionOwner)?.Position;

    /// <summary>Whether the hit carries <paramref name="kind"/>.</summary>
    /// <param name="kind">One kind of harm, of the several a hit may be at once.</param>
    public bool Carries(HitKind kind) => Kinds.Contains(kind);

    /// <summary>Whether the hit carries any of <paramref name="kinds"/>.</summary>
    /// <param name="kinds">The kinds; of none, it carries none.</param>
    public bool CarriesAny(IEnumerable<HitKind> kinds) => kinds.Any(Kinds.Contains);
}
