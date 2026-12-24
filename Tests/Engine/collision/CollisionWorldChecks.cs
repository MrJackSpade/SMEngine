using Engine.Collision;
using Engine.Shared;

namespace Engine.Tests.Collision;

/// <summary>Checks that the collision world finds what a rectangle overlaps, by role, in a stable order.</summary>
public sealed class CollisionWorldChecks
{
    /// <summary>What a rectangle overlaps comes in the order it was registered, wherever it stands, one registered again coming last.</summary>
    [Check]
    public void OverlapsAreReportedInTheOrderCollidersWereRegistered()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (_, third) = AddHurtbox(room, 30);
        var (_, first) = AddHurtbox(room, 10);
        var (_, second) = AddHurtbox(room, 20);
        room.World.Unregister(third);
        room.World.Register(third);

        var found = room.World.Overlapping(new PixelRect(0, 0, 128, 48), ColliderRole.Hurtbox);

        Expect.True(found.SequenceEqual([first, second, third]));
    }

    /// <summary>Of a body and a hurtbox in the same place, only the hurtbox is found when hurtboxes are asked for.</summary>
    [Check]
    public void OnlyTheRoleAskedForIsFound()
    {
        using var room = new StandInRoom("........", "........", "########");
        room.AddBody(20, 32);
        var (_, hurtbox) = AddHurtbox(room, 20);
        var found = room.World.Overlapping(new PixelRect(0, 0, 128, 48), ColliderRole.Hurtbox);
        Expect.True(found.SequenceEqual([hurtbox]));
    }

    /// <summary>A rectangle flush against a collider overlaps it only where touching is asked to count.</summary>
    [Check]
    public void TouchingCountsOnlyWhenAskedFor()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (_, hurtbox) = AddHurtbox(room, 20);
        var beside = new PixelRect(hurtbox.RoomRect.Right, hurtbox.RoomRect.Top, 4, 4);
        Expect.Equal(0, room.World.Overlapping(beside, ColliderRole.Hurtbox).Count);
        Expect.Equal(1, room.World.Overlapping(beside, ColliderRole.Hurtbox, touchingCounts: true).Count);
    }

    /// <summary>Of two hurtboxes in the rectangle, that of the owner left out is not found.</summary>
    [Check]
    public void AnOwnersOwnCollidersCanBeLeftOut()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, _) = AddHurtbox(room, 20);
        var (_, other) = AddHurtbox(room, 22);
        var found = room.World.Overlapping(new PixelRect(0, 0, 128, 48), ColliderRole.Hurtbox, except: owner);
        Expect.True(found.SequenceEqual([other]));
    }

    /// <summary>The first found is the first registered of those that match, of the role asked for, turned on, and not of the owner left out.</summary>
    [Check]
    public void TheFirstOverlappingIsTheFirstRegisteredThatMatches()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, first) = AddHurtbox(room, 20);
        var (_, second) = AddHurtbox(room, 22);
        var (_, third) = AddHurtbox(room, 24);
        var area = new PixelRect(0, 0, 128, 48);
        Expect.Equal(first, room.World.FirstOverlapping(area, ColliderRole.Hurtbox, null, 0, static (_, _) => true));
        Expect.Equal(second, room.World.FirstOverlapping(area, ColliderRole.Hurtbox, owner, 0, static (_, _) => true), "but its owner's");
        Expect.Equal(third, room.World.FirstOverlapping(area, ColliderRole.Hurtbox, null, third, static (wanted, found) => found == wanted), "that matches");
        first.Enabled = false;
        Expect.Equal(second, room.World.FirstOverlapping(area, ColliderRole.Hurtbox, null, 0, static (_, _) => true), "turned on");
        Expect.Equal(null, room.World.FirstOverlapping(new PixelRect(100, 0, 8, 8), ColliderRole.Hurtbox, null, 0, static (_, _) => true), "where none is");
    }

    /// <summary>A collider's place in the room is told from where its owner stands as it is asked, with nothing said of the move.</summary>
    [Check]
    public void AColliderFollowsItsOwner()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, hurtbox) = AddHurtbox(room, 20);
        owner.Position = PixelPosition.FromWhole(100, 40);
        Expect.Equal(new PixelRect(96, 24, 8, 16), hurtbox.RoomRect);
    }

    /// <summary>Adds something with one hurtbox, standing at the given column.</summary>
    /// <param name="room">The room it is added to, whose floor's top is at pixel 32.</param>
    /// <param name="x">The pixel across that its middle is at.</param>
    private static (StandInBody Owner, Collider Hurtbox) AddHurtbox(StandInRoom room, int x)
    {
        var (owner, _) = room.AddBody(x, 32);
        Collider hurtbox = owner.AddCollider(ColliderRole.Hurtbox, new PixelRect(-4, -16, 8, 16));
        room.World.Register(hurtbox);
        return (owner, hurtbox);
    }
}
