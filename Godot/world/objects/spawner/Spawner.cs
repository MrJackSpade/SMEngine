using Engine.Actors;
using Engine.Shared;
using Godot;

namespace Engine.World.Objects;

/// <summary>
/// Something that produces enemies by a rule: one every so often, up to so many alive at once. Its first is there as
/// the room is set up, among the room's enemies from its first update, as enemies placed in the room are. It makes
/// them at its own place, or, given several places, at one of them it chooses by its rule and holds while its enemy
/// lives. What it made may come home to it and be made again (<see cref="TakeBack"/>).
/// </summary>
/// <remarks>
/// Spawners that share a set of places (<see cref="PlaceSet"/>) never hold the same one at once. One that finds no
/// place its rule allows makes nothing on that update and tries again on the next.
/// </remarks>
public partial class Spawner : RoomObject
{
    /// <summary>How a spawner with several places chooses among those no other holds.</summary>
    public enum PlaceChoice
    {
        /// <summary>The next after the one it last took, round and round.</summary>
        InTurn,

        /// <summary>One by the game's chance.</summary>
        ByChance,

        /// <summary>The first that is in view; with none in view, the first.</summary>
        InViewFirst,

        /// <summary>The one nearest the middle of the view.</summary>
        NearestView,

        /// <summary>The first that is out of view; with none out of view, none.</summary>
        OutOfView,
    }

    /// <summary>The definition of the enemy it produces, a data file of the assets.</summary>
    [Export]
    public string Spawns { get; set; } = "";

    /// <summary>How many updates pass between one enemy and the next.</summary>
    [Export]
    public int IntervalUpdates { get; set; } = 120;

    /// <summary>How many of its enemies may be alive at once.</summary>
    [Export]
    public int MaxAlive { get; set; } = 1;

    /// <summary>The places its enemies may be made at, in the room's pixels, in the order they are looked through; none for its own place alone.</summary>
    [Export]
    public Godot.Collections.Array<Vector2I> Places { get; set; } = [];

    /// <summary>How it chooses among its places.</summary>
    [Export]
    public PlaceChoice Chooses { get; set; } = PlaceChoice.InTurn;

    /// <summary>The name of the set of places it shares with other spawners of the room, which then never hold the same place at once; empty for places of its own.</summary>
    [Export]
    public string PlaceSet { get; set; } = "";

    private readonly Brood _brood = new();

    /// <summary>How many of its enemies are alive.</summary>
    public int AliveCount => _brood.Alive.Count;

    /// <summary>The place its enemy was made at and still holds, counted from none; below nothing when it holds none.</summary>
    public int HeldPlace { get; protected set; } = -1;

    /// <summary>The place it last took; below nothing before it has taken one.</summary>
    protected int LastPlace { get; set; } = -1;

    /// <inheritdoc/>
    protected override void OnEnterRoom()
    {
        base.OnEnterRoom();
        (_brood.IntervalUpdates, _brood.MaxAlive) = (IntervalUpdates, MaxAlive);
        if (MaxAlive > 0)
            Produce();
    }

    /// <inheritdoc/>
    protected override void OnStep()
    {
        (_brood.IntervalUpdates, _brood.MaxAlive) = (IntervalUpdates, MaxAlive);
        if (_brood.Step(Room))
            Produce();
    }

    /// <summary>
    /// Takes back an enemy it made that has come home: the enemy is taken out of the room with no death, the place it
    /// held is free, and it is made again after the spawner's interval.
    /// </summary>
    public void TakeBack(Enemy enemy)
    {
        _brood.TakeBack(enemy);
        if (AliveCount == 0)
            HeldPlace = -1;
    }

    /// <summary>Produces one of its enemies, at its place or the one of its places it takes, and waits its interval before the next.</summary>
    private void Produce()
    {
        if (Places.Count > 0 && !PlacesItself)
        {
            if (TakePlace(ViewForPlaces) is not { } place)
                return;
            Position = PixelPosition.FromWhole(place.X, place.Y);
        }

        _brood.Produce(Room, CreateEnemy(), Position);
    }

    /// <summary>Makes one of its enemies.</summary>
    protected virtual Enemy CreateEnemy()
    {
        return Room.Content.MakeEnemy(Spawns);
    }

    /// <summary>Whether a kind of spawner takes its place itself as it makes its enemy, and is not given one before.</summary>
    protected virtual bool PlacesItself => false;

    /// <summary>The view its places are chosen by: the part of the room play goes by, as it stands.</summary>
    protected virtual PixelRect ViewForPlaces => Room.Session.PlayView;

    /// <summary>Whether <paramref name="other"/> shares its places, so that the two never hold the same one: it names the same set.</summary>
    protected virtual bool SharesPlacesWith(Spawner other) => PlaceSet.Length > 0 && other.PlaceSet == PlaceSet;

    /// <summary>
    /// Chooses and holds the place its next enemy is made at, by <paramref name="view"/> and its rule: the place, in
    /// the room's pixels, or null where its rule allows none now.
    /// </summary>
    /// <exception cref="InvalidOperationException">It has no places.</exception>
    protected Vector2I? TakePlace(PixelRect view)
    {
        if (Places.Count == 0)
            throw new InvalidOperationException($"The spawner \"{Name}\" has no places for its enemies to be made at.");
        HashSet<int> taken =
            [.. Room.GetChildren().OfType<Spawner>().Where(other => other != this && SharesPlacesWith(other)).Select(other => other.HeldPlace)];
        int chosen = ChoosePlace(view, taken);
        if (chosen < 0)
            return null;
        (HeldPlace, LastPlace) = (chosen, chosen);
        return Places[chosen];
    }

    /// <summary>
    /// Which of its places its next enemy is made at, by its rule (<see cref="Chooses"/>): none of those in
    /// <paramref name="taken"/>, which the spawners it shares them with hold; below nothing for none.
    /// </summary>
    protected virtual int ChoosePlace(PixelRect view, IReadOnlySet<int> taken)
    {
        List<int> free = [.. Enumerable.Range(0, Places.Count).Where(place => !taken.Contains(place))];
        if (free.Count == 0)
            return -1;
        bool InView(int place) => view.Contains(Places[place].X, Places[place].Y);
        switch (Chooses)
        {
            case PlaceChoice.ByChance:
                return free[Room.Session.Random.NextBelow(free.Count)];

            case PlaceChoice.InViewFirst:
                return free.Where(InView).DefaultIfEmpty(free[0]).First();

            case PlaceChoice.NearestView:
                long FromMiddle(int place)
                {
                    long across = (2L * Places[place].X) - (2L * view.Left) - view.Width, down = (2L * Places[place].Y) - (2L * view.Top) - view.Height;
                    return (across * across) + (down * down);
                }

                return free.MinBy(FromMiddle);

            case PlaceChoice.OutOfView:
                return free.Where(place => !InView(place)).DefaultIfEmpty(-1).First();

            default:
                return free.Where(place => place > LastPlace).DefaultIfEmpty(free[0]).First();
        }
    }
}
