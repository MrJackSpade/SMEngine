using Engine.Actors;
using Engine.Collision;
using Engine.Input;
using Engine.Shared;
using Engine.Tests.World;
using Engine.World;

namespace Engine.Tests.Actors;

/// <summary>Checks of the link between enemies that belong together.</summary>
public sealed class EnemyGroupChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    private const string Tough = """{ "health": 100, "contact_damage": 0 }""";

    [Check]
    public void AMemberFindsTheOthersOfItsGroupThatAreAlive()
    {
        using var world = World(out GroupedEnemy first, out GroupedEnemy second, out GroupedEnemy stranger);
        Expect.True(first.Others.SequenceEqual([second]));
        Expect.True(second.Others.SequenceEqual([first]));
        Expect.True(stranger.Others.Count == 0);

        second.Die();
        Expect.True(first.Others.Count == 0);
    }

    [Check]
    public void AMemberGoesOnVanishesOrDiesWithAnotherAsItSays()
    {
        using var world = World(out GroupedEnemy first, out GroupedEnemy second, out GroupedEnemy stranger);
        var third = world.Place(new GroupedEnemy { Name = "Third", DataFile = "tough.json", Group = "pair" }, 180, 72);
        world.Room.Spawn(third);
        second.WhenGroupMemberDies = Enemy.GroupEnd.Vanishes;

        first.Die();
        Expect.True(second.IsDead);
        Expect.False(third.IsDead);
        Expect.False(stranger.IsDead);
    }

    [Check]
    public void AStatusIsGivenToTheMembersThatTakeTheGroups()
    {
        using var world = World(out GroupedEnemy first, out GroupedEnemy second, out GroupedEnemy stranger);
        second.TakesGroupStatus = true;
        first.TakesGroupStatus = true;

        first.BeginStatus("frozen", 50);
        Expect.True(second.IsFrozen);
        Expect.False(stranger.IsFrozen);
    }

    [Check]
    public void HealthSharedIsOnePoolAndItsEndIsTheEndOfAllWhoShareIt()
    {
        using var world = World(out GroupedEnemy first, out GroupedEnemy second, out GroupedEnemy stranger);
        first.SharesGroupHealth = true;
        second.SharesGroupHealth = true;
        Collider part = EntityNode.ColliderOf(first, ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");

        first.TakeHit(new Hit(30, HitSide.Player, new HitKind("beam")), part);
        Expect.Equal(70, first.Health.Current);
        Expect.Equal(70, second.Health.Current);
        Expect.Equal(100, stranger.Health.Current);

        world.Step(10);
        first.TakeHit(new Hit(70, HitSide.Player, new HitKind("beam")), part);
        Expect.True(first.IsDead);
        Expect.True(second.IsDead);
        Expect.False(stranger.IsDead);
    }

    [Check]
    public void AGroupIsReadyWhenEveryLiveMemberIs()
    {
        using var world = World(out GroupedEnemy first, out GroupedEnemy second, out GroupedEnemy _);
        first.IsReady = true;
        Expect.False(first.AllReady);
        second.IsReady = true;
        Expect.True(first.AllReady);
    }

    private static StandInWorld World(out GroupedEnemy first, out GroupedEnemy second, out GroupedEnemy stranger)
    {
        var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Assets.With("tough.json", Tough);
        first = world.Place(new GroupedEnemy { Name = "First", DataFile = "tough.json", Group = "pair" }, 100, 72);
        second = world.Place(new GroupedEnemy { Name = "Second", DataFile = "tough.json", Group = "pair" }, 140, 72);
        stranger = world.Place(new GroupedEnemy { Name = "Stranger", DataFile = "tough.json" }, 220, 72);
        world.Setup();
        return world;
    }
}

/// <summary>A stand-in enemy that lets a check ask what its group gives it.</summary>
public partial class GroupedEnemy : StandInEnemy
{
    /// <summary>The other live members of its group.</summary>
    public IReadOnlyList<Enemy> Others => [.. GroupMembers];

    /// <summary>Whether it is ready for its group.</summary>
    public bool IsReady
    {
        get => IsReadyForGroup;
        set => IsReadyForGroup = value;
    }

    /// <summary>Whether its whole group is ready.</summary>
    public bool AllReady => GroupIsReady;
}
