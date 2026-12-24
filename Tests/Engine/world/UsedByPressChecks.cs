using Engine.Input;
using Engine.World;
using Godot;

namespace Engine.Tests.World;

/// <summary>Checks of a trigger used by a press (<see cref="Trigger.UsedBy"/>).</summary>
public sealed class UsedByPressChecks
{
    /// <summary>An open room with a floor whose top is at pixel 80.</summary>
    private static readonly string[] OpenRoom = [.. Enumerable.Repeat(new string('.', 32), 5), new string('#', 32)];

    /// <summary>Standing in it does nothing; the press of its action tells its target, each time it is pressed.</summary>
    [Check]
    public void ATriggerUsedByAPressTellsItsTargetAtEachPress()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        var zone = world.Place(new CameraZone { Name = "Zone", ToldAtSetup = "close" }, 300, 0);
        world.Place(new Trigger { Name = "Lever", Size = new Vector2I(32, 40), UsedBy = GameAction.Up.Name, Target = new NodePath("../Zone"), What = "open" }, 84, 40);
        world.Setup();

        world.Step(5);
        Expect.False(zone.IsOpen, "standing in it alone uses nothing");

        world.Press(GameAction.Up);
        Expect.True(zone.IsOpen, "the press uses it");

        zone.Triggered("close");
        world.Step(2);
        world.Press(GameAction.Up);
        Expect.True(zone.IsOpen, "and uses it again");
    }

    /// <summary>The press of its action away from it uses nothing.</summary>
    [Check]
    public void APressAwayFromItUsesNothing()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        var zone = world.Place(new CameraZone { Name = "Zone", ToldAtSetup = "close" }, 300, 0);
        world.Place(new Trigger { Name = "Lever", Size = new Vector2I(32, 40), UsedBy = GameAction.Up.Name, Target = new NodePath("../Zone"), What = "open" }, 300, 40);
        world.Setup();

        world.Step(5);
        world.Press(GameAction.Up);

        Expect.False(zone.IsOpen);
    }

    /// <summary>One with a conversation to start asks the session for it as it is used.</summary>
    [Check]
    public void ATriggerUsedStartsItsConversation()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(100, 80);
        world.Place(new Trigger { Name = "Smith", Size = new Vector2I(32, 40), UsedBy = GameAction.Up.Name, Says = "conversations/smith.json" }, 84, 40);
        world.Setup();

        world.Step(5);
        Expect.Equal(null, world.Session.TakeConversation());

        world.Press(GameAction.Up);
        Expect.Equal("conversations/smith.json", world.Session.TakeConversation());
    }
}
