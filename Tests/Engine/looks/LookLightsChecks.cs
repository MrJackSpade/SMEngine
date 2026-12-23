using Engine.Actors.Components;
using Engine.Looks;
using Engine.Tests.World;
using Engine.World;
using Godot;

namespace Engine.Tests.Looks;

/// <summary>
/// The lights a look makes (#5311, <see cref="LookLights"/>, <c>pen:light</c>): a node for each light asked for in a frame,
/// with the values asked at the share every light is given, written only where they changed, off where none is asked for,
/// dark with LIGHTING off, and steadied by SOFT FLASHES; a pen asked for none has none.
/// </summary>
public sealed class LookLightsChecks
{
    /// <summary>The colour most lights here are asked for in.</summary>
    private static readonly Color Amber = new(1, 0.5f, 0.25f);

    /// <summary>
    /// Runs <paramref name="check"/> with a world's light whose host is in the scene tree, so that it shows lights as LIGHTING
    /// says, and a node under it to make lights under, as a pen; on a canvas layer of its own, and freed after.
    /// </summary>
    /// <param name="check">What is run, given the light and the node.</param>
    private static void InTheTree(Action<WorldLight, Node2D> check)
    {
        var layer = new CanvasLayer();
        var host = new Node2D();
        layer.AddChild(host);
        TestRunner.Stage.AddChild(layer);
        try
        {
            var world = new WorldLight(host);
            var pen = new Node2D();
            host.AddChild(pen);
            check(world, pen);
        }
        finally
        {
            layer.Free();
        }
    }

    /// <summary>The nodes of a pen's lights, on or off, in the order they were made.</summary>
    /// <param name="pen">The pen, or the node that stands for one.</param>
    private static PointLight2D[] LightsUnder(Node pen) => [.. pen.GetChildren().OfType<PointLight2D>()];

    /// <summary>
    /// A round light with shadows, in the air, has one node with each value it was asked for, half as strong where lights are
    /// given half; asked for next as a plain one and with a flat oval beside it, the two nodes have the values of each.
    /// </summary>
    [Check]
    public void ALightAskedForHasOneNodeWithExactlyTheValuesAskedAtTheShareEveryLightIsGiven() => InTheTree((world, pen) =>
    {
        world.Darkness = 0.5f;
        var lights = new LookLights(pen, world);
        lights.Begin(1);
        lights.Light(new Vector2(40, 50), Amber, 2, 64, new LightOptions(null, true, true));
        lights.Settle();

        PointLight2D light = LightsUnder(pen).Single();
        Expect.True(light.Enabled);
        Expect.Equal(new Vector2(40, 50), light.Position);
        Expect.Equal(Amber, light.Color);
        Expect.Equal(1f, light.Energy);
        Expect.True(ReferenceEquals(LightPictures.Round, light.Texture), "a round light casts the round glow");
        Expect.Equal(0.5f, light.TextureScale);
        Expect.Equal(Vector2.One, light.Scale);
        Expect.Equal(40f, light.Height);
        Expect.True(light.ShadowEnabled);
        Expect.Equal(Light2D.ShadowFilterEnum.Pcf5, light.ShadowFilter);
        Expect.Equal(1 | AirLight.Mask | AirLight.FrontMask, light.RangeItemCullMask);
        Expect.Equal(1 | BlocksLight.Mask | AirLight.Mask | AirLight.FrontMask, light.ShadowItemCullMask);
        Expect.True(LightFields.Reaches(light, BehindFront.Lit) && LightFields.Reaches(light, AirLight.Mask), "it is in the fields of the rock and the air");

        // Then a flat oval after it, with no shadows and not in the air; the first asked again with neither.
        lights.Begin(2);
        lights.Light(new Vector2(40, 50), Amber, 2, 64, null);
        lights.Light(new Vector2(100, 80), Colors.White, 3, 96, new LightOptions(32, null, null));
        lights.Settle();
        PointLight2D[] both = LightsUnder(pen);
        Expect.Equal(2, both.Length);
        Expect.True(!both[0].ShadowEnabled && both[0].RangeItemCullMask == 1 && both[0].ShadowItemCullMask == (1 | BlocksLight.Mask), "the first casts no shadow and is not in the air");
        PointLight2D oval = both[1];
        Expect.Equal(new Vector2(100, 80), oval.Position);
        Expect.Equal(1.5f, oval.Energy);
        Expect.True(ReferenceEquals(LightPictures.Flat, oval.Texture), "a flat oval casts the flat glow");
        Expect.Equal(0.75f, oval.TextureScale);
        Expect.Equal(new Vector2(1, 1 / 3f), oval.Scale);
        Expect.False(oval.ShadowEnabled);
        Expect.True(LightFields.Reaches(oval, BehindFront.Lit) && !LightFields.Reaches(oval, AirLight.Mask), "it lights the rock and not the air");
    });

    /// <summary>A light's node changed from outside stays so while the same light is asked for, as nothing is written; in a frame that asks for none it is off and in no field.</summary>
    [Check]
    public void ALightAskedForAgainUnchangedWritesNothingAndOneNotAskedForIsOff() => InTheTree((world, pen) =>
    {
        var lights = new LookLights(pen, world);
        void Ask(long update)
        {
            lights.Begin(update);
            lights.Light(new Vector2(40, 50), Amber, 2, 64, new LightOptions(16, true, false));
            lights.Settle();
        }

        // Its node's values changed by another's hand stay as that left them: asked for again as it was, none is written over them.
        Ask(1);
        PointLight2D light = LightsUnder(pen).Single();
        (light.Position, light.Color, light.Energy, light.TextureScale) = (new Vector2(1, 2), Colors.Red, 9, 3);
        (light.Texture, light.Scale, light.ShadowEnabled, light.RangeItemCullMask, light.ShadowItemCullMask) = (null, new Vector2(4, 5), false, 64, 32);
        Ask(2);
        Ask(3);
        Expect.Equal((new Vector2(1, 2), Colors.Red, 9f, 3f), (light.Position, light.Color, light.Energy, light.TextureScale));
        Expect.Equal((true, new Vector2(4, 5), false, 64, 32), (light.Texture is null, light.Scale, light.ShadowEnabled, light.RangeItemCullMask, light.ShadowItemCullMask));

        lights.Begin(4);
        lights.Settle();
        Expect.False(light.Enabled, "asked for in no frame, it is off");
        Expect.False(LightFields.Reaches(light, BehindFront.Lit), "and in no field");
    });

    /// <summary>With LIGHTING switched off a light there already and one made since are both unseen and in no field, and both seen once it is on.</summary>
    [Check]
    public void WithLightingOffALightIsDarkAsTheGamesOwnAre() => InTheTree((world, pen) =>
    {
        var lights = new LookLights(pen, world);
        lights.Begin(1);
        lights.Light(new Vector2(40, 50), Amber, 2, 64, new LightOptions(null, true, true));
        lights.Settle();
        world.Switch(Look.Lighting, false);
        lights.Begin(2);
        lights.Light(new Vector2(40, 50), Amber, 2, 64, new LightOptions(null, true, true));
        lights.Light(new Vector2(90, 50), Amber, 2, 64, null);
        lights.Settle();
        foreach (PointLight2D light in LightsUnder(pen))
        {
            Expect.False(light.IsVisibleInTree(), $"{light.Name} is not shown with LIGHTING off");
            Expect.False(LightFields.Reaches(light, BehindFront.Lit), $"{light.Name} is in no field");
        }

        world.Switch(Look.Lighting, true);
        Expect.True(LightsUnder(pen).All(light => light.IsVisibleInTree()), "each is shown again with LIGHTING on");
    });

    /// <summary>With SOFT FLASHES off each frame's light is as strong as it was asked for, whatever the last was, and out when not asked for.</summary>
    [Check]
    public void WithSoftFlashesOffALightJumpsAndGoesOutAtOnce() => InTheTree((world, pen) =>
    {
        var lights = new LookLights(pen, world);
        PointLight2D Frame(long update, float? strength)
        {
            lights.Begin(update);
            if (strength is { } asked)
                lights.Light(new Vector2(40, 50), Amber, asked, 64, null);
            lights.Settle();
            return LightsUnder(pen).Single();
        }

        Expect.Equal(2.5f, Frame(1, 2.5f).Energy);
        Expect.Equal(0.5f, Frame(2, 0.5f).Energy);
        Expect.False(Frame(3, null).Enabled, "not asked for, it goes out at once");
    });

    /// <summary>With SOFT FLASHES on a light comes up over five updates, goes down and out as slowly, moves once an update however many frames ask, and has its colour move a fifth of a channel.</summary>
    [Check]
    public void WithSoftFlashesOnALightMovesAFifthOfItsPeakOnceAnUpdateAndFadesOutAfter() => InTheTree((world, pen) =>
    {
        world.SoftensFlashes = true;
        var lights = new LookLights(pen, world);
        PointLight2D Frame(long update, float? strength, Color colour)
        {
            lights.Begin(update);
            if (strength is { } asked)
                lights.Light(new Vector2(40, 50), colour, asked, 64, null);
            lights.Settle();
            return LightsUnder(pen).Single();
        }

        // From the dark to its full 2.5 a fifth of it an update, asked twice on one update and moving once; then asked for 1,
        // down a fifth of its peak; then asked for no more, fading a fifth an update and out.
        var shown = new List<string>();
        (long Update, float? Strength)[] frames = [(1, 2.5f), (1, 2.5f), (2, 2.5f), (3, 2.5f), (4, 2.5f), (5, 2.5f), (6, 1), (7, null), (8, null), (9, null), (10, null)];
        foreach ((long update, float? strength) in frames)
        {
            PointLight2D light = Frame(update, strength, Amber);
            shown.Add(light.Enabled ? light.Energy.ToString(System.Globalization.CultureInfo.InvariantCulture) : "out");
        }

        Expect.Equal("0.5 0.5 1 1.5 2 2.5 2 1.5 1 0.5 out", string.Join(" ", shown));

        // Its colour, out of the dark, shows as it is, and then moves a fifth of a full channel an update.
        Expect.Equal(Amber, Frame(11, 2.5f, Amber).Color);
        Color next = Frame(12, 2.5f, new Color(0, 0.5f, 1)).Color;
        Expect.True(Mathf.IsEqualApprox(next.R, 0.8f) && Mathf.IsEqualApprox(next.G, 0.5f) && Mathf.IsEqualApprox(next.B, 0.45f), $"it shows {next}");
    });

    /// <summary>A room with ground from 80 down.</summary>
    private static readonly string[] Rows = ["................", "................", "................", "................", "................", "################"];

    /// <summary>A mod's look that asks one pen for a light has a node there with the values its code gave, and none under the pen it asked for a rectangle alone.</summary>
    [Check]
    public void APensCodeMakesALightWithTheValuesItAsksAndAPenAskedForNoneHasNoLight()
    {
        using var mod = new LookMod("lit", """{ "of": "rooms", "pens": { "lamp": { "depth": "things" }, "plain": { "depth": "things" } }, "code": "looks/lit/look.luau" }""", """
            return {
                draw = function(self)
                    self:pen("lamp"):light(40, 50, 96, 1.5, 0.25, 0.5, 0.75, { down = 24, shadows = true, air = true })
                    self:pen("plain"):rect(0, 0, 8, 8)
                end,
            }
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Session.Content.LayOver([mod.Folder]);
        LookShaders.Check(world.Session.Content, world.Session.Definition.AllLookPieces);
        world.Setup();
        world.Session.DrawLooks();

        Node Pen(string name) => world.Room.FindChild(name, recursive: true, owned: false) ?? throw new CheckFailedException($"the look has its pen \"{name}\"");
        PointLight2D light = LightsUnder(Pen("lamp")).Single();
        Expect.True(light.Enabled);
        Expect.Equal(new Vector2(40, 50), light.Position);
        Expect.Equal(new Color(0.25f, 0.5f, 0.75f), light.Color);
        Expect.Equal(1.5f * world.Session.Light.Given, light.Energy);
        Expect.True(ReferenceEquals(LightPictures.Flat, light.Texture), "a flat oval casts the flat glow");
        Expect.Equal(0.75f, light.TextureScale);
        Expect.Equal(new Vector2(1, 0.25f), light.Scale);
        Expect.True(light.ShadowEnabled);
        Expect.Equal(1 | AirLight.Mask | AirLight.FrontMask, light.RangeItemCullMask);
        Expect.Equal(0, LightsUnder(Pen("plain")).Length);
    }
}
