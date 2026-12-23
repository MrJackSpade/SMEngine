using Engine.Shared;

namespace Engine.Actors.Components;

/// <summary>
/// The rule of a chain that follows its leader: a ring of the places the leader has been, each link a number of
/// places behind the one ahead of it. The leader's place is written where the ring stands (<see cref="Record"/>), the
/// links are placed, and the ring moves on (<see cref="Advance"/>).
/// </summary>
public sealed class ChainTrail : IChainRule
{
    private readonly PixelPosition[] _places;

    /// <summary>A trail that remembers <paramref name="length"/> places, all of them <paramref name="start"/> to begin with.</summary>
    public ChainTrail(int length, PixelPosition start)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        _places = new PixelPosition[length];
        Fill(start);
    }

    /// <summary>How many places it remembers.</summary>
    public int Length => _places.Length;

    /// <summary>How many places behind the one ahead of it each link is: behind the leader, for link 0.</summary>
    public int Spacing { get; set; } = 1;

    /// <summary>Where in the ring the leader's place is written now.</summary>
    public int Lead { get; private set; }

    /// <summary>The place remembered at <paramref name="place"/> of the ring.</summary>
    public PixelPosition this[int place] => _places[place];

    /// <summary>Makes every place it remembers <paramref name="at"/>.</summary>
    public void Fill(PixelPosition at) => Array.Fill(_places, at);

    /// <summary>Writes the leader's place where the ring stands.</summary>
    public void Record(PixelPosition leader) => _places[Lead] = leader;

    /// <summary>Moves the ring on to its next place.</summary>
    public void Advance() => Lead = Wrap(Lead + 1);

    /// <summary>The place of the ring <paramref name="places"/> behind where it stands.</summary>
    public int Behind(int places) => Wrap(Lead - places);

    /// <summary>A place brought within the ring.</summary>
    public int Wrap(int place) => ((place % Length) + Length) % Length;

    /// <summary>Puts link 0 <see cref="Spacing"/> places behind where the ring stands, and each link after it as far behind the one before.</summary>
    public void Place(IReadOnlyList<ChainLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        int place = Lead;
        foreach (ChainLink link in links)
        {
            place = Wrap(place - Spacing);
            link.Position = _places[place];
        }
    }
}
