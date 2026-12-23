using Engine.Collision;
using Engine.Shared;
using Engine.World;

namespace Engine.Actors;

/// <summary>
/// A blast that grows: on each update it reaches further out from its middle, as its list of reaches says, and its hit
/// lands on everything within the box of its reach that it has not hit lately. What stays inside it is hit again
/// once that long has passed. Whatever makes the blast, a bomb or an enemy, grows it once an update
/// (<see cref="Grow"/>) and lands it (<see cref="Land"/>), and draws it as it likes.
/// </summary>
/// <param name="reaches">How far it reaches across either way on each of its updates, in pixels, in order.</param>
/// <param name="widthParts">With <paramref name="heightParts"/>, its shape: it reaches up and down that many parts for each of these across. 1 or more.</param>
/// <param name="heightParts">How many parts it reaches up and down for each <paramref name="widthParts"/> across.</param>
/// <param name="rehitAfter">How many of its updates pass before it hits again what it has hit; 0 to hit on every one.</param>
public sealed class GrowingBlast(IReadOnlyList<int> reaches, int widthParts = 1, int heightParts = 1, int rehitAfter = 0)
{
    /// <summary>The update of the blast on which each thing was last hit.</summary>
    private readonly Dictionary<IHittable, int> _reachedAt = [];

    /// <summary>How many of its updates have been played.</summary>
    public int Updates { get; private set; }

    /// <summary>How far across it reaches now either way, in pixels; none before it grows and once it is over.</summary>
    public int Reach { get; private set; }

    /// <summary>How far up and down it reaches now, in pixels: its reach across in its shape, to the nearest.</summary>
    public int ReachDown => (Reach * heightParts + (widthParts - 1) / 2) / widthParts;

    /// <summary>Whether its last reach is done.</summary>
    public bool IsOver { get; private set; }

    /// <summary>Plays one update of it: it takes its next reach, or with none left is over and reaches nothing.</summary>
    /// <returns>Whether it reaches out on this update.</returns>
    public bool Grow()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(widthParts, 1);
        if (Updates >= reaches.Count)
        {
            (IsOver, Reach) = (true, 0);
            return false;
        }

        Reach = reaches[Updates];
        Updates++;
        return true;
    }

    /// <summary>The box of its reach as it stands, about <paramref name="middle"/>.</summary>
    /// <param name="middle">Where its middle is, in the room.</param>
    public PixelRect AreaAbout(PixelPosition middle) => PixelRect.Around(middle.X.Whole, middle.Y.Whole, Reach, ReachDown);

    /// <summary>
    /// Lands <paramref name="hit"/> on what the blast reaches as it stands and has not hit lately, and gives back what
    /// it was tried against. One that reaches nothing lands on nothing.
    /// </summary>
    /// <param name="room">The room it is in.</param>
    /// <param name="hit">Its hit.</param>
    /// <param name="middle">Where its middle is, in the room.</param>
    /// <param name="from">Whatever makes the blast, which it never lands on.</param>
    /// <param name="landsOn">Which targets it is tried against at all; every one, when null.</param>
    public IReadOnlyList<(IHittable Target, Collider Part, HitResult Result)> Land(
        Room room, Hit hit, PixelPosition middle, ICollisionOwner? from = null, Func<IHittable, bool>? landsOn = null)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (Reach <= 0)
            return [];
        var lately = new HashSet<IHittable>();
        foreach ((IHittable reached, int at) in _reachedAt)
        {
            if (Updates - at < rehitAfter)
                lately.Add(reached);
        }

        IReadOnlyList<(IHittable Target, Collider Part, HitResult Result)> landed = room.DeliverHit(hit, AreaAbout(middle), from, lately, landsOn);
        foreach ((IHittable target, Collider _, HitResult result) in landed)
        {
            if (result != HitResult.Ignored)
                _reachedAt[target] = Updates;
        }

        return landed;
    }
}
