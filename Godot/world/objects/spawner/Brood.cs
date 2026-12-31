using Engine.Actors;
using Engine.Shared;

namespace Engine.World.Objects;

/// <summary>
/// What something that makes enemies keeps of them: which of those it made are still alive, how many may be at
/// once, and its wait between one and the next. A <see cref="Spawner"/> has one. An enemy that lets others out, as a
/// hive or an emitter does, holds one as a part and steps it in its own turn, from its own place.
/// </summary>
public sealed class Brood
{
    private readonly List<Enemy> _alive = [];
    private Countdown _wait = Countdown.Over;

    /// <summary>How many updates pass between one enemy and the next.</summary>
    public int IntervalUpdates { get; set; } = 120;

    /// <summary>How many of its enemies may be alive at once.</summary>
    public int MaxAlive { get; set; } = 1;

    /// <summary>Those it made that are alive and in the room, as of the last update it was stepped or asked to make one.</summary>
    public IReadOnlyList<Enemy> Alive => _alive;

    /// <summary>
    /// Plays one update: those that have died or left are forgotten and the wait counted, and it says whether one more
    /// is due now: the wait over, and room for one.
    /// </summary>
    public bool Step(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        _alive.RemoveAll(enemy => enemy.IsDead || room.IsLeaving(enemy));
        _wait = _wait.Stepped();
        return !_wait.IsRunning && _alive.Count < MaxAlive;
    }

    /// <summary>
    /// Puts <paramref name="enemy"/> in <paramref name="room"/> at <paramref name="at"/> as one of its own, and begins
    /// the wait before the next.
    /// </summary>
    /// <param name="from">What produces it, whose id its own is counted from (#5936).</param>
    public void Produce(Room room, Enemy enemy, PixelPosition at, IRoomEntity from)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(enemy);
        enemy.Position = at;
        room.Spawn(enemy, from);
        _alive.Add(enemy);
        _wait = Countdown.Of(IntervalUpdates);
    }

    /// <summary>
    /// Takes back one it made that has come home: it is taken out of the room with no death, and its place among
    /// those alive is free for the next, which comes after the wait.
    /// </summary>
    /// <exception cref="InvalidOperationException">It did not make the enemy.</exception>
    public void TakeBack(Enemy enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        if (!_alive.Remove(enemy))
            throw new InvalidOperationException($"The enemy \"{enemy.Name}\" is taken back by what did not make it.");
        enemy.BeTakenOut();
        _wait = Countdown.Of(IntervalUpdates);
    }
}
