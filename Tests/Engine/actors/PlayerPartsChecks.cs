using Engine.Actors;
using Engine.Collision;
using Engine.Shared;
using Engine.Tests.Collision;

namespace Engine.Tests.Actors;

/// <summary>Checks of the parts a game's player is built from that stand apart from the player: the line that latches, its swing and the cone of sight.</summary>
public sealed class PlayerPartsChecks
{
    /// <summary>A room eight tiles by four with nothing in it but a floor, whose top is at pixel 48.</summary>
    private static readonly string[] OpenRoom = ["........", "........", "........", "########"];

    /// <summary>A line fired up takes hold of what can be latched onto as its end reaches it, tells it where, ends where it holds, and tells it as it lets go.</summary>
    [Check]
    public void ALineLatchesOntoWhatItsEndReaches()
    {
        using var room = new StandInRoom(OpenRoom);
        var hook = new LatchableBody { Position = PixelPosition.FromWhole(60, 8) };
        try
        {
            room.World.Register(hook.AddCollider(ColliderRole.Solid, new PixelRect(-4, -4, 8, 8)));
            var line = new LatchLine(reach: 100, speed: 8);
            PixelPosition origin = PixelPosition.FromWhole(60, 40);
            line.Fire(0, -1);
            Expect.False(line.Extend(room.World, room.Terrain, origin));
            Expect.False(line.Extend(room.World, room.Terrain, origin));
            Expect.False(line.Extend(room.World, room.Terrain, origin));
            Expect.True(line.Extend(room.World, room.Terrain, origin));
            Expect.True(hook.IsHeld);
            Expect.Equal(PixelPosition.FromWhole(60, 8), hook.LatchedAt);
            Expect.Equal(hook.LatchPoint, line.End);

            line.Release();
            Expect.False(hook.IsHeld);
            Expect.False(line.IsOut);
        }
        finally
        {
            hook.Free();
        }
    }

    /// <summary>A line is given up in solid ground, and at its full reach with nothing met.</summary>
    [Check]
    public void ALineIsGivenUpInGroundAndAtItsFullReach()
    {
        using var room = new StandInRoom(OpenRoom);
        var line = new LatchLine(reach: 100, speed: 8);
        PixelPosition origin = PixelPosition.FromWhole(60, 20);
        line.Fire(0, 1);
        for (int update = 0; update < 3; update++)
        {
            line.Extend(room.World, room.Terrain, origin);
            Expect.True(line.IsOut);
        }

        line.Extend(room.World, room.Terrain, origin);
        Expect.False(line.IsOut);

        var shortLine = new LatchLine(reach: 20, speed: 8);
        shortLine.Fire(1, 0);
        shortLine.Extend(room.World, room.Terrain, origin);
        shortLine.Extend(room.World, room.Terrain, origin);
        Expect.True(shortLine.IsOut);
        shortLine.Extend(room.World, room.Terrain, origin);
        Expect.False(shortLine.IsOut);
    }

    /// <summary>A swing begun out to one side ends where it was hung, swings through straight down to the other side, and a push the other way holds it back.</summary>
    [Check]
    public void ASwingTurnsAboutWhatHoldsIt()
    {
        PixelPosition anchor = PixelPosition.FromWhole(100, 0), end = PixelPosition.FromWhole(150, 50);
        LineSwing swing = LineSwing.Between(anchor, end);
        Expect.Equal(end, swing.EndFrom(anchor));
        Expect.True(swing.Angle > 0);

        int updates = 0;
        while (swing.Angle > 0 && updates < 1000)
        {
            swing.Step(gravity: 0.1);
            updates++;
        }

        Expect.True(swing.Angle <= 0);
        Expect.True(swing.Turning < 0);
        Expect.True(swing.EndFrom(anchor).X.Whole <= 100);

        var held = new LineSwing(50, 0.5);
        held.Step(gravity: 0.1, push: 0.1 * Math.Sin(0.5));
        Expect.Equal(0.5, held.Angle);
    }

    /// <summary>A cone of sight sees nothing shut, opens to its widest and no wider, sees what lies within it ahead and nothing behind, and turns no further than its limits.</summary>
    [Check]
    public void AConeOfSightSeesWhatLiesWithinIt()
    {
        var cone = new SightCone(widest: 0.3, opensBy: 0.1, highest: -1, lowest: 1);
        PixelPosition eye = PixelPosition.FromWhole(100, 100);
        Expect.False(cone.Sees(eye, Facing.Right, PixelPosition.FromWhole(150, 100)));

        cone.Open();
        Expect.True(cone.Sees(eye, Facing.Right, PixelPosition.FromWhole(150, 100)));
        Expect.False(cone.Sees(eye, Facing.Right, PixelPosition.FromWhole(150, 110)));
        Expect.False(cone.Sees(eye, Facing.Right, PixelPosition.FromWhole(50, 100)));
        Expect.True(cone.Sees(eye, Facing.Left, PixelPosition.FromWhole(50, 100)));

        for (int update = 0; update < 10; update++)
            cone.Open();
        Expect.Equal(0.3, cone.HalfWidth);
        Expect.True(cone.Sees(eye, Facing.Right, PixelPosition.FromWhole(150, 110)));

        cone.Turn(5);
        Expect.Equal(1.0, cone.Way);
        Expect.False(cone.Sees(eye, Facing.Right, PixelPosition.FromWhole(150, 100)));
        Expect.True(cone.Sees(eye, Facing.Right, PixelPosition.FromWhole(130, 150)));
        PixelRect bounds = cone.BoundsWithin(eye, Facing.Right, 100);
        Expect.True(bounds.Left == 100 && bounds.Top == 100 && bounds.Width > 0 && bounds.Height > 0);

        cone.Shut();
        Expect.False(cone.IsOpen);
        Expect.Equal(0.0, cone.Way);
    }
}
