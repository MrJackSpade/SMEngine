using Engine.Looks;
using Engine.Tests.World;
using Engine.World;

namespace Engine.Tests.Looks;

/// <summary>
/// Checks of the game's own things only looked at that are made in play (#5311): made through the room's looks by
/// <c>load_</c> and their name, the game's own made where no look takes its place or one asks for it, and a look of the game's
/// own joining the room's looks as it comes into the room and leaving them as it goes.
/// </summary>
public sealed class LooksMadeInPlayChecks
{
    /// <summary>A room with ground from 80 down.</summary>
    private static readonly string[] Rows = ["................", "................", "................", "................", "................", "################"];

    /// <summary>With no mod, a look made in play is drawn in the next frame, and no more once it is taken out of the room.</summary>
    [Check]
    public void ALookMadeInPlayJoinsTheRoomsLooksAndLeavesThemAsItGoes()
    {
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        world.Setup();
        Expect.True(world.Room.Looks is { HasBegun: true }, "the room's looks are made as it is set up, holding none");

        // In the tree, as a room in play is, so that what comes into it and goes out of it is told so.
        Godot.Node loop = world.Room.GetParent();
        TestRunner.Stage.AddChild(loop);
        DrawnInPlay? made = Load(world);
        Expect.True(made is not null, "the game's own is made at once, as no look takes its place");
        world.Session.DrawLooks();
        Expect.Equal(1, made!.Drawn);

        world.Room.RemoveChild(made);
        world.Session.DrawLooks();
        Expect.Equal(1, made.Drawn);
        made.Free();
        TestRunner.Stage.RemoveChild(loop);
    }

    /// <summary>With a mod's look that does not give its load function the game's own is made, and drawn in the next frame.</summary>
    [Check]
    public void WithNoLookGivingItsFunctionTheGamesOwnIsMadeInPlay()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""", "return {}");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        Godot.Node loop = world.Room.GetParent();
        TestRunner.Stage.AddChild(loop);
        DrawnInPlay? made = Load(world);
        Expect.True(made is not null, "the game's own is made");
        world.Session.DrawLooks();
        Expect.Equal(1, made!.Drawn);
        TestRunner.Stage.RemoveChild(loop);
    }

    /// <summary>With a mod's look that gives <c>load_drawn_in_play</c>, though it does nothing, the game's own is not made.</summary>
    [Check]
    public void AModsLoadFunctionKeepsTheGamesOwnFromBeingMadeInPlay()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { load_drawn_in_play = function(self, seen) end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        Expect.True(Load(world) is null, "the game's own is never made");
    }

    /// <summary>A mod's load function that calls <c>draw_base</c> has the game's own made, and drawn in the next frame.</summary>
    [Check]
    public void DrawBaseInAModsLoadFunctionHasTheGamesOwnMadeInPlay()
    {
        using var mod = new LookMod("telling", """{ "of": "rooms", "pens": {}, "code": "looks/telling/look.luau" }""",
            """return { load_drawn_in_play = function(self, seen) self:draw_base() end }""");
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        Godot.Node loop = world.Room.GetParent();
        TestRunner.Stage.AddChild(loop);
        DrawnInPlay? made = Load(world);
        Expect.True(made is not null, "draw_base has the game's own made");
        world.Session.DrawLooks();
        Expect.Equal(1, made!.Drawn);
        TestRunner.Stage.RemoveChild(loop);
    }

    /// <summary>Has the world's room make a <see cref="DrawnInPlay"/> through its looks, and answers it where it was made: in the tree, as a room in play is, it joins the room's looks.</summary>
    /// <param name="world">The world, set up.</param>
    /// <returns>The one made; null where a look took its place.</returns>
    private static DrawnInPlay? Load(StandInWorld world)
    {
        DrawnInPlay? made = null;
        world.Room.LoadLook(DrawnInPlay.LookName, world.Room, static room => new SeenPlayer(room), room =>
        {
            made = new DrawnInPlay();
            room.AddChild(made);
        });
        return made;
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
}
