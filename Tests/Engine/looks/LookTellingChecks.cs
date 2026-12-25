using Engine.Actors;
using Engine.Content;
using Engine.Looks;
using Engine.Shared;
using Engine.Tests.Content;
using Engine.Tests.World;
using Engine.World;
using Godot;
using Engine.Scripting;

namespace Engine.Tests.Looks;

/// <summary>
/// Checks of what a look is told and what it takes the place of (#5311): signals and cues after the update they happened in,
/// <c>load_</c> and <c>draw_</c> functions in the game's place, the highest mod's winning, and its passes and bits read from
/// its data.
/// </summary>
public sealed class LookTellingChecks
{
    /// <summary>A room with ground from 80 down.</summary>
    private static readonly string[] Rows = ["................", "................", "................", "................", "................", "################"];

    /// <summary>A cue the room shows is told with its name and place once the update it was shown in is over.</summary>
    [Check]
    public void ACueIsToldAfterTheUpdateItIsShownIn()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_cue = function(self, cue, x, y) error(cue .. " at " .. x .. " " .. y) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        world.Room.Shows("lever_pulled", PixelPosition.FromWhole(10, 20));
        world.Step(1);
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith("looks/telling/look.luau:1: lever_pulled at 10 20", StringComparison.Ordinal), told);
    }

    /// <summary>A player who falls to the ground is told as landed on that update alone, at their feet and with a speed over 0, and not through thirty updates of running after.</summary>
    [Check]
    public void ThePlayerLandingIsToldOnceOnTheUpdateTheyLandAtTheirFeetAndNeverInTheAirOrRunning()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_player_landed = function(self, x, y, landing) error("landed at " .. x .. " " .. y .. " at " .. landing.speed) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 40);
        Begin(world, mod);

        // Falling: told nothing, update after update, until the update the player comes down on, which is told their
        // feet.
        string? told = null;
        int updates = 0;
        while (told is null)
        {
            Expect.True(updates++ < 120, "the player lands");
            bool inAir = !world.Player.IsOnGround;
            world.Step(1);
            try
            {
                world.Room.Looks!.AfterUpdate(played: true);
                Expect.False(world.Player.IsOnGround && inAir, "the update the player came down on is told");
            }
            catch (ModCodeException landed)
            {
                Expect.True(inAir && world.Player.IsOnGround, $"told only on the update the player came down on: {landed.Message}");
                told = landed.Message;
            }
        }

        PixelPosition feet = world.Player.Feet;
        string at = $"landed at {feet.X.ToNumber()} {feet.Y.ToNumber()} at ";
        Expect.True(told.Contains(at, StringComparison.Ordinal), told);
        Expect.True(double.Parse(told[(told.IndexOf(at, StringComparison.Ordinal) + at.Length)..], System.Globalization.CultureInfo.InvariantCulture) > 0, $"told how fast the player came down: {told}");

        // Running along the ground: told nothing.
        for (int update = 0; update < 30; update++)
        {
            world.Step(1, Engine.Input.GameAction.Right);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        Expect.True(world.Player.Position.X.Whole > 50, $"the player ran, to {world.Player.Position.X.Whole}");
    }

    /// <summary>A block of one tile that gives way under the player is told on that update alone, at the tile's middle, with the colours it was drawn in as it stood.</summary>
    [Check]
    public void EachTileOfABlockThatBreaksIsToldAtItsMiddleAfterTheUpdateItBreaksAndNeverBefore()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_block_broke = function(self, x, y, breaking) error("broke at " .. x .. " " .. y .. " in " .. #breaking.colours .. " " .. (if #breaking.colours > 0 then math.round(breaking.colours[1].red * 255) else "none")) end }""");
        // The player stands on a block that gives way when stood on, the tile under their feet from 32 to 48 across.
        using var world = new StandInWorld("................", "................", "................", "................", "................",
            "##C#############", "################").StartAt(40, 80);
        Begin(world, mod);
        var tile = new PixelRect(32, 80, 16, 16);
        string? told = null;
        IReadOnlyList<Color> stoodIn = [];
        for (int updates = 0; told is null; updates++)
        {
            Expect.True(updates < 60, "the block breaks under the player");
            bool stood = world.Room.Terrain.BlocksIn(tile).Count > 0;
            stoodIn = world.Room.Terrain.ColoursShownAt(32, 80);
            world.Step(1);
            bool stands = world.Room.Terrain.BlocksIn(tile).Count > 0;
            try
            {
                world.Room.Looks!.AfterUpdate(played: true);
                Expect.True(stands || !stood, "the update it broke on is told");
            }
            catch (ModCodeException broke)
            {
                Expect.True(stood && !stands, $"told only on the update it broke: {broke.Message}");
                told = broke.Message;
            }
        }

        // Told the colours it was drawn in as it stood, the most used first.
        Expect.True(told.EndsWith($"broke at 40 88 in {stoodIn.Count} {(stoodIn.Count > 0 ? stoodIn[0].R8 : "none")}", StringComparison.Ordinal), told);

        // Broken, it is told no more.
        for (int update = 0; update < 20; update++)
        {
            world.Step(1);
            world.Room.Looks!.AfterUpdate(played: true);
        }
    }

    /// <summary>A block a shot breaks is told with the shot's kind and the picture shown there, which in the stand-in's room is none.</summary>
    [Check]
    public void ATileOfABlockAHitBreaksIsToldThePictureItStoodInAndTheKindsOfTheHit()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_block_broke = function(self, x, y, breaking) error("broke at " .. x .. " in " .. breaking.picture .. " by " .. table.concat(breaking.kinds, "+") .. ".") end }""");
        // A block a shot breaks under the player's feet, from 32 to 48 across, and one beside it that gives way when
        // stood on.
        using var world = new StandInWorld("................", "................", "................", "................", "................",
            "##S#############", "################").StartAt(88, 80);
        Begin(world, mod);
        // The stand-in's tiles are drawn with no picture: it is told the one drawn there, none.
        string stood = world.Room.Terrain.PictureShownAt(5, 2);
        world.Room.Terrain.TakeHit(new Hit(1, HitSide.Player, new HitKind("shot")), new PixelRect(32, 80, 1, 1));
        string? told = null;
        try
        {
            world.Room.Looks!.AfterUpdate(played: true);
        }
        catch (ModCodeException broke)
        {
            told = broke.Message;
        }

        Expect.True(told is not null && told.Contains($"broke at 40 in {stood} by shot.", StringComparison.Ordinal), told ?? "nothing told");
    }

    /// <summary>With no mod, the room's looks hold nothing heard on any of ninety updates, though a block breaks and the player lands within them.</summary>
    [Check]
    public void WithNoLookToldWhatHappensNothingIsGatheredToTellThem()
    {
        // The player stands on a block that gives way when stood on, falls through it and lands below: with no mod, no
        // look is told what happens, and nothing is kept to tell one.
        using var world = new StandInWorld("................", "................", "................", "................", "................",
            "##C#############", "................", "................", "################").StartAt(40, 80);
        world.Setup();
        var heard = (System.Collections.IList)typeof(LookHost).GetField("_heard", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(world.Room.Looks)!;
        var tile = new PixelRect(32, 80, 16, 16);
        bool broke = false;
        for (int update = 0; update < 90; update++)
        {
            world.Step(1);
            broke |= world.Room.Terrain.BlocksIn(tile).Count == 0;
            Expect.Equal(0, heard.Count);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        Expect.True(broke, "the block broke under the player");
    }

    /// <summary>An enemy's death is told with its place, data file, body and colours as they were, though it has left the room, and nothing through twenty updates of its life.</summary>
    [Check]
    public void AnEnemyThatDiesIsToldWhereItStoodAfterTheUpdateItDiesAndNeverWhileItLives()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """
            return { on_enemy_died = function(self, x, y, death)
                error("died at " .. x .. " " .. y .. " of " .. death.definition .. " " .. tostring(death.body and death.body.width) .. " [" .. death.death .. "] in " .. #death.colours)
            end }
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        var enemy = world.Place(new Engine.Tests.Actors.StandInEnemy { Name = "Enemy" }, 160, 40);
        Begin(world, mod);
        for (int update = 0; update < 20; update++)
        {
            world.Step(1);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        PixelPosition stood = enemy.Position;
        string body = enemy.OwnRect is { } own ? own.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) : "nil";
        int colours = LookColour.OfShown(enemy.Visuals).Count;
        enemy.Die();
        // Gone from the room by the time it is told, it is told as it was.
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.Contains($"died at {stood.X.ToNumber()} {stood.Y.ToNumber()} of {enemy.DataFile} {body} [", StringComparison.Ordinal), told);
        Expect.True(told.EndsWith($"] in {colours}", StringComparison.Ordinal), $"told the colours it showed as it died: {told}");
    }

    /// <summary>The death of an enemy killed by a rocket is told with the same handle the look kept of it, not frozen, and the hit's way, kind and where the one who dealt it stood.</summary>
    [Check]
    public void AnEnemysDeathIsToldWithTheHandleTheRoomHandedForItWhileItLivedWhetherItWasFrozenAndTheHitThatEmptiedItsHealth()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """
            return {
                step = function(self) self.kept = self:room():enemies()[1] end,
                on_enemy_died = function(self, x, y, death)
                    local hit = death.hit
                    error("same " .. tostring(death.enemy == self.kept) .. " frozen " .. tostring(death.frozen) .. " way " .. hit.way_x .. " " .. hit.way_y
                        .. " kinds " .. table.concat(hit.kinds, " ") .. " by " .. hit.by_x .. " " .. hit.by_y .. " pictures " .. #death.pictures)
                end,
            }
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        var enemy = world.Place(new Engine.Tests.Actors.StandInEnemy { Name = "Enemy" }, 160, 40);
        Begin(world, mod);
        world.Step(1);
        world.Room.Looks!.AfterUpdate(played: true);

        // Killed by a rocket going right and a little up, launched by the player: told the handle the look kept as it
        // stepped.
        Engine.Collision.Collider part = EntityNode.ColliderOf(enemy, Engine.Collision.ColliderRole.Hurtbox) ?? throw new CheckFailedException("no hurtbox");
        PixelPosition by = world.Player.Position;
        Expect.Equal(HitResult.Destroyed, enemy.TakeHit(new Hit(100000, HitSide.Player, new HitKind("rocket")) { Direction = PixelOffset.FromWhole(3, -1), Source = world.Player }, part));
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith($"same true frozen false way 3 -1 kinds rocket by {by.X.ToNumber()} {by.Y.ToNumber()} pictures 0", StringComparison.Ordinal), told);
    }

    /// <summary>
    /// Of a pen's drawings, one that carries values is a part's of its own, given them, and those after it that carry none
    /// another's; each part has the pen's shader and light, and is kept for the next frame, which adds one where it needs it.
    /// </summary>
    [Check]
    public void ADrawingThatCarriesValuesIsDrawnByAPartOfThePenThatGivesThemToItsShaderAndTheDrawingsAfterItThatCarryNoneByAnotherInOrder()
    {
        using var mod = new LookMod("carrying", """{ "of": "rooms", "pens": { "pieces": { "depth": "blasts", "shader": "looks/carrying/carried.gdshader", "lit_by": ["glows"] } }, "code": "looks/carrying/look.luau" }""",
            """
            return { draw = function(self)
                local pen = self:pen("pieces")
                pen:rect(0, 0, 1, 1)
                pen:carry("middle", 1, 2)
                pen:carry("spin", 0.5)
                pen:rect(1, 0, 1, 1)
                pen:rect(2, 0, 1, 1)
                pen:rect(3, 0, 1, 1)
                if self.more then
                    pen:carry("middle", 3, 4)
                    pen:carry("spin", 0.25)
                    pen:rect(4, 0, 1, 1)
                end
                self.more = true
            end }
            """);
        File.WriteAllText(Path.Combine(mod.Look, "carried.gdshader"),
            "shader_type canvas_item;\ninstance uniform vec2 middle = vec2(0.0);\ninstance uniform float spin = 0.0;\nvoid fragment() { COLOR = vec4(middle, spin, 1.0); }\n");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        world.Room.Looks!.DrawFrame();
        LookPen pen = (world.Room.FindChild("looks_carrying_look_json", recursive: true, owned: false) ?? throw new CheckFailedException("the look is shown")).GetNode<LookPen>("pieces");

        // The pen draws what comes before the first drawing that carries values; a part draws that drawing, given its values;
        // another, given none, the two after it.
        Node2D[] parts = [.. pen.GetChildren().OfType<Node2D>().Where(child => child is not PointLight2D)];
        Expect.Equal(2, parts.Length);
        Expect.True(parts.All(part => part.Material == pen.Material), "each part draws with the pen's shader");
        Expect.True(parts.All(part => part.LightMask == pen.LightMask), "and is lit as the pen is");
        Expect.Equal("middle (1, 2) spin 0.5 | ", GivenTo(parts));
        Expect.Equal("1 | 2 3", RunsOf(parts));

        // The next frame a third part draws a fourth drawing with values of its own; the first is given nothing again.
        world.Room.Looks!.DrawFrame();
        Node2D[] more = [.. pen.GetChildren().OfType<Node2D>().Where(child => child is not PointLight2D)];
        Expect.Equal(3, more.Length);
        Expect.True(ReferenceEquals(parts[0], more[0]) && ReferenceEquals(parts[1], more[1]), "the parts are kept");
        Expect.Equal("middle (1, 2) spin 0.5 |  | middle (3, 4) spin 0.25", GivenTo(more));
        Expect.Equal("1 | 2 3 | 4", RunsOf(more));
    }

    /// <summary>The values each of <paramref name="parts"/> of a pen gave its shader as instance uniforms, each by its name, a part's after another's.</summary>
    /// <param name="parts">The nodes under the pen that draw for it, its lights left out, in order.</param>
    private static string GivenTo(Node2D[] parts) =>
        string.Join(" | ", parts.Select(part =>
        {
            string names = (string)part.GetType().GetProperty("Names")!.GetValue(part)!;
            var given = (Variant[])part.GetType().GetProperty("Given")!.GetValue(part)!;
            return string.Join(" ", names.Length == 0 ? [] : names.Split(' ').Select((name, at) => $"{name} {given[at].Obj}"));
        }));

    /// <summary>The left edges of the rectangles each of <paramref name="parts"/> of a pen draws, a part's after another's.</summary>
    /// <param name="parts">The nodes under the pen that draw for it, its lights left out, in order.</param>
    private static string RunsOf(Node2D[] parts) =>
        string.Join(" | ", parts.Select(part =>
        {
            var run = (System.Collections.IEnumerable)part.GetType().GetField("_run", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(part)!;
            return string.Join(" ", run.Cast<object>().Select(drawn => ((Rect2)drawn.GetType().GetProperty("Rect")!.GetValue(drawn)!).Position.X));
        }));

    /// <summary>A drawing that carries a value, made by a look that draws an enemy's remains in the game's place, is a part's of the pen, given the value.</summary>
    [Check]
    public void ADrawingThatCarriesValuesMadeInAFunctionInTheGamesPlaceIsDrawnByAPartAsOneOfTheLooksOwnDrawingIs()
    {
        using var mod = new LookMod("carrying", """{ "of": "rooms", "pens": { "pieces": { "depth": "blasts", "shader": "looks/carrying/carried.gdshader" } }, "code": "looks/carrying/look.luau" }""",
            """
            return { draw_crumbling = function(self, remains)
                local pen = self:pen("pieces")
                pen:carry("middle", 5, 6)
                pen:rect(7, 0, 1, 1)
            end }
            """);
        File.WriteAllText(Path.Combine(mod.Look, "carried.gdshader"),
            "shader_type canvas_item;\ninstance uniform vec2 middle = vec2(0.0);\nvoid fragment() { COLOR = vec4(middle, 0.0, 1.0); }\n");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("effects/crumbling.json", """{ "steps": [ { "picture": "", "updates": 30 } ] }""");
        Begin(world, mod);
        world.Room.Spawn(Remains.Of(FrameTimeline.Read(world.Session.Content, "effects/crumbling.json"), PixelPosition.FromWhole(100, 50), DropTable.Nothing));
        world.Room.Looks!.DrawFrame();
        LookPen pen = (world.Room.FindChild("looks_carrying_look_json", recursive: true, owned: false) ?? throw new CheckFailedException("the look is shown")).GetNode<LookPen>("pieces");
        Node2D[] parts = [.. pen.GetChildren().OfType<Node2D>().Where(child => child is not PointLight2D)];
        Expect.Equal("middle (5, 6)", GivenTo(parts));
        Expect.Equal("7", RunsOf(parts));
    }

    /// <summary>The light mask of a pen and of a kind of bit is that of the lights its data names, Godot's plain one where it names none, and the backdrop's for a pen at that depth.</summary>
    [Check]
    public void APenAndABitAreLitByTheKindsOfLightTheirDataNamesAndByTheRoomsOwnAloneWhereItNamesNone()
    {
        using var mod = new LookMod("lit", """
            { "of": "rooms", "code": "looks/lit/look.luau", "pens": {
                "plain": { "depth": "things" }, "every": { "depth": "things", "lit_by": ["room", "glows", "behind_front"] },
                "glows": { "depth": "things", "lit_by": ["glows"] }, "far": { "depth": "backdrop", "lit_by": [] } } }
            """, """return { step = function(self) self:throw("plain", 10, 10) self:throw("every", 10, 10) end }""");
        File.WriteAllText(Path.Combine(mod.Look, "bits", "plain.json"), """{ "palette": [[1, 1, 1, 1]], "cooling": 10, "size": 1, "depth": "things" }""");
        File.WriteAllText(Path.Combine(mod.Look, "bits", "every.json"), """{ "palette": [[1, 1, 1, 1]], "cooling": 10, "size": 1, "depth": "things", "lit_by": ["room", "glows", "behind_front"] }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        world.Room.Looks!.AfterUpdate(played: true);
        Node look = world.Room.FindChild("looks_lit_look_json", recursive: true, owned: false) ?? throw new CheckFailedException("the look is shown");

        // The mask Godot gives whatever is drawn, which the room's own light reaches; what stands in the room; a glow's; and the backdrop's.
        Expect.Equal(1, look.GetNode<LookPen>("plain").LightMask);
        Expect.Equal(Engine.World.BehindFront.Lit, look.GetNode<LookPen>("every").LightMask);
        Expect.Equal(Engine.World.GlowLight.Mask, look.GetNode<LookPen>("glows").LightMask);
        Expect.Equal(Engine.World.Backdrop.FarLightMask, look.GetNode<LookPen>("far").LightMask);
        Expect.Equal(1, look.GetNode<LookBits>("Bits_plain").LightMask);
        Expect.Equal(Engine.World.BehindFront.Lit, look.GetNode<LookBits>("Bits_every").LightMask);
    }

    /// <summary>A pen lit by a light there is no kind of stops the mod as the room is set up, naming the pen and the light.</summary>
    [Check]
    public void AKindOfLightThereIsNotIsTheModsErrorAtItsPen()
    {
        using var mod = new LookMod("lit", """{ "of": "rooms", "pens": { "lamp": { "depth": "things", "lit_by": ["moon"] } } }""", "return {}");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        string told = FailureOf(() => Begin(world, mod));
        Expect.True(told.Contains("pens.lamp", StringComparison.Ordinal) && told.Contains("moon", StringComparison.Ordinal), told);
    }

    /// <summary>A pen with a shader, asked for a plain rectangle, has no node beneath it.</summary>
    [Check]
    public void APenNoneOfWhoseDrawingsCarriesAValueHasNoPart()
    {
        using var mod = new LookMod("plain", """{ "of": "rooms", "pens": { "plain": { "depth": "blasts", "shader": "looks/plain/waves.gdshader" } }, "code": "looks/plain/look.luau" }""",
            """return { draw = function(self) self:pen("plain"):rect(0, 0, 1, 1) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        world.Room.Looks!.DrawFrame();
        LookPen pen = (world.Room.FindChild("looks_plain_look_json", recursive: true, owned: false) ?? throw new CheckFailedException("the look is shown")).GetNode<LookPen>("plain");
        Expect.Equal(0, pen.GetChildCount());
    }

    /// <summary>A wall jump begun facing right is told once, a pixel left of the player's body at the height of their feet, and neither running before nor the jump after is.</summary>
    [Check]
    public void AWallJumpIsToldOnceAtThePlayersFeetOnTheSideOfTheWallBehindThem()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_player_wall_jumped = function(self, x, y) error("jumped off at " .. x .. " " .. y) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);

        // Standing and running: told nothing.
        for (int update = 0; update < 20; update++)
        {
            world.Step(1, Engine.Input.GameAction.Right);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        Expect.Equal(Engine.Shared.Facing.Right, world.Player.Facing);
        world.Player.ChangeState(new Engine.Actors.WallJumpingState());
        PixelRect body = world.Player.BodyRect;
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith($"jumped off at {body.Left - 1} {world.Player.Feet.Y.Whole}", StringComparison.Ordinal), told);

        // Carried on by the jump: told nothing more.
        for (int update = 0; update < 10; update++)
        {
            world.Step(1, Engine.Input.GameAction.Jump);
            world.Room.Looks!.AfterUpdate(played: true);
        }
    }

    /// <summary>The player falling into water and lifted out of it is told each time, on that update, at the surface and with the liquid's file; standing in it is not told.</summary>
    [Check]
    public void ThePlayersFeetCrossingTheLiquidsSurfaceAreToldWhereTheyCrossItEachWayAndNeverOtherwise()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""", """
            return {
                on_player_entered_liquid = function(self, x, y, liquid) error("went in at " .. x .. " " .. y .. " of " .. liquid.kind) end,
                on_player_left_liquid = function(self, x, y, liquid) error("came out at " .. x .. " " .. y .. " of " .. liquid.kind) end,
            }
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 40);
        world.Assets.With("water.json", """{ "name": "water" }""");
        world.Place(new Liquid { Name = "Water", TypeFile = "water.json", LowSurface = 60, HighSurface = 60 }, 0, 0);
        Begin(world, mod);

        // Falling from above it: told nothing until the update the player's feet go under its surface.
        string? told = null;
        double surface = 0;
        for (int updates = 0; told is null; updates++)
        {
            Expect.True(updates < 120, "the player's feet go in");
            bool wasIn = world.Player.FeetAreInLiquid;
            world.Step(1);
            // Its surface stirs: where it stood on the update.
            surface = world.Room.Liquid!.Surface.ToNumber();
            try
            {
                world.Room.Looks!.AfterUpdate(played: true);
                Expect.True(wasIn == world.Player.FeetAreInLiquid, "the update the player's feet went in on is told");
            }
            catch (ModCodeException crossed)
            {
                Expect.True(!wasIn && world.Player.FeetAreInLiquid, $"told only on the update the player's feet went in: {crossed.Message}");
                told = crossed.Message;
            }
        }

        Expect.True(told.EndsWith($"went in at {world.Player.Position.X.ToNumber()} {surface} of water.json", StringComparison.Ordinal), told);

        // Standing in it: told nothing.
        world.StepUntilLanded();
        for (int update = 0; update < 20; update++)
        {
            world.Step(1);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        // Lifted out of it: told the player came out, where they crossed it.
        world.Player.Position = new PixelPosition(world.Player.Position.X, world.Player.Position.Y - Pixels.FromWhole(40));
        world.Step(1);
        surface = world.Room.Liquid!.Surface.ToNumber();
        told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith($"came out at {world.Player.Position.X.ToNumber()} {surface} of water.json", StringComparison.Ordinal), told);
    }

    /// <summary>A player who runs off a ledge into lava is told as burned on every update their feet are under it, at their body's middle, and on none before.</summary>
    [Check]
    public void TheRoomHurtingThePlayerIsToldOnEachUpdateItDoesAtTheMiddleOfTheirBodyAndNeverOtherwise()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_player_burned = function(self, x, y, burn) error("burned at " .. x .. " " .. y .. " by " .. burn.source) end }""");
        // A ledge above the liquid's surface, and a pit beneath it to the right.
        using var world = new StandInWorld("................", "................", "................", "................", "................",
            "######..........", "................", "################").StartAt(40, 80);
        world.Assets.With("lava.json", """{ "name": "lava", "damage_hundredths": 1 }""");
        world.Place(new Liquid { Name = "Lava", TypeFile = "lava.json", LowSurface = 100, HighSurface = 100 }, 0, 0);
        Begin(world, mod);
        int burned = 0, standing = 0;
        for (int update = 0; update < 120; update++)
        {
            world.Step(1, Engine.Input.GameAction.Right);
            bool under = world.Room.Liquid!.IsSubmerged(world.Player.Feet);
            standing += under ? 0 : 1;
            try
            {
                world.Room.Looks!.AfterUpdate(played: true);
                Expect.False(under, $"the update {update} the player's feet were under it is told");
            }
            catch (ModCodeException told)
            {
                Expect.True(under, $"told only while the player's feet are under it, on the update {update}: {told.Message}");
                PixelRect body = world.Player.BodyRect;
                Expect.True(told.Message.Contains($"burned at {body.Left + body.Width / 2} {body.Top + body.Height / 2} by ", StringComparison.Ordinal), told.Message);
                burned++;
            }
        }

        Expect.True(standing > 0 && burned > 0, $"the player stood out of it for {standing} updates and was burned in it for {burned}");
    }

    /// <summary>A room built twice of a file that places such a thing holds, each time, its name and look name, and no node of it.</summary>
    [Check]
    public void ARoomBuiltOfItsFileIsGivenThePlaceOfAThingOnlyLookedAtAndNotTheThing()
    {
        using var assets = new TempAssets();
        assets.With("rooms/misty.room", """{ "things": { "Mist": { "kind": "only_looked", "at": [8, 8] } } }""");
        var builder = new RoomBuilder(assets.Library, [PlacedKind.Of<OnlyLooked>()]);

        // As the room is entered, and again as it is entered anew: each built of the file, neither has the thing made.
        foreach (int entering in new[] { 1, 2 })
        {
            Room room = builder.Build("rooms/misty.room");
            Expect.True(room.GetNodeOrNull("Mist") is null, $"the thing only looked at is not made as the room is built, entering {entering}");
            Expect.Equal("Mist only_looked", string.Join(" ", room.OnlyLooks.Select(place => $"{place.Name} {place.LookName}")));
            room.Free();
        }
    }

    /// <summary>With a look that gives the thing's load function none is made, as the room is set up or as a frame is drawn.</summary>
    [Check]
    public void AThingOnlyLookedAtIsNeverMadeWhereALookShownTakesItsPlace()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { load_only_looked = function(self, thing) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        int before = OnlyLooked.EverMade;
        PlaceMist(world);
        Begin(world, mod);
        world.Session.DrawLooks();
        Expect.True(world.Room.GetNodeOrNull("Mist") is null, "the mist is not in the room");
        Expect.Equal(before, OnlyLooked.EverMade);
    }

    /// <summary>With a look that does not give the thing's load function it is in the room once that is set up.</summary>
    [Check]
    public void AThingOnlyLookedAtIsMadeWhereNoLookTakesItsPlace()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""", "return {}");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        PlaceMist(world);
        Begin(world, mod);
        Expect.True(world.Room.GetNodeOrNull("Mist") is OnlyLooked, "the mist is made as the room places it");
    }

    /// <summary>With a look for a lit display, the thing is made at the first frame the display is unlit, gone at the first it is lit again, and the look's load function called a second time.</summary>
    [Check]
    public void AThingOnlyLookedAtIsMadeWhileTheLookThatTakesItsPlaceIsNotShownAndLetGoAsItIsShownAgain()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "display": { "lit": true }, "pens": {}, "code": "looks/telling/look.luau" }""", """
            local Look = {}
            function Look.load_only_looked(self, thing) self.loads = (self.loads or 0) + 1 end
            function Look.step(self) if self.loads == 2 then error("loaded again as it was shown again") end end
            return Look
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        PlaceMist(world);
        Begin(world, mod);
        var definition = (Engine.Tests.Core.StandInDefinition)world.Session.Definition;
        Expect.True(world.Room.GetNodeOrNull("Mist") is null, "taken as the room is set up");

        // The display changes mid-room: the look is not shown, and the game's mist is made at the next frame.
        definition.Display["lit"] = false;
        world.Session.DrawLooks();
        Expect.True(world.Room.GetNodeOrNull("Mist") is OnlyLooked, "made while the look is not shown");

        // Shown again: the mist is let go of, and the look loads in its place again.
        definition.Display["lit"] = true;
        world.Session.DrawLooks();
        Expect.True(world.Room.GetNodeOrNull("Mist") is null, "let go of as the look is shown again");
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith("loaded again as it was shown again", StringComparison.Ordinal), told);
    }

    /// <summary>Gives the world's room the place of a thing only looked at, named "Mist", as a room built of its file is given it.</summary>
    /// <param name="world">The world, not set up yet.</param>
    private static void PlaceMist(StandInWorld world) => world.Room.PlaceOnlyLook("Mist", "only_looked", static () => new OnlyLooked { Name = "Mist" });

    /// <summary>A load function is handed the name the room gives the thing, and can ask the room its width by then.</summary>
    [Check]
    public void ALoadFunctionIsGivenTheThingsNameOnceTheRoomIsSetUp()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { load_only_looked = function(self, thing) error("loaded " .. thing .. " in a room " .. self:room():width() .. " wide") end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        PlaceMist(world);
        string told = FailureOf(() => Begin(world, mod));
        Expect.True(told.EndsWith($"loaded Mist in a room {world.Room.Terrain.WidthInPixels} wide", StringComparison.Ordinal), told);
    }

    /// <summary>A look's <c>draw_liquid</c> is called once a frame, three times in three, and not in the five updates before them.</summary>
    [Check]
    public void ADrawFunctionIsAskedOnceForEachFrameInTheGamesPlace()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""", """
            local Look = {}
            function Look.draw_liquid(self)
                self.frames = (self.frames or 0) + 1
                if self.frames == 3 then error("drew the liquid for a third frame") end
            end
            return Look
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("water.json", """{ "name": "water" }""");
        world.Place(new Liquid { Name = "Water", TypeFile = "water.json", LowSurface = 60, HighSurface = 60 }, 0, 0);
        Begin(world, mod);
        world.Step(5);
        world.Session.DrawLooks();
        world.Session.DrawLooks();
        string told = FailureOf(world.Session.DrawLooks);
        Expect.True(told.EndsWith("looks/telling/look.luau:4: drew the liquid for a third frame", StringComparison.Ordinal), told);
    }

    /// <summary>Of two mods whose looks give <c>draw_liquid</c>, that of the one laid first is called.</summary>
    [Check]
    public void WhereTwoModsGiveOneFunctionTheHigherModsIsCalled()
    {
        using var higher = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { draw_liquid = function(self) error("the higher mod's") end }""");
        using var lower = new LookMod("other", """{ "of": "rooms", "pens": {}, "code": "looks/other/look.luau" }""",
            """return { draw_liquid = function(self) error("the lower mod's") end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("water.json", """{ "name": "water" }""");
        world.Place(new Liquid { Name = "Water", TypeFile = "water.json", LowSurface = 60, HighSurface = 60 }, 0, 0);
        world.Session.Content.LayOver([higher.Folder, lower.Folder]);
        world.Setup();
        string told = FailureOf(world.Session.DrawLooks);
        Expect.True(told.EndsWith("the higher mod's", StringComparison.Ordinal), told);
    }

    /// <summary>
    /// <c>base_draws</c> is false with no giver beneath, or one of the game's own that draws another liquid, and true with one
    /// that draws this liquid or a lower mod's; none of them is called to answer it.
    /// </summary>
    [Check]
    public void WithinADrawFunctionALookAsksWhetherAGiverBeneathWouldDrawTheThingInTheGamesPlaceWithNothingCalled()
    {
        // None beneath: the liquid would draw its own picture.
        Expect.Equal("beneath draws false", BeneathAnswer(static _ => null, lowerCode: null));

        // The game's own beneath, which draws only the liquid it is the look of: this liquid, or another.
        Expect.Equal("beneath draws true", BeneathAnswer(static water => new DrawsOneLiquid(water), lowerCode: null));
        Expect.Equal("beneath draws false", BeneathAnswer(static _ => new DrawsOneLiquid(new AnotherLiquid()), lowerCode: null));

        // A lower mod's look that gives the function counts as drawing, whatever is beneath it.
        Expect.Equal("beneath draws true", BeneathAnswer(static _ => null, """return { draw_liquid = function(self) error("the lower mod's was called") end }"""));
    }

    /// <summary>
    /// What a mod's look of the room's water answers, asked within its <c>draw_liquid</c> whether a giver beneath draws the water:
    /// beneath it the game's own look <paramref name="own"/> makes of the water, where it makes one, and a lower mod's look whose
    /// code is <paramref name="lowerCode"/>, where there is one.
    /// </summary>
    /// <param name="own">Makes the game's own look, given the room's water; null for none.</param>
    /// <param name="lowerCode">The code of the lower mod's look; null for one that gives no function.</param>
    /// <returns>"beneath draws true" or "beneath draws false".</returns>
    private static string BeneathAnswer(Func<Liquid, ILook?> own, string? lowerCode)
    {
        using var asking = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { draw_liquid = function(self) error("beneath draws " .. tostring(self:base_draws())) end }""");
        using var lower = new LookMod("other", """{ "of": "rooms", "pens": {}, "code": "looks/other/look.luau" }""", lowerCode ?? "return {}");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("water.json", """{ "name": "water" }""");
        var water = new Liquid { Name = "Water", TypeFile = "water.json", LowSurface = 60, HighSurface = 60 };
        world.Place(water, 0, 0);
        if (own(water) is { } look)
            world.Room.JoinLook(look);
        world.Session.Content.LayOver([asking.Folder, lower.Folder]);
        world.Setup();
        string told = FailureOf(world.Session.DrawLooks);
        return told[(told.LastIndexOf(": ", StringComparison.Ordinal) + 2)..];
    }

    /// <summary>A look of the game's own that gives <c>draw_liquid</c> and draws only <paramref name="draws"/>, as the game's own looks of a liquid do; never called here.</summary>
    /// <param name="draws">The one liquid it says it draws.</param>
    private sealed class DrawsOneLiquid(IDrawnByLook draws) : ILook
    {
        /// <summary>The rank of the game's own looks, beneath every mod's.</summary>
        public int Rank => ILook.GamesOwn;

        /// <summary>True: it is always shown.</summary>
        public bool IsShown => true;

        /// <summary>For <c>draw_liquid</c>, a function that fails the check if it is called and says it draws its one liquid; null for any other name.</summary>
        /// <param name="name">The function asked for.</param>
        public LookFunction? Gives(string name) => name == "draw_liquid"
            ? LookFunction.Of(static (in LookCall call) => throw new CheckFailedException("the game's own look was called"), thing => ReferenceEquals(thing, draws))
            : null;
    }

    /// <summary>A liquid other than the room's, which a look may draw.</summary>
    private sealed class AnotherLiquid : IDrawnByLook
    {
        /// <summary>The name of a liquid to a look, so that the one that draws it is <c>draw_liquid</c>.</summary>
        public string LookName => "liquid";

        /// <summary>What a look sees of it: itself.</summary>
        public object Seen => this;

        /// <summary>Does nothing: it has no picture of its own to show or hide.</summary>
        /// <param name="shown">Whether its own would be shown.</param>
        public void ShowOwn(bool shown)
        {
        }
    }

    /// <summary>A pass whose data has it 0 cells wide stops the mod as the room is set up, with where in the data it is.</summary>
    [Check]
    public void APassOfNoSizeIsRefusedNamingIt()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "passes": { "waves": { "shader": "looks/telling/waves.gdshader", "width": 0, "height": 8, "covers": "view" } } }""", "return {}");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        string told = FailureOf(() => Begin(world, mod));
        Expect.True(told.Contains("looks/telling/look.json: passes.waves: A pass is 0 cells across", StringComparison.Ordinal), told);
    }

    /// <summary>A kind of bit with no colours stops the mod as the look's code first throws one, naming the bit's file.</summary>
    [Check]
    public void AKindOfBitWithNoColoursIsRefusedNamingIt()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { step = function(self) self:throw("dust", 10, 10) end }""");
        File.WriteAllText(Path.Combine(mod.Look, "bits", "dust.json"), """{ "palette": [], "cooling": 10, "size": 1, "depth": "things" }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.Contains("looks/telling/bits/dust.json: A kind of bit has at least one colour.", StringComparison.Ordinal), told);
    }

    /// <summary>An enemy frozen for twenty updates is told as frozen once and as thawed once, each on its update with the enemy's place and body, and nothing before or between.</summary>
    [Check]
    public void AnEnemyIsToldFrozenOnTheUpdateItFreezesAndThawedOnTheUpdateItThawsAndNeverOtherwise()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """
            return {
                on_enemy_frozen = function(self, x, y, enemy) error("frozen at " .. x .. " " .. y .. " " .. tostring(enemy.body and enemy.body.width)) end,
                on_enemy_thawed = function(self, x, y, enemy) error("thawed at " .. x .. " " .. y .. " " .. tostring(enemy.body and enemy.body.width)) end,
            }
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        var enemy = world.Place(new Engine.Tests.Actors.StandInEnemy { Name = "Enemy" }, 160, 40);
        Begin(world, mod);
        for (int update = 0; update < 10; update++)
        {
            world.Step(1);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        string body = enemy.OwnRect is { } own ? own.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) : "nil";
        string at = $"{enemy.Position.X.ToNumber()} {enemy.Position.Y.ToNumber()} {body}";
        enemy.BeginStatus(Engine.Actors.Enemy.Frozen, 20);
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith("frozen at " + at, StringComparison.Ordinal), told);

        // Frozen still: told nothing, until the update its freeze ends.
        told = "";
        for (int updates = 0; told.Length == 0; updates++)
        {
            Expect.True(updates < 40, "its freeze runs out");
            bool wasFrozen = enemy.IsFrozen;
            world.Step(1);
            try
            {
                world.Room.Looks!.AfterUpdate(played: true);
                Expect.True(enemy.IsFrozen || !wasFrozen, "the update it thawed on is told");
            }
            catch (ModCodeException thawed)
            {
                Expect.True(wasFrozen && !enemy.IsFrozen, $"told only on the update it thawed: {thawed.Message}");
                told = thawed.Message;
            }
        }

        Expect.True(told.EndsWith($"thawed at {enemy.Position.X.ToNumber()} {enemy.Position.Y.ToNumber()} {body}", StringComparison.Ordinal), told);
    }

    /// <summary>An enemy killed while frozen is never told as thawed, through the thirty updates its freeze would have ended in.</summary>
    [Check]
    public void AnEnemyThatDiesFrozenIsToldNoThaw()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_enemy_thawed = function(self, x, y, enemy) error("thawed") end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        var enemy = world.Place(new Engine.Tests.Actors.StandInEnemy { Name = "Enemy" }, 160, 40);
        Begin(world, mod);
        enemy.BeginStatus(Engine.Actors.Enemy.Frozen, 20);
        world.Room.Looks!.AfterUpdate(played: true);
        enemy.Die();
        for (int update = 0; update < 30; update++)
        {
            world.Room.Looks!.AfterUpdate(played: true);
            world.Step(1);
        }
    }

    /// <summary>An item the player runs into is told as taken on the update it is gone from the room and none before, at its middle and with its size.</summary>
    [Check]
    public void AnItemTakenIsToldOnceAtItsMiddleOnTheUpdateItLeavesTheRoom()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_item_taken = function(self, x, y, item) error("taken at " .. x .. " " .. y .. " over " .. item.body.width .. " " .. item.body.height) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("items/tank.json", """{ "name": "rocket tank", "expands": "rockets", "expands_by": 5 }""");
        var item = world.Place(new Engine.World.Objects.Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 100, 72);
        Begin(world, mod);
        PixelRect area = item.Area;
        string? told = null;
        for (int updates = 0; told is null; updates++)
        {
            Expect.True(updates < 120, "the player takes the item, and it leaves the room");
            bool lay = world.Room.Objects.Contains(item);
            world.Step(1, Engine.Input.GameAction.Right);
            try
            {
                world.Room.Looks!.AfterUpdate(played: true);
                Expect.True(world.Room.Objects.Contains(item) || !lay, "the update it left on is told");
            }
            catch (ModCodeException taken)
            {
                Expect.True(lay && !world.Room.Objects.Contains(item), $"told only on the update it left the room: {taken.Message}");
                told = taken.Message;
            }
        }

        Expect.True(told.EndsWith($"taken at {area.Left + area.Width / 2} {area.Top + area.Height / 2} over {area.Width} {area.Height}", StringComparison.Ordinal), told);
    }

    /// <summary>A drop that lasts five updates out of reach is told as run out on the fifth, and one at the player as taken on the next update, each at its middle and with its width.</summary>
    [Check]
    public void ADropTakenIsToldAtItsMiddleAndOneWhoseTimeRunsOutIsToldItRanOut()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_drop_taken = function(self, x, y, drop) error("taken at " .. x .. " " .. y .. " over " .. drop.body.width) end, on_drop_ran_out = function(self, x, y, drop) error("ran out at " .. x .. " " .. y .. " over " .. drop.body.width) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("pickups/rocket.json", """{ "name": "rocket", "adds_to": "rockets", "quantity": 2, "lasts_updates": 5 }""");
        Begin(world, mod);
        world.Player.Inventory.SetCapacity("rockets", 10);
        PickupType type = PickupType.Read(world.Assets.Library, "pickups/rocket.json");

        // Out of the player's reach, it runs out on its fifth update: told it ran out, then, and not taken.
        var lying = Pickups.Of(type, PixelPosition.FromWhole(200, 70));
        world.Room.Spawn(lying);
        PixelRect lay = lying.Area;
        for (int update = 0; update < 4; update++)
        {
            world.Step(1);
            world.Room.Looks!.AfterUpdate(played: true);
        }

        world.Step(1);
        string ranOut = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(ranOut.EndsWith($"ran out at {lay.Left + lay.Width / 2} {lay.Top + lay.Height / 2} over {lay.Width}", StringComparison.Ordinal), ranOut);
        Expect.Equal(0, world.Room.Pickups.Count);

        // At the player, it is taken on the next update, and told then.
        var drop = Pickups.Of(type, PixelPosition.FromWhole(42, 70));
        world.Room.Spawn(drop);
        world.Room.Looks!.AfterUpdate(played: true);
        PixelRect area = drop.Area;
        world.Step(1);
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.Equal(2, world.Player.Inventory.Amount("rockets"));
        Expect.True(told.EndsWith($"taken at {area.Left + area.Width / 2} {area.Top + area.Height / 2} over {area.Width}", StringComparison.Ordinal), told);
    }

    /// <summary>A cue shown of an enemy that then dies in the same update is told with the enemy's body and colours as the cue was shown.</summary>
    [Check]
    public void ACueShownOfAThingIsToldWithTheThingAsItWasThen()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { on_cue = function(self, cue, x, y, thing) error(cue .. " at " .. x .. " " .. y .. " of " .. (if thing then thing.body.width .. " in " .. #thing.colours else "nothing")) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        var enemy = world.Place(new Engine.Tests.Actors.StandInEnemy { Name = "Enemy" }, 160, 40);
        Begin(world, mod);
        Engine.Looks.ThingFacts thing = enemy.LookFacts;
        world.Room.Shows("lever_pulled", enemy.Position, thing);
        enemy.Die();
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith($"lever_pulled at {enemy.Position.X.ToNumber()} {enemy.Position.Y.ToNumber()} of {thing.Body!.Width} in {thing.Colours.Count}", StringComparison.Ordinal), told);
    }

    /// <summary>
    /// A look's code is told the strength of the room's shake, the one item lying in it with its place and its colours, the most
    /// used first, and the underside of the rock over a place, or nil where there is none in the span asked for.
    /// </summary>
    [Check]
    public void ALookSeesHowTheRoomShakesTheItemsLyingInTheOpenWithTheColoursTheyShowAndTheUndersideOfItsRock()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """
            return { step = function(self)
                local room = self:room()
                local items = room:items_lying()
                local colours = if #items > 0 then items[1].colours else {}
                error("shakes " .. room:shake() .. " items " .. #items .. " " .. (if #items > 0 then items[1].body.x .. " " .. items[1].body.width else "") ..
                    " in " .. #colours .. " " .. (if #colours > 0 then colours[1].red .. " " .. colours[1].blue else "") ..
                    " ceiling " .. tostring(room:ceiling_below(40, 0, 60)) .. " open " .. tostring(room:ceiling_below(40, 60, 80)))
            end }
            """);
        // Rock overhead from 16 to 32 down, open below it to the floor. The item's picture is red, but for a blue line along its
        // foot: red the most used. The picture is given with the item's file, before the library is made again from them.
        Image picture = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        picture.Fill(new Color(1, 0, 0));
        for (int x = 0; x < 16; x++)
            picture.SetPixel(x, 15, new Color(0, 0, 1));
        var standIn = new StandInWorld("................", "################", "................", "................", "................",
            "################");
        standIn.Assets.With("items/tank.json", """{ "name": "rocket tank", "expands": "rockets", "expands_by": 5, "picture": "items/tank.png" }""")
            .WithBytes("items/tank.png", picture.SavePngToBuffer());
        using var world = standIn.StartAt(40, 80);
        var item = world.Place(new Engine.World.Objects.Item { Name = "Tank", TypeFile = "items/tank.json", RememberedAs = "tank in open room" }, 200, 72);
        Begin(world, mod);
        world.Room.Shake(2, 30, ShakeWay.Down, ShakeReach.Tiles);
        world.Step(1);
        string told = FailureOf(() => world.Room.Looks!.AfterUpdate(played: true));
        Expect.True(told.EndsWith($"shakes {world.Room.ShakeStrength} items 1 {item.Area.Left} {item.Area.Width} in 2 1 0 ceiling 32 open nil", StringComparison.Ordinal), told);
        Expect.True(world.Room.ShakeStrength > 0, "the room shakes");
    }

    /// <summary>An effect read from <c>puff.json</c> is drawn by a look's <c>draw_puff</c> while it is in the room; one made in code calls nothing.</summary>
    [Check]
    public void AnEffectFromADataFileIsDrawnInItsPlaceByTheLookThatGivesDrawAndItsFilesNameAndOneMadeInCodeIsNot()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { draw_puff = function(self, effect) local x, y = effect:middle() error("puff at " .. x .. " " .. y .. " in " .. #effect:colours()) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("effects/puff.json", """{ "steps": [ { "picture": "", "updates": 10 } ] }""");
        Begin(world, mod);
        world.Room.Spawn(Effect.HoldingPlace(PixelPosition.FromWhole(60, 50), 10));
        world.Room.Looks!.DrawFrame();

        var effect = Effect.Of(FrameTimeline.Read(world.Session.Content, "effects/puff.json"), PixelPosition.FromWhole(100, 50));
        world.Room.Spawn(effect);
        Expect.Equal("puff", effect.LookName);
        string told = FailureOf(() => world.Room.Looks!.DrawFrame());
        Expect.True(told.EndsWith("puff at 100 50 in 0", StringComparison.Ordinal), told);

        // Gone from the room, it is drawn no more.
        world.Room.Remove(effect);
        world.Step(1);
        world.Room.Looks!.DrawFrame();
    }

    /// <summary>
    /// Remains played from <c>crumbling.json</c> are drawn by a look's <c>draw_crumbling</c>, their own picture clear while it
    /// does or while the game crumbles them and shown again once neither is so; gone from the room, they are no longer held to be drawn.
    /// </summary>
    [Check]
    public void RemainsWhoseDeathIsPlayedFromADataFileAreDrawnInTheirPlaceByTheLookThatGivesDrawAndThatFilesNameTheirPictureMadeClear()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """
            return { draw_crumbling = function(self, remains)
                local x, y = remains:position()
                local mx, my = remains:middle()
                self.told = "remains at " .. x .. " " .. y .. " middle " .. mx .. " " .. my .. " crumbles " .. tostring(remains:crumbles())
            end, draw = function(self) local told = self.told self.told = nil if told then error(told) end end }
            """);
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("effects/crumbling.json", """{ "steps": [ { "picture": "", "updates": 30 } ] }""");
        Begin(world, mod);
        var remains = Remains.Of(FrameTimeline.Read(world.Session.Content, "effects/crumbling.json"), PixelPosition.FromWhole(100, 50), DropTable.Nothing);
        world.Room.Spawn(remains);
        Expect.Equal("crumbling", remains.LookName);
        world.Room.Looks!.DrawFrame();
        Engine.Actors.Components.ActorVisual visual = remains.GetChildren().OfType<Engine.Actors.Components.ActorVisual>().Single();
        Expect.Equal(0f, visual.Modulate.A);
        string told = FailureOf(() => world.Room.Looks!.DrawFrame());
        Expect.True(told.EndsWith("remains at 100 50 middle 100 50 crumbles false", StringComparison.Ordinal), told);

        // Shown crumbling by the game too, and then not: made clear while either is so, and shown once neither is.
        remains.CrumbleHides(true);
        world.Room.Looks!.DrawFrame();
        told = FailureOf(() => world.Room.Looks!.DrawFrame());
        Expect.True(told.EndsWith("crumbles true", StringComparison.Ordinal), told);
        remains.ShowOwn(true);
        Expect.Equal(0f, visual.Modulate.A);
        remains.CrumbleHides(false);
        Expect.Equal(Colors.White, visual.Modulate);
        remains.ShowOwn(false);
        Expect.Equal(0f, visual.Modulate.A);

        // Gone from the room, they are drawn no more.
        world.Room.Remove(remains);
        world.Step(1);
        var drawable = (System.Collections.IList)typeof(LookHost).GetField("_drawable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(world.Room.Looks)!;
        Expect.Equal(0, drawable.Count);
    }

    /// <summary>A shot of a class whose data file is named "pellet" is drawn by a look's <c>draw_pellet</c> while it is in the room; a plain shot calls nothing.</summary>
    [Check]
    public void AShotOfAKindWithADataFileIsDrawnInItsPlaceByTheLookThatGivesDrawAndItsFilesNameUntilItGoesAndAPlainShotIsNot()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { draw_pellet = function(self, shot) local x, y = shot:middle() error("pellet at " .. x .. " " .. y .. " step " .. tostring(shot:step())) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        var hit = new Hit(0, HitSide.Enemies, HitKind.Contact);
        world.Room.Spawn(Projectiles.Of(hit, PixelPosition.FromWhole(60, 50), PixelVelocity.Zero, new ProjectileSettings(), null));
        world.Room.Looks!.DrawFrame();

        var shot = new FiledShot { Name = "Pellet" };
        shot.Launch(hit, PixelPosition.FromWhole(100, 50), PixelVelocity.Zero, new ProjectileSettings(), null);
        world.Room.Spawn(shot);
        Expect.Equal("pellet", shot.LookName);
        string told = FailureOf(() => world.Room.Looks!.DrawFrame());
        Expect.True(told.EndsWith("pellet at 100 50 step nil", StringComparison.Ordinal), told);

        // Gone from the room, it is drawn no more.
        world.Room.Remove(shot);
        world.Step(1);
        world.Room.Looks!.DrawFrame();
    }

    /// <summary>A shot launched by the type read from <c>flash.json</c> is drawn by a look's <c>draw_flash</c>.</summary>
    [Check]
    public void AShotLaunchedFromTheDataFileOfAKindOfShotIsDrawnInItsPlaceByTheLookThatGivesDrawAndThatFilesName()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { draw_flash = function(self, shot) local x, y = shot:middle() error("flash at " .. x .. " " .. y) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Assets.With("shots/flash.json", """{ "damage": 0 }""");
        Begin(world, mod);
        Projectile shot = Engine.Actors.ShotType.Read(world.Session.Content, "shots/flash.json").Launch(PixelPosition.FromWhole(100, 50), PixelVelocity.Zero, HitSide.Enemies, null, null);
        world.Room.Spawn(shot);
        Expect.Equal("flash", shot.LookName);
        string told = FailureOf(() => world.Room.Looks!.DrawFrame());
        Expect.True(told.EndsWith("flash at 100 50", StringComparison.Ordinal), told);
    }

    /// <summary>Lays <paramref name="mod"/> over the world's assets, as the session lays the mods installed, and sets the room up.</summary>
    /// <param name="world">The world, not set up yet.</param>
    /// <param name="mod">The mod, which must outlast the world.</param>
    private static void Begin(StandInWorld world, LookMod mod)
    {
        world.Session.Content.LayOver([mod.Folder]);
        LookShaders.Check(world.Session.Content, world.Session.Definition.AllLookPieces);
        world.Setup();
    }

    /// <summary>What the failure of a mod's look says as <paramref name="play"/> plays; the stand-in's game holds no mod installed to tell of it.</summary>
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
