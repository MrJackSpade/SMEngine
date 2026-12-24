using Engine.Input;
using Engine.Shared;
using Engine.Tests.Core;

namespace Engine.Tests.Input;

/// <summary>Checks that a whole stick bound to an input reaches play as an intent with the way it is pushed, and its angle.</summary>
public sealed class PushChecks
{
    /// <summary>An intent asked for by a stick.</summary>
    private static readonly GameAction Aim = new("aim");

    /// <summary>A scheme that walks by the left stick's ways and aims by the whole of it, as only the scheme says which counts.</summary>
    private sealed class AimingScheme : ControlScheme
    {
        /// <inheritdoc/>
        public override string Name => "aiming";

        /// <inheritdoc/>
        public override IReadOnlyList<SchemeInput> Inputs { get; } =
        [
            new SchemeInput(GameAction.Left.Name, "left", ["axis:0-"]),
            new SchemeInput(Aim.Name, "aim", [Sticks.Binding(0)], Kind: SchemeInputKind.Stick),
        ];

        /// <inheritdoc/>
        public override void Step(SchemeInputs inputs, SchemeSituation situation, SchemeIntents intents)
        {
            foreach (SchemeInput input in Inputs)
                intents.Give(new GameAction(input.Name), inputs[input.Name]);
        }
    }

    /// <summary>That scheme.</summary>
    private static readonly AimingScheme Aiming = new();

    /// <summary>The angle of a place is worked out, and the place of an angle, which is kept as it was given; the middle has none.</summary>
    [Check]
    public void APushHasItsPlaceAndItsAngle()
    {
        Expect.Equal(Heading.Of(Compass.UpRight), Push.To(181, -181).Heading);
        Expect.Equal(Heading.Down, Push.To(0, 3).Heading, "however short it is");
        Expect.Equal(null, Push.To(0, 0).Heading);
        Expect.Equal(Push.None, Push.To(0, 0));
        Heading turned = Heading.FromSteps(1234);
        Expect.Equal(turned, Push.Along(turned).Heading);
        Expect.Equal((-Push.Reach, 0), (Push.Along(Heading.Left).X, Push.Along(Heading.Left).Y));
        Expect.Throws<ArgumentOutOfRangeException>(() => Push.To(Push.Reach + 1, 0));
    }

    /// <summary>An input's push is its intent's, one asked for by a button has none, and it goes with the intent taken out and is given anew as a scheme settles it.</summary>
    [Check]
    public void AnIntentIsPushedAsTheInputThatAsksForIt()
    {
        var intents = new SchemeIntents();
        Aiming.Step(new SchemeInputs(new Dictionary<string, InputState> { ["left"] = new(true, true), ["aim"] = new(true, true, -0.5f, 0.5f) }), SchemeSituation.None, intents);
        GameInput wanted = GameInput.None.With(intents);
        Expect.Equal(Push.To(-128, 128), wanted.PushOf(Aim));
        Expect.Equal(Push.None, wanted.PushOf(GameAction.Left));
        Expect.Equal(Push.To(-128, 128), wanted.Without(GameAction.Left).With([GameAction.Jump], []).PushOf(Aim), "what else is settled leaves it");
        Expect.Equal(Push.None, wanted.Without(Aim).PushOf(Aim));
        GameInput settled = wanted.With(Aim, Push.Along(Heading.Up));
        Expect.True(settled.IsHeld(Aim) && settled.PushOf(Aim).Heading == Heading.Up, "a scheme says which way it is asked for");
    }

    /// <summary>The whole stick and its ways are each given by the one stick, the menus' left going by the left of play, and only the input on the whole of it is told how far.</summary>
    [Check]
    public void AStickPushedGivesTheInputItIsOnItsPush()
    {
        using var game = new StandInGame();
        game.Definition.Scheme = Aiming;
        ControlSchemes schemes = game.Session.Schemes;
        Expect.Equal("aim left menu_left", string.Join(" ", schemes.InputsGivenBy(new HashSet<string> { "axis:0-", "stick:0" }).Order(StringComparer.Ordinal)));
        IReadOnlyDictionary<string, Push> pushes = schemes.PushesGivenBy(new Sticks((-256, 10), (0, 256)));
        Expect.Equal("aim", string.Join(" ", pushes.Keys));
        Expect.Equal(Push.To(-256, 10), pushes["aim"]);
        Expect.Equal(0, schemes.PushesGivenBy(new Sticks((0, 0), (0, 256))).Count, "the other stick is not its");

        InputSample sample = InputSample.None with { Down = new HashSet<string> { "aim" }, Pushes = pushes };
        Expect.Equal(Push.To(-256, 10), schemes.IntentsOf(sample).PushOf(Aim));
    }

    /// <summary>On the page of buttons an input on a stick takes the whole of the stick pushed, and nothing that is no stick.</summary>
    [Check]
    public void ARowOfAStickTakesTheStickPushed()
    {
        using var game = new StandInGame();
        game.Definition.Scheme = Aiming;
        InputMapping mapping = game.Session.Schemes.Mapping;
        var page = new ButtonMapping(game.Session, () => Aiming, keepsMenuDirections: false);
        Expect.False(page.Bind("aim", "pad:9"), "a button is no stick");
        Expect.True(page.Bind("aim", "axis:3-"), "any way of a stick is the stick");
        Expect.Equal("stick:1", string.Join(",", mapping.ButtonsOf(Aiming, "aim")));
        Expect.True(page.Bind("left", "axis:2-"), "its ways may be an input's of their own");
        Expect.Equal("stick:1", string.Join(",", mapping.ButtonsOf(Aiming, "aim")));
    }
}
