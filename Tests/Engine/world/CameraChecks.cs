using Engine.Shared;
using Engine.Tests.Content;
using Engine.World;

namespace Engine.Tests.World;

/// <summary>
/// Checks of what a game says of the camera: the size of a room's screens, how far in from the view's corner the
/// screen that decides its way is taken, and what a view counted back to before the room's start does.
/// </summary>
public sealed class CameraChecks
{
    private static readonly ViewTracking Tracking = new(128, Rising: false, 112, 112);

    [Check]
    public void TheViewIsKeptInARoomOfTheGamesOwnScreens()
    {
        using var assets = new TempAssets();
        var cells = new RoomScrollCells();
        cells.Load(2, 2, [ScreenScroll.Open, ScreenScroll.Open, ScreenScroll.Open, ScreenScroll.Open], "", assets.Library);
        var camera = new Camera(100, 80) { Screen = 128 };
        camera.EnterRoom(cells, 2, 2);

        camera.Place(1000, 1000);

        Expect.Equal(48, camera.LowerRest);
        Expect.Equal(128, camera.Left);
        Expect.Equal(128 + 48, camera.Top);
        Expect.Equal(-1, camera.ScreenOf(-1));
        Expect.Equal(1, camera.ScreenOf(128));
    }

    /// <summary>
    /// A view less than a screen tall, low in an open screen above a closed one: its middle is in the open screen, and
    /// half a screen down from its top is in the closed one, which a view that asks there drifts across out of.
    /// </summary>
    [Check]
    public void TheScreenThatDecidesTheWayIsUnderTheViewsMiddleUnlessTheGameSaysHowFarIn()
    {
        using var assets = new TempAssets();
        int LeftAfterAnUpdate(Camera camera)
        {
            var cells = new RoomScrollCells();
            cells.Load(2, 2, [ScreenScroll.Open, ScreenScroll.Open, ScreenScroll.Closed, ScreenScroll.Open], "", assets.Library);
            camera.EnterRoom(cells, 2, 2);
            camera.Place(0, 0);
            camera.MoveTo(0, 136);
            PixelPosition player = PixelPosition.FromWhole(128, 200);
            camera.Track(player, player, Tracking, frozen: false);
            return camera.Left;
        }

        Expect.Equal(0, LeftAfterAnUpdate(new Camera(256, 224)));
        Expect.Equal(3, LeftAfterAnUpdate(new Camera(256, 224) { CheckedAcrossIn = 128, CheckedDownIn = 128 }));
    }

    /// <summary>
    /// A view left of the room, in a closed screen: counted from the room's start it stays in the room, and for a game
    /// whose view cannot be below nothing it goes to the screen's far boundary.
    /// </summary>
    [Check]
    public void AViewCountedBackToBeforeTheRoomIsCountedFromItsStartUnlessTheGameSaysOtherwise()
    {
        using var assets = new TempAssets();
        int LeftAfterAnUpdate(Camera camera)
        {
            var cells = new RoomScrollCells();
            cells.Load(2, 1, [ScreenScroll.Closed, ScreenScroll.Open], "", assets.Library);
            camera.EnterRoom(cells, 2, 1);
            camera.Place(0, 0);
            camera.MoveTo(-10, 0);
            PixelPosition player = PixelPosition.FromWhole(128, 100);
            camera.Track(player, player, Tracking, frozen: false);
            return camera.Left;
        }

        Expect.Equal(0, LeftAfterAnUpdate(new Camera(256, 224)));
        Expect.Equal(256, LeftAfterAnUpdate(new Camera(256, 224) { BelowNothingIsPastEveryBoundary = true }));
    }
}
