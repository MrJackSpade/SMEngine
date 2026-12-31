using Engine.Actors.Components;
using Engine.Shared;
using Engine.World;
using Engine.World.Effects;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of what the rain says of its drops, and of whom a light thrown from behind the room's front falls on.</summary>
public sealed partial class RainChecks
{
    /// <summary>
    /// The drops falling are given in the room, each a line of its sheet's length going down; none are while the overlay's own
    /// pictures show in the rain's place, nor by rain that does not fall.
    /// </summary>
    [Check]
    public void TheRainGivesTheDropsItShowsFalling()
    {
        using var world = new StandInWorld("................", "................", "................", "................", "................", "################");
        Condition always = new() { Kind = ConditionKind.None }, never = new() { Kind = ConditionKind.Any };
        ParticleRain falls = world.Place(new ParticleRain { Name = "Rain", AlwaysWhen = always, OwnPicturesWhen = always }, 0, 0);
        ParticleRain dry = world.Place(new ParticleRain { Name = "Dry", AlwaysWhen = never, OwnPicturesWhen = never }, 0, 0);
        world.Setup();
        Expect.True(!falls.FallingDrops().Any(), "none is given before any is laid over the display");

        foreach (ParticleRain rain in new[] { falls, dry })
            rain.Step(world.Room.Terrain);
        (Vector2 Tip, Vector2 Falls, float Length)[] drops = [.. falls.FallingDrops()];
        Expect.True(drops.Length > 0, "the drops falling are given");
        Expect.True(drops.All(drop => drop.Tip.X >= 0 && drop.Tip.X < world.Room.Terrain.WidthInPixels), "none is past the room's sides");
        Expect.True(drops.All(drop => drop.Falls.Y > 0 && Math.Abs(drop.Falls.Length() - 1) < 0.001f), "each falls down, its way one pixel long");
        Expect.Equal(2, drops.Select(drop => drop.Length).Distinct().Count());
        Expect.True(!dry.FallingDrops().Any(), "rain that does not fall gives none");

        world.Session.Light.Switch(Look.InDepth, false);
        Expect.True(!falls.FallingDrops().Any(), "with its own pictures shown in its place it gives none");
    }

    /// <summary>A thing whose body is the two solid tiles laid at the middle of the room, now <see cref="Down"/> from there.</summary>
    private sealed partial class Carrier : Node2D, ICarriesGround
    {
        public int Down { get; set; }

        public PixelRect GroundAtRest => new(16, 32, 32, 16);

        public (int Right, int Down) FromRest => (0, Down);
    }

    /// <summary>
    /// The terrain that is a thing's body is met where the thing is and not where it is laid while the thing is away; the room's
    /// other ground stays, and with the thing at rest all of it is as it is laid.
    /// </summary>
    [Check]
    public void GroundAThingCarriesIsMetWhereTheThingIs()
    {
        using var world = new StandInWorld("......", "......", ".##...", "......", "......", "######");
        Carrier carrier = world.Place(new Carrier { Name = "Carrier" }, 0, 0);
        world.Setup();
        var ground = new CarriedGround(world.Room);
        bool Solid(int x, int y) => ground.IsSolidAt(world.Room.Terrain, new Vector2(x, y));

        ground.Follow();
        Expect.True(Solid(24, 40), "at rest its body is where it is laid");

        carrier.Down = -20;
        ground.Follow();
        Expect.False(Solid(24, 40), "away, nothing is where it is laid");
        Expect.False(Solid(24, 11), "nor above it");
        Expect.True(Solid(24, 12) && Solid(24, 27), "its body is where it is");
        Expect.False(Solid(24, 28), "and no further down");
        Expect.False(Solid(50, 20), "nor to its side");
        Expect.True(Solid(24, 88), "the room's own ground stays");

        Expect.True(ground.CarrierAt(world.Room.Terrain, new Vector2(24, 20)) is { } carried && ground.MovedBy(carried) == new Vector2(0, -20), "its body moved as it did");
        Expect.True(ground.CarrierAt(world.Room.Terrain, new Vector2(24, 88)) is null, "no thing carries the room's own ground");

        // Partly over where it rests, it is solid there where it is and open where it is not.
        carrier.Down = -8;
        ground.Follow();
        Expect.True(Solid(24, 36), "where it overlaps its place at rest it is solid");
        Expect.False(Solid(24, 44), "below it, it is open");
    }

    /// <summary>
    /// Light thrown from behind the front falls on a thing's picture but not on that of the thing that throws it, on which
    /// every other light still falls.
    /// </summary>
    [Check]
    public void AThrownLightDoesNotFallOnWhatThrowsIt()
    {
        using var visual = new ActorVisual();
        visual._Process(0);
        Expect.Equal(BehindFront.Lit, visual.LightMask);

        visual.ThrowsLight = true;
        visual._Process(0);
        Expect.Equal(0, visual.LightMask & BehindFront.Mask);
        Expect.Equal(BehindFront.Lit & ~BehindFront.Mask, visual.LightMask & BehindFront.Lit, "every other light falls on it still");
        Expect.True((visual.LightMask & BehindFront.Thrower) != 0, "and one that is to reach the thrower too can");
        var lamp = new PointLight2D();
        BehindFront.Throw(lamp);
        Expect.Equal(0, lamp.RangeItemCullMask & visual.LightMask);
        lamp.Free();
    }
}
