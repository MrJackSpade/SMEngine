using Engine.Looks;
using Engine.Shared;
using Engine.Tests.Core;
using Engine.Tests.World;
using Engine.World;
using Godot;
using Engine.Scripting;

namespace Engine.Tests.Looks;

/// <summary>
/// What a room's looks cost and change with no mod's look in it (#5311, <see cref="LookHost"/>): a thing only looked at is made as
/// the room's things enter, where its file gives it, and is there for the room's first picture; a frame, and a look of the game's
/// own coming and going, gather and make nothing; and the room is told of what happens only while a look shown answers it.
/// </summary>
public sealed class LookHostChecks
{
    /// <summary>A room with ground from 80 down.</summary>
    private static readonly string[] Rows = ["................", "................", "................", "................", "................", "################"];

    /// <summary>What finds an object's own private fields, which some checks look at or fill.</summary>
    private const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    /// <summary>An overlay placed before the room's second thing is made between the first and the second, draws the chance the second draws, and covers the display before any frame.</summary>
    [Check]
    public void AThingOnlyLookedAtIsSetUpWhereTheRoomsFileGivesItAndLiesOverTheDisplayInTheRoomsFirstPicture()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        var first = world.Place(new DrawsAsItEnters { Name = "First" }, 0, 0);
        world.Room.PlaceOnlyLook("Overlay", "only_looked_overlay", static () => new OnlyLookedOverlay { Name = "Overlay" }, following: ["Second"]);
        var second = world.Place(new DrawsAsItEnters { Name = "Second" }, 0, 0);
        world.Setup();

        var overlay = world.Room.GetNode<OnlyLookedOverlay>("Overlay");
        Expect.True(first.Before != second.Before, "each draws a number as it is set up");
        Expect.Equal(second.Before, overlay.LastDrawn);
        Expect.Equal("First Overlay Second", string.Join(" ", world.Room.GetChildren().Select(child => child.Name.ToString()).Where(name => name is "First" or "Overlay" or "Second")));
        var over = (PixelRect)typeof(OverlayEffect).GetField("_display", Inside)!.GetValue(overlay)!;
        Expect.Equal(world.Session.Shown.RectOf(world.Session.Camera), over);
    }

    /// <summary>With no mod, frames in which a look and a thing join and leave allocate not one byte and never ask the thing's name, and the game's own look is stepped and drawn in each.</summary>
    [Check]
    public void WithNoModAFrameAndALookOrAThingComingAndGoingMakeNothing()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        LookHost looks = world.Room.Looks!;
        var kept = new Moves();
        world.Room.JoinLook(kept);
        ILook coming = new Moves();
        var thing = new Thing();
        void Frames()
        {
            looks.AfterUpdate(played: true);
            looks.DrawFrame();
            world.Room.JoinLook(coming);
            world.Room.JoinDrawn(thing, "effects/thing.json");
            looks.AfterUpdate(played: true);
            looks.DrawFrame();
            world.Room.LeaveLook(coming);
            world.Room.LeaveDrawn(thing);
            looks.AfterUpdate(played: true);
            looks.DrawFrame();
        }

        // Once for each list to have grown to what it holds, and then again.
        Frames();
        Frames();
        int named = thing.Named;
        long before = GC.GetAllocatedBytesForCurrentThread();
        Frames();
        long made = GC.GetAllocatedBytesForCurrentThread() - before;
        Expect.Equal(0L, made);
        Expect.Equal(named, thing.Named);
        Expect.Equal(9, kept.Stepped);
        Expect.Equal(9, kept.Drawn);
    }

    /// <summary>A thing made in play makes only the game's own with no mod, allocating nothing, and only what the look sees where a mod's look gives its load function.</summary>
    [Check]
    public void WhatALookWouldSeeOfAThingMadeInPlayIsMadeOnlyWhereALookGivesTheFunctionThatTakesItsPlace()
    {
        using (var world = new StandInWorld(Rows).StartAt(40, 80))
        {
            world.Setup();
            var plain = new Counted(world.Room);
            Load(world.Room, plain);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Load(world.Room, plain);
            Expect.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
            Expect.Equal((0, 2), (plain.Seen, plain.Made));
        }

        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""", "return { load_counted = function(self, seen) end }");
        using var taking = new StandInWorld(Rows).StartAt(40, 80);
        Begin(taking, mod);
        var taken = new Counted(taking.Room);
        Load(taking.Room, taken);
        Expect.Equal((1, 0), (taken.Seen, taken.Made));
    }

    /// <summary>The same holds of a part that is kept as long as its thing stands.</summary>
    [Check]
    public void WhatALookWouldSeeOfAPartKeptWhileItsThingStandsIsMadeOnlyWhereALookGivesTheFunctionThatTakesItsPlace()
    {
        using (var world = new StandInWorld(Rows).StartAt(40, 80))
        {
            world.Setup();
            var plain = new Counted(world.Room);
            Hold(world.Room, plain);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Hold(world.Room, plain);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            Expect.Equal((0, 2, 0L), (plain.Seen, plain.Made, made));
        }

        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""", "return { load_counted = function(self, seen) end }");
        using var taking = new StandInWorld(Rows).StartAt(40, 80);
        Begin(taking, mod);
        var taken = new Counted(taking.Room);
        Hold(taking.Room, taken);
        Expect.Equal((1, 0), (taken.Seen, taken.Made));
    }

    /// <summary>What a look would draw a thing by is not made, nor anything allocated, with no mod, and is where a mod's look gives the thing's draw function.</summary>
    [Check]
    public void APartOfAThingThatALookMayDrawIsMadeOnlyWhereALookGivesTheFunctionThatDrawsIt()
    {
        using (var world = new StandInWorld(Rows).StartAt(40, 80))
        {
            world.Setup();
            var plain = new Counted(world.Room);
            Join(world.Room, plain);
            long before = GC.GetAllocatedBytesForCurrentThread();
            Join(world.Room, plain);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            Expect.Equal((0, 0L), (plain.Made, made));
        }

        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""", "return { draw_thing = function(self, seen) end }");
        using var drawing = new StandInWorld(Rows).StartAt(40, 80);
        Begin(drawing, mod);
        var drawn = new Counted(drawing.Room);
        Join(drawing.Room, drawn);
        Expect.Equal(1, drawn.Made);
    }

    /// <summary>Has <paramref name="room"/> make a part kept while the room stands, named "counted", through its looks, counting in <paramref name="counted"/>.</summary>
    /// <param name="room">The room, set up.</param>
    /// <param name="counted">What counts what is made for a look to see, and the game's own made and let go of.</param>
    private static void Hold(Room room, Counted counted) => room.HoldLook(room, "counted", counted, static of =>
    {
        of.Seen++;
        return new SeenPlayer(of.Room);
    }, static of => of.Made++, static of => of.Made--);

    /// <summary>Has a part of a thing named "thing" join what the looks of <paramref name="room"/> draw, counting in <paramref name="counted"/> each made.</summary>
    /// <param name="room">The room, set up.</param>
    /// <param name="counted">What counts each made.</param>
    private static void Join(Room room, Counted counted) => room.JoinDrawn("thing", counted, static of =>
    {
        of.Made++;
        return new Thing();
    });

    /// <summary>Has <paramref name="room"/> make a thing only looked at named "counted" through its looks, counting in <paramref name="counted"/>.</summary>
    /// <param name="room">The room, set up.</param>
    /// <param name="counted">What counts what is made for a look to see, and the game's own.</param>
    private static void Load(Room room, Counted counted) => room.LoadLook("counted", counted, static of =>
    {
        of.Seen++;
        return new SeenPlayer(of.Room);
    }, static of => of.Made++);

    /// <summary>How many times what a look sees of a thing was made, and the game's own.</summary>
    /// <param name="room">The room the thing is of.</param>
    private sealed class Counted(Room room)
    {
        /// <summary>The room the thing is of, which what a look sees is made from.</summary>
        public Room Room { get; } = room;

        /// <summary>How many times what a look sees was made.</summary>
        public int Seen { get; set; }

        /// <summary>How many of the game's own were made, those let go of taken off.</summary>
        public int Made { get; set; }
    }

    /// <summary>A room with a look that answers no signal tells its looks nothing; with one that answers any one signal, or a cue, it does while that look is shown.</summary>
    [Check]
    public void TheRoomTellsItsLooksWhatHappensOnlyWhileOneShownAnswersASignalOrACue()
    {
        const string Data = """{ "of": "rooms", "pens": {}, "display": { "lit": true }, "code": "looks/telling/look.luau" }""";
        using (var deaf = new LookMod("telling", Data, "return { step = function(self) end, draw = function(self) end, load_thing = function(self) end }"))
        {
            using var world = new StandInWorld(Rows).StartAt(40, 80);
            Begin(world, deaf);
            Expect.False(world.Room.TellsLooks, "a look that answers no signal and no cue is told nothing");
        }

        foreach (string answer in LookAnswers())
        {
            using var mod = new LookMod("telling", Data, $"return {{ {answer} = function(self) end }}");
            using var world = new StandInWorld(Rows).StartAt(40, 80);
            Begin(world, mod);
            Expect.True(world.Room.TellsLooks, $"a look shown that gives {answer} is told what happens");
            ((StandInDefinition)world.Session.Definition).Display["lit"] = false;
            Expect.False(world.Room.TellsLooks, $"and not while it is not shown, giving {answer}");
        }
    }

    /// <summary>Each function by which a look's code answers what it is told: a cue's, and one for each signal the game tells looks of.</summary>
    private static IEnumerable<string> LookAnswers() =>
        typeof(LookSignals).GetFields().Where(field => field.IsLiteral).Select(field => "on_" + (string)field.GetRawConstantValue()!).Append("on_cue");

    /// <summary>With one page of tiles more than a shader is handed, a frame with a pass that reads the tiles throws, naming the look, the pass, the room and both counts.</summary>
    [Check]
    public void ARoomWhoseTilesLieOnMorePagesThanAShaderIsHandedStopsTheModNamingThePassThatReadsThem()
    {
        using var mod = new LookMod("telling", """
            { "of": "rooms", "pens": {},
              "passes": { "bed": { "shader": "looks/telling/waves.gdshader", "width": 8, "height": 8, "covers": "view", "reads_tiles": true } } }
            """, "return {}");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        // The pages its tiles' pictures lie on, one more than a shader is handed.
        object atlas = typeof(Terrain).GetField("_atlas", Inside)!.GetValue(world.Room.Terrain)!;
        var pages = (System.Collections.IList)typeof(TileAtlas).GetField("_pages", Inside)!.GetValue(atlas)!;
        while (pages.Count <= LookTiles.MostPages)
            pages.Add(Activator.CreateInstance(pages.GetType().GetGenericArguments()[0], 1, 64, 16));
        world.Step(1);
        world.Room.Looks!.AfterUpdate(played: true);
        string told = "";
        try
        {
            world.Room.Looks.DrawFrame();
        }
        catch (Engine.Content.ContentException wrong)
        {
            told = wrong.Message;
        }

        Expect.Equal($"looks/telling/look.json: passes.bed: The pictures of the tiles of Room lie on {LookTiles.MostPages + 1} pages, and a shader is handed at most {LookTiles.MostPages}.", told);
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

    /// <summary>A look of the game's own that moves and draws, and gives no function in another's place.</summary>
    private sealed class Moves : ISteppedLook, IDrawnLook
    {
        /// <summary>How many times it was stepped.</summary>
        public int Stepped { get; private set; }

        /// <summary>How many times it was drawn.</summary>
        public int Drawn { get; private set; }

        /// <summary>The rank of the game's own looks, beneath every mod's.</summary>
        public int Rank => ILook.GamesOwn;

        /// <summary>True: it is always shown.</summary>
        public bool IsShown => true;

        /// <summary>None: it takes nothing's place.</summary>
        /// <param name="name">The function asked for.</param>
        public LookFunction? Gives(string name) => null;

        /// <summary>Counts a step.</summary>
        /// <param name="terrain">The room's terrain, not looked at.</param>
        public void Step(Terrain terrain) => Stepped++;

        /// <summary>Counts a frame, and draws nothing.</summary>
        /// <param name="frame">What the frame is of, not looked at.</param>
        public void DrawLook(in LookFrame frame) => Drawn++;

        /// <summary>Does nothing: it holds nothing over from a frame.</summary>
        /// <param name="shown">Whether it was shown in the frame.</param>
        public void SettleLook(bool shown)
        {
        }
    }

    /// <summary>A thing made in play that a look may draw in its place, which counts how many times its name is asked.</summary>
    private sealed class Thing : IDrawnByLook
    {
        /// <summary>How many times its name was asked.</summary>
        public int Named { get; private set; }

        /// <summary>What a look's draw function calls it, "thing"; asking counts.</summary>
        public string LookName
        {
            get
            {
                Named++;
                return "thing";
            }
        }

        /// <summary>What a look sees of it: itself.</summary>
        public object Seen => this;

        /// <summary>Does nothing: it has no look of its own to show or hide.</summary>
        /// <param name="shown">Whether its own would be shown.</param>
        public void ShowOwn(bool shown)
        {
        }
    }
}
