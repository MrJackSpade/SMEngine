using Engine.World;

namespace Engine.Core;

/// <summary>
/// The plain way with sound, which a game has unless it gives its own: every sound asked for is let in and starts on the update it was asked for, on
/// the channel its asker named, and nothing waits. Music asked for with a wait plays when the wait is over, each
/// piece after the one asked for before it. A fanfare takes the music's place and gives it back.
/// </summary>
/// <remarks>
/// A game may give it rules (<see cref="SoundRulesValues"/>, <see cref="GameDefinition.SoundRulesFile"/>). A sound the
/// rules give a hold keeps its channel for so many updates: while it does, a sound of a lower rank asked for on that
/// channel is turned away, and one of its rank or a higher cuts in and takes the channel, with its own hold or none.
/// A room whose version names no music plays its area's, where the rules name one.
/// </remarks>
public sealed class ImmediateSoundFlow : ISoundFlow
{
    private readonly SoundRulesValues? _rules;

    /// <summary>The updates each held channel is still held for, and the rank of the sound that holds it.</summary>
    private readonly Dictionary<string, (int Left, int Rank)> _held = new(StringComparer.Ordinal);

    /// <summary>The plain way with sound, by <paramref name="rules"/>; with none, no sound holds its channel and no area has music.</summary>
    public ImmediateSoundFlow(SoundRulesValues? rules = null) => _rules = rules;

    /// <summary>The sounds started and not yet taken, in the order they were asked for.</summary>
    private readonly List<AcceptedSound> _started = [];

    /// <summary>The music waiting, the first to play first, each with how many music turns it waits.</summary>
    private readonly Queue<(string Music, int Wait)> _music = new();

    /// <summary>How many turns more the first of them waits.</summary>
    private int _musicWait;

    /// <summary>Every channel a sound was ever asked for on, and those silenced and not yet taken.</summary>
    private readonly HashSet<string> _used = [], _silenced = [];

    /// <inheritdoc/>
    public string Music { get; private set; } = "";

    /// <inheritdoc/>
    /// <remarks>Music carries no sound effects.</remarks>
    public string MusicSoundEffects => "";

    /// <inheritdoc/>
    /// <remarks>Music always loops.</remarks>
    public bool MusicLoops => true;

    /// <inheritdoc/>
    public bool HasWaitingSounds => false;

    /// <inheritdoc/>
    public bool HasWaitingMusic => _music.Count > 0;

    /// <inheritdoc/>
    public SoundAdmission Ask(string sound, string channel, SoundPriority priority, ISoundSource? from)
    {
        SoundHoldData? hold = _rules?.Holds.GetValueOrDefault(sound);
        int rank = hold?.Rank ?? 0;
        if (_held.TryGetValue(channel, out (int Left, int Rank) held) && rank < held.Rank)
            return new SoundAdmission(false, 0);
        if (hold is { Updates: > 0 })
            _held[channel] = (hold.Updates, rank);
        else
            _held.Remove(channel);
        _started.Add(new AcceptedSound(sound, channel, from));
        _used.Add(channel);
        return new SoundAdmission(true, 0);
    }

    /// <summary>Everything falls silent at once; what was asked for earlier in the update is not heard.</summary>
    /// <param name="priority">Not weighed: every silence is let in.</param>
    public void AskSilence(SoundPriority priority)
    {
        _started.Clear();
        _held.Clear();
        _silenced.UnionWith(_used);
    }

    /// <inheritdoc/>
    public void AskMusic(string music, int wait)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(wait);
        if (wait == 0 && _music.Count == 0)
        {
            Music = music;
            return;
        }

        if (_music.Count == 0)
            _musicWait = wait;
        _music.Enqueue((music, wait));
    }

    /// <summary>The music there was before a fanfare that has not yet given way to it; null with no fanfare playing.</summary>
    private string? _musicBeforeFanfare;

    /// <summary>The fanfare takes the music's place at once, and the music there was comes back once what it was for is over.</summary>
    /// <param name="fanfare">The fanfare's music, by its name.</param>
    public void AskFanfare(string fanfare)
    {
        _musicBeforeFanfare = Music;
        AskMusic(fanfare, 0);
    }

    /// <inheritdoc/>
    public void EndFanfare()
    {
        if (_musicBeforeFanfare is not { } before)
            return;
        _musicBeforeFanfare = null;
        AskMusic(before, 0);
    }

    /// <summary>
    /// The room's music is asked for at once, unless its version keeps whatever is playing: the music its version names,
    /// or, where it names none, its area's by the rules.
    /// </summary>
    public void EnterRoom(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (room.Version is { KeepsMusic: true })
            return;
        string music = room.Version?.Music ?? "";
        if (music.Length == 0 && _rules is { AreaMusic.Count: > 0 } rules
            && room.Session.Layout.Places.TryGetValue(room.Scene, out RoomPlace place) && rules.AreaMusic.TryGetValue(place.Area, out string? ofArea))
            music = ofArea;
        AskMusic(music, 0);
    }

    /// <inheritdoc/>
    public void OpenUpdate(bool musicTurn)
    {
        if (!musicTurn)
            return;
        if (_music.Count > 0 && _musicWait > 0)
            _musicWait--;
        while (_music.Count > 0 && _musicWait == 0)
        {
            Music = _music.Dequeue().Music;
            if (_music.Count > 0)
                _musicWait = _music.Peek().Wait;
        }
    }

    /// <summary>The music waiting takes its turn here when the update's mode says so; no sound ever waits. Each hold of a channel counts the update.</summary>
    public void CloseUpdate(ClosingSoundWork work)
    {
        OpenUpdate(work.MusicTurn);
        foreach (string channel in _held.Keys.ToArray())
        {
            (int left, int rank) = _held[channel];
            if (left <= 1)
                _held.Remove(channel);
            else
                _held[channel] = (left - 1, rank);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<AcceptedSound> TakeStarted()
    {
        var taken = _started.ToList();
        _started.Clear();
        return taken;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> TakeSilenced()
    {
        string[] taken = [.. _silenced];
        _silenced.Clear();
        return taken;
    }
}
