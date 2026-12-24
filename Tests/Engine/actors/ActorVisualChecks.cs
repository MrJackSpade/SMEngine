using Engine.Actors.Components;
using Engine.Shared;
using Engine.Tests.Content;
using Engine.Values;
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
    /// A bent picture's limb is cut out and drawn turned about its joint, pixel for pixel, mirrored as the picture is; its
    /// surface turns with it, its slopes turned too, and so does a map of it; behind, it shows only where the rest is clear.
    /// </summary>
    [Check]
    public void ABentPictureTurnsItsLimbWithItsSurface()
    {
        Color red = new(1, 0, 0), blue = new(0, 0, 1);
        CanvasTexture picture = Surfaced(new() { [new(6, 4)] = red }, new() { [new(6, 4)] = new Color(1, 0.5f, 1) });
        var joint = new Vector2(4, 4);
        Vector2[] limb = [new(1, -1), new(4, -1), new(4, 2), new(1, 2)];
        var quarter = new PictureBend(joint, limb, Mathf.Tau / 4);

        // A quarter turn clockwise takes the pixel two right of the joint to two below it.
        Texture2D turned = Bent(picture, quarter);
        Expect.Equal(0f, PixelOf(turned, 6, 4).A, "the limb is cut out of where it was");
        Expect.Equal(red, PixelOf(turned, 3, 6), "and drawn turned about its joint");
        Color slope = PixelOf(((CanvasTexture)turned).NormalTexture!, 3, 6);
        Expect.True(MathF.Abs(slope.R - 0.5f) < 0.01f && slope.G < 0.01f, $"its surface turns with it, a slope to the right now one downward, green being up: {slope}");
        Expect.True(ReferenceEquals(turned, Bent(picture, quarter)), "asked for again it is the one made");

        // A map of it, clear but for one pixel of the limb.
        ImageTexture glow = Plain(new() { [new(6, 4)] = blue });
        Texture2D glowing = BentPictures.Of(glow, picture, quarter, mirrored: false, Vector2.Zero, limbPicture: null);
        Expect.Equal(blue, PixelOf(glowing, 3, 6), "a map of the picture is bent as the picture is");
        Expect.Equal(0f, PixelOf(glowing, 6, 4).A);

        // Shown mirrored, the limb lies to the left of the origin, and turns clockwise on the screen still: up in the picture.
        Vector2[] left = [new(-1, -1), new(-4, -1), new(-4, 2), new(-1, 2)];
        Texture2D over = BentPictures.Of(picture, picture, new PictureBend(new Vector2(-4, 4), left, Mathf.Tau / 4), mirrored: true, Vector2.Zero, limbPicture: null);
        Expect.Equal(red, PixelOf(over, 4, 1), "mirrored, a turn clockwise takes a limb to the left upward");

        // Behind the rest of the picture, it shows only where that is clear.
        CanvasTexture body = Surfaced(new() { [new(6, 4)] = red, [new(3, 6)] = blue }, []);
        Expect.Equal(red, PixelOf(Bent(body, quarter), 3, 6), "in front, the limb covers the rest");
        Expect.Equal(blue, PixelOf(Bent(body, quarter with { Behind = true }), 3, 6), "behind, the rest covers it");
        Expect.Equal(0f, PixelOf(Bent(body, quarter with { Behind = true }), 6, 4).A, "and it is cut out of where it was still");
    }

    /// <summary>A leaning limb keeps every pixel, each of its rows slid across as far as the turn would take it.</summary>
    [Check]
    public void ALeaningLimbsRowsSlideAcross()
    {
        Color red = new(1, 0, 0), blue = new(0, 0, 1);
        Vector2[] above = [new(-1, -4), new(1, -4), new(1, 0), new(-1, 0)];
        Texture2D leant = Bent(Plain(new() { [new(4, 1)] = red, [new(4, 3)] = blue }), new PictureBend(new Vector2(4.5f, 4.5f), above, Mathf.Tau / 8, Leans: true));
        Expect.Equal(red, PixelOf(leant, 7, 1), "a leaning limb's row slides across as far as the turn takes it");
        Expect.Equal(blue, PixelOf(leant, 5, 3), "a row nearer the joint less, on its own row still");
    }

    /// <summary>
    /// A limb from another picture is drawn in place of the one cut out, mirrored about that picture's joint. A pixel of it
    /// that takes a neighbour's colour, at the corner of a slanting step, takes that neighbour's surface too, so light falls
    /// on it as on the pixel it shows.
    /// </summary>
    [Check]
    public void ABorrowedLimbIsDrawnWithItsOwnSurface()
    {
        Color red = new(1, 0, 0), green = new(0, 1, 0), sloped = new(1, 0.5f, 1);
        CanvasTexture picture = Surfaced(new() { [new(6, 4)] = red }, []);
        var joint = new Vector2(4, 4);

        // Two left of its joint and mirrored, it is drawn two right of this one's.
        var mirrored = new PictureLimb("other", joint, [new(0, 3), new(3, 3), new(3, 6), new(0, 6)], Mirrored: true);
        Texture2D lent = Bent(picture, new PictureBend(joint, [new(1, -1), new(4, -1), new(4, 2), new(1, 2)], 0, mirrored), Surfaced(new() { [new(1, 4)] = green }, []));
        Expect.Equal(green, PixelOf(lent, 6, 4), "another picture's limb is drawn in place of the one cut out, mirrored about its joint");

        // The pixel (4, 4) is drawn from (4.8, 4.8) of the other picture: the corner between the step's two pixels, filled.
        CanvasTexture step = Surfaced(new() { [new(5, 4)] = red, [new(4, 5)] = red }, new() { [new(5, 4)] = sloped, [new(4, 5)] = sloped });
        var corner = new PictureLimb("step", new Vector2(4.3f, 4.3f), [new(0, 0), new(9, 0), new(9, 9), new(0, 9)], Mirrored: false);
        Vector2[] whole = [new(-4, -4), new(5, -4), new(5, 5), new(-4, 5)];
        var filled = (CanvasTexture)Bent(Surfaced([], []), new PictureBend(joint, whole, 0, corner), step);
        Expect.Equal(red, PixelOf(filled, 4, 4), "the corner of the step takes its pixels' colour");
        Color slope = PixelOf(filled.NormalTexture!, 4, 4);
        Expect.True(slope.R > 0.9f, $"and their surface, sloping to the right, not the clear pixel's under it: {slope}");
    }

    /// <summary>
    /// A look is handed a picture with its limb turned as the thing showed it, pixel for pixel, its own limb or a borrowed
    /// one, mirrored or not; the colours of the limb change by the region it was drawn in, wherever it is turned to.
    /// </summary>
    [Check]
    public void ALookIsHandedAPictureWithItsLimbTurned()
    {
        Color red = new(1, 0, 0), green = new(0, 1, 0), blue = new(0, 0, 1), body = Color.Color8(254, 254, 254), arm = Color.Color8(253, 253, 253);
        var picture = new Dictionary<Vector2I, Color> { [new(2, 4)] = red, [new(5, 4)] = red, [new(6, 4)] = blue, [new(7, 4)] = red };
        var lent = new Dictionary<Vector2I, Color> { [new(1, 4)] = green, [new(2, 4)] = blue };
        using var assets = new TempAssets()
            .WithBytes("pictures/a.png", Plain(picture).GetImage().SavePngToBuffer())
            .WithBytes("pictures/lent.png", Plain(lent).GetImage().SavePngToBuffer())
            .WithBytes("pictures/a.regions.png", Plain(new() { [new(5, 4)] = arm, [new(6, 4)] = arm, [new(7, 4)] = arm }, body).GetImage().SavePngToBuffer());
        Engine.Content.ContentLibrary library = assets.Library;
        Vector2[] right = [new(0, -2), new(5, -2), new(5, 3), new(0, 3)], left = [new(0, -2), new(-5, -2), new(-5, 3), new(0, 3)];
        var other = new PictureLimb("pictures/lent.png", new Vector2(4, 4), [new(0, 2), new(4, 2), new(4, 7), new(0, 7)], Mirrored: true);
        var offset = new Vector2I(-4, -4);
        // What is wholly clear shows no colour, whichever it has.
        static Color Visible(Color colour) => colour.A == 0 ? Colors.Transparent : colour;
        foreach (bool mirrored in new[] { false, true })
        {
            foreach (PictureLimb? from in new[] { null, other })
            {
                var bend = new PictureBend(Vector2.Zero, mirrored ? left : right, 0.6f, from);
                Texture2D own = library.LoadTexture("pictures/a.png");
                Image drawn = Engine.Content.ContentLibrary.PixelsOf(BentPictures.Of(own, own, bend, mirrored, offset, from is null ? null : library.LoadTexture(from.Picture)));
                Engine.Content.ContentLibrary.ShownPicture seen = library.Shown("pictures/a.png", [], mirrored, bend: (bend, offset));
                string how = $"mirrored {mirrored}, borrowed {from is not null}";
                for (int pixel = 0; pixel < 81; pixel++)
                    Expect.Equal(Visible(drawn.GetPixel(mirrored ? 8 - pixel % 9 : pixel % 9, pixel / 9)), Visible(seen.Colours[pixel]), $"{how}, at {pixel % 9}, {pixel / 9}");
                Expect.True(!seen.Colours.SequenceEqual(library.Shown("pictures/a.png", [], mirrored).Colours), $"{how}, it is not the picture whole");
            }
        }

        // Region 2 is the arm's: its red changes, wherever it is turned to, and the body's does not.
        var quarter = new PictureBend(Vector2.Zero, right, Mathf.Tau / 4);
        IReadOnlyList<Color> coloured = library.Shown("pictures/a.png", [new ColourSwap(red, green) { Region = 2 }], mirrored: false, bend: (quarter, offset)).Colours;
        Expect.Equal(green, coloured[5 * 9 + 3], "the arm's red, turned to below the joint, changes as the arm's does");
        Expect.Equal(red, coloured[4 * 9 + 2], "and the body's is left");
    }

    /// <summary>What a visual draws its limb turned with is kept while it shows, however many other turns of the same limb are made since.</summary>
    [Check]
    public void ABentPictureShownIsKeptHoweverManyMoreAreMade()
    {
        using var assets = new TempAssets().WithBytes("pictures/a.png", Picture(new Color(1, 0, 0)));
        var visual = new ActorVisual();
        try
        {
            visual.Bind(assets.Library);
            visual.Show("pictures/a.png");
            Vector2[] limb = [new(0, 0), new(2, 0), new(2, 2), new(0, 2)];
            visual.Bend = new PictureBend(Vector2.Zero, limb, 1);
            visual._Draw();
            Texture2D picture = visual.ShownPicture!, shown = Bent(picture, visual.Bend.Value);
            Expect.True(ReferenceEquals(shown, ActorVisual.HeldBy(visual).Single()), "what it is drawn with is kept by it");
            for (int more = 0; more < 300; more++)
                Bent(picture, new PictureBend(Vector2.Zero, limb, 2 + more));
            Expect.True(!ReferenceEquals(shown, Bent(picture, visual.Bend.Value)), "the turns kept for a picture are let go of as more are made");
            Expect.True(ReferenceEquals(shown, ActorVisual.HeldBy(visual).Single()), "and what is on the screen is not");
        }
        finally
        {
            visual.Free();
        }
    }

    /// <summary><paramref name="picture"/> bent as it lies with its corner at its visual's origin.</summary>
    private static Texture2D Bent(Texture2D picture, PictureBend bend, Texture2D? limbs = null) => BentPictures.Of(picture, picture, bend, mirrored: false, Vector2.Zero, limbs);

    /// <summary>The pixel of <paramref name="picture"/> at a place, its own colour where it is drawn with a surface.</summary>
    private static Color PixelOf(Texture2D picture, int x, int y) => (picture is CanvasTexture { DiffuseTexture: { } own } ? own : picture).GetImage().GetPixel(x, y);

    /// <summary>A picture nine pixels square, clear or of <paramref name="fill"/> but for <paramref name="pixels"/>.</summary>
    private static ImageTexture Plain(Dictionary<Vector2I, Color> pixels, Color? fill = null)
    {
        using Image image = Image.CreateEmpty(9, 9, false, Image.Format.Rgba8);
        image.Fill(fill ?? Colors.Transparent);
        foreach ((Vector2I at, Color colour) in pixels)
            image.SetPixelv(at, colour);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Such a picture with a surface, flat but for <paramref name="slopes"/>.</summary>
    private static CanvasTexture Surfaced(Dictionary<Vector2I, Color> pixels, Dictionary<Vector2I, Color> slopes) =>
        new() { DiffuseTexture = Plain(pixels), NormalTexture = Plain(slopes, new Color(0.5f, 0.5f, 1)) };

    /// <summary>
    /// A picture turned lies on whole pixels, no two on one, each a pixel of the picture near where the turn takes it, and
    /// none of what it does not draw; a quarter turned it is itself again. Its timeline's data says how far, and a place in
    /// it is shown where the turn takes it.
    /// </summary>
    [Check]
    public void ATurnedPictureStaysOnWholePixels()
    {
        // A slab of two colours with nothing round it.
        var size = new Vector2I(20, 10);
        int ColourAt(int x, int y) => x is < 2 or > 17 || y is < 2 or > 7 ? 0 : x < 10 ? 1 : 2;
        int[] colours = [.. Enumerable.Range(0, 200).Select(pixel => ColourAt(pixel % 20, pixel / 20))];
        Vector2 middle = new Vector2(19, 9) / 2;
        foreach (int tilt in new[] { -90, -45, -24, 0, 24, 45, 90 })
        {
            FrameTimeline timeline = FrameTimeline.From(new TimelineData { Steps = [new() { Updates = 1 }], Tilt = tilt });
            var covered = TurnedPixels.Covered(colours, size, timeline.Steps[0].Tilt).ToList();
            Expect.Equal(covered.Count, covered.Select(pixel => pixel.At).Distinct().Count());
            Expect.True(Math.Abs(covered.Count - 96) <= (tilt % 90 == 0 ? 0 : 6), $"turned {tilt}, it covers {covered.Count} of its 96");
            foreach ((Vector2I at, Vector2I pixel) in covered)
            {
                Expect.True(ColourAt(pixel.X, pixel.Y) != 0, $"turned {tilt}, {at} shows nothing");
                Expect.True((at - middle).DistanceTo((pixel - middle).Rotated(Mathf.DegToRad(tilt))) < 1.5f, $"turned {tilt}, {pixel} is at {at}");
            }
        }

        var visual = new ActorVisual();
        try
        {
            visual.Show(new TimelineStep("", 1, []) { Tilt = 90 });
            Expect.True(visual.ShownPlace(new Vector2(3, 0)).IsEqualApprox(new Vector2(0, 3)), "a place in it turns with it");
            visual.Mirror(true);
            Expect.True(visual.ShownPlace(new Vector2(3, 1)).IsEqualApprox(new Vector2(1, 3)), "and is mirrored with it");
            visual.Mirror(false);
            visual.Show("");
            Expect.True(visual.ShownPlace(new Vector2(3, 0)).IsEqualApprox(new Vector2(3, 0)), "and not once it is shown unturned");
        }
        finally
        {
            visual.Free();
        }
    }

    /// <summary>
    /// A picture handed to a look turned is the picture as it is shown turned, pixel for pixel, and mirrored it is that mirrored
    /// about the same middle; unturned it is the picture where it lies.
    /// </summary>
    [Check]
    public void ATurnedPictureIsHandedToALookAsItIsShown()
    {
        var size = new Vector2I(20, 11);
        Color ColourAt(int x, int y) => x is < 2 or > 17 || y is < 2 or > 7 ? new Color(0, 0, 0, 0) : x < 10 ? new Color(1, 0, 0) : new Color(0, 0, 1);
        using Image picture = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgba8);
        for (int pixel = 0; pixel < size.X * size.Y; pixel++)
            picture.SetPixel(pixel % size.X, pixel / size.X, ColourAt(pixel % size.X, pixel / size.X));
        using var assets = new TempAssets().WithBytes("pictures/slab.png", picture.SavePngToBuffer());
        int[] colours = [.. Enumerable.Range(0, size.X * size.Y).Select(pixel => { Color colour = ColourAt(pixel % size.X, pixel / size.X); return colour.A == 0 ? 0 : colour.R > 0 ? 1 : 2; })];
        foreach (int tilt in new[] { 0, 45, -45 })
        {
            foreach (bool mirrored in new[] { false, true })
            {
                Engine.Content.ContentLibrary.ShownPicture shown = assets.Library.Shown("pictures/slab.png", [], mirrored, tilt);
                string seen = string.Join(" ", Enumerable.Range(0, shown.Width * shown.Height).Where(at => shown.Drawn[at])
                    .Select(at => (X: at % shown.Width + shown.From.X, Y: at / shown.Width + shown.From.Y, shown.Colours[at])).Select(each => $"{each.X},{each.Y},{each.Item3.ToHtml(false)}").Order(StringComparer.Ordinal));
                string wanted = string.Join(" ", TurnedPixels.Covered(colours, size, tilt)
                    .Select(each => $"{(mirrored ? size.X - 1 - each.At.X : each.At.X)},{each.At.Y},{ColourAt(each.Pixel.X, each.Pixel.Y).ToHtml(false)}").Order(StringComparer.Ordinal));
                Expect.Equal(wanted, seen, $"turned {tilt}, mirrored {mirrored}");
            }
        }
    }

    /// <summary>
    /// Two things that show one picture turned each its own way are each drawn on their own turn of it, and what a thing is
    /// drawn with is kept by it for as long as it shows it, whatever else is drawn since.
    /// </summary>
    [Check]
    public void APictureTurnedTwoWaysAtOnceIsKeptTurnedBoth()
    {
        using var assets = new TempAssets().WithBytes("pictures/a.png", Picture(new Color(1, 0, 0)));
        ActorVisual first = new(), second = new();
        try
        {
            foreach ((ActorVisual visual, int tilt) in new[] { (first, 30), (second, 60) })
            {
                visual.Bind(assets.Library);
                visual.Show(new TimelineStep("pictures/a.png", 1, []) { Tilt = tilt });
                visual._Draw();
            }

            Texture2D picture = first.ShownPicture!;
            Expect.True(ReferenceEquals(ActorVisual.HeldBy(first).Single(), TurnedPixels.Of(picture, 30)), "the first turn of it is kept as another is drawn");
            Expect.True(ReferenceEquals(ActorVisual.HeldBy(second).Single(), TurnedPixels.Of(picture, 60)), "and so is the second");
        }
        finally
        {
            first.Free();
            second.Free();
        }
    }

    /// <summary>
    /// The light a picture's glow throws comes from where what glows is shown, its shape turned as the picture is: by its
    /// step's tilt, the other way about where it is mirrored, and by the turn of what shows it.
    /// </summary>
    [Check]
    public void AGlowsLightTurnsWithItsPicture()
    {
        // Clear but for its right end, eight pixels right of its middle.
        using Image lamp = Image.CreateEmpty(20, 4, false, Image.Format.Rgba8);
        lamp.FillRect(new Rect2I(16, 0, 4, 4), new Color(1, 0.5f, 0));
        using var assets = new TempAssets().WithBytes("pictures/lamp.png", lamp.SavePngToBuffer());
        var parent = new Node2D();
        var visual = new ActorVisual { Name = "Visual", PictureOffset = new Vector2I(-10, -2) };
        var glow = new SurfaceEmission { Name = "Glow" };
        parent.AddChild(visual);
        parent.AddChild(glow);
        ((SceneTree)Godot.Engine.GetMainLoop()).Root.AddChild(parent);
        try
        {
            visual.Bind(assets.Library);
            foreach ((int tilt, bool mirrored, float turned, Vector2 at) in new[]
            {
                (0, false, 0f, new Vector2(8, 0)), (90, false, 0f, new Vector2(0, 8)), (90, true, 0f, new Vector2(0, 8)), (0, true, 0f, new Vector2(-8, 0)),
                (0, false, Mathf.Tau / 4, new Vector2(0, 8)), (90, false, Mathf.Tau / 4, new Vector2(-8, 0)),
            })
            {
                visual.Show(new TimelineStep("pictures/lamp.png", 1, []) { Tilt = tilt });
                visual.Mirror(mirrored);
                visual.Rotation = turned;
                glow._Process(0);
                PointLight2D light = glow.GetChildren().OfType<PointLight2D>().Single(each => each.Enabled);
                string how = $"tilted {tilt}, mirrored {mirrored}, turned {turned}";
                Expect.True(light.Position.DistanceTo(at) < 0.01f, $"{how}, it comes from {light.Position}, not {at}");
                // The light's picture is spread about its own middle, twice as large: what glows in it is to lie at the light.
                Vector2 glows = light.Transform * (light.Offset + new Vector2(mirrored ? -8 : 8, 0) * Engine.World.GlowLight.Reach);
                Expect.True(glows.DistanceTo(at) < 0.01f, $"{how}, its shape has what glows at {glows}, not {at}");
            }
        }
        finally
        {
            parent.Free();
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
