using Engine.Actors.Movement;
using Engine.Shared;
using Engine.Tests.World;
using Engine.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of the shared ways of moving, each as its mover would be seen to move.</summary>
public sealed class MovementChecks
{
    /// <summary>A room sixteen tiles by six, closed all round, its floor's top at pixel 80.</summary>
    private static readonly string[] Boxed =
    [
        "################", "#..............#", "#..............#", "#..............#", "#..............#", "################",
    ];

    /// <summary>A hop takes its mover up and on to the way it faces, and lands it on the pixel it left, on the ground.</summary>
    [Check]
    public void AHopLeapsLandsAndWaits()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Hopper", StartsFacing = Facing.Right }, 100, 72);
        world.Setup();
        var hop = new Hop { WaitUpdates = 5, AcrossSpeed = Pixels.FromWhole(1), UpSpeed = Pixels.FromWhole(3) };

        Pixels highest = enemy.Position.Y;
        bool landed = false;
        for (int update = 0; update < 200 && !landed; update++)
        {
            landed = hop.Step(enemy).Finished;
            if (enemy.Position.Y < highest)
                highest = enemy.Position.Y;
        }

        Expect.True(landed);
        Expect.True(highest < Pixels.FromWhole(60));

        // It lands on the pixel it left, at that pixel's far end: a hop's moves are tried where they end.
        Expect.Equal(72, enemy.Position.Y.Whole);
        Expect.True(enemy.Position.X > Pixels.FromWhole(100));
        Expect.False(hop.IsInAir);
    }

    /// <summary>A crawler set clockwise on a lone tile goes all the way round it, clinging to each of its faces in turn and never leaving them.</summary>
    [Check]
    public void ASurfaceCrawlGoesRoundTheOutsideOfABlock()
    {
        // A single solid tile in open space, at pixels 64 through 79 across and 32 through 47 down.
        using var world = new StandInWorld(
            "................", "................", "....#...........", "................", "................", "################")
            .StartAt(20, 80);
        var enemy = new StandInEnemy { Name = "Crawler" };
        world.Place(enemy, 72, 28);
        world.Setup();
        // An 8 by 8 body sitting on top of the tile.
        foreach (Engine.Collision.Collider collider in EntityNode.CollidersOf(enemy))
            collider.Rect = new PixelRect(-4, -4, 8, 8);
        var crawl = new SurfaceCrawl { Speed = Pixels.FromWhole(1) };
        crawl.Start(SurfaceCrawl.Clings.Below, clockwise: true);

        var sides = new List<SurfaceCrawl.Clings> { crawl.Side };
        for (int update = 0; update < 120; update++)
        {
            crawl.Step(enemy);
            if (sides[^1] != crawl.Side)
                sides.Add(crawl.Side);
            // It never leaves the tile's surface by more than its own size.
            Expect.True(enemy.Position.X >= Pixels.FromWhole(56) && enemy.Position.X <= Pixels.FromWhole(88));
            Expect.True(enemy.Position.Y >= Pixels.FromWhole(24) && enemy.Position.Y <= Pixels.FromWhole(56));
        }

        // Going round clockwise from the top it clings in turn to the tile's right face, underside, left face and top.
        Expect.True(sides.Count >= 5);
        Expect.Equal(SurfaceCrawl.Clings.Left, sides[1]);
        Expect.Equal(SurfaceCrawl.Clings.Above, sides[2]);
        Expect.Equal(SurfaceCrawl.Clings.Right, sides[3]);
        Expect.Equal(SurfaceCrawl.Clings.Below, sides[4]);
    }

    private static readonly string[] Ledged =
    [
        "................", "................", "................", "....####........", "................", "################",
    ];

    [Check]
    public void APatrolTurnsAtAWall()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Walker", StartsFacing = Facing.Right }, 200, 72);
        world.Setup();
        var patrol = new Patrol { Speed = Pixels.FromWhole(2) };

        bool hitWall = false;
        for (int update = 0; update < 100 && !hitWall; update++)
            hitWall = patrol.Step(enemy).HitWall;

        Expect.True(hitWall);
        Expect.Equal(Facing.Left, enemy.Facing);
        Expect.True(enemy.Position.X.Whole <= 232);
    }

    [Check]
    public void APatrolThatTurnsAtLedgesStaysOnItsGround()
    {
        // A platform from 64 to 127 across, its top at 48.
        using var world = new StandInWorld(Ledged).StartAt(20, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Walker", StartsFacing = Facing.Right }, 100, 40);
        world.Setup();
        var patrol = new Patrol { TurnsAtLedges = true };

        int edges = 0;
        for (int update = 0; update < 300; update++)
        {
            if (patrol.Step(enemy).ReachedEdge)
                edges++;
            Expect.Equal(40, enemy.Position.Y.Whole);
            Expect.True(enemy.Position.X.Whole is >= 56 and <= 136, $"it left its platform, at {enemy.Position.X.Whole}");
        }

        Expect.True(edges >= 2, $"it reached {edges} edges");
    }

    [Check]
    public void APatrolTurnsAtItsBound()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Walker", StartsFacing = Facing.Right }, 100, 72);
        world.Setup();
        var patrol = new Patrol { RightBound = 150, LeftBound = 90 };

        bool finished = false;
        for (int update = 0; update < 100 && !finished; update++)
            finished = patrol.Step(enemy).Finished;
        Expect.True(finished);
        Expect.Equal(150, enemy.Position.X.Whole);
        Expect.Equal(Facing.Left, enemy.Facing);

        finished = false;
        for (int update = 0; update < 100 && !finished; update++)
            finished = patrol.Step(enemy).Finished;
        Expect.Equal(90, enemy.Position.X.Whole);
        Expect.Equal(Facing.Right, enemy.Facing);
    }

    [Check]
    public void AWaveRisesAndFallsAboutItsHeightAsItGoesAlong()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Flyer", StartsFacing = Facing.Right }, 60, 48);
        world.Setup();
        var wave = new Wave { AcrossSpeed = Pixels.FromWhole(1), Height = Pixels.FromWhole(8), TurnPerUpdate = Heading.PerTurn / 32 };

        int lowest = 48, highest = 48;
        for (int update = 0; update < 32; update++)
        {
            wave.Step(enemy);
            lowest = Math.Max(lowest, enemy.Position.Y.Whole);
            highest = Math.Min(highest, enemy.Position.Y.Whole);
        }

        Expect.Equal(92, enemy.Position.X.Whole);
        Expect.True(lowest >= 54 && highest <= 42, $"it went from {highest} to {lowest}");
        Expect.True(Math.Abs(enemy.Position.Y.Whole - 48) <= 1, $"a whole wave left it at {enemy.Position.Y.Whole}");
    }

    [Check]
    public void ASwoopDivesItsDepthAndClimbsBackToItsPerch()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Swinger", StartsFacing = Facing.Right }, 60, 24);
        world.Setup();
        var swoop = new Swoop { Depth = 32, AcrossSpeed = Pixels.FromWhole(1) };

        // Until it is launched it stays perched.
        swoop.Step(enemy);
        Expect.Equal(24, enemy.Position.Y.Whole);

        swoop.Launch(enemy);
        int deepest = 24;
        bool perched = false;
        for (int update = 0; update < 200 && !perched; update++)
        {
            perched = swoop.Step(enemy).Finished;
            deepest = Math.Max(deepest, enemy.Position.Y.Whole);
        }

        Expect.True(perched);
        Expect.True(deepest >= 56, $"it dived to {deepest}");
        Expect.Equal(24, enemy.Position.Y.Whole);
        Expect.Equal(SwoopStage.Perched, swoop.Stage);
        Expect.True(enemy.Position.X.Whole > 60);
    }

    [Check]
    public void ASpringWaitsToBeReleasedSpringsAndComesHome()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Springer" }, 100, 72);
        world.Setup();
        var spring = new Spring { SpringsItself = false };
        Pixels home = enemy.Position.Y;

        for (int update = 0; update < 10; update++)
            spring.Step(enemy);
        Expect.Equal(home, enemy.Position.Y);

        spring.Release(enemy);
        Pixels highest = home;
        bool back = false;
        for (int update = 0; update < 300 && !back; update++)
        {
            back = spring.Step(enemy).Finished;
            if (enemy.Position.Y < highest)
                highest = enemy.Position.Y;
        }

        Expect.True(back);
        Expect.True(highest < home - Pixels.FromWhole(20), $"it sprang to {highest}");
        Expect.Equal(home, enemy.Position.Y);
        Expect.Equal(SpringStage.Resting, spring.Stage);
    }

    [Check]
    public void HomingOvershootsItsPlaceAndComesRoundWithinItsTopSpeed()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Chaser" }, 60, 48);
        world.Setup();
        var homing = new Homing { TopSpeed = Pixels.FromWhole(2) };
        PixelPosition target = PixelPosition.FromWhole(160, 48);

        bool overshot = false, cameRound = false;
        for (int update = 0; update < 300; update++)
        {
            homing.Step(enemy, target);
            Expect.True(enemy.Velocity.X.Abs() <= Pixels.FromWhole(2));
            overshot |= enemy.Position.X.Whole > 160;
            cameRound |= overshot && enemy.Velocity.X.IsNegative;
        }

        Expect.True(overshot);
        Expect.True(cameRound);
        Expect.Equal(48, enemy.Position.Y.Whole);
    }

    [Check]
    public void ABounceLosesHeightEachTimeAndComesToRest()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Bouncer" }, 100, 30);
        world.Setup();
        var bounce = new Bounce();

        int floors = 0;
        for (int update = 0; update < 3000 && !bounce.IsAtRest; update++)
        {
            if (bounce.Step(enemy).HitFloor)
                floors++;
        }

        Expect.True(bounce.IsAtRest);
        Expect.True(floors >= 3, $"it met the floor {floors} times");
        Expect.Equal(72, enemy.Position.Y.Whole);
        Expect.Equal(PixelVelocity.Zero, enemy.Velocity);
    }

    [Check]
    public void APathIsFollowedStepByStepToItsEndAndMirroredForAMoverFacingLeft()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Follower", StartsFacing = Facing.Right }, 60, 48);
        world.Setup();
        PixelOffset[] steps = [PixelOffset.FromWhole(1, 0), PixelOffset.FromWhole(1, -1), PixelOffset.FromWhole(0, 2)];
        var path = new PathFollow { Steps = steps, MirroredByFacing = true };

        Expect.False(path.Step(enemy).Finished);
        Expect.False(path.Step(enemy).Finished);
        Expect.True(path.Step(enemy).Finished);
        Expect.Equal(PixelPosition.FromWhole(62, 49), enemy.Position);

        // Over, it moves no more.
        path.Step(enemy);
        Expect.Equal(PixelPosition.FromWhole(62, 49), enemy.Position);

        path.Restart();
        enemy.Facing = Facing.Left;
        for (int update = 0; update < 3; update++)
            path.Step(enemy);
        Expect.Equal(PixelPosition.FromWhole(60, 50), enemy.Position);
    }

    [Check]
    public void ASortieComesOutFliesOffAndIsHomeAgainOnceOutOfView()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Flier", StartsFacing = Facing.Right }, 100, 72);
        world.Setup();
        var sortie = new Sortie { EmergeDistance = 16 };
        PixelPosition home = enemy.Position;

        sortie.Step(enemy);
        Expect.Equal(home, enemy.Position);

        sortie.Launch(enemy);
        for (int update = 0; update < 16; update++)
            sortie.Step(enemy);
        Expect.Equal(PixelPosition.FromWhole(100, 56), enemy.Position);
        Expect.Equal(SortieStage.Flying, sortie.Stage);

        bool back = false;
        bool leftView = false;
        for (int update = 0; update < 1000 && !back; update++)
        {
            back = sortie.Step(enemy).Finished;
            leftView |= !world.Room.IsInView(enemy.Position);
        }

        Expect.True(back);
        Expect.True(leftView);
        Expect.Equal(home, enemy.Position);
        Expect.Equal(SortieStage.Home, sortie.Stage);
    }

    [Check]
    public void AHopThatDoesNotLaunchItselfWaitsForItsOwner()
    {
        using var world = new StandInWorld(Boxed).StartAt(40, 80);
        var enemy = world.Place(new StandInEnemy { Name = "Hopper", StartsFacing = Facing.Right }, 100, 72);
        world.Setup();
        var hop = new Hop { WaitUpdates = 0, LaunchesItself = false };

        for (int update = 0; update < 50; update++)
            hop.Step(enemy);
        Expect.False(hop.IsInAir);
        Expect.Equal(PixelPosition.FromWhole(100, 72).Y.Whole, enemy.Position.Y.Whole);

        hop.Launch(enemy, new PixelVelocity(Pixels.FromWhole(-1), Pixels.FromWhole(-3)));
        Expect.True(hop.IsInAir);
        bool landed = false;
        for (int update = 0; update < 200 && !landed; update++)
            landed = hop.Step(enemy).Finished;
        Expect.True(landed);
        Expect.True(enemy.Position.X.Whole < 100);
    }
}
