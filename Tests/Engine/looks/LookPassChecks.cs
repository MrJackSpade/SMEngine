using Engine.Content;
using Engine.Looks;
using Engine.Tests.World;
using Godot;
using Engine.Scripting;

namespace Engine.Tests.Looks;

/// <summary>
/// A look's passes (#5311): one whose data gives it rounds drawn that many times for each update of the look clock, each round
/// from the picture the round before drew and told which round of the frame it is; one that gives none drawn once a frame, as
/// before, with nothing made or written for it; and a pass reading the picture of another pass of its look that its data names,
/// drawn before it this frame.
/// </summary>
public sealed class LookPassChecks
{
    /// <summary>A room with ground from 80 down.</summary>
    private static readonly string[] Rows = ["................", "................", "................", "................", "................", "################"];

    /// <summary>
    /// A pass of three rounds is drawn three times in a frame of one update and six in one of two, and a pass with none once in
    /// each, with its two pictures and told no round; in a frame of no update neither is.
    /// </summary>
    [Check]
    public void APassWithRoundsIsDrawnThatManyTimesForEachUpdateEachRoundFromThePictureTheRoundBeforeDrewAndOneWithoutOnceAFrameMakingNothing()
    {
        using var mod = new LookMod("passes", """
            { "of": "rooms", "pens": {},
              "passes": { "settle": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "rounds": 3 },
                          "trail": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view" } } }
            """, "return {}");
        using var world = Begun(mod);
        LookPass settle = PassOf(world, "settle"), trail = PassOf(world, "trail");

        Frame(world, updates: 1);
        Rounds(settle, 3, steps: 1);
        Expect.Equal(1, Drawn(trail).Count);
        Expect.Equal(2, PicturesOf(trail).Count());
        Expect.True(Drawn(trail).All(shader => shader.GetShaderParameter("pass_round").VariantType == Variant.Type.Nil), "a pass without rounds is told no round");

        // A pass not at rest still begins its first draw from a clear picture, never an undrawn viewport texture.
        Expect.True(Drawn(settle)[0].GetShaderParameter("last").Obj is ImageTexture settleFirst && settleFirst.GetImage().IsInvisible(), "first draw with rounds reads a clear picture");
        Expect.True(Drawn(trail)[0].GetShaderParameter("last").Obj is ImageTexture trailFirst && trailFirst.GetImage().IsInvisible(), "first draw without rounds reads a clear picture");

        // A frame of two updates draws twice as many rounds, making the pictures it lacks.
        Frame(world, updates: 2);
        Rounds(settle, 6, steps: 2);
        Expect.True(Drawn(settle)[0].GetShaderParameter("last").Obj is ViewportTexture, "later draw with rounds reads what it drew");
        Expect.True(Drawn(trail)[0].GetShaderParameter("last").Obj is ViewportTexture, "later draw without rounds reads what it drew");
        Expect.Equal(6, PicturesOf(settle).Count());
        Expect.Equal(1, Drawn(trail).Count);
        Expect.Equal(2, PicturesOf(trail).Count());

        // A frame in which play has not moved on draws none.
        Frame(world, updates: 0);
        Expect.Equal(0, Drawn(settle).Count);
        Expect.Equal(0, Drawn(trail).Count);
    }

    /// <summary>
    /// A pass at rest from the first makes no picture and is not drawn, and is read as clear; its code has it drawn, beginning from a
    /// clear picture with the values given it before, after the passes before it; and at rest again it is not drawn and is read as clear.
    /// </summary>
    [Check]
    public void APassAtRestIsNeitherMadeNorDrawnUntilItsCodeHasItDrawnAndThenBeginsFromAClearPictureEachTime()
    {
        using var mod = new LookMod("passes", """
            { "of": "rooms", "code": "looks/passes/look.luau",
              "pens": { "over": { "depth": "overlay", "shader": "looks/passes/waves.gdshader" } },
              "passes": { "settle": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 6, "covers": "view", "rounds": 3, "at_rest": true },
                          "colour": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "reads": ["settle"] } } }
            """, """
            local Look = {}
            function Look.draw(self)
                self.frames = (self.frames or 0) + 1
                local settle = self:pass("settle")
                if self.frames == 1 then settle:set("level", 0.25) end
                settle:set_resting(self.frames ~= 2 and self.frames ~= 3 and self.frames ~= 5)
            end
            return Look
            """);
        using var world = Begun(mod);
        LookPass settle = PassOf(world, "settle"), colour = PassOf(world, "colour");
        Expect.Equal(0, PicturesOf(settle).Count());

        for (int frame = 1; frame <= 2; frame++)
        {
            Frame(world, updates: 1);
            Expect.Equal(0, PicturesOf(settle).Count());
            Clear(Drawn(colour).Single().GetShaderParameter("pass_settle"));
        }

        // Its code had it drawn in the second frame: from the third it is, from a clear picture, its own pictures before those of the pass that reads it.
        Frame(world, updates: 1);
        Rounds(settle, 3, steps: 1);
        Clear(Drawn(settle)[0].GetShaderParameter("last"));
        Expect.Equal(0.25f, (float)Drawn(settle)[0].GetShaderParameter("level"));
        Expect.True(PicturesOf(settle).All(own => Order(world, own) < PicturesOf(colour).Min(read => Order(world, read))), "it is drawn before the pass that reads it");
        Expect.True(Drawn(colour).Single().GetShaderParameter("pass_settle").Obj is ViewportTexture, "what reads it reads what it drew");

        // Going on, it begins from what it drew, not from clear.
        Frame(world, updates: 1);
        Expect.True(Drawn(settle)[0].GetShaderParameter("last").Obj is ViewportTexture, "it goes on from what it drew");

        // At rest from the frame before, and then drawn again: from clear.
        Frame(world, updates: 1);
        Expect.Equal(0, Drawn(settle).Count);
        Clear(Drawn(colour).Single().GetShaderParameter("pass_settle"));
        Frame(world, updates: 1);
        Rounds(settle, 3, steps: 1);
        Clear(Drawn(settle)[0].GetShaderParameter("last"));

        static void Clear(Variant read)
        {
            Image image = (read.Obj as ImageTexture ?? throw new CheckFailedException("a clear picture is read")).GetImage();
            Expect.Equal(new Vector2I(8, 6), image.GetSize());
            Expect.True(image.IsInvisible(), "nothing is in it");
        }
    }

    /// <summary>A pass that names another is handed the picture that one drew last this frame and the area it covers, and is drawn after all of its pictures, those made later too.</summary>
    [Check]
    public void APassReadsThePictureOfAnotherPassOfItsLookAsDrawnBeforeItThisFrameAndStillAfterItMakesPictures()
    {
        using var mod = new LookMod("passes", """
            { "of": "rooms", "pens": {},
              "passes": { "velocity": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "rounds": 2 },
                          "colour": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "reads": ["velocity"] } } }
            """, "return {}");
        using var world = Begun(mod);
        LookPass velocity = PassOf(world, "velocity"), colour = PassOf(world, "colour");
        foreach (int updates in new[] { 1, 3 })
        {
            Frame(world, updates);
            ShaderMaterial drawn = Drawn(colour).Single();
            Expect.True(ReferenceEquals(velocity.Picture, (Texture2D)drawn.GetShaderParameter("pass_velocity")), "it reads the picture the other drew last this frame");
            Expect.Equal(velocity.Area, (Vector4)drawn.GetShaderParameter("pass_velocity_area"));
            // Each picture comes into the tree in the order the passes are drawn: every one of the other's before every one of its own.
            int last = PicturesOf(velocity).Max(picture => Order(world, picture)), first = PicturesOf(colour).Min(picture => Order(world, picture));
            Expect.True(last < first, $"the other's pictures, to {last}, come into the tree before its own, from {first}");
        }
    }

    /// <summary>A pass whose data has it read itself, or a pass there is not, stops the mod, with where in its data and why.</summary>
    [Check]
    public void APassThatReadsItselfOrNoPassOfItsLookIsRefusedNamingIt()
    {
        foreach ((string reads, string told) in new[] { ("colour", "the pass itself"), ("nothing", "no other pass of the look") })
        {
            using var mod = new LookMod("passes", $$"""
                { "of": "rooms", "pens": {},
                  "passes": { "colour": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "reads": ["{{reads}}"] } } }
                """, "return {}");
            using var world = new StandInWorld(Rows).StartAt(40, 80);
            string failure = FailureOf(() => Begin(world, mod));
            Expect.True(failure.Contains($"looks/passes/look.json: passes.colour.reads: \"{reads}\" is {told}", StringComparison.Ordinal), failure);
        }
    }

    /// <summary>Of two passes that name rooms, the one that names this is made here and the other is not; a pass here that reads the other stops the mod, saying so.</summary>
    [Check]
    public void APassWhoseDataNamesRoomsIsMadeInThoseAloneAndOneThatReadsItElsewhereIsRefusedNamingIt()
    {
        // The stand-in room is known by its node's name.
        using (var mod = new LookMod("passes", """
            { "of": "rooms", "pens": {},
              "passes": { "here": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "rooms": ["Room"] },
                          "elsewhere": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "rooms": ["rooms/other.room"] } } }
            """, "return {}"))
        {
            using var world = Begun(mod);
            Frame(world, updates: 1);
            Expect.Equal(1, Drawn(PassOf(world, "here")).Count);
            Expect.True(world.Room.FindChild("elsewhere", recursive: true, owned: false) is null, "the pass of another room is not made");
        }

        using var reading = new LookMod("passes", """
            { "of": "rooms", "pens": {},
              "passes": { "elsewhere": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "rooms": ["rooms/other.room"] },
                          "colour": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "reads": ["elsewhere"] } } }
            """, "return {}");
        using var refused = new StandInWorld(Rows).StartAt(40, 80);
        string failure = FailureOf(() => Begin(refused, reading));
        Expect.True(failure.Contains("looks/passes/look.json: passes.colour.reads: \"elsewhere\" is not made in Room, which its data does not name", StringComparison.Ordinal), failure);
    }

    /// <summary>A picture two by one that a look's code made and set once is handed to the shader of every picture of the pass, those a longer frame makes after too.</summary>
    [Check]
    public void ItsCodeGivesAPassAPictureTheLookMadeWhichEachPictureOfThePassIsGivenThoseMadeAfterAmongThem()
    {
        using var mod = new LookMod("passes", """
            { "of": "rooms", "pens": {}, "code": "looks/passes/look.luau",
              "passes": { "settle": { "shader": "looks/passes/waves.gdshader", "width": 8, "height": 8, "covers": "view", "rounds": 2 } } }
            """, """
            return {
                draw = function(self)
                    if self.made == nil then
                        self.made = self:make_picture(2, 1, { { red = 1, green = 0, blue = 0 }, { red = 0, green = 1, blue = 0 } })
                        self:pass("settle"):set_picture("numbers", self.made)
                    end
                end,
            }
            """);
        using var world = Begun(mod);
        LookPass settle = PassOf(world, "settle");
        Frame(world, updates: 1);
        var given = (Texture2D)ShadersOf(settle)[0].GetShaderParameter("numbers");
        Expect.Equal(new Vector2(2, 1), given.GetSize());

        // A frame of three updates makes the pictures the pass lacks, each given the picture too.
        Frame(world, updates: 3);
        Expect.Equal(6, PicturesOf(settle).Count());
        Expect.True(ShadersOf(settle).All(shader => ReferenceEquals(given, shader.GetShaderParameter("numbers").Obj)), "every picture of the pass is given it");
    }

    /// <summary>The shaders of every picture of <paramref name="pass"/>.</summary>
    /// <param name="pass">The pass, whether or not its pictures are drawn this frame.</param>
    private static List<ShaderMaterial> ShadersOf(LookPass pass) =>
        [.. PicturesOf(pass).Select(picture => (ShaderMaterial)picture.GetNode<ColorRect>("Cells").Material)];

    /// <summary>A world whose room is set up with a mod's look.</summary>
    /// <param name="mod">The mod, which must outlast the world.</param>
    private static StandInWorld Begun(LookMod mod)
    {
        var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        return world;
    }

    /// <summary>Lays a mod over a world's assets, reads its looks' shaders, and sets the world's room up with its looks.</summary>
    /// <param name="world">The world, not set up yet.</param>
    /// <param name="mod">The mod, which must outlast the world.</param>
    private static void Begin(StandInWorld world, LookMod mod)
    {
        world.Session.Content.LayOver([mod.Folder]);
        LookShaders.Check(world.Session.Content, world.Session.Definition.AllLookPieces);
        world.Setup();
    }

    /// <summary>Plays <paramref name="updates"/> updates of the look clock and draws a frame, each picture of a pass to be drawn in it found afresh.</summary>
    /// <param name="world">The world, set up with the look.</param>
    /// <param name="updates">How many updates the frame shows; 0 for one in which play has not moved on.</param>
    private static void Frame(StandInWorld world, int updates)
    {
        foreach (SubViewport picture in world.Room.FindChildren("Picture*", "SubViewport", recursive: true, owned: false).Cast<SubViewport>())
            picture.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        for (int update = 0; update < updates; update++)
        {
            world.Step(1);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        world.Room.Looks!.DrawFrame();
    }

    /// <summary>Fails unless <paramref name="pass"/> is drawn <paramref name="rounds"/> times this frame for <paramref name="steps"/> updates, each told its round and drawn from the round before's picture.</summary>
    /// <param name="pass">The pass, just drawn (<see cref="Frame"/>).</param>
    /// <param name="rounds">How many rounds the frame should have had, of all its updates together.</param>
    /// <param name="steps">How many updates its shader should have been told of.</param>
    private static void Rounds(LookPass pass, int rounds, int steps)
    {
        List<SubViewport> pictures = [.. PicturesOf(pass).Where(picture => picture.RenderTargetUpdateMode == SubViewport.UpdateMode.Once)];
        Expect.Equal(rounds, pictures.Count);
        for (int round = 0; round < rounds; round++)
        {
            var shader = (ShaderMaterial)pictures[round].GetNode<ColorRect>("Cells").Material;
            Expect.Equal(round, (int)shader.GetShaderParameter("pass_round"));
            Expect.Equal(rounds, (int)shader.GetShaderParameter("pass_rounds"));
            Expect.Equal(steps, (int)shader.GetShaderParameter("steps"));
            if (round > 0)
                Expect.True(ReferenceEquals(pictures[round - 1].GetTexture(), (Texture2D)shader.GetShaderParameter("last")), $"round {round} is drawn from the picture round {round - 1} drew");
        }

        Expect.True(ReferenceEquals(pictures[^1].GetTexture(), pass.Picture), "the last round's picture is the one read after");
    }

    /// <summary>A pass of the room's look, by its name in the look's data; it fails the check where there is none.</summary>
    /// <param name="world">The world, set up with the look.</param>
    /// <param name="name">The pass's name.</param>
    private static LookPass PassOf(StandInWorld world, string name) =>
        world.Room.FindChild(name, recursive: true, owned: false) as LookPass ?? throw new CheckFailedException($"the look has a pass \"{name}\"");

    /// <summary>Every picture a pass has made, in the order they are drawn, whether or not one is this frame.</summary>
    /// <param name="pass">The pass of the look, whose pictures are viewports directly under it.</param>
    private static IEnumerable<SubViewport> PicturesOf(LookPass pass) => pass.GetChildren().OfType<SubViewport>();

    /// <summary>The shaders of the pictures of <paramref name="pass"/> to be drawn this frame, in the order they are drawn.</summary>
    /// <param name="pass">The pass, just drawn (<see cref="Frame"/>).</param>
    private static List<ShaderMaterial> Drawn(LookPass pass) =>
        [.. PicturesOf(pass).Where(picture => picture.RenderTargetUpdateMode == SubViewport.UpdateMode.Once).Select(picture => (ShaderMaterial)picture.GetNode<ColorRect>("Cells").Material)];

    /// <summary>Where <paramref name="picture"/> lies among every node of the room, in the order the tree holds them.</summary>
    /// <param name="world">The world whose room it is.</param>
    /// <param name="picture">A node of the room's, at any depth.</param>
    private static int Order(StandInWorld world, Node picture) =>
        world.Room.FindChildren("*", "", recursive: true, owned: false).IndexOf(picture);

    /// <summary>What the failure of a mod's look says as something is played.</summary>
    /// <param name="play">What is played, which must end in a failure of the mod's.</param>
    /// <exception cref="CheckFailedException">It did not.</exception>
    private static string FailureOf(Action play)
    {
        try
        {
            play();
        }
        catch (Exception failed) when (failed is ModCodeException or ContentException)
        {
            return failed.Message;
        }

        throw new CheckFailedException("Play went on without stopping at a failure of the mod.");
    }
}
