using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.Actors;
using Engine.World;
using Engine.World.Effects;

namespace Engine.Tests.World;

/// <summary>
/// Checks of what goes through a liquid being watched for its look (<see cref="LiquidStir"/>): the player's way, splashes and
/// body only where they meet the liquid, the enemies' wherever it is, and nothing carried over from before it was forgotten.
/// </summary>
public sealed class LiquidStirChecks
{
    /// <summary>A room open from top to bottom but for its ground.</summary>
    private static readonly string[] Rows = [.. Enumerable.Repeat("....................", 11), "####################"];

    /// <summary>How far down the room the water's surface lies.</summary>
    private const int Surface = 80;

    /// <summary>How far across the room the enemy stands, well away from the player.</summary>
    private const int EnemyX = 240;

    /// <summary>
    /// The player and an enemy both go up out of water held back from the player: the enemy alone splashes and lies in it. Let in,
    /// it has the player's way, splash and body too.
    /// </summary>
    [Check]
    public void LiquidHeldBackFromThePlayerIsStirredByTheEnemiesAloneUntilItIsLetIn()
    {
        using StandInWorld world = Filled(heldBack: true, out Liquid water);
        StandInEnemy enemy = world.Place(new StandInEnemy { Name = "Guard" }, EnemyX, Surface);
        world.Setup();
        var stir = new LiquidStir(LiquidStir.Water, new SwimTrail());

        void Rise()
        {
            for (int y = Surface + 40; y >= Surface - 40; y -= 4)
            {
                // The look clock, by which an enemy is followed from one update to the next, runs with the session where the
                // room was played.
                world.Step(1);
                world.Session.Step(new GameInput([], []));
                enemy.Position = PixelPosition.FromWhole(EnemyX, y);
                Watch(world, water, stir, 40, y);
            }
        }

        Rise();
        Expect.Equal(-1.0, stir.WayUntil);
        Expect.True(stir.Splashes.Any(static splash => splash.High > 0), "the enemy splashes");
        Expect.True(stir.Splashes.All(static splash => splash.High == 0 || Math.Abs(splash.X - EnemyX) < 20), "the enemy alone splashes");
        Expect.True(stir.Bodies.Count == 1 && Math.Abs(stir.Bodies[0].X - EnemyX) < 20, "the enemy alone lies in it");

        water.LetIn();
        Rise();
        Expect.True(stir.WayUntil > 0, "let in, the player leaves their way through it");
        Expect.True(stir.Splashes.Any(static splash => splash.High > 0 && Math.Abs(splash.X - 40) < 20), "let in, the player splashes");
        Expect.Equal(2, stir.Bodies.Count);
    }

    /// <summary>Four pixels swum before the player is forgotten count for nothing after: a point of their way takes the whole five again.</summary>
    [Check]
    public void WhatThePlayerSwamBeforeTheyWereForgottenLaysNoPointOfTheirWayAfter()
    {
        using StandInWorld world = Filled(heldBack: false, out Liquid water);
        world.Setup();
        var stir = new LiquidStir(LiquidStir.Water, new SwimTrail());
        const int deep = Surface + 40;
        Watch(world, water, stir, 40, deep);
        Watch(world, water, stir, 44, deep);
        stir.Forget();
        Watch(world, water, stir, 44, deep);
        Watch(world, water, stir, 48, deep);
        Expect.Equal(-1.0, stir.WayUntil);
        Watch(world, water, stir, 49, deep);
        Expect.True(stir.WayUntil > 0, "five pixels on, a point is laid");
    }

    /// <summary>Five pixels waded before the player is forgotten count for nothing after: spray takes the whole six again.</summary>
    [Check]
    public void WhatThePlayerWadedBeforeTheyWereForgottenThrowsNoSprayAfter()
    {
        using StandInWorld world = Filled(heldBack: false, out Liquid water);
        world.Setup();
        var stir = new LiquidStir(LiquidStir.Water, new SwimTrail());
        Watch(world, water, stir, 40, Surface);
        Watch(world, water, stir, 45, Surface);
        stir.Forget();
        Watch(world, water, stir, 45, Surface);
        Watch(world, water, stir, 50, Surface);
        Expect.Equal(-1.0, stir.SplashesUntil);
        Watch(world, water, stir, 51, Surface);
        Expect.True(stir.Splashes.Any(static splash => splash.High > 0 && splash.Spray), "six pixels on, spray is thrown");
    }

    /// <summary>A world of <see cref="Rows"/> with <paramref name="water"/> in it, not yet set up.</summary>
    private static StandInWorld Filled(bool heldBack, out Liquid water)
    {
        StandInWorld world = new StandInWorld(Rows).StartAt(40, 176);
        world.Assets.With("water.json", """{ "name": "water" }""");
        water = world.Place(new Liquid { Name = "Water", TypeFile = "water.json", LowSurface = Surface, HighSurface = Surface, HeldBack = heldBack }, 0, 0);
        return world;
    }

    /// <summary>The player, their middle put at a place, is watched there for an update, and a frame of it settled.</summary>
    private static void Watch(StandInWorld world, Liquid water, LiquidStir stir, int x, int y)
    {
        world.Player.Position = PixelPosition.FromWhole(x, y);
        stir.Watch(water, world.Room);
        stir.Settle(asked: true);
    }
}
