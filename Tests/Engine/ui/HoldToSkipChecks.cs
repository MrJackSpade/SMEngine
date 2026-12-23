using Engine.Ui;

namespace Engine.Tests.Ui;

/// <summary>A cinematic's hold to skip (#3034).</summary>
public sealed class HoldToSkipChecks
{
    /// <summary>The cinematic is skipped on the 180th update held in a row; let go one short, the circle goes and all 180 are wanted again.</summary>
    [Check]
    public void TheHoldHeldItsUpdatesInARowSkipsAndLettingGoStartsTheCountAgain()
    {
        var hold = new HoldToSkip { HeldUpdates = 180 };
        try
        {
            Expect.False(hold.Step(holding: false));
            Expect.False(hold.Visible);
            for (int update = 1; update < hold.HeldUpdates; update++)
                Expect.False(hold.Step(holding: true));
            Expect.True(hold.Visible);

            // Let go one update short: the circle goes and the count begins again.
            Expect.False(hold.Step(holding: false));
            Expect.False(hold.Visible);
            Expect.Equal(0, hold.Held);
            for (int update = 1; update < hold.HeldUpdates; update++)
                Expect.False(hold.Step(holding: true));
            Expect.True(hold.Step(holding: true));
        }
        finally
        {
            hold.Free();
        }
    }
}
