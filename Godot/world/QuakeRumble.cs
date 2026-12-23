namespace Engine.World;

/// <summary>
/// The rumble of a quake that goes on, heard in a rhythm: whatever keeps the room shaking steps it once on each
/// update of the shaking. The rhythm is the game's: the waits between rumbles, taken in turn and round again, an
/// update or more added to every one, and how much chance lengthens each.
/// </summary>
/// <remarks>
/// The wait is counted down an update at a time and the rumble comes on the update the count has already run out;
/// the next wait is the next of the rhythm's, with as many updates more as the digits it goes by of the last number
/// chance gave, taken as it stands and not drawn. Whoever steps it says where in the number those digits lie.
/// </remarks>
/// <param name="waits">The waits between rumbles, in updates, taken in turn and round again; at least one.</param>
/// <param name="extraWait">The updates added to every wait.</param>
/// <param name="chanceDigits">How many binary digits of the last number chance gave lengthen a wait; 0 for none.</param>
public sealed class QuakeRumble(IReadOnlyList<int> waits, int extraWait = 0, int chanceDigits = 0)
{
    /// <summary>How many more updates of the quake pass before the one the next rumble comes on.</summary>
    private int _wait;

    /// <summary>Which of the waits follows the next rumble, by its place.</summary>
    private int _next;

    /// <summary>Starts the rhythm over: the next step is heard.</summary>
    public void StartOver() => (_wait, _next) = (0, 0);

    /// <summary>
    /// Passes one update of the quake in <paramref name="room"/>, asking for <paramref name="sound"/> when its wait
    /// has run out; the digits of the last number that lengthen the next wait lie at <paramref name="chanceAt"/>.
    /// </summary>
    /// <param name="room">The room that quakes, whose game the sound and the last random number are of.</param>
    /// <param name="sound">The rumble's sound, by name, asked for on the rooms' channel.</param>
    /// <param name="chanceAt">The lowest of the digits, counted in binary digits from the number's lowest, which is 0.</param>
    public void Step(Room room, string sound, int chanceAt = 0)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentException.ThrowIfNullOrEmpty(sound);
        if (_wait > 0)
        {
            _wait--;
            return;
        }

        room.Session.Sounds.Request(sound, channel: "room");
        _wait = waits[_next] + (chanceDigits > 0 ? room.Session.Random.Last.Part(chanceAt, chanceDigits) : 0) + extraWait;
        _next = (_next + 1) % waits.Count;
    }
}
