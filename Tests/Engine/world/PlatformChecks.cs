using Engine.Actors;
using Engine.Collision;
using Engine.Shared;
using Engine.World.Objects;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of a platform: a solid that moves along its line by its settings and takes whoever stands on it along.</summary>
public sealed class PlatformChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private static Platform PlatformIn(StandInWorld world, Platform platform, int x, int y)
    {
        StandInWorld.AddCollider(platform, ColliderRole.Solid, new PixelRect(-16, -4, 32, 8));
        return world.Place(platform, x, y);
    }

    [Check]
    public void APlatformSetOffAtOnceGoesToItsFarEndAndStaysThere()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 72);
        Platform platform = PlatformIn(world, new Platform { Name = "Lift", Travels = new Vector2I(0, -16), Speed = 2 }, 160, 60);
        world.Setup();
        world.Step(20);
        Expect.Equal(44, platform.Position.Y.Whole);
        Expect.Equal(Platform.Doing.AtFarEnd, platform.Does);
    }

    [Check]
    public void APlatformThatRestsAtEachEndShuttles()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 72);
        Platform platform = PlatformIn(world, new Platform { Name = "Lift", Travels = new Vector2I(16, 0), Speed = 4, RestsAtFarEnd = 2, RestsAtHome = 2 }, 160, 40);
        world.Setup();
        bool reachedFarEnd = false, cameHome = false;
        for (int update = 0; update < 40; update++)
        {
            world.Step(1);
            reachedFarEnd |= platform.Position.X.Whole == 176;
            cameHome |= reachedFarEnd && platform.Position.X.Whole == 160;
        }

        Expect.True(reachedFarEnd, "it reaches the far end of its line");
        Expect.True(cameHome, "and comes home again");
    }

    [Check]
    public void APlatformToldToStartSetsOffOnlyThen()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 72);
        Platform platform = PlatformIn(world, new Platform { Name = "Lift", Begins = Platform.Beginning.Told, Travels = new Vector2I(0, -8), Speed = 1 }, 160, 60);
        world.Setup();
        world.Step(5);
        Expect.Equal(60, platform.Position.Y.Whole);
        platform.Triggered(Platform.Start);
        world.Step(3);
        Expect.True(platform.Position.Y.Whole < 60);
        Expect.Throws<InvalidOperationException>(() => platform.Triggered("dance"));
    }

    [Check]
    public void APlatformTakesWhoeverStandsOnItAlong()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(160, 40);
        Platform platform = PlatformIn(world, new Platform { Name = "Lift", Begins = Platform.Beginning.StoodOn, Travels = new Vector2I(0, -16), Speed = 1 }, 160, 64);
        world.Setup();
        world.StepUntilLanded();
        Expect.Equal(60, world.Player.BodyRect.Bottom);

        world.Step(30);
        Expect.Equal(48, platform.Position.Y.Whole);
        Expect.Equal(44, world.Player.BodyRect.Bottom);
    }
}
