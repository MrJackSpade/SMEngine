using Engine.Actors;
using Engine.Actors.Components;
using Engine.Collision;
using Engine.Shared;
using Engine.Tests.World;
using Engine.Values;

namespace Engine.Tests.Actors;

/// <summary>Checks of what a boss is made of: its stages as states, its looks by the health it has left, and a death that scatters what it leaves.</summary>
public sealed class StandInBossChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    [Check]
    public void TheBandOfAHealthIsTheFirstItReachesAndTheLastBelowThemAll()
    {
        var bands = new HealthBands<string>();
        bands.Add(600, "whole");
        bands.Add(300, "worn");
        bands.Add(100, "failing");
        Expect.Equal("whole", bands.At(900));
        Expect.Equal("whole", bands.At(600));
        Expect.Equal("worn", bands.At(599));
        Expect.Equal(2, bands.IndexAt(100));
        Expect.Equal("failing", bands.At(0));
        Expect.Throws<ArgumentException>(() => bands.Add(100, "again"));
        Expect.Throws<InvalidOperationException>(() => new HealthBands<int>().IndexAt(5));
    }

    [Check]
    public void AScatterPlacesAThingByTheDigitsOfOneDraw()
    {
        Scatter scatter = Scatter.From(new ScatterData { X = 60, Y = 40, Across = new DigitFieldData { From = 0, Digits = 4 }, Down = new DigitFieldData { From = 8, Digits = 3 } });
        PixelOffset placed = scatter.Place(new RandomDraw(0x0503));
        Expect.Equal(63, placed.X.Whole);
        Expect.Equal(45, placed.Y.Whole);
    }

    [Check]
    public void ABossGoesThroughItsIntroItsFightAndADeathThatPlaysOut()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 72);
        world.Assets
            .With("pickups/rocket.json", """{ "name": "rocket", "adds_to": "rockets", "quantity": 2, "lasts_updates": 500 }""")
            .With("boss.json", """{ "health": 100, "contact_damage": 0, "drops": { "minor": { "pickups/rocket.json": 1 } } }""");
        var boss = world.Place(new StandInBoss { Name = "Boss", DataFile = "boss.json" }, 200, 40);
        world.Setup();
        world.Player.Inventory.SetCapacity("rockets", 50);

        Expect.Equal("Arriving", boss.Stage);
        world.Step(StandInBoss.IntroUpdates);
        Expect.Equal("Fighting", boss.Stage);
        Expect.Equal("whole", boss.LookByHealth);

        Collider part = boss.GetChildren().OfType<Collider>().First(collider => collider.Role == ColliderRole.Hurtbox);
        boss.TakeHit(new Hit(60, HitSide.Player, new HitKind("beam")), part);
        Expect.Equal("worn", boss.LookByHealth);

        // The hit that empties its health does not end it: its death plays out, and only then is it gone.
        boss.TakeHit(new Hit(60, HitSide.Player, new HitKind("beam")), part);
        Expect.False(world.Room.IsGone("Boss"));
        world.Step(120);
        Expect.True(world.Room.IsGone("Boss"));
        // What it scattered, and the one drop every enemy leaves as it dies.
        Expect.Equal(StandInBoss.DropsLeft + 1, world.Room.Pickups.Count);
    }
}

/// <summary>A boss for the engine's checks: it arrives, fights, and on its health running out waits a while, scatters what it leaves and dies.</summary>
public partial class StandInBoss : Boss
{
    /// <summary>How many updates it arrives for, how many its death waits, and how many drops it scatters.</summary>
    public const int IntroUpdates = 8, DeathWait = 10, DropsLeft = 4;

    private static readonly Scatter DropScatter = new(PixelOffset.FromWhole(60, 40), 0, 4, 8, 3);

    private readonly HealthBands<string> _looks = new();
    private StateMachine<StandInBoss>? _stages;
    private bool _dying;

    /// <summary>A stand-in boss with a hurtbox, and its looks by the health it has left.</summary>
    public StandInBoss()
    {
        StandInWorld.AddCollider(this, ColliderRole.Hurtbox, new PixelRect(-8, -8, 16, 16));
        _looks.Add(50, "whole");
        _looks.Add(0, "worn");
    }

    /// <summary>The stage it is in, by name.</summary>
    public string Stage => _stages?.Name ?? "";

    /// <summary>Its look, by the health it has left.</summary>
    public string LookByHealth => _looks.At(Health.Current);

    /// <inheritdoc/>
    protected override void OnEnterRoom() =>
        _stages = new StateMachine<StandInBoss>(this, new Pause<StandInBoss>(IntroUpdates, () => new Fighting(), "Arriving"));

    /// <inheritdoc/>
    protected override bool DiesAtOnce(Hit hit)
    {
        _dying = true;
        return false;
    }

    /// <inheritdoc/>
    protected override void Behave() => _stages?.Step();

    private sealed class Fighting : State<StandInBoss>
    {
        /// <inheritdoc/>
        public override State<StandInBoss> Step(StandInBoss owner) =>
            owner._dying ? new Pause<StandInBoss>(DeathWait, () => new Ending(), "Dying") : this;
    }

    private sealed class Ending : State<StandInBoss>
    {
        /// <inheritdoc/>
        public override State<StandInBoss> Step(StandInBoss owner)
        {
            owner.DropScattered(owner.Drops, DropsLeft, DropScatter, PixelPosition.Origin);
            owner.AskVictoryMusic();
            owner.Die();
            return this;
        }
    }
}
