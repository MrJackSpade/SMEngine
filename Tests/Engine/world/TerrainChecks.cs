using Engine.Collision;
using Engine.Shared;
using Engine.Tests.Collision;
using Engine.World;

namespace Engine.Tests.World;

/// <summary>Checks of terrain: its solid pixels, its slopes, its blocks' rules and its patches.</summary>
public sealed class TerrainChecks
{
    /// <summary>A hit of the player's by a shot, which the stand-in room's shot blocks break for.</summary>
    private static readonly Hit Shot = new(1, HitSide.Player, new HitKind("shot"));

    /// <summary>A hit of the player's by a bomb, which shot blocks stand up to and the hidden block shows itself for.</summary>
    private static readonly Hit Bomb = new(1, HitSide.Player, new HitKind("bomb"));

    /// <summary>A solid tile is solid to its very last pixel, the empty ones beside it are not, and the terrain is as wide as its tiles.</summary>
    [Check]
    public void SolidAndEmptyTilesAreSolidAndEmpty()
    {
        using var room = new StandInRoom("#.", "..");
        Expect.True(room.Terrain.IsSolidIn(new PixelRect(15, 15, 1, 1), SlopeTreatment.Climb));
        Expect.False(room.Terrain.IsSolidIn(new PixelRect(16, 0, 16, 32), SlopeTreatment.Climb));
        Expect.Equal(32, room.Terrain.WidthInPixels);
    }

    /// <summary>A slope is solid from its surface down in each column of pixels, is found by any box over its surface, and is not there at all for one that ignores slopes.</summary>
    [Check]
    public void ASlopeIsSolidOnlyBelowItsSurface()
    {
        using var room = new StandInRoom("/.", "##");
        // The slope rises to the right: its first column is one pixel high, its last sixteen.
        Expect.True(room.Terrain.IsSolidIn(new PixelRect(0, 15, 1, 1), SlopeTreatment.Climb));
        Expect.False(room.Terrain.IsSolidIn(new PixelRect(0, 14, 1, 1), SlopeTreatment.Climb));
        Expect.True(room.Terrain.IsSolidIn(new PixelRect(15, 0, 1, 1), SlopeTreatment.Climb));
        Expect.True(room.Terrain.HasSlopeIn(new PixelRect(0, 0, 16, 16)));
        Expect.False(room.Terrain.HasSlopeIn(new PixelRect(0, 0, 1, 14)));
        Expect.False(room.Terrain.IsSolidIn(new PixelRect(0, 0, 16, 16), SlopeTreatment.Ignore));
    }

    /// <summary>A shot block stands up to a bomb and breaks for a shot, and is solid still until the blocks are next stepped.</summary>
    [Check]
    public void AHitOfTheRightKindBreaksABlockAndAnotherKindDoesNot()
    {
        using var room = new StandInRoom("S.", "##");
        var area = new PixelRect(0, 0, 16, 16);
        Expect.True(room.Terrain.IsSolidIn(area, SlopeTreatment.Climb));

        Expect.Equal(0, room.Terrain.TakeHit(Bomb, area).Count);
        Expect.True(room.Terrain.IsSolidIn(area, SlopeTreatment.Climb));

        Expect.Equal(1, room.Terrain.TakeHit(Shot, area).Count);
        Expect.True(room.Terrain.Blocks[0].Broken);

        // Broken, it stands in the way until the blocks' step.
        Expect.True(room.Terrain.IsSolidIn(area, SlopeTreatment.Climb));
        room.Terrain.StepChanges();
        Expect.False(room.Terrain.IsSolidIn(area, SlopeTreatment.Climb));
    }

    /// <summary>A block broken by a hit that opens the way at once is no longer solid even before the blocks are stepped.</summary>
    [Check]
    public void AHitThatOpensTheWayAtOnceLeavesNothingStanding()
    {
        using var room = new StandInRoom("S.", "##");
        var area = new PixelRect(0, 0, 16, 16);

        Expect.Equal(1, room.Terrain.TakeHit(Shot, area, atOnce: true).Count);
        Expect.False(room.Terrain.IsSolidIn(area, SlopeTreatment.Climb));
    }

    /// <summary>The first block found in a rectangle is an intact one that matches; one broken is passed over.</summary>
    [Check]
    public void TheFirstBlockInARectangleIsIntactAndMatches()
    {
        using var room = new StandInRoom("SS", "##");
        var both = new PixelRect(0, 0, 32, 16);
        Block left = room.Terrain.Blocks[0], right = room.Terrain.Blocks[1];
        Expect.Equal(left, room.Terrain.FirstBlockIn(both, static _ => true));
        Expect.Equal(right, room.Terrain.FirstBlockIn(both, found => found == right), "that matches");
        room.Terrain.TakeHit(Shot, left.Rect, atOnce: true);
        Expect.Equal(right, room.Terrain.FirstBlockIn(both, static _ => true), "intact");
        Expect.Equal(null, room.Terrain.FirstBlockIn(left.Rect, static _ => true), "where none is");
    }

    /// <summary>The stand-in's regrowing block is still broken three steps after the shot, and whole and solid on the fourth.</summary>
    [Check]
    public void ABlockThatRegrowsComesBackWhenItsTimeIsUp()
    {
        using var room = new StandInRoom("R.", "##");
        var area = new PixelRect(0, 0, 16, 16);
        room.Terrain.TakeHit(Shot, area);

        for (int update = 0; update < 3; update++)
            room.Terrain.StepChanges();
        Expect.True(room.Terrain.Blocks[0].Broken);

        room.Terrain.StepChanges();
        Expect.False(room.Terrain.Blocks[0].Broken);
        Expect.True(room.Terrain.IsSolidIn(area, SlopeTreatment.Climb));
    }

    /// <summary>A plain shot block is still broken 100 steps after the shot.</summary>
    [Check]
    public void ABlockThatDoesNotRegrowStaysBroken()
    {
        using var room = new StandInRoom("S.", "##");
        room.Terrain.TakeHit(Shot, new PixelRect(0, 0, 16, 16));
        for (int update = 0; update < 100; update++)
            room.Terrain.StepChanges();
        Expect.True(room.Terrain.Blocks[0].Broken);
    }

    /// <summary>A crumbling block, stood on once, holds through one step and breaks on the second.</summary>
    [Check]
    public void ABlockGivesWayAShortWhileAfterBeingStoodOn()
    {
        using var room = new StandInRoom("..", "C#");
        var feet = new PixelRect(4, 0, 8, 16);
        room.Terrain.StandOn(feet);

        // It lasts two updates, the one it is stood on and the next.
        room.Terrain.StepChanges();
        Expect.False(room.Terrain.Blocks[0].Broken);
        room.Terrain.StepChanges();
        Expect.True(room.Terrain.Blocks[0].Broken);
    }

    /// <summary>A hidden block is solid as it is, and a bomb shows what it is without breaking it.</summary>
    [Check]
    public void AHiddenBlockIsRevealedByItsKindAndStillBlocksWhileHidden()
    {
        using var room = new StandInRoom("H.", "##");
        var area = new PixelRect(0, 0, 16, 16);
        Block block = room.Terrain.Blocks[0];
        Expect.True(block.Hidden);
        Expect.True(room.Terrain.IsSolidIn(area, SlopeTreatment.Climb));

        room.Terrain.TakeHit(Bomb, area);
        Expect.False(block.Hidden);
        Expect.False(block.Broken);
    }

    /// <summary>A patch named in the layout opens the corner and taking it back closes it again, a block outside it stays broken throughout, and a name the layout has not is refused.</summary>
    [Check]
    public void APatchReplacesTilesAndCanBeTakenBack()
    {
        using var room = new StandInRoom("#S", "##");
        var corner = new PixelRect(0, 0, 16, 16);
        room.Terrain.TakeHit(Shot, new PixelRect(16, 0, 16, 16));

        room.Terrain.ApplyPatch("top left opened");
        Expect.True(room.Terrain.IsPatchApplied("top left opened"));
        Expect.False(room.Terrain.IsSolidIn(corner, SlopeTreatment.Climb));
        // A block the patch did not touch keeps its state.
        Expect.True(room.Terrain.Blocks[0].Broken);

        room.Terrain.RevertPatch("top left opened");
        Expect.True(room.Terrain.IsSolidIn(corner, SlopeTreatment.Climb));
        Expect.Throws<ArgumentException>(() => room.Terrain.ApplyPatch("no such patch"));
    }
}
