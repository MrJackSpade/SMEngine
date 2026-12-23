using Engine.Actors.Components;
using Engine.Shared;

namespace Engine.Tests.Actors;

/// <summary>Checks of a chain's rules: links behind a leader, hanging and swinging from a root, between two ends, and along an arc.</summary>
public sealed class ChainChecks
{
    [Check]
    public void LinksFollowTheirLeaderAlongTheWayItCame()
    {
        var trail = new ChainTrail(16, PixelPosition.FromWhole(0, 0)) { Spacing = 2 };
        var chain = new Chain(3, trail);
        for (int update = 1; update <= 8; update++)
        {
            trail.Record(PixelPosition.FromWhole(update * 10, 5));
            chain.Place();
            trail.Advance();
        }

        // The leader is at 80; each link is two places behind the one ahead of it.
        Expect.Equal(60, chain.Links[0].Position.X.Whole);
        Expect.Equal(40, chain.Links[1].Position.X.Whole);
        Expect.Equal(20, chain.Links[2].Position.X.Whole);
        Expect.Equal(5, chain.Links[2].Position.Y.Whole);
    }

    [Check]
    public void ATrailsRingComesRoundToItsStart()
    {
        var trail = new ChainTrail(4, PixelPosition.FromWhole(7, 7));
        Expect.Equal(3, trail.Behind(1));
        for (int update = 0; update < 4; update++)
            trail.Advance();
        Expect.Equal(0, trail.Lead);
        Expect.Equal(7, trail[2].X.Whole);
    }

    [Check]
    public void AChainAtRestHangsFromItsRootByItsJointsAngles()
    {
        var swing = new ChainSwing { Root = PixelPosition.FromWhole(100, 100) };
        swing.Add(Pixels.FromWhole(8), Pixels.FromWhole(8), 0);
        swing.Add(Pixels.FromWhole(8), Pixels.FromWhole(16), 64);
        var chain = new Chain(2, swing);
        swing.Swing();
        chain.Place();

        // The base hangs straight down; the next joint points a quarter turn on, to the right.
        Expect.Equal(100, chain.Links[0].Position.X.Whole);
        Expect.Equal(108, chain.Links[0].Position.Y.Whole);
        Expect.Equal(108, chain.Links[1].Position.X.Whole);
        Expect.Equal(108, chain.Links[1].Position.Y.Whole);
        Expect.Equal(64, chain.Links[1].Pointing);
        Expect.True(swing.IsAtRest);
    }

    [Check]
    public void ASwingPassesDownTheChainEachJointSettingOffAfterTheLast()
    {
        var swing = new ChainSwing { SwingStep = 2, JointSpacing = 4, Limits = (-16, 16) };
        swing.Add(Pixels.FromWhole(8), Pixels.FromWhole(8), 0);
        swing.Add(Pixels.FromWhole(8), Pixels.FromWhole(8), 0);
        swing.Base.Activate();

        // The base waits two updates for its turn, and swings on the third; the next joint is only then set waiting.
        swing.Swing();
        swing.Swing();
        Expect.Equal(0, swing.Base.Angle);
        Expect.False(swing.Tip.Active);
        swing.Swing();
        Expect.Equal(-2, swing.Base.Angle);
        Expect.True(swing.Tip.Active);
        Expect.Equal(0, swing.Tip.Angle);

        // It turns about at its limit.
        for (int update = 0; update < 7; update++)
            swing.Swing();
        Expect.Equal(-16, swing.Base.Angle);
        Expect.Equal(1, swing.Base.Direction);
    }

    [Check]
    public void ALashStretchesItsJointsAndTheyDrawBackIn()
    {
        var swing = new ChainSwing { SwingStep = 4, Limits = (-32, 32), LashStretch = Pixels.FromWhole(12), ExtensionSpeed = Pixels.FromWhole(1), LeftwardTarget = -8 };
        swing.Add(Pixels.FromWhole(8), Pixels.FromWhole(8), 0);
        swing.Add(Pixels.FromWhole(8), Pixels.FromWhole(16), 0);
        var chain = new Chain(2, swing);
        swing.ActivateAll();
        swing.Swing();
        chain.Place();
        Expect.Equal(9, swing.Tip.Distance.Whole);

        // Both reach the target and come to rest there, the base first.
        swing.Swing();
        swing.Swing();
        Expect.True(swing.IsAtRest);
        Expect.Equal(-8, swing.Base.Angle);

        // A joint stretches until it has passed what it stretches toward, and then draws back in to its rest.
        for (int update = 0; update < 24; update++)
            chain.Place();
        Expect.Equal(8, swing.Tip.Distance.Whole);
    }

    [Check]
    public void ASwingPlacesOnlyAChainOfItsOwnLength()
    {
        var swing = new ChainSwing();
        swing.Add(Pixels.FromWhole(8), Pixels.FromWhole(8), 0);
        Expect.Throws<InvalidOperationException>(() => new Chain(2, swing).Place());
    }

    [Check]
    public void LinksSpreadEvenlyBetweenTwoEnds()
    {
        var span = new ChainSpan { From = PixelPosition.FromWhole(0, 0), To = PixelPosition.FromWhole(40, 20) };
        var chain = new Chain(3, span);
        chain.Place();
        Expect.Equal(10, chain.Links[0].Position.X.Whole);
        Expect.Equal(5, chain.Links[0].Position.Y.Whole);
        Expect.Equal(30, chain.Links[2].Position.X.Whole);
        Expect.Equal(15, chain.Links[2].Position.Y.Whole);
    }

    [Check]
    public void LinksLieAlongAnArcEachBehindTheLast()
    {
        var arc = new ChainArc { Centre = PixelPosition.FromWhole(100, 100), Radius = 32, Lead = 64, Spacing = 64 };
        var chain = new Chain(2, arc);
        chain.Place();

        // The first is a quarter turn round, out to the right; the second straight down.
        Expect.Equal(132, chain.Links[0].Position.X.Whole);
        Expect.Equal(100, chain.Links[0].Position.Y.Whole);
        Expect.Equal(100, chain.Links[1].Position.X.Whole);
        Expect.Equal(132, chain.Links[1].Position.Y.Whole);
        Expect.Equal(0, chain.Links[1].Pointing);
    }
}
