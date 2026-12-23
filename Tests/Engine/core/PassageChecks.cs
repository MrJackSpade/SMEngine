using Engine.Core;
using Engine.Input;
using Engine.Shared;
using Engine.World;
using Godot;

namespace Engine.Tests.Core;

/// <summary>Checks of the engine's passages between rooms: the fade and the scroll.</summary>
public sealed class PassageChecks
{
    [Check]
    public void AFadePassageDarkensToBlackChangesRoomAndBrightensAgain()
    {
        using var game = new StandInGame();
        game.Definition.Passage = (playing, exit) => new FadePassageMode(playing, exit);
        // The stand-in rooms' way in stands in their floor: the player is put on it to walk.
        game.Session.Player.Position = PixelPosition.FromWhole(40, 60);
        game.StepUntil(() => game.Mode is FadePassageMode, GameAction.Right);
        Expect.Equal("a", RoomOf(game));

        // The room is changed on the update the screen goes black, and not before.
        bool changedOnlyWhenBlack = true, wentBlack = false;
        for (int update = 0; update < 100 && game.Mode is FadePassageMode; update++)
        {
            game.Step(1);
            wentBlack |= game.Session.Darkness.IsBlack;
            changedOnlyWhenBlack &= RoomOf(game) == "a" || wentBlack;
        }

        Expect.True(game.Mode is PlayingMode);
        Expect.True(wentBlack);
        Expect.True(changedOnlyWhenBlack);
        Expect.Equal("b", RoomOf(game));
        Expect.True(game.Session.Darkness.IsFullyLit);
    }

    [Check]
    public void AScrollPassageSlidesTheViewAScreensLengthIntoTheRoomReached()
    {
        using var game = new StandInGame();
        ScrollPassageMode? passage = null;
        game.Definition.Passage = (playing, exit) => passage = new ScrollPassageMode(playing, exit, step: 64);
        // The stand-in rooms' way in stands in their floor: the player is put on it to walk.
        game.Session.Player.Position = PixelPosition.FromWhole(40, 60);
        game.StepUntil(() => game.Mode is ScrollPassageMode, GameAction.Right);
        Expect.Equal("a", RoomOf(game));

        // Its first update sets the room reached up, the view a screen short of where it rests.
        game.Step(1);
        Expect.Equal("b", RoomOf(game));
        Camera camera = game.Session.Camera;
        Vector2I way = passage!.Way;
        int length = way.X != 0 ? camera.Width : camera.Height;
        var began = new Vector2I(camera.Left, camera.Top);

        int updates = 0;
        while (game.Mode is ScrollPassageMode && updates < 100)
        {
            game.Step(1);
            updates++;
        }

        Expect.True(game.Mode is PlayingMode);
        Expect.Equal((length + 63) / 64, updates);
        Expect.Equal(began + (way * length), new Vector2I(camera.Left, camera.Top));
    }

    [Check]
    public void TheScrollGoesTowardTheEdgeOfTheViewTheWayOutLayNearest()
    {
        var view = new PixelRect(0, 0, 256, 224);
        Expect.Equal(new Vector2I(1, 0), ScrollPassageMode.SideOf(new PixelRect(240, 96, 16, 64), view));
        Expect.Equal(new Vector2I(-1, 0), ScrollPassageMode.SideOf(new PixelRect(0, 96, 16, 64), view));
        Expect.Equal(new Vector2I(0, 1), ScrollPassageMode.SideOf(new PixelRect(96, 208, 64, 16), view));
        Expect.Equal(new Vector2I(0, -1), ScrollPassageMode.SideOf(new PixelRect(96, 0, 64, 16), view));
    }

    private static string RoomOf(StandInGame game) =>
        (game.Mode as PlayingMode ?? (PlayingMode)game.Mode.Keeps!).Room.Scene;
}
