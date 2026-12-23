using Engine.Collision;
using Engine.Shared;

namespace Engine.Tests.Collision;

/// <summary>Checks of moving a body through terrain and solids: walls, floors, slopes, fractions and being carried.</summary>
public sealed class MoverChecks
{
    /// <summary>A move of two and a half pixels along a floor takes the body exactly that far, and neither up nor down.</summary>
    [Check]
    public void ABodyWalksAcrossOpenFloorKeepingItsFraction()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, body) = room.AddBody(20, 32);
        Pixels step = Pixels.FromParts(2, Pixels.FractionsPerPixel / 2);

        MoveResult result = room.Mover.MoveAcross(body, step, MoveOptions.Plain);

        Expect.False(result.Blocked);
        Expect.Equal(Pixels.FromWhole(20) + step, owner.Position.X);
        Expect.Equal(Pixels.FromWhole(32), owner.Position.Y);
    }

    /// <summary>A move into a wall ends with the body's side at the wall's face, says terrain stopped it, and gives how far it got.</summary>
    [Check]
    public void AWallStopsABodyFlushAgainstIt()
    {
        using var room = new StandInRoom("....#...", "....#...", "########");
        var (owner, body) = room.AddBody(40, 32);

        MoveResult result = room.Mover.MoveAcross(body, Pixels.FromWhole(50), MoveOptions.Plain);

        Expect.True(result.Blocked);
        Expect.True(result.BlockedByTerrain);
        // The wall's left face is at pixel 64, and the body reaches 4 to the right of its origin.
        Expect.Equal(Pixels.FromWhole(60), owner.Position.X);
        Expect.Equal(Pixels.FromWhole(20), result.Moved);
    }

    /// <summary>A move left into a wall ends with the body's left side at the wall's right face.</summary>
    [Check]
    public void ABodyMovingLeftIsStoppedTheSameWay()
    {
        using var room = new StandInRoom("#.......", "#.......", "########");
        var (owner, body) = room.AddBody(40, 32);
        MoveResult result = room.Mover.MoveAcross(body, Pixels.FromWhole(-50), MoveOptions.Plain);
        Expect.True(result.Blocked);
        Expect.Equal(Pixels.FromWhole(20), owner.Position.X);
    }

    /// <summary>A body in the air is not on the ground; moved down past the floor it stops with its feet on it, and then is.</summary>
    [Check]
    public void AFallingBodyLandsOnTheFloor()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, body) = room.AddBody(40, 20);
        Expect.False(room.Mover.IsOnGround(body, MoveOptions.Plain));

        MoveResult result = room.Mover.MoveDown(body, Pixels.FromWhole(100), MoveOptions.Plain);

        Expect.True(result.Blocked);
        Expect.Equal(Pixels.FromWhole(32), owner.Position.Y);
        Expect.True(room.Mover.IsOnGround(body, MoveOptions.Plain));
    }

    /// <summary>A body moved up past a ceiling stops with its head at the ceiling's underside.</summary>
    [Check]
    public void ARisingBodyIsStoppedByTheCeiling()
    {
        using var room = new StandInRoom("########", "........", "........", "########");
        var (owner, body) = room.AddBody(40, 48);
        MoveResult result = room.Mover.MoveDown(body, Pixels.FromWhole(-100), MoveOptions.Plain);
        Expect.True(result.Blocked);
        // The ceiling's underside is at pixel 16 and the body is 16 tall.
        Expect.Equal(Pixels.FromWhole(32), owner.Position.Y);
    }

    /// <summary>A move across into a slope that rises goes its whole way and takes the body up with it, on the ground still.</summary>
    [Check]
    public void ABodyWalkingIntoASlopeClimbsIt()
    {
        using var room = new StandInRoom("........", "....../#", "########");
        var (owner, body) = room.AddBody(80, 32, halfWidth: 2);

        MoveResult result = room.Mover.MoveAcross(body, Pixels.FromWhole(20), MoveOptions.Plain);

        Expect.False(result.Blocked);
        Expect.Equal(Pixels.FromWhole(100), owner.Position.X);
        Expect.True(owner.Position.Y < Pixels.FromWhole(32));
        Expect.True(room.Mover.IsOnGround(body, MoveOptions.Plain));
    }

    /// <summary>The same move, told to take slopes for walls, is stopped and takes the body no higher.</summary>
    [Check]
    public void ASlopeTreatedAsAWallStopsTheBody()
    {
        using var room = new StandInRoom("........", "....../#", "########");
        var (owner, body) = room.AddBody(80, 32, halfWidth: 2);
        MoveResult result = room.Mover.MoveAcross(body, Pixels.FromWhole(20), MoveOptions.Plain with { Slopes = SlopeTreatment.Wall });
        Expect.True(result.Blocked);
        Expect.Equal(Pixels.FromWhole(32), owner.Position.Y);
    }

    /// <summary>A move told to ignore slopes goes through one, neither stopped nor lifted.</summary>
    [Check]
    public void AnIgnoredSlopeIsNotThere()
    {
        using var room = new StandInRoom("........", "....../.", "########");
        var (owner, body) = room.AddBody(80, 32, halfWidth: 2);
        MoveResult result = room.Mover.MoveAcross(body, Pixels.FromWhole(30), MoveOptions.Plain with { Slopes = SlopeTreatment.Ignore });
        Expect.False(result.Blocked);
        Expect.Equal(Pixels.FromWhole(32), owner.Position.Y);
    }

    /// <summary>A move off a tile's top on to a slope that falls away, told to follow the ground down, takes the body down it, on the ground.</summary>
    [Check]
    public void ABodyWalkingDownASlopeStaysOnTheGroundWhenAskedTo()
    {
        using var room = new StandInRoom("........", "..#\\....", "########");
        var (owner, body) = room.AddBody(46, 16, halfWidth: 2);
        Expect.True(room.Mover.IsOnGround(body, MoveOptions.Plain));

        room.Mover.MoveAcross(body, Pixels.FromWhole(10), MoveOptions.Plain with { FollowGroundDown = 2 });

        Expect.True(owner.Position.Y > Pixels.FromWhole(16));
        Expect.True(room.Mover.IsOnGround(body, MoveOptions.Plain));
    }

    /// <summary>The same move, not told to, leaves the body as high as it was, over the slope and off the ground.</summary>
    [Check]
    public void WithoutFollowingTheGroundABodyWalksOffIntoTheAir()
    {
        using var room = new StandInRoom("........", "..#\\....", "########");
        var (owner, body) = room.AddBody(46, 16, halfWidth: 2);
        room.Mover.MoveAcross(body, Pixels.FromWhole(10), MoveOptions.Plain);
        Expect.Equal(Pixels.FromWhole(16), owner.Position.Y);
        Expect.False(room.Mover.IsOnGround(body, MoveOptions.Plain));
    }

    /// <summary>A move past the room's right edge, where no tile is, stops the body against the edge.</summary>
    [Check]
    public void TheRoomsEdgesAreSolid()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, body) = room.AddBody(100, 32);
        MoveResult result = room.Mover.MoveAcross(body, Pixels.FromWhole(500), MoveOptions.Plain);
        Expect.True(result.Blocked);
        Expect.Equal(Pixels.FromWhole(124), owner.Position.X);
    }

    /// <summary>A move into something's solid collider stops flush against it, and says that collider stopped it and not terrain.</summary>
    [Check]
    public void ASolidStopsABodyAndIsReportedAsWhatStoppedIt()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, body) = room.AddBody(20, 32);
        var (_, solid) = room.AddSolid(new PixelRect(60, 16, 16, 16));

        MoveResult result = room.Mover.MoveAcross(body, Pixels.FromWhole(100), MoveOptions.Plain);

        Expect.True(result.Blocked);
        Expect.False(result.BlockedByTerrain);
        Expect.True(ReferenceEquals(solid, result.BlockedBy));
        Expect.Equal(Pixels.FromWhole(56), owner.Position.X);
    }

    /// <summary>A move goes its whole way through a solid that is disabled.</summary>
    [Check]
    public void ADisabledSolidStopsNothing()
    {
        using var room = new StandInRoom("........", "........", "########");
        var (owner, body) = room.AddBody(20, 32);
        var (_, solid) = room.AddSolid(new PixelRect(60, 16, 16, 16));
        solid.Enabled = false;
        Expect.False(room.Mover.MoveAcross(body, Pixels.FromWhole(60), MoveOptions.Plain).Blocked);
        Expect.Equal(Pixels.FromWhole(80), owner.Position.X);
    }

    /// <summary>A body moved down on to a solid in the air stops on its top and is on the ground there.</summary>
    [Check]
    public void ABodyCanStandOnASolid()
    {
        using var room = new StandInRoom("........", "........", "........", "########");
        var (owner, body) = room.AddBody(68, 20);
        room.AddSolid(new PixelRect(60, 30, 16, 4));
        room.Mover.MoveDown(body, Pixels.FromWhole(100), MoveOptions.Plain);
        Expect.Equal(Pixels.FromWhole(30), owner.Position.Y);
        Expect.True(room.Mover.IsOnGround(body, MoveOptions.Plain));
    }
}
