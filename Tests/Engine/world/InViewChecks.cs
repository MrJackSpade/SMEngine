using Engine.Shared;

namespace Engine.Tests.World;

/// <summary>Checks of a room's answer to whether something is in view, and of a window measured about the view of play.</summary>
public sealed class InViewChecks
{
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    [Check]
    public void APlaceIsInViewToTheViewsEdgesAndAsFarPastThemAsTheMarginGiven()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Setup();
        PixelRect view = world.Session.ThingsView;

        // Plainly the view things are in is the view of play.
        Expect.Equal(world.Session.PlayView, view);

        Expect.True(world.Room.IsInView(view.Left, view.Top));
        Expect.True(world.Room.IsInView(view.Right, view.Bottom));
        Expect.False(world.Room.IsInView(view.Right + 1, view.Top));
        Expect.False(world.Room.IsInView(view.Left, view.Top - 1));

        Expect.True(world.Room.IsInView(view.Right + 8, view.Top, margin: 8));
        Expect.False(world.Room.IsInView(view.Right + 9, view.Top, margin: 8));
        Expect.True(world.Room.IsInView(PixelPosition.FromWhole(view.Left - 8, view.Bottom + 8), margin: 8));
    }

    [Check]
    public void ARectangleIsInViewWhileAnyOfItIs()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Setup();
        PixelRect view = world.Session.ThingsView;

        Expect.True(world.Room.IsInView(new PixelRect(view.Right - 4, view.Top, 16, 16)));
        Expect.False(world.Room.IsInView(new PixelRect(view.Right + 4, view.Top, 16, 16)));
        Expect.True(world.Room.IsInView(new PixelRect(view.Right + 4, view.Top, 16, 16), margin: 4));
        Expect.False(world.Room.IsInView(new PixelRect(view.Left - 20, view.Top, 16, 16)));
    }

    [Check]
    public void AWindowAboutPlayIsItselfWherePlayGoesByTheCamerasView()
    {
        using var world = new StandInWorld(OpenRoom).StartAt(24, 80);
        world.Setup();
        var window = new PixelRect(world.Session.Camera.Left - 16, world.Session.Camera.Top - 8, 300, 250);
        Expect.Equal(window, world.Session.AboutPlay(window));
    }
}
