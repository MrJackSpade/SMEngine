using Engine.Actors;
using Engine.Actors.Movement;
using Engine.Collision;
using Engine.Shared;
using Engine.Tests.World;

namespace Engine.Tests.Actors;

/// <summary>
/// Checks of the courses a projectile's settings may carry, each asked for its speed from a moment of a flight, and of
/// the volleys an enemy launches from one call.
/// </summary>
public sealed class ProjectileCourseChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private static Pixels Whole(int pixels) => Pixels.FromWhole(pixels);

    private static CourseMoment Moment(int flown, PixelVelocity velocity, PixelVelocity launchedWith) =>
        new(flown, PixelPosition.FromWhole(116, 100), velocity, PixelPosition.FromWhole(116, 100), launchedWith, null);

    [Check]
    public void AnEasedCourseComesToItsSpeedByNoMoreThanItsStepAndStaysThere()
    {
        var course = new EasedCourse(new PixelVelocity(Whole(1), Pixels.Zero), Whole(2));
        var velocity = new PixelVelocity(Whole(6), Whole(-3));

        velocity = course.SpeedFor(Moment(0, velocity, velocity));
        Expect.Equal(new PixelVelocity(Whole(4), Whole(-1)), velocity);
        velocity = course.SpeedFor(Moment(1, velocity, velocity));
        Expect.Equal(new PixelVelocity(Whole(2), Pixels.Zero), velocity);
        velocity = course.SpeedFor(Moment(2, velocity, velocity));
        Expect.Equal(new PixelVelocity(Whole(1), Pixels.Zero), velocity);
        Expect.Equal(velocity, course.SpeedFor(Moment(3, velocity, velocity)));
    }

    [Check]
    public void AReturningCourseSlowsThroughRestAndComesBackAsFastAsItLeft()
    {
        var course = new ReturningCourse(Whole(2));
        var launched = new PixelVelocity(Whole(-3), Pixels.Zero);
        PixelVelocity velocity = launched;
        var speeds = new List<int>();
        for (int flown = 0; flown < 5; flown++)
        {
            velocity = course.SpeedFor(Moment(flown, velocity, launched));
            speeds.Add(velocity.X.Whole);
            Expect.True(velocity.Y.IsZero);
        }

        Expect.Equal("-1,1,3,3,3", string.Join(",", speeds));
    }

    [Check]
    public void AnOrbitingCourseGoesRoundACentreFixedAtLaunchOrItsLauncher()
    {
        var course = new OrbitingCourse(Whole(16), Heading.PerTurn / 4, Heading.Right);
        PixelPosition centre = PixelPosition.FromWhole(116, 100) - Heading.Right.OnCircle(Whole(16));
        PixelOffset toNext = centre + Heading.Down.OnCircle(Whole(16)) - PixelPosition.FromWhole(116, 100);

        Expect.Equal(new PixelVelocity(toNext.X, toNext.Y), course.SpeedFor(Moment(0, PixelVelocity.Zero, PixelVelocity.Zero)));

        OrbitingCourse aboutLauncher = course with { AboutLauncher = true };
        PixelPosition launcher = PixelPosition.FromWhole(200, 50);
        PixelOffset toLaunchers = launcher + Heading.Down.OnCircle(Whole(16)) - PixelPosition.FromWhole(116, 100);
        Expect.Equal(new PixelVelocity(toLaunchers.X, toLaunchers.Y),
            aboutLauncher.SpeedFor(Moment(0, PixelVelocity.Zero, PixelVelocity.Zero) with { Launcher = launcher }));
        Expect.Throws<InvalidOperationException>(() => aboutLauncher.SpeedFor(Moment(0, PixelVelocity.Zero, PixelVelocity.Zero)));
    }

    [Check]
    public void ALobbedCourseRisesBackAlongItsCurveAndFallsForwardAlongItNoFasterThanToldTo()
    {
        var curve = new SpeedCurve([Pixels.Zero, Whole(1), Whole(2), Whole(3)]);
        var course = new LobbedCourse(curve, From: 3 * SpeedCurve.PartsPerMark, Step: SpeedCurve.PartsPerMark, FastestFall: 2 * SpeedCurve.PartsPerMark);
        var launched = new PixelVelocity(Whole(1), Pixels.Zero);
        var speeds = new List<int>();
        for (int flown = 0; flown < 7; flown++)
        {
            PixelVelocity velocity = course.SpeedFor(Moment(flown, launched, launched));
            speeds.Add(velocity.Y.Whole);
            Expect.Equal(Whole(1), velocity.X);
        }

        Expect.Equal("-2,-1,0,0,1,2,2", string.Join(",", speeds));
    }

    /// <summary>A projectile whose settings carry a course goes by it: thrown at four pixels an update and eased to rest by one, it goes six pixels and stops.</summary>
    [Check]
    public void AProjectileFliesTheCourseItsSettingsCarry()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Setup();
        var settings = new ProjectileSettings { Course = new EasedCourse(PixelVelocity.Zero, Whole(1)), MeetingTerrain = ProjectileTerrain.PassesThrough };
        Projectile projectile = Projectiles.Of(new Hit(1, HitSide.Enemies, HitKind.Contact), PixelPosition.FromWhole(150, 30), new PixelVelocity(Whole(4), Pixels.Zero), settings, null);
        Expect.True(world.Room.Spawn(projectile));

        world.Step(10);

        Expect.Equal(PixelPosition.FromWhole(156, 30), projectile.Position);
    }

    [Check]
    public void AnEnemyLaunchesAFanARingAndAShotAtAPlaceFromOneCallEach()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(40, 80);
        world.Assets.With("volley.json", """{ "health": 50, "contact_damage": 0, "shots": { "spike": { "damage": 1 } } }""");
        var enemy = world.Place(new VolleyEnemy { Name = "Volley", DataFile = "volley.json" }, 128, 40);
        world.Setup();
        Pixels speed = Whole(2);

        IReadOnlyList<Projectile> fan = enemy.Fan(Heading.Down, 3, Heading.PerTurn / 8, speed);
        Expect.Equal(3, fan.Count);
        Expect.Equal(Heading.Down.Turned(-Heading.PerTurn / 8).Velocity(speed), fan[0].Velocity);
        Expect.Equal(Heading.Down.Velocity(speed), fan[1].Velocity);
        Expect.Equal(Heading.Down.Turned(Heading.PerTurn / 8).Velocity(speed), fan[2].Velocity);

        IReadOnlyList<Projectile> ring = enemy.Ring(4, speed);
        Expect.Equal(4, ring.Count);
        Expect.Equal(Heading.Right.Velocity(speed), ring[0].Velocity);
        Expect.Equal(Heading.Left.Velocity(speed), ring[2].Velocity);

        Projectile aimed = enemy.At(PixelPosition.FromWhole(128, 80), speed);
        Expect.Equal(Heading.Down.Velocity(speed), aimed.Velocity);
        Expect.Equal(PixelPosition.FromWhole(128, 40), aimed.Position);
    }
}

/// <summary>A stand-in enemy that lets a check call the volleys.</summary>
public partial class VolleyEnemy : StandInEnemy
{
    /// <summary>A fan of its spikes from where it stands.</summary>
    public IReadOnlyList<Projectile> Fan(Heading middle, int count, int between, Pixels speed) => FireFan("spike", Position, speed, middle, count, between);

    /// <summary>A ring of its spikes from where it stands.</summary>
    public IReadOnlyList<Projectile> Ring(int count, Pixels speed) => FireRing("spike", Position, speed, count);

    /// <summary>A spike from where it stands toward <paramref name="target"/>.</summary>
    public Projectile At(PixelPosition target, Pixels speed) => FireAt("spike", Position, target, speed);
}
