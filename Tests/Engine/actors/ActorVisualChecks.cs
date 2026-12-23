using Engine.Actors.Components;
using Engine.Shared;
using Engine.Tests.Content;
using Godot;

namespace Engine.Tests.Actors;

/// <summary>Checks of how a visual shows its pictures (#4439).</summary>
public sealed class ActorVisualChecks
{
    /// <summary>
    /// A picture shown again is the picture shown, where the step showing it puts it; shown from another library, it is
    /// that library's, and another picture is that picture.
    /// </summary>
    [Check]
    public void APictureShownAgainIsKeptAndMovedWhereItsStepPutsIt()
    {
        using var assets = new TempAssets()
            .WithBytes("pictures/a.png", Picture(new Color(1, 0, 0)))
            .WithBytes("pictures/b.png", Picture(new Color(0, 1, 0)));
        var visual = new ActorVisual { PictureOffset = new Vector2I(-2, -3) };
        try
        {
            visual.Bind(assets.Library);
            visual.Show("pictures/a.png");
            Texture2D? shown = visual.ShownPicture;
            Expect.True(shown is not null, "the picture shows nothing");

            visual.Show(new TimelineStep("pictures/a.png", 1, []) { Offset = (5, 7) });
            Expect.True(ReferenceEquals(shown, visual.ShownPicture), "the picture shown again is not the picture shown");
            Expect.Equal(new Vector2I(3, 4), visual.ShownOffset);

            visual.Show("pictures/a.png");
            Expect.Equal(new Vector2I(-2, -3), visual.ShownOffset);

            visual.Bind(new Engine.Content.ContentLibrary(Engine.Content.MemoryAssets.OfFolder(assets.Folder)));
            visual.Show("pictures/a.png");
            Expect.True(!ReferenceEquals(shown, visual.ShownPicture), "the picture bound to another library is the first library's");

            visual.Show("pictures/b.png");
            Expect.Equal(new Color(0, 1, 0), ((CanvasTexture)visual.ShownPicture!).DiffuseTexture!.GetImage().GetPixel(0, 0));
        }
        finally
        {
            visual.Free();
        }
    }

    /// <summary>
    /// A visual that keeps its pictures, as the player's do, finds a picture it no longer shows still loaded after the
    /// rooms change, where another visual's is let go of and read again (#4439).
    /// </summary>
    [Check]
    public void APictureKeptIsNotLetGoOfAsRoomsChangeAndOneNotKeptIs()
    {
        using var assets = new TempAssets()
            .WithBytes("pictures/a.png", Picture(new Color(1, 0, 0)))
            .WithBytes("pictures/b.png", Picture(new Color(0, 1, 0)));
        foreach (bool keeps in new[] { true, false })
        {
            var library = new Engine.Content.ContentLibrary(Engine.Content.MemoryAssets.OfFolder(assets.Folder));
            var visual = new ActorVisual { KeepsPictures = keeps };
            try
            {
                visual.Bind(library);
                visual.Show("pictures/a.png");
                Texture2D first = visual.ShownPicture!;
                visual.Show("pictures/b.png");

                // Two changes of room: the picture was asked for before the first, and is drawn by nothing.
                library.LetGoOfUnusedPictures();
                library.LetGoOfUnusedPictures();
                visual.Show("pictures/a.png");
                Expect.Equal(keeps, ReferenceEquals(first, visual.ShownPicture));
            }
            finally
            {
                visual.Free();
            }
        }
    }

    /// <summary>A picture two pixels square, all of one colour, as a file's bytes.</summary>
    /// <param name="colour">The colour, by which a check tells one picture from another.</param>
    /// <summary>
    /// A visual turned a quarter round shows its picture read turned, lying where the turn about its origin puts it; and
    /// a step of pieces shows them together as one picture, each where the step puts it.
    /// </summary>
    [Check]
    public void APictureIsShownTurnedAboutItsOriginAndAStepsPiecesAsOnePicture()
    {
        Image wide = Image.CreateEmpty(3, 2, false, Image.Format.Rgba8);
        wide.Fill(new Color(0, 0, 1));
        wide.SetPixel(0, 0, new Color(1, 0, 0));
        using var assets = new TempAssets()
            .WithBytes("pictures/wide.png", wide.SavePngToBuffer())
            .WithBytes("pictures/a.png", Picture(new Color(1, 0, 0)))
            .WithBytes("pictures/b.png", Picture(new Color(0, 1, 0)));
        var visual = new ActorVisual { PictureOffset = new Vector2I(1, 0) };
        try
        {
            visual.Bind(assets.Library);
            visual.Turned = Engine.Content.PictureTurn.SwapAxes | Engine.Content.PictureTurn.FlipX;
            visual.Show("pictures/wide.png");
            Image turned = ((CanvasTexture)visual.ShownPicture!).DiffuseTexture!.GetImage();
            Expect.Equal(new Vector2I(2, 3), turned.GetSize(), "the size of a picture three wide and two high, a quarter round clockwise");
            Expect.Equal(new Color(1, 0, 0), turned.GetPixel(1, 0), "its top left pixel, now at its top right");
            Expect.Equal(new Color(0, 0, 1), turned.GetPixel(0, 0), "the pixel at its top left now");
            // From (1, 0) to (4, 2), a quarter round clockwise about the origin, it lies from (-2, 1) to (0, 4).
            Expect.Equal(new Vector2I(-2, 1), visual.ShownOffset, "where its corner lies, turned about the origin");

            visual.Turned = Engine.Content.PictureTurn.None;
            visual.Show(new TimelineStep("pictures/a.png", 1, [])
            {
                Offset = (5, 7),
                Pieces = [new TimelinePiece("pictures/a.png", (0, 0), Engine.Content.PictureTurn.None), new TimelinePiece("pictures/b.png", (3, 1), Engine.Content.PictureTurn.None)],
            });
            Image together = ((CanvasTexture)visual.ShownPicture!).DiffuseTexture!.GetImage();
            Expect.Equal(new Vector2I(5, 3), together.GetSize(), "the size of two pieces two square, the second three across and one down");
            Expect.Equal(new Color(1, 0, 0), together.GetPixel(0, 0), "the first piece");
            Expect.Equal(new Color(0, 1, 0), together.GetPixel(3, 1), "the second piece");
            Expect.Equal(0f, together.GetPixel(2, 0).A, "between the pieces");
            Expect.Equal(new Vector2I(6, 7), visual.ShownOffset, "where the pieces' corner lies");

            visual.Show(new TimelineStep("pictures/wide.png", 1, [])
            {
                Pieces = [new TimelinePiece("pictures/wide.png", (0, 0), Engine.Content.PictureTurn.None) { From = (1, 0, 2, 2) }],
            });
            Image cut = ((CanvasTexture)visual.ShownPicture!).DiffuseTexture!.GetImage();
            Expect.Equal(new Vector2I(2, 2), cut.GetSize(), "the size of a piece two square of a picture");
            Expect.Equal(new Color(0, 0, 1), cut.GetPixel(0, 0), "the piece's corner, one across in the picture");

            visual.Show("pictures/a.png");
            Expect.Equal(new Vector2I(2, 2), visual.ShownPicture!.GetSize() is var size ? new Vector2I((int)size.X, (int)size.Y) : default, "one picture shown again, as it is");
        }
        finally
        {
            visual.Free();
        }
    }

    /// <summary>
    /// Pieces that have maps of regions are laid with one map of regions: each piece's map only where the piece itself
    /// is drawn, since a map is white, not clear, outside its picture's shape, and white where no piece is.
    /// </summary>
    [Check]
    public void PiecesWithMapsOfRegionsAreLaidWithOneMapEachOnlyWhereItsPieceIsDrawn()
    {
        Color grey = Color.Color8(128, 128, 128);
        Color dark = Color.Color8(64, 64, 64);
        // The upper piece is drawn in its right column alone; its map is white over its clear left column.
        Image upper = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        upper.SetPixel(1, 0, new Color(0, 1, 0));
        upper.SetPixel(1, 1, new Color(0, 1, 0));
        Image upperMap = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        upperMap.Fill(Colors.White);
        upperMap.SetPixel(1, 0, dark);
        Image lowerMap = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        lowerMap.Fill(grey);
        using var assets = new TempAssets()
            .WithBytes("pictures/lower.png", Picture(new Color(1, 0, 0)))
            .WithBytes("pictures/lower.regions.png", lowerMap.SavePngToBuffer())
            .WithBytes("pictures/upper.png", upper.SavePngToBuffer())
            .WithBytes("pictures/upper.regions.png", upperMap.SavePngToBuffer());
        (string name, Vector2I at) = assets.Library.Laid(
            [
                new Engine.Content.PicturePart("pictures/lower.png", new Vector2I(0, 0), Engine.Content.PictureTurn.None, null),
                new Engine.Content.PicturePart("pictures/upper.png", new Vector2I(1, 0), Engine.Content.PictureTurn.None, null),
            ], Engine.Content.PictureTurn.None);
        Expect.Equal(Vector2I.Zero, at, "where the corner of the whole lies");
        Texture2D read = assets.Library.LoadTexture(name[..^".png".Length] + Engine.Content.ContentLibrary.RegionMapEnding);
        Image map = read is CanvasTexture canvas ? canvas.DiffuseTexture!.GetImage() : read.GetImage();
        Expect.Equal(new Vector2I(3, 2), map.GetSize(), "the size of the map of two pieces two square, the second one across");
        Expect.Equal(grey.R8, map.GetPixel(0, 0).R8, "the lower piece's region where it alone is drawn");
        Expect.Equal(grey.R8, map.GetPixel(1, 0).R8, "the lower piece's region under the upper piece's clear column");
        Expect.Equal(dark.R8, map.GetPixel(2, 0).R8, "the upper piece's region where it is drawn");
        Expect.Equal(255, map.GetPixel(2, 1).R8, "the upper piece's own white where it is drawn");
    }

    /// <summary>
    /// A picture laid turned has the map of regions a folder laid over the tree gives its picture, though no list of
    /// names says so, as an imported sprite's maps are given; and has none again once the folder is taken away.
    /// </summary>
    [Check]
    public void APictureLaidTurnedHasTheMapOfRegionsAFolderLaidOverTheTreeGivesIt()
    {
        Image map = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        map.Fill(Colors.White);
        map.SetPixel(0, 0, Color.Color8(128, 128, 128));
        using var assets = new TempAssets().WithBytes("pictures/a.png", Picture(new Color(1, 0, 0)));
        // The folder holds the map as a plain file beside where the picture is named, with no list of names of its own.
        using var mod = new TempAssets();
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(mod.Folder, "pictures"));
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(mod.Folder, "pictures", "a.regions.png"), map.SavePngToBuffer());
        (string name, _) = assets.Library.Laid(
            [new Engine.Content.PicturePart("pictures/a.png", Vector2I.Zero, Engine.Content.PictureTurn.None, null)], Engine.Content.PictureTurn.FlipX);
        string regions = name[..^".png".Length] + Engine.Content.ContentLibrary.RegionMapEnding;
        Expect.False(assets.Library.Has(regions), "a map of regions before any folder gives one");

        assets.Library.LayOver([mod.Folder]);
        Expect.True(assets.Library.Has(regions), "the map of regions the folder gives");
        Texture2D read = assets.Library.LoadTexture(regions);
        Image laid = read is CanvasTexture canvas ? canvas.DiffuseTexture!.GetImage() : read.GetImage();
        Expect.Equal(128, laid.GetPixel(1, 0).R8, "the map's top left region, flipped to its top right with the picture");
        Expect.Equal(255, laid.GetPixel(0, 0).R8, "the map's top left once flipped");

        assets.Library.LayOver([]);
        Expect.False(assets.Library.Has(regions), "a map of regions once the folder is taken away");
    }

    private static byte[] Picture(Color colour)
    {
        Image image = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        image.Fill(colour);
        return image.SavePngToBuffer();
    }
}
