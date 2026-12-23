using Engine.Shared;
using Engine.Tests.Core;

namespace Engine.Tests.Shared;

/// <summary>Checks of the countdown, the random generator and facing.</summary>
public sealed class CountersChecks
{
    /// <summary>A countdown of two runs until its second step, is over then, and is no different stepped again.</summary>
    [Check]
    public void ACountdownEndsAfterItsUpdatesAndStaysEnded()
    {
        Countdown countdown = Countdown.Of(2);
        Expect.True(countdown.IsRunning);
        countdown = countdown.Stepped();
        Expect.True(countdown.IsRunning);
        countdown = countdown.Stepped();
        Expect.True(countdown.IsOver);
        Expect.Equal(Countdown.Over, countdown.Stepped());
    }

    /// <summary>Two generators on the same seed agree on each of fifty draws.</summary>
    [Check]
    public void TheSameSeedGivesTheSameDraws()
    {
        var first = new GameRandom(new PlainRandomSequence(12345));
        var second = new GameRandom(new PlainRandomSequence(12345));
        for (int draw = 0; draw < 50; draw++)
            Expect.Equal(first.Next(), second.Next());
    }

    /// <summary>Each of two hundred draws below seven is from 0 to 6.</summary>
    [Check]
    public void ADrawBelowACountStaysBelowIt()
    {
        var random = new GameRandom(new PlainRandomSequence(99));
        for (int draw = 0; draw < 200; draw++)
        {
            int value = random.NextBelow(7);
            Expect.True(value >= 0 && value < 7);
        }
    }

    /// <summary>A distance toward the right is as it was and toward the left under 0; and the opposite of right is left.</summary>
    [Check]
    public void FacingTurnsDistancesItsOwnWay()
    {
        Pixels step = Pixels.FromWhole(3);
        Expect.Equal(step, Facing.Right.Toward(step));
        Expect.Equal(-step, Facing.Left.Toward(step));
        Expect.Equal(Facing.Left, Facing.Right.Opposite());
    }
}
