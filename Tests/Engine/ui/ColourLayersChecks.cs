using Engine.Shared;
using Engine.Ui;

namespace Engine.Tests.Ui;

/// <summary>Checks of named colourings laid in layers, and of colourings shown in turn (<see cref="ColourLayers"/>, <see cref="ColouringSteps"/>).</summary>
public sealed class ColourLayersChecks
{
    /// <summary>What a recolouring last asked to be shown, and how often it was asked.</summary>
    private sealed class Recorded : IRecoloured
    {
        /// <summary>What each colour changed is shown as, in the order asked, written out.</summary>
        public string Shown { get; private set; } = "";

        /// <summary>How many times a recolouring was asked.</summary>
        public int Asked { get; private set; }

        /// <inheritdoc/>
        public void Recolour(string source, IReadOnlyList<ColourSwap> swaps)
        {
            Asked++;
            Shown = string.Join(' ', swaps.Select(swap => swap.To.ToHtml(false)));
        }

        /// <inheritdoc/>
        public bool ShowsPicturesIn(string place) => place == "hero/body";
    }

    /// <summary>Four colourings of the same colour of the body's pictures, and one of pictures the body does not show.</summary>
    private static Colourings Named() => new(
        new Dictionary<string, Dictionary<string, Dictionary<string, string>>>
        {
            ["plain"] = new() { ["hero/body"] = new() { ["000000"] = "111111" } },
            ["glow_0"] = new() { ["hero/body"] = new() { ["000000"] = "222222" } },
            ["glow_1"] = new() { ["hero/body"] = new() { ["000000"] = "333333" } },
            ["flash_0"] = new() { ["hero/body"] = new() { ["000000"] = "444444" } },
            ["elsewhere"] = new() { ["hero/cape"] = new() { ["000000"] = "555555" } },
        },
        "hero_colours.json");

    /// <summary>The upper layer is asked first, and of one layer what was laid last; one effect's colourings take each other's place.</summary>
    [Check]
    public void TheUpperLayerAndTheLastLaidComeFirst()
    {
        var layers = new ColourLayers(Named(), "hero", "suit", "over");
        var body = new Recorded();
        layers.Show("suit", "plain");
        layers.ShowOn(body);
        Expect.Equal("111111", body.Shown);
        layers.Lay("over", "glow", "glow_0");
        layers.Lay("over", "flash", "flash_0");
        layers.ShowOn(body);
        Expect.Equal("444444 222222 111111", body.Shown);
        layers.Lay("over", "glow", "glow_1");
        layers.ShowOn(body);
        Expect.Equal("333333 444444 111111", body.Shown, "a glow's next colouring takes its last one's place, laid over the flash");
        layers.Show("over", null);
        layers.ShowOn(body);
        Expect.Equal("111111", body.Shown);
        Expect.Equal("plain", layers.Shown("suit"));
        Expect.Equal(null, layers.Shown("over"));
    }

    /// <summary>What lasts is asked anew only when what is shown has changed, and only the pictures it shows are coloured.</summary>
    [Check]
    public void WhatLastsIsAskedOnlyWhenTheLayersChange()
    {
        var layers = new ColourLayers(Named(), "hero", "suit", "over");
        var body = new Recorded();
        layers.Show("suit", "plain");
        layers.ShowOn(body);
        layers.ShowOn(body);
        layers.Show("suit", "plain");
        layers.ShowOn(body);
        Expect.Equal(1, body.Asked);
        layers.Show("over", "elsewhere");
        layers.ShowOn(body);
        Expect.Equal(2, body.Asked);
        Expect.Equal("111111", body.Shown, "a colouring of pictures it does not show changes nothing of it");
        var shot = new Recorded();
        layers.ShowOnThose([shot]);
        layers.ShowOnThose([shot]);
        Expect.Equal(1, shot.Asked);
        layers.ShowAloneOn("glow_1", shot);
        Expect.Equal("333333", shot.Shown);
    }

    /// <summary>Colourings shown in turn hold each for its updates, go round where they do, and end where they do not.</summary>
    [Check]
    public void ColouringsShownInTurnHoldGoRoundAndEnd()
    {
        var round = new ColouringStepsPlay(ColouringSteps.Of([new("a", 2), new("b", 1)], 0, "A glow"));
        Expect.Equal("a,,b,a,,b", string.Join(',', Enumerable.Range(0, 6).Select(_ => round.Step())));
        var once = new ColouringStepsPlay(ColouringSteps.Of([new("a", 1), new("b", 2)], null, "A flash"));
        Expect.Equal("a,b,,", string.Join(',', Enumerable.Range(0, 4).Select(_ => once.Step())));
        Expect.True(once.HasEnded);
        Expect.Equal("b", once.Shown);
        ColouringSteps kept = ColouringSteps.Of([new("a", 1), new("b", 1), new("c", 1)], 1, "A pulse");
        int place = 0;
        Expect.Equal("a,b,c,b,c", string.Join(',', Enumerable.Range(0, 5).Select(_ => kept.Next(ref place))));
        Expect.Equal("c", kept.At(7).Colouring);
        Expect.Equal(1, kept.After(2));
    }
}
