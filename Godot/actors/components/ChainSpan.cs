using Engine.Shared;

namespace Engine.Actors.Components;

/// <summary>
/// The rule of a chain stretched between two ends: its links spread evenly from <see cref="From"/> toward
/// <see cref="To"/>, none on either end, each on a whole pixel.
/// </summary>
public sealed class ChainSpan : IChainRule
{
    /// <summary>The end link 0 is nearest.</summary>
    public PixelPosition From { get; set; }

    /// <summary>The end the last link is nearest.</summary>
    public PixelPosition To { get; set; }

    /// <inheritdoc/>
    public void Place(IReadOnlyList<ChainLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        int across = To.X.Whole - From.X.Whole, down = To.Y.Whole - From.Y.Whole;
        foreach (ChainLink link in links)
        {
            int share = link.Index + 1, shares = links.Count + 1;
            link.Position = PixelPosition.FromWhole(From.X.Whole + across * share / shares, From.Y.Whole + down * share / shares);
        }
    }
}

/// <summary>
/// The rule of a chain laid along an arc: link 0 at <see cref="Lead"/> on a circle about <see cref="Centre"/>, and each
/// link after it <see cref="Spacing"/> further back round it. Angles are in 256ths of a turn from straight down,
/// growing toward the right, and each link points along its own.
/// </summary>
public sealed class ChainArc : IChainRule
{
    /// <summary>The middle of the circle.</summary>
    public PixelPosition Centre { get; set; }

    /// <summary>The circle's radius, in pixels.</summary>
    public int Radius { get; set; }

    /// <summary>The angle link 0 is at.</summary>
    public int Lead { get; set; }

    /// <summary>How far round each link is behind the one before it.</summary>
    public int Spacing { get; set; }

    /// <summary>How far a length laid along an angle reaches along the angle's sine, in whole pixels (<see cref="ChainSwing.ReachToNearest"/> unless set).</summary>
    public Func<int, int, int> Reach { get; set; } = ChainSwing.ReachToNearest;

    /// <inheritdoc/>
    public void Place(IReadOnlyList<ChainLink> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        foreach (ChainLink link in links)
        {
            int angle = Lead - link.Index * Spacing;
            link.Pointing = Turns.Wrap(angle);
            link.Position = Centre + PixelOffset.FromWhole(Reach(angle, Radius), Reach(angle + Turns.PerTurn / 4, Radius));
        }
    }
}
