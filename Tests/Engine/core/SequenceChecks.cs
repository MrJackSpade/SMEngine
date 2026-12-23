using Engine.Core;
using Engine.Shared;

namespace Engine.Tests.Core;

/// <summary>Checks of a scripted sequence: steps in order, those that take time and those that take none.</summary>
public sealed class SequenceChecks
{
    [Check]
    public void AStepThatTakesTimeHoldsTheSequenceAndOneThatTakesNoneGivesWayInTheSameUpdate()
    {
        var said = new List<string>();
        var sequence = new Sequence(
            Steps.Do(() => said.Add("first")),
            Steps.Wait(3),
            Steps.Do(() => said.Add("second")),
            Steps.Do(() => said.Add("third")),
            Steps.Wait(1));

        // The first update does the first thing and begins the wait.
        Expect.False(sequence.PlayUpdate());
        Expect.True(said.SequenceEqual(["first"]));
        Expect.False(sequence.PlayUpdate());
        Expect.False(sequence.PlayUpdate());
        Expect.True(said.SequenceEqual(["first"]));

        // The wait's three updates over, the two things after it are done on the fourth, and the last wait takes it.
        Expect.True(sequence.PlayUpdate());
        Expect.True(said.SequenceEqual(["first", "second", "third"]));
        Expect.True(sequence.IsOver);
    }

    [Check]
    public void WaitingUntilPassesOnTheUpdateItsConditionFirstHolds()
    {
        bool ready = false;
        int done = 0;
        var sequence = new Sequence(Steps.Until(() => ready), Steps.Do(() => done++));

        sequence.PlayUpdate();
        sequence.PlayUpdate();
        Expect.Equal(0, done);
        ready = true;
        Expect.True(sequence.PlayUpdate());
        Expect.Equal(1, done);
    }

    [Check]
    public void AFadeGoesInEvenStepsAndEndsOnItsLevel()
    {
        var shown = new List<float>();
        var sequence = new Sequence(Steps.Fade(shown.Add, 0, 1, 4));
        int updates = 0;
        while (!sequence.PlayUpdate())
            updates++;
        Expect.Equal(3, updates);
        Expect.True(shown.SequenceEqual([0.25f, 0.5f, 0.75f, 1f]), string.Join(", ", shown));
    }

    [Check]
    public void AMoveGoesInAStraightLineAndStopsOnItsPlace()
    {
        PixelPosition at = PixelPosition.FromWhole(10, 20);
        PixelPosition to = PixelPosition.FromWhole(25, 20);
        var sequence = new Sequence(Steps.MoveTo(() => at, place => at = place, to, Pixels.FromWhole(4)));

        Expect.False(sequence.PlayUpdate());
        Expect.Equal(PixelPosition.FromWhole(14, 20), at);
        Expect.False(sequence.PlayUpdate());
        Expect.False(sequence.PlayUpdate());
        Expect.Equal(PixelPosition.FromWhole(22, 20), at);
        Expect.True(sequence.PlayUpdate());
        Expect.Equal(to, at);
    }

    [Check]
    public void StepsPlayedTogetherEndWhenTheLongestDoes()
    {
        var said = new List<string>();
        var sequence = new Sequence(
            Steps.Together(
                new Sequence(Steps.Wait(2), Steps.Do(() => said.Add("short"))),
                new Sequence(Steps.Wait(4), Steps.Do(() => said.Add("long")))),
            Steps.Do(() => said.Add("after")));

        sequence.PlayUpdate();
        sequence.PlayUpdate();
        Expect.True(said.Count == 0);
        sequence.PlayUpdate();
        Expect.True(said.SequenceEqual(["short"]));
        sequence.PlayUpdate();
        Expect.True(said.SequenceEqual(["short"]));
        Expect.True(sequence.PlayUpdate());
        Expect.True(said.SequenceEqual(["short", "long", "after"]));
    }
}
