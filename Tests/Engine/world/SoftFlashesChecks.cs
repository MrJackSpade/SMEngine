using Engine.Shared;
using Engine.Ui;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Tests.World;

/// <summary>
/// How fast a light may change with SOFT FLASHES on (<see cref="SoftFlashes"/>), a light asked each frame
/// (<see cref="SteadyLight"/>) and a recolouring over time (<see cref="ColourSteps.Steadies"/>): a fifth of its peak an
/// update at most with it on, and what it wants at once with it off.
/// </summary>
public sealed class SoftFlashesChecks
{
    /// <summary>A light with a peak of 3 climbs from dark by 0.6 an update, falls by as much, and goes straight to what is wanted when that is nearer.</summary>
    [Check]
    public void AFlashFromDarkToFullRisesAFifthOfItsPeakAnUpdateAndFallsTheSame()
    {
        float shown = 0;
        float[] risen = new float[5];
        for (int update = 0; update < 5; update++)
            risen[update] = shown = SoftFlashes.Steadied(shown, 3, 3);
        float[] wanted = [0.6f, 1.2f, 1.8f, 2.4f, 3f];
        for (int update = 0; update < 5; update++)
            Expect.True(Mathf.IsEqualApprox(risen[update], wanted[update]), $"on update {update + 1} it shows {risen[update]}, not {wanted[update]}");
        Expect.True(Mathf.IsEqualApprox(SoftFlashes.Steadied(3, 0, 3), 2.4f), "it falls a fifth of its peak");
        Expect.Equal(1.5f, SoftFlashes.Steadied(1.4f, 1.5f, 3));
    }

    /// <summary>Asked for a strength at random 200 updates over, a light with a peak of 2 never moves by more than 0.4 in one.</summary>
    [Check]
    public void AFlickerIsNarrowedToAFifthOfItsPeakAboutWhereItStands()
    {
        var random = new Random(4);
        float shown = 1;
        for (int update = 0; update < 200; update++)
        {
            float next = SoftFlashes.Steadied(shown, (float)random.NextDouble() * 2, 2);
            Expect.True(Math.Abs(next - shown) <= 0.4f + 1e-5f, $"it moved from {shown} to {next}");
            shown = next;
        }
    }

    /// <summary>Each channel, alpha too, moves by at most 0.2 toward the colour wanted, and reaches one no further off than that at once.</summary>
    [Check]
    public void AColourMovesEachChannelAFifthOfAFullOneAnUpdateAtMost()
    {
        Color next = SoftFlashes.Steadied(new Color(1, 0, 0), new Color(0, 0, 1, 0.5f));
        Expect.True(Mathf.IsEqualApprox(next.R, 0.8f) && next.G == 0 && Mathf.IsEqualApprox(next.B, 0.2f) && Mathf.IsEqualApprox(next.A, 0.8f), $"it shows {next}");
        Expect.Equal(new Color(0.5f, 0.5f, 0.5f), SoftFlashes.Steadied(new Color(0.4f, 0.6f, 0.5f), new Color(0.5f, 0.5f, 0.5f)));
    }

    /// <summary>With the setting off, a light's strength and colour are always just what was asked for, even asked several times in one update.</summary>
    [Check]
    public void WithSoftFlashesOffALightShowsWhatItWantsEveryTimeItIsAsked()
    {
        Node host = new();
        try
        {
            var world = new WorldLight(host);
            var light = new SteadyLight();
            (long Update, float Wanted)[] asked = [(1, 0), (1, 3), (2, 0.5f), (2, 2.75f), (2, 0), (7, 3)];
            foreach ((long update, float wanted) in asked)
                Expect.Equal(wanted, light.Energy(world, update, wanted, 3));
            Color[] colours = [Colors.Red, Colors.Blue, Colors.Green];
            foreach (Color colour in colours)
                Expect.Equal(colour, light.Colour(world, 3, colour));
        }
        finally
        {
            host.Free();
        }
    }

    /// <summary>
    /// With the setting on, only the first asking of an update moves a light, by a fifth of its peak, and the rest of that
    /// update's are answered the same. Its colour starts out as asked after the dark, and then moves by a fifth too.
    /// </summary>
    [Check]
    public void WithSoftFlashesOnALightMovesAFifthOfItsPeakOnceAnUpdateWhateverItIsAskedBetween()
    {
        Node host = new();
        try
        {
            var world = new WorldLight(host);
            var light = new SteadyLight();
            Expect.Equal(3f, light.Energy(world, 1, 3, 3));
            world.SoftensFlashes = true;
            light.Dark();

            // Asked three times an update, wanting full, then nothing, then full: it moves only as each update is first asked.
            float[] shown = new float[6];
            float[] wantedEach = [3, 3, 3, 0, 0, 3];
            for (int update = 0; update < 6; update++)
            {
                shown[update] = light.Energy(world, 10 + update, wantedEach[update], 3);
                Expect.Equal(shown[update], light.Energy(world, 10 + update, 0, 3));
                Expect.Equal(shown[update], light.Energy(world, 10 + update, 3, 3));
            }

            float[] expected = [0.6f, 1.2f, 1.8f, 1.2f, 0.6f, 1.2f];
            for (int update = 0; update < 6; update++)
                Expect.True(Mathf.IsEqualApprox(shown[update], expected[update]), $"on update {update + 1} it shows {shown[update]}, not {expected[update]}");

            // A colour comes out of the dark as it is, and then moves a fifth of a full channel an update.
            Expect.Equal(Colors.Red, light.Colour(world, 20, Colors.Red));
            Expect.Equal(Colors.Red, light.Colour(world, 20, Colors.Blue));
            Color next = light.Colour(world, 21, Colors.Blue);
            Expect.True(Mathf.IsEqualApprox(next.R, 0.8f) && Mathf.IsEqualApprox(next.B, 0.2f), $"it shows {next}");
        }
        finally
        {
            host.Free();
        }
    }

    /// <summary>With the setting off, a flash is shown whole on the update it begins and taken off whole on the one it ends, and nothing is asked of the sky on any other.</summary>
    [Check]
    public void WithSoftFlashesOffARecolouringShowsEachStepAtOnceAndNothingBetween()
    {
        (ColourSteps steps, RecordedColours sky) = Flash();
        var shown = new List<string>();
        for (int update = 0; update < 10; update++)
        {
            sky.Asked = false;
            steps.Step();
            steps.Steady();
            shown.Add(sky.Asked ? $"{sky.Shown}/{sky.Swaps}" : "-");
        }

        // White at once as the flash begins, the black the room shows at once as its next step begins, and nothing between.
        Expect.Equal("1/1 - 0/0 - - - - - - -", string.Join(" ", shown));
    }

    /// <summary>
    /// With the setting on, a two-update flash gets only two fifths of the way to white before it falls back a fifth an
    /// update, and no colour is left changed after it. Turned off part-way through a step, that step shows whole at once.
    /// </summary>
    [Check]
    public void WithSoftFlashesOnARecolouringNearsEachStepAFifthAnUpdateAndGoesBackAsGradually()
    {
        (ColourSteps steps, RecordedColours sky) = Flash();
        steps.Steadies = true;
        var shown = new List<float>();
        for (int update = 0; update < 10; update++)
        {
            steps.Step();
            steps.Steady();
            shown.Add(sky.Shown);
        }

        // It rises a fifth an update while its step lasts, then falls back as it rose, to the black the room shows.
        float[] expected = [0.2f, 0.4f, 0.2f, 0, 0, 0, 0, 0, 0, 0];
        for (int update = 0; update < expected.Length; update++)
            Expect.True(Mathf.IsEqualApprox(shown[update], expected[update]), $"on update {update + 1} it shows {shown[update]}, not {expected[update]}");
        Expect.Equal(0, sky.Swaps);

        // Let go of steadying in the middle of a step, it shows that step at once.
        steps.Stop();
        steps.Step();
        steps.Steady();
        Expect.True(Mathf.IsEqualApprox(sky.Shown, 0.2f), $"it shows {sky.Shown}");
        steps.Steadies = false;
        steps.Step();
        steps.Steady();
        Expect.Equal(1f, sky.Shown);
    }

    /// <summary>A flash: two updates of white over the black a sky shows, then the black again for twenty, shown on a sky that records what it is shown.</summary>
    private static (ColourSteps Steps, RecordedColours Sky) Flash()
    {
        var data = new ColourStepsData
        {
            Steps =
            [
                new ColourStepData { Updates = 2, Colours = new Dictionary<string, Dictionary<string, string>> { ["tiles/sky"] = new() { ["000000"] = "ffffff" } } },
                new ColourStepData { Updates = 20, Colours = [] },
            ],
        };
        var steps = new ColourSteps(data, "Lightning");
        var sky = new RecordedColours();
        steps.ShowOn(sky);
        return (steps, sky);
    }

    /// <summary>What a recolouring last asked to be shown: how bright black is shown, how many colours it changes, and whether it was asked since told otherwise.</summary>
    private sealed class RecordedColours : IRecoloured
    {
        /// <summary>How bright the first colour changed is shown, by its red, from 0 to 1; 0 where none is changed.</summary>
        public float Shown { get; private set; }

        /// <summary>How many colours the last asking changed.</summary>
        public int Swaps { get; private set; }

        /// <summary>Whether it has been asked for a recolouring since a check last set this to false.</summary>
        public bool Asked { get; set; }

        /// <summary>Records what is asked, and shows nothing.</summary>
        /// <param name="source">The pictures recoloured, which are not looked at.</param>
        /// <param name="swaps">The colours changed and what each is changed to; none for the picture as it is.</param>
        public void Recolour(string source, IReadOnlyList<ColourSwap> swaps)
        {
            Swaps = swaps.Count;
            Shown = swaps.Count > 0 ? swaps[0].To.R : 0;
            Asked = true;
        }

        /// <summary>Whether it is the sky the flash of the checks recolours.</summary>
        /// <param name="place">The folder of pictures asked after, as a step's colours name it.</param>
        public bool ShowsPicturesIn(string place) => place == "tiles/sky";
    }
}
