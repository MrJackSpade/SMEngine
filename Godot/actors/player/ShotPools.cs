using Godot;

namespace Engine.Actors;

/// <summary>
/// What of a pool's count one firing holds, or one projectile: for as long as a projectile of it is out, and after
/// for as long as what they left on ending is still there.
/// </summary>
public class ShotHolding
{
    private readonly int _count;
    private readonly int? _countLeft;

    /// <summary>
    /// A holding of <paramref name="count"/> of <paramref name="pool"/>'s count, of which what its projectiles leave
    /// goes on holding <paramref name="countLeft"/>, or all of it where none is given.
    /// </summary>
    public ShotHolding(string pool, int count, int? countLeft = null)
    {
        Pool = pool;
        _count = count;
        _countLeft = countLeft;
    }

    /// <summary>The pool it holds of.</summary>
    public string Pool { get; }

    /// <summary>The name of the weapon whose firing it is; empty for a projectile no weapon fired.</summary>
    public string Weapon { get; init; } = "";

    /// <summary>The projectiles it holds for.</summary>
    public List<Projectile> Shots { get; } = [];

    /// <summary>What its projectiles left as they ended.</summary>
    public List<Node> Left { get; } = [];

    /// <summary>Whether a projectile it holds for is still out, one that counts for nothing (<see cref="ProjectileSettings.HoldsNoPlace"/>) aside.</summary>
    public bool ShotsOut => Shots.Any(Holds);

    /// <summary>Whether <paramref name="shot"/> counts: it is still out, and its settings do not give its count up.</summary>
    private static bool Holds(Projectile shot) => GodotObject.IsInstanceValid(shot) && !shot.HasEnded && !shot.Settings.HoldsNoPlace;

    /// <summary>How many of the pool's count it holds: all it took while a projectile is out, and what is left holds after.</summary>
    public int Count => ShotsOut ? _count : Math.Min(_count, _countLeft ?? _count);

    /// <summary>Whether it holds anything yet: a projectile of it is out, or something one left is still there.</summary>
    public virtual bool StillHolds => ShotsOut || Left.Any(GodotObject.IsInstanceValid);
}

/// <summary>
/// The count of what is out of each pool the player's weapons share (<see cref="WeaponStats.Pool"/>): each firing, or
/// each projectile, counts until all its projectiles have ended and what they left is gone, and a weapon fires only
/// while its pool has room (<see cref="WeaponStats.MaxLive"/>). A game whose count goes another way, or that keeps
/// more than a count, gives its own (<see cref="Player.MakeShotPools"/>).
/// </summary>
public class ShotPools
{
    /// <summary>What holds of the pools' counts.</summary>
    protected List<ShotHolding> Holdings { get; } = [];

    /// <summary>The weapons whose pools these are; theirs from the moment the weapons are made.</summary>
    protected Weapons Weapons { get; private set; } = null!;

    /// <summary>Makes these the pools of <paramref name="weapons"/>.</summary>
    internal void BelongTo(Weapons weapons) => Weapons = weapons;

    /// <summary>How many of <paramref name="pool"/>'s count are held.</summary>
    public int Held(string pool) => Holdings.Where(held => held.Pool == pool && held.StillHolds).Sum(held => held.Count);

    /// <summary>
    /// How many of <paramref name="pool"/>'s count are counted as held, which what may be fired goes by: plainly those
    /// held.
    /// </summary>
    public virtual int Counted(string pool) => Held(pool);

    /// <summary>How many firings of the weapon named <paramref name="weapon"/> still hold anything.</summary>
    public int FiringsOut(string weapon) => Holdings.Count(held => held.Weapon == weapon && held.StillHolds);

    /// <summary>
    /// A holding of <paramref name="count"/> of <paramref name="pool"/>'s count for a firing of the weapon named
    /// <paramref name="weapon"/>, of which what is left holds <paramref name="countLeft"/>.
    /// </summary>
    protected virtual ShotHolding HoldingOf(string pool, string weapon, int count, int? countLeft) =>
        new(pool, count, countLeft) { Weapon = weapon };

    /// <summary>Has <paramref name="projectiles"/> count in <paramref name="weapon"/>'s pool: together, or each by itself.</summary>
    internal void Hold(WeaponStats weapon, IReadOnlyList<Projectile> projectiles)
    {
        if (weapon.PlacesTaken > 0)
        {
            ShotHolding together = HoldingOf(weapon.Pool, weapon.Name, weapon.PlacesTaken, weapon.PlacesLeftHeld);
            foreach (Projectile projectile in projectiles)
            {
                together.Shots.Add(projectile);
                KeepWhatIsLeft(together, projectile);
            }

            Holdings.Add(together);
            return;
        }

        foreach (Projectile projectile in projectiles)
        {
            ShotHolding alone = HoldingOf(weapon.Pool, weapon.Name, 1, null);
            alone.Shots.Add(projectile);
            KeepWhatIsLeft(alone, projectile);
            Holdings.Add(alone);
        }
    }

    /// <summary>
    /// Has what <paramref name="projectile"/> leaves as it ends go on holding until it is gone too, but for what it
    /// leaves when an enemy's answer ended it (<see cref="Projectile.EndedOnEnemy"/>): its count is free as it goes.
    /// </summary>
    protected static void KeepWhatIsLeft(ShotHolding held, Projectile projectile)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(projectile);
        projectile.LeftOnEnding += left =>
        {
            if (!projectile.EndedOnEnemy)
                held.Left.Add(left);
        };
    }

    /// <summary>Has <paramref name="taking"/> hold whatever <paramref name="from"/> held, in its stead, with no change to how much is held.</summary>
    internal void HandOver(Projectile from, Projectile taking)
    {
        foreach (ShotHolding held in Holdings.Where(held => held.Shots.Contains(from)))
        {
            held.Shots[held.Shots.IndexOf(from)] = taking;
            KeepWhatIsLeft(held, taking);
        }
    }

    /// <summary>
    /// Told of a firing of <paramref name="weapon"/> that would have taken <paramref name="count"/> of its pool's
    /// count and that the player could not pay for. Answers how many updates longer the wait before the next shot
    /// is for it: plainly none, and nothing is held.
    /// </summary>
    public virtual int CouldNotPay(WeaponStats weapon, int count) => 0;

    /// <summary>Told that the player has entered a room. Plainly nothing comes of it.</summary>
    public virtual void EnterRoom()
    {
    }

    /// <summary>
    /// <paramref name="shots"/>, the player's, in the order they are tried one after another by what stops at the
    /// first that meets: plainly the order given.
    /// </summary>
    public virtual IEnumerable<Projectile> InOrderTried(IEnumerable<Projectile> shots) => shots;

    /// <summary>Forgets what holds nothing any more.</summary>
    internal void Forget() => Holdings.RemoveAll(held => !held.StillHolds);
}
