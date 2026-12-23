using Engine.Actors;
using Engine.Shared;

namespace Engine.Tests.Actors;

/// <summary>Checks of a timeline's cue read into its name and its parts.</summary>
public sealed class CueChecks
{
    [Check]
    public void ACueHasItsNameAndItsPartsByTheirPlaces()
    {
        Cue cue = Cue.Of("claw:left:-3:12");

        Expect.Equal("claw", cue.Name);
        Expect.Equal(4, cue.Length);
        Expect.Equal("left", cue[1]);
        Expect.Equal(Facing.Left, cue.Side(1));
        Expect.Equal(-3, cue.Whole(2));
        Expect.Equal(PixelOffset.FromWhole(-3, 12), cue.Offset(2));
        Expect.Equal(1.5, Cue.Of("speed:1.5").Number(1));
        Expect.Equal("ready", Cue.Of("ready").Name);
    }

    [Check]
    public void TheSameWordsAreReadOnce() => Expect.True(ReferenceEquals(Cue.Of("move:3:4"), Cue.Of("move:3:4")));

    [Check]
    public void APartThatIsNotThereOrNotWhatIsAskedForIsAnError()
    {
        Cue cue = Cue.Of("move:far");

        Expect.Throws<InvalidOperationException>(() => _ = cue[2]);
        Expect.Throws<InvalidOperationException>(() => cue.Whole(1));
        Expect.Throws<InvalidOperationException>(() => cue.Whole(2));
        Expect.Throws<InvalidOperationException>(() => cue.Side(1));
        Expect.Throws<InvalidOperationException>(() => cue.Number(1));
    }
}
