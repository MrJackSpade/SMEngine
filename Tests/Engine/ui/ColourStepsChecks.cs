using Engine.Ui;

namespace Engine.Tests.Ui;

/// <summary>Checks of colour steps that go round through levels: by their own count, and by a count of their owner's.</summary>
public sealed class ColourStepsChecks
{
    private static ColourChange[] Levels() =>
        [.. Enumerable.Range(0, 3).Select(_ => ColourChange.From(new Dictionary<string, Dictionary<string, string>>()))];

    [Check]
    public void LevelsGoRoundEachForItsUpdatesAndSayWhenOneBegins()
    {
        ColourChange[] levels = Levels();
        ColourSteps glow = ColourSteps.Round(levels, 2, "glow");
        Expect.False(glow.HasBegun);
        Expect.Throws<InvalidOperationException>(() => _ = glow.Now);

        var shown = new List<string>();
        for (int update = 0; update < 7; update++)
        {
            glow.Step();
            shown.Add(glow.At + (glow.BeganStepNow ? "!" : ""));
        }

        Expect.Equal("0!,0,1!,1,2!,2,0!", string.Join(",", shown));
        Expect.True(ReferenceEquals(levels[0], glow.Now));
    }

    [Check]
    public void LevelsAreGoneToByACountOfTheirOwners()
    {
        ColourChange[] levels = Levels();
        ColourSteps glow = ColourSteps.Round(levels, 2, "glow");

        Expect.True(glow.GoTo(0));
        Expect.Equal(0, glow.At);
        Expect.False(glow.GoTo(1));
        Expect.True(glow.GoTo(2));
        Expect.True(ReferenceEquals(levels[1], glow.Now));
        Expect.True(glow.GoTo(7));
        Expect.Equal(0, glow.At);
        Expect.True(glow.GoTo(5));
        Expect.Equal(2, glow.At);
    }

    [Check]
    public void LevelsThatAreNoneOrLastNoUpdateAreRefused()
    {
        Expect.Throws<InvalidDataException>(() => ColourSteps.Round([], 2, "glow"));
        Expect.Throws<InvalidDataException>(() => ColourSteps.Round(Levels(), 0, "glow"));
    }
}
