using Engine.Actors;
using Engine.Collision;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.World;
using Engine.World;
using Godot;

namespace Engine.Tests.Actors;

/// <summary>Checks of hits landing: enemies and their reactions, projectiles and their settings, weapons, drops and body powers.</summary>
public sealed partial class CombatChecks
{
    /// <summary>A room sixteen tiles by six with nothing in it but a floor, whose top is at pixel 80.</summary>
    private static readonly string[] OpenRoom =
    [
        "................", "................", "................", "................", "................", "################",
    ];

    /// <summary>The kind every beam's hit has, which <see cref="ToughEnemy"/> takes half of.</summary>
    private static readonly HitKind Beam = new("beam");

    /// <summary>The kind that freezes <see cref="ToughEnemy"/> instead of killing it.</summary>
    private static readonly HitKind Ice = new("ice");

    /// <summary>The kind that, with a beam's, does <see cref="ToughEnemy"/> twice the damage.</summary>
    private static readonly HitKind Piercing = new("piercing");

    /// <summary>An enemy of a hundred health with a reaction to a beam, to piercing with it and to ice, and none to a bomb.</summary>
    private const string ToughEnemy = """
        {
          "health": 100, "contact_damage": 10,
          "reactions": {
            "beam": { "kinds": ["beam"], "damage": "half" },
            "piercing": { "kinds": ["beam", "piercing"], "damage": "double", "unhittable_updates": 5 },
            "ice": { "kinds": ["ice"], "damage": "full", "status": "frozen", "status_when": "instead_of_dying", "status_updates": 50 }
          }
        }
        """;

    /// <summary>A growing blast lands on nothing it has not reached, hits what it reaches, passes over it until its time to be hit again, and is over when its reaches are done.</summary>
    [Check]
    public void AGrowingBlastHitsWhatItReachesAndAgainOnlyAfterAWhile()
    {
        using var world = WorldWithEnemy(out StandInEnemy enemy);
        var blast = new GrowingBlast([20, 200, 200, 200], widthParts: 2, heightParts: 1, rehitAfter: 2);
        var hit = new Hit(10, HitSide.Player, new HitKind("bomb"));
        PixelPosition middle = PixelPosition.FromWhole(40, 72);

        Expect.True(blast.Grow());
        Expect.Equal(10, blast.ReachDown);
        blast.Land(world.Room, hit, middle);
        Expect.Equal(100, enemy.Health.Current);

        Expect.True(blast.Grow());
        blast.Land(world.Room, hit, middle);
        Expect.Equal(90, enemy.Health.Current);

        Expect.True(blast.Grow());
        blast.Land(world.Room, hit, middle);
        Expect.Equal(90, enemy.Health.Current);

        Expect.True(blast.Grow());
        blast.Land(world.Room, hit, middle);
        Expect.Equal(80, enemy.Health.Current);

        Expect.False(blast.Grow());
        Expect.True(blast.IsOver);
        Expect.Equal(0, blast.Land(world.Room, hit, middle).Count);
    }

    /// <summary>A beam's hit does half its damage and one of beam and piercing double, not both; and that last leaves the enemy unhittable for its five updates.</summary>
    [Check]
    public void TheReactionNamingTheMostOfAHitsKindsApplies()
    {
        using var world = WorldWithEnemy(out StandInEnemy enemy);
        Collider part = EntityNode.ColliderOf(enemy, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");

        Expect.Equal(HitResult.Hurt, enemy.TakeHit(new Hit(20, HitSide.Player, Beam), part));
        Expect.Equal(90, enemy.Health.Current);

        Expect.Equal(HitResult.Hurt, enemy.TakeHit(new Hit(20, HitSide.Player, Beam, Piercing), part));
        Expect.Equal(50, enemy.Health.Current);

        // The piercing reaction leaves it briefly unhittable.
        Expect.Equal(HitResult.Absorbed, enemy.TakeHit(new Hit(20, HitSide.Player, Beam), part));
        world.Step(6);
        Expect.Equal(HitResult.Hurt, enemy.TakeHit(new Hit(20, HitSide.Player, Beam), part));
        Expect.Equal(40, enemy.Health.Current);
    }

    /// <summary>A bomb's hit, which the enemy has no reaction to, takes all of its thirty.</summary>
    [Check]
    public void AStateShieldsAnEnemyWithAnAnswer()
    {
        using var world = WorldWithEnemy(out StandInEnemy enemy);
        Collider part = EntityNode.ColliderOf(enemy, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");

        // Shielded so, it turns back whatever hits it, and takes no harm.
        enemy.Shield = HitAnswers.Turns;
        Expect.Equal(HitResult.TurnedBack, enemy.TakeHit(new Hit(20, HitSide.Player, Beam), part));
        Expect.Equal(100, enemy.Health.Current);

        // Shielded so, a hit lands on it and does nothing.
        enemy.Shield = HitAnswers.Nothing;
        enemy.TakeHit(new Hit(20, HitSide.Player, Beam), part);
        Expect.Equal(100, enemy.Health.Current);

        // With no shield it answers as its reactions say.
        enemy.Shield = "";
        Expect.Equal(HitResult.Hurt, enemy.TakeHit(new Hit(20, HitSide.Player, Beam), part));
        Expect.Equal(90, enemy.Health.Current);
    }

    [Check]
    public void AHitWithNoMatchingReactionDoesItsFullDamage()
    {
        using var world = WorldWithEnemy(out StandInEnemy enemy);
        Collider part = EntityNode.ColliderOf(enemy, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        enemy.TakeHit(new Hit(30, HitSide.Player, new HitKind("bomb")), part);
        Expect.Equal(70, enemy.Health.Current);
    }

    /// <summary>
    /// Ice that would not kill only hurts; ice that would freezes the enemy with its health as it was, solid and not
    /// behaving, and it thaws no sooner than its fifty updates.
    /// </summary>
    [Check]
    public void AStatusInsteadOfDyingFreezesTheEnemyAndLeavesItAlive()
    {
        using var world = WorldWithEnemy(out StandInEnemy enemy);
        Collider part = EntityNode.ColliderOf(enemy, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        Collider solid = EntityNode.ColliderOf(enemy, ColliderRole.Solid) ?? throw new CheckFailedException("no solid");

        // A hit that would not kill does plain damage and no status.
        enemy.TakeHit(new Hit(40, HitSide.Player, Ice), part);
        Expect.Equal(60, enemy.Health.Current);
        Expect.False(enemy.IsFrozen);

        // A hit that would kill freezes instead.
        Expect.Equal(HitResult.Hurt, enemy.TakeHit(new Hit(500, HitSide.Player, Ice), part));
        Expect.True(enemy.IsFrozen);
        Expect.False(enemy.IsDead);
        Expect.Equal(60, enemy.Health.Current);
        Expect.True(solid.Enabled);

        int before = enemy.UpdatesBehaved;
        world.Step(10);
        Expect.Equal(before, enemy.UpdatesBehaved);

        // The status's own time does not run while the hit that began it still holds the enemy, and the turn that
        // finds the time run out is still held: it thaws some updates after its fifty, and not before them.
        int frozenFor = 10;
        while (enemy.IsFrozen)
        {
            world.Step(1);
            if (++frozenFor > 600)
                throw new CheckFailedException("The enemy did not thaw.");
        }

        Expect.True(frozenFor >= 50);
        Expect.False(solid.Enabled);
    }

    /// <summary>The player falling onto a frozen enemy lands on its top and is not hurt by it.</summary>
    [Check]
    public void AFrozenEnemyCanBeStoodOn()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(120, 40);
        world.Assets.With("enemy.json", ToughEnemy);
        var enemy = world.Place(new StandInEnemy { Name = "Enemy", DataFile = "enemy.json" }, 120, 72);
        world.Setup();
        enemy.BeginStatus(Enemy.Frozen, 500);

        world.StepUntilLanded();

        // The enemy's top is at pixel 64.
        Expect.Equal(64, world.Player.BodyRect.Bottom);
        Expect.Equal(99, world.Player.Inventory.Amount(Inventory.Energy));
    }

    /// <summary>An enemy over the player costs them its contact damage and knocks them back, from its second turn on.</summary>
    [Check]
    public void AnEnemyHurtsThePlayerItTouches()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        world.Assets.With("enemy.json", ToughEnemy);
        world.Place(new StandInEnemy { Name = "Enemy", DataFile = "enemy.json" }, 104, 72);

        // By the plain rules an enemy touches from the first turn it takes.
        world.Step(1);
        Expect.Equal(89, world.Player.Inventory.Amount(Inventory.Energy));
        Expect.True(world.Player.State is KnockedBackState);
    }

    /// <summary>A hit that kills an enemy leaves the room with none alive and that one gone at once, and out of its list an update after.</summary>
    [Check]
    public void ADestroyedEnemyLeavesTheRoomAndIsRecordedAsGone()
    {
        using var world = WorldWithEnemy(out StandInEnemy enemy);
        Collider part = EntityNode.ColliderOf(enemy, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        Expect.True(world.Room.HasLiveEnemies);

        Expect.Equal(HitResult.Destroyed, enemy.TakeHit(new Hit(500, HitSide.Player, new HitKind("bomb")), part));
        Expect.False(world.Room.HasLiveEnemies);
        Expect.True(world.Room.IsGone("Enemy"));

        world.Step(1);
        Expect.Equal(0, world.Room.Enemies.Count);
    }

    /// <summary>An enemy that may drop energy or a rocket drops nothing for a player with use for neither, and the rocket for one with room for rockets alone.</summary>
    [Check]
    public void ADropFollowsWhatThePlayerNeeds()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets
            .With("pickups/energy.json", """{ "name": "energy", "adds_to": "energy", "quantity": 5, "lasts_updates": 100 }""")
            .With("pickups/rocket.json", """{ "name": "rocket", "adds_to": "rockets", "quantity": 2, "lasts_updates": 100 }""")
            .With("enemy.json", """
                { "health": 1, "contact_damage": 0,
                  "drops": { "minor": { "pickups/energy.json": 1, "pickups/rocket.json": 1 } } }
                """);
        var first = world.Place(new StandInEnemy { Name = "First", DataFile = "enemy.json" }, 200, 72);
        var second = world.Place(new StandInEnemy { Name = "Second", DataFile = "enemy.json" }, 220, 72);
        world.Setup();

        // Full of energy and unable to hold rockets, the player has no use for either: nothing drops.
        first.Die();
        world.Step(1);
        Expect.Equal(0, world.Room.Pickups.Count);

        // Able to hold rockets, a rocket is the only useful drop.
        world.Player.Inventory.SetCapacity("rockets", 10);
        second.Die();
        world.Step(1);
        Expect.Equal(1, world.Room.Pickups.Count);
        Expect.Equal("rockets", world.Room.Pickups[0].Type.AddsTo);
    }

    /// <summary>A pickup beside the player is theirs in an update and gone the next; one out of reach is gone once its five updates are over, and gives nothing.</summary>
    [Check]
    public void APickupIsCollectedOnTouchAndOtherwiseRunsOut()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80).Setup();
        world.Assets.With("pickups/rocket.json", """{ "name": "rocket", "adds_to": "rockets", "quantity": 2, "lasts_updates": 5 }""");
        world.Player.Inventory.SetCapacity("rockets", 10);
        PickupType type = PickupType.Read(world.Assets.Library, "pickups/rocket.json");

        world.Room.Spawn(Pickups.Of(type, PixelPosition.FromWhole(42, 70)));
        world.Step(1);
        Expect.Equal(2, world.Player.Inventory.Amount("rockets"));
        world.Step(1);
        Expect.Equal(0, world.Room.Pickups.Count);

        world.Room.Spawn(Pickups.Of(type, PixelPosition.FromWhole(200, 70)));
        world.Step(7);
        Expect.Equal(0, world.Room.Pickups.Count);
        Expect.Equal(2, world.Player.Inventory.Amount("rockets"));
    }

    /// <summary>A shot of standard settings, fired from afar, does its damage once to the enemy in its way and is gone from the room.</summary>
    [Check]
    public void AShotTravelsHurtsTheEnemyItMeetsAndEnds()
    {
        using var world = WorldWithEnemy(out StandInEnemy enemy);
        var shot = Projectiles.Of(
            new Hit(30, HitSide.Player, new HitKind("bomb")), PixelPosition.FromWhole(60, 72),
            new PixelVelocity(Pixels.FromWhole(4), Pixels.Zero), new ProjectileSettings(), world.Player);
        world.Room.Spawn(shot);

        world.Step(40);

        Expect.Equal(70, enemy.Health.Current);
        Expect.True(shot.HasEnded);
        Expect.Equal(0, world.Room.Projectiles.Count);
    }

    /// <summary>
    /// #5236: a shot goes on after whoever launched it has left the game, as a diver's debris does once the diver has
    /// burrowed away; when it hurts the player, the moment is by the name the launcher had.
    /// </summary>
    [Check]
    public void AShotWhoseLauncherIsGoneHurtsThePlayerByTheLaunchersName()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Room.Rules.Add(new MomentRule { On = "player_hurt", By = "Thrower", Records = ["hurt_by_thrower"] });
        world.Setup();
        var thrower = new Godot.Node2D { Name = "Thrower" };
        var shot = Projectiles.Of(
            new Hit(10, HitSide.Enemies, new HitKind("debris")) { Source = thrower }, PixelPosition.FromWhole(60, 72),
            new PixelVelocity(Pixels.FromWhole(-4), Pixels.Zero), new ProjectileSettings(), launcher: null);
        world.Room.Spawn(shot);
        thrower.Free();

        world.Step(20);

        Expect.Equal(89, world.Player.Inventory.Amount(Inventory.Energy));
        Expect.True(world.Session.Progress.Has("hurt_by_thrower"));
    }

    /// <summary>A shot that passes through its targets does its damage to each of two enemies in a row, once each, though it is over them for many updates.</summary>
    [Check]
    public void APiercingShotGoesOnThroughAndHurtsEachEnemyOnce()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Assets.With("enemy.json", ToughEnemy);
        var first = world.Place(new StandInEnemy { Name = "First", DataFile = "enemy.json" }, 120, 72);
        var second = world.Place(new StandInEnemy { Name = "Second", DataFile = "enemy.json" }, 180, 72);
        world.Setup();
        var settings = new ProjectileSettings { MeetingTarget = ProjectileTarget.PassesThrough };
        world.Room.Spawn(Projectiles.Of(
            new Hit(30, HitSide.Player, new HitKind("bomb")), PixelPosition.FromWhole(60, 72),
            new PixelVelocity(Pixels.FromWhole(2), Pixels.Zero), settings, world.Player));

        world.Step(80);

        Expect.Equal(70, first.Health.Current);
        Expect.Equal(70, second.Health.Current);
    }

    /// <summary>An enemy a bomb's hit only strikes, doing it no harm (<see cref="HitResult.Touched"/>).</summary>
    private const string StruckEnemy = """
        {
          "health": 100, "contact_damage": 10,
          "reactions": { "bomb": { "kinds": ["bomb"], "damage": "none", "touches": true } }
        }
        """;

    /// <summary>
    /// A hit an enemy's reaction says only strikes it does it no harm and shows no dud: a shot that goes on through
    /// what it hurts goes on through it to the next, and one that does not is gone on it (#4704).
    /// </summary>
    [Check]
    public void AShotThatOnlyStrikesAnEnemyGoesOnThroughItAsThroughOneItHurts()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Assets.With("struck.json", StruckEnemy);
        world.Assets.With("enemy.json", ToughEnemy);
        var struck = world.Place(new StandInEnemy { Name = "Struck", DataFile = "struck.json" }, 120, 72);
        var behind = world.Place(new StandInEnemy { Name = "Behind", DataFile = "enemy.json" }, 180, 72);
        world.Setup();
        Collider part = EntityNode.ColliderOf(struck, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        Expect.Equal(HitResult.Touched, struck.TakeHit(new Hit(30, HitSide.Player, new HitKind("bomb")), part));

        var piercing = new ProjectileSettings { MeetingTarget = ProjectileTarget.PassesThrough };
        world.Room.Spawn(Projectiles.Of(
            new Hit(30, HitSide.Player, new HitKind("bomb")), PixelPosition.FromWhole(60, 72),
            new PixelVelocity(Pixels.FromWhole(2), Pixels.Zero), piercing, world.Player));
        world.Step(80);
        Expect.Equal(100, struck.Health.Current);
        Expect.Equal(70, behind.Health.Current);

        var ending = Projectiles.Of(
            new Hit(30, HitSide.Player, new HitKind("bomb")), PixelPosition.FromWhole(60, 72),
            new PixelVelocity(Pixels.FromWhole(2), Pixels.Zero), new ProjectileSettings(), world.Player);
        world.Room.Spawn(ending);
        world.Step(80);
        Expect.True(ending.HasEnded, "a shot that does not go through what it hurts is gone on what it strikes");
        Expect.Equal(100, struck.Health.Current);
        Expect.Equal(70, behind.Health.Current);
    }

    /// <summary>A shot of standard settings ends before the wall in its way, and one set to pass through terrain is beyond it and going.</summary>
    [Check]
    public void AShotMeetingAWallEndsOrPassesThroughAsItsSettingsSay()
    {
        string[] walled = ["................", "................", "................", "........#.......", "........#.......", "################"];

        using (var stops = new StandInWorld(walled).StartAt(24, 80).Setup())
        {
            var shot = Projectiles.Of(new Hit(1, HitSide.Player, Beam), PixelPosition.FromWhole(60, 72),
                new PixelVelocity(Pixels.FromWhole(4), Pixels.Zero), new ProjectileSettings(), stops.Player);
            stops.Room.Spawn(shot);
            stops.Step(30);
            Expect.True(shot.HasEnded);
            Expect.True(shot.Position.X < Pixels.FromWhole(128));
        }

        using var passes = new StandInWorld(walled).StartAt(24, 80).Setup();
        var through = Projectiles.Of(new Hit(1, HitSide.Player, Beam), PixelPosition.FromWhole(60, 72),
            new PixelVelocity(Pixels.FromWhole(4), Pixels.Zero),
            new ProjectileSettings { MeetingTerrain = ProjectileTerrain.PassesThrough, ViewMargin = -1 }, passes.Player);
        passes.Room.Spawn(through);
        passes.Step(30);
        Expect.False(through.HasEnded);
        Expect.True(through.Position.X > Pixels.FromWhole(150));
    }

    /// <summary>A shot set to hit the terrain it ends on breaks a block that breaks to a shot.</summary>
    [Check]
    public void AShotThatHitsTerrainBreaksTheBlockItMeets()
    {
        using var world = new StandInWorld(
            "................", "................", "................", "................", "........S.......", "################")
            .StartAt(24, 80).Setup();
        world.Room.Spawn(Projectiles.Of(new Hit(1, HitSide.Player, new HitKind("shot")), PixelPosition.FromWhole(60, 72),
            new PixelVelocity(Pixels.FromWhole(4), Pixels.Zero),
            new ProjectileSettings { MeetingTerrain = ProjectileTerrain.EndsAndHits }, world.Player));
        world.Step(30);
        Expect.True(world.Room.Terrain.Blocks[0].Broken);
    }

    /// <summary>A shot that meets nothing and lasts five updates is still going after four and has ended after six.</summary>
    [Check]
    public void AShotLastsOnlyAsLongAsItsSettingsSay()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80).Setup();
        var shot = Projectiles.Of(new Hit(1, HitSide.Player, Beam), PixelPosition.FromWhole(60, 40),
            new PixelVelocity(Pixels.FromParts(0, 1000), Pixels.Zero), new ProjectileSettings { LastsUpdates = 5 }, world.Player);
        world.Room.Spawn(shot);
        world.Step(4);
        Expect.False(shot.HasEnded);
        world.Step(2);
        Expect.True(shot.HasEnded);
    }

    /// <summary>A shot going a pixel an update leaves nothing for three updates, its first puff on the fourth and one each second update after, two pixels apart.</summary>
    [Check]
    public void AShotLeavesItsTrailWhereItWasAsEachUpdateBegan()
    {
        using var world = new StandInWorld(OpenRoom);
        world.Assets
            .With("shot.json", """{ "steps": [ { "picture": "", "updates": 1 } ], "loops_to": 0 }""")
            .With("smoke.json", """{ "steps": [ { "picture": "", "updates": 100 } ] }""")
            .With("trail_right.json", """{ "first_after": 4, "every": 2, "steps": [ { "leaves": [ { "effect": "smoke.json", "at": { "x": 0, "y": -8 } } ] } ] }""");
        world.StartAt(24, 80).Setup();
        world.Room.Spawn(Projectiles.Of(new Hit(1, HitSide.Player, Beam), PixelPosition.FromWhole(60, 40), new PixelVelocity(Pixels.FromWhole(1), Pixels.Zero),
            new ProjectileSettings { Timeline = "shot.json", Trail = "trail_{direction}.json" }, world.Player));
        int[] Left() => [.. world.Room.GetChildren().OfType<Effect>().Select(puff => puff.Position.X.Whole)];
        world.Step(3);
        Expect.Equal(0, Left().Length);
        world.Step(1);
        Expect.Equal(1, Left().Length);
        world.Step(4);
        int[] left = Left();
        Expect.Equal(3, left.Length);
        Expect.Equal(2, left[1] - left[0]);
        Expect.Equal(2, left[2] - left[1]);
    }

    /// <summary>A weapon fires on a press and takes its cost, does neither while it cools down or with its two shots live, and counts only what it fired.</summary>
    [Check]
    public void AWeaponFiresOnAPressWithinItsCooldownLimitAndCost()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80).Setup();
        world.Assets.With("weapons/launcher.json", """
            { "name": "launcher", "damage": 30, "kinds": ["rocket"], "speed": 3, "cooldown": 10, "max_live": 2,
              "costs": "rockets", "cost": 1,
              "projectile": { "width": 8, "height": 8, "view_margin": -1, "meeting_terrain": "passes_through" } }
            """);
        world.Player.Weapons.Add(WeaponStats.Read(world.Assets.Library, "weapons/launcher.json"));
        world.Player.Inventory.SetCapacity("rockets", 5);
        world.Player.Inventory.Add("rockets", 5);

        world.Press(GameAction.Attack);
        Expect.Equal(1, world.Room.Projectiles.Count);
        Expect.Equal(4, world.Player.Inventory.Amount("rockets"));

        // Still cooling down: a second press does nothing.
        world.Step(1);
        world.Press(GameAction.Attack);
        Expect.Equal(1, world.Room.Projectiles.Count);

        world.Step(10);
        world.Press(GameAction.Attack);
        Expect.Equal(2, world.Room.Projectiles.Count);

        // Two live is the limit.
        world.Step(11);
        world.Press(GameAction.Attack);
        Expect.Equal(2, world.Room.Projectiles.Count);
        Expect.Equal(3, world.Player.Inventory.Amount("rockets"));
        // Two shots were fired, and those that were not are not counted.
        Expect.Equal((2, "launcher"), world.Player.Weapons.Firings);
    }

    /// <summary>A stand-in player who aims by an angle of its own.</summary>
    private sealed partial class FreeAimingPlayer : Core.StandInPlayer
    {
        /// <summary>The heading it aims along.</summary>
        public Heading Aimed { get; set; }

        /// <inheritdoc/>
        public override Heading? FreeHeading => Aimed;
    }

    /// <summary>
    /// A player who aims by an angle has their shots leave along it at the weapon's speed, side by side across it, named and
    /// drawn as the nearest of the eight ways turned the rest; one that gains speed keeps to its line, and one sent off
    /// another way by its speeds across and down goes by those, turned no more.
    /// </summary>
    [Check]
    public void AShotAimedByAnAngleFliesAlongItAndGainsSpeedAlongIt()
    {
        using var world = new StandInWorld(OpenRoom);
        var aimed = Heading.FromTurn(-30, of: 360);
        FreeAimingPlayer? player = null;
        world.Definition.MakesPlayer = () => player = new FreeAimingPlayer { Name = "Player", Aimed = aimed };
        world.Assets.With("weapons/twin.json", """
            { "name": "twin", "damage": 1, "kinds": ["beam"], "speed": 4, "cooldown": 0, "max_live": 8,
              "charge_updates": 60, "charged_shots": [
                { "side": -8, "projectile": { "width": 2, "height": 2, "picture": "pictures/shot_{direction}.png", "motion": "accelerating", "acceleration": 1, "speed_limit": 6, "view_margin": -1, "meeting_terrain": "passes_through" } },
                { "side": 8, "projectile": { "width": 2, "height": 2, "view_margin": -1, "meeting_terrain": "passes_through" } } ] }
            """).WithBytes("pictures/shot_up_right.png", ShotPicture());
        world.StartAt(40, 80).Setup();
        world.Player.Weapons.Add(WeaponStats.Read(world.Assets.Library, "weapons/twin.json"));
        Expect.True(ReferenceEquals(player, world.Player), "the player who aims by an angle is the one played");

        PixelPosition muzzle = world.Player.MuzzlePoint;
        Expect.True(world.Player.Weapons.Fire(world.Player, world.Player.Weapons.Named("twin"), charged: true), "the weapon fires");
        Projectile[] shots = [.. world.Room.Projectiles];
        Expect.Equal(2, shots.Length);
        foreach ((Projectile shot, int side) in shots.Zip([-8, 8]))
        {
            Expect.Equal(muzzle + aimed.Turned(Heading.PerTurn / 4).OnCircle(Pixels.FromWhole(side)), shot.Position);
            Expect.Equal(aimed.Velocity(Pixels.FromWhole(4)), shot.Velocity);
            Expect.Equal(shot.Velocity.OverOneUpdate, shot.Hit.Direction);
        }

        var visual = shots[0].GetNode<Engine.Actors.Components.ActorVisual>("Visual");
        visual.PictureOffset = new Vector2I(1, -1);
        Expect.Equal("pictures/shot_up_right.png", visual.Picture);
        Expect.True(Math.Abs(visual.Rotation - Mathf.DegToRad(15)) < 0.001f, $"drawn up and to the right, it is turned the 15 degrees on to its heading, not {visual.Rotation}");

        world.Step(4);
        Expect.Equal(aimed.Velocity(Pixels.FromWhole(6)), shots[0].Velocity, "it gains speed along its heading, up to its limit");
        Expect.Equal(aimed.Velocity(Pixels.FromWhole(4)), shots[1].Velocity, "and one that gains none keeps its own");

        // A look sees it turned so, its picture lying from its place on to the right and its middle turning about that place.
        (double middleX, double middleY) = shots[0].ShownMiddle;
        Vector2 off = new Vector2(4, 0).Rotated(Mathf.DegToRad(15));
        PixelPosition flies = shots[0].Position;
        Expect.True(Math.Abs(middleX - flies.X.ToNumber() - off.X) < 0.01 && Math.Abs(middleY - flies.Y.ToNumber() - off.Y) < 0.01, "its picture's middle turns about its place with it");
        // A look sees what is on the screen alone.
        Node played = world.Room.GetParent();
        TestRunner.Stage.AddChild(played);
        Engine.Looks.SeenPicture? shown = shots[0].ShownSeen;
        TestRunner.Stage.RemoveChild(played);
        Engine.Looks.SeenPicture seen = shown ?? throw new InvalidOperationException("The shot shows no picture.");
        Engine.Content.ContentLibrary.ShownPicture turned = world.Room.Content.Shown("pictures/shot_up_right.png", [], mirrored: false, tilt: 15);
        Expect.Equal(new Vector2(turned.Width, turned.Height), seen.Place.Size);
        Expect.True(ReferenceEquals(turned, seen.Shown), "a look is handed it turned to its heading");
        Expect.True(seen.Place.GetCenter().DistanceTo(new Vector2((float)middleX, (float)middleY)) <= 1.5f, $"and where it is drawn, not about {seen.Place.GetCenter()}");

        shots[0].LaunchAnew(new PixelVelocity(Pixels.FromWhole(2), Pixels.FromWhole(-2)));
        Expect.Equal(0f, visual.Rotation);
        world.Step(1);
        Expect.Equal(shots[0].Velocity.X, -shots[0].Velocity.Y, "sent off anew it goes by its speeds across and down");
    }

    /// <summary>A picture of a shot, six plain pixels by two.</summary>
    private static byte[] ShotPicture()
    {
        using Image image = Image.CreateEmpty(6, 2, false, Image.Format.Rgba8);
        image.Fill(Colors.White);
        return image.SavePngToBuffer();
    }

    /// <summary>A beam's hit has the damage and kinds of the equipment held and on, and none of what is not held; charged, it does three times all of that and is of the charged kind too.</summary>
    [Check]
    public void SwitchedOnEquipmentAddsItsPropertiesToAShot()
    {
        using var assets = new Content.TempAssets().With("beam.json", """
            { "name": "beam", "damage": 20, "kinds": ["beam"], "speed": 4,
              "charge_updates": 60, "charged_damage_times": 3, "charged_kind": "charged",
              "properties": [ { "equipment": "cold beam", "kinds": ["ice"], "damage": 10 },
                              { "equipment": "piercing beam", "kinds": ["piercing"], "damage": 100 } ] }
            """);
        WeaponStats beam = WeaponStats.Read(assets.Library, "beam.json");
        var inventory = new Inventory();
        inventory.Grant("cold beam");

        Hit plain = beam.HitFor(inventory, charged: false);
        Expect.Equal(30, plain.Damage);
        Expect.True(plain.Carries(Beam) && plain.Carries(Ice) && !plain.Carries(Piercing));

        Hit charged = beam.HitFor(inventory, charged: true);
        Expect.Equal(90, charged.Damage);
        Expect.True(charged.Carries(new HitKind("charged")));
    }

    /// <summary>The player running into a block breaks it only once the power of their body that hits it is active.</summary>
    [Check]
    public void AnActiveBodyPowerHitsWhatThePlayersBodyTouches()
    {
        using var world = new StandInWorld(
            "................", "................", "................", "................", "...S............", "################")
            .StartAt(40, 80);
        world.Setup();
        var power = new BodyPower("ram", 50, new HitKind("shot"));
        world.Player.AddBodyPower(power);

        // The block's left face is at pixel 48; the player walks into it.
        world.Step(20, GameAction.Right);
        Expect.False(world.Room.Terrain.Blocks[0].Broken);

        power.IsActive = true;
        world.Step(2, GameAction.Right);
        Expect.True(world.Room.Terrain.Blocks[0].Broken);
    }

    /// <summary>A world with one tough stand-in enemy named "Enemy", well clear of the player.</summary>
    /// <param name="enemy">Set to the enemy, a <see cref="ToughEnemy"/> at full health.</param>
    private static StandInWorld WorldWithEnemy(out StandInEnemy enemy)
    {
        var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Assets.With("enemy.json", ToughEnemy);
        enemy = world.Place(new StandInEnemy { Name = "Enemy", DataFile = "enemy.json" }, 120, 72);
        world.Setup();
        return world;
    }
}
