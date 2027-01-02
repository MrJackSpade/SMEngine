using Engine.Content;
using Engine.Core;
using Engine.Input;
using Engine.Looks;
using Engine.Scripting;
using Engine.Tests.Core;

namespace Engine.Tests.Looks;

/// <summary>Checks of looks shown in rooms (#5311): what is asked of their code and when, what they are shown by, and that they see play and cannot touch it.</summary>
public sealed class LookChecks
{
    /// <summary>A look's code that fails on its sixth step, by which a check knows how often it was stepped, and draws the player's body.</summary>
    private const string Counting = """
        local Look = {}
        function Look.step(self)
            self.steps = (self.steps or 0) + 1
            if self.steps == 6 then error("the sixth step") end
        end
        function Look.draw(self)
            local body = self:room():player():body()
            self:pen("glow"):rect(body.x, body.y, body.width, body.height, 1, 1, 1, 0.5)
        end
        return Look
        """;

    /// <summary>Six updates of play with ten of a pause among them are six steps of the look: the failure on its sixth comes on the sixth of play.</summary>
    [Check]
    public void ItsCodeStepsOnceForEachUpdateOfTheLookClockAndNeverWhilePlayIsHeld()
    {
        using var mod = new LookFolder("""{ "of": "rooms", "pens": { "glow": { "depth": "overlay" } }, "code": "looks/counting/look.luau" }""", Counting);
        using StandInGame game = Begun(mod);

        // Two updates of play, as the pause is asked for: two steps.
        game.Press(GameAction.Pause);
        Expect.True(game.Mode is PausedMode, $"the pause is in control, not {game.Mode.GetType().Name}");
        game.Step(10);
        game.Press(GameAction.Pause);
        Expect.True(game.Mode is PlayingMode, $"play is in control again, not {game.Mode.GetType().Name}");

        // Held through the pause, it has stepped twice, and steps the third to fifth time now.
        game.Step(3);
        string failure = FailureOf(() => game.Step(1));
        Expect.True(failure.EndsWith("looks/counting/look.luau:4: the sixth step", StringComparison.Ordinal), failure);
    }

    /// <summary>Two frames of three updates and four are two draws, the second after seven steps.</summary>
    [Check]
    public void ItDrawsOnceForEachFrameShownAndNeverWithinTheUpdates()
    {
        using var mod = new LookFolder("""{ "of": "rooms", "pens": {}, "code": "looks/counting/look.luau" }""", """
            local Look = {}
            function Look.step(self) self.steps = (self.steps or 0) + 1 end
            function Look.draw(self)
                self.draws = (self.draws or 0) + 1
                if self.draws == 2 then error("drawn twice, after " .. tostring(self.steps) .. " steps") end
            end
            return Look
            """);
        using StandInGame game = Begun(mod);

        // A frame that played three updates draws once; then one that played four.
        game.Step(3);
        game.Session.DrawLooks();
        game.Step(4);
        string failure = FailureOf(game.Session.DrawLooks);
        Expect.True(failure.EndsWith("looks/counting/look.luau:5: drawn twice, after 7 steps", StringComparison.Ordinal), failure);
    }

    /// <summary>A look for a lit display is not stepped while it is unlit, and is on the first update it is lit again.</summary>
    [Check]
    public void ItIsShownOnlyWhileTheDisplayIsAsItsDataSays()
    {
        using var mod = new LookFolder("""{ "of": "rooms", "display": { "lit": true }, "pens": {}, "code": "looks/counting/look.luau" }""", """
            return { step = function(self) error("stepped") end }
            """);
        using StandInGame game = Begun(mod);
        var definition = (StandInDefinition)game.Session.Definition;
        definition.Display["lit"] = false;
        game.Step(5);
        definition.Display["lit"] = true;
        string failure = FailureOf(() => game.Step(1));
        Expect.True(failure.EndsWith("looks/counting/look.luau:1: stepped", StringComparison.Ordinal), failure);
    }

    /// <summary>A look whose data names room "b" is never stepped in room "a".</summary>
    [Check]
    public void ItIsShownOnlyInTheRoomsItIsALookOf()
    {
        using var mod = new LookFolder("""{ "of": "rooms", "rooms": ["b"], "pens": {}, "code": "looks/counting/look.luau" }""", """
            return { step = function(self) error("stepped") end }
            """);
        using StandInGame game = Begun(mod);
        game.Step(5);
        Expect.True(game.Mode is PlayingMode, $"play goes on in a room the look is not of, under {game.Mode.GetType().Name}");
    }

    /// <summary>The room a look is given has no function to tell a thing of the room something: calling it is the mod's error, with its line.</summary>
    [Check]
    public void ItsCodeIsOfferedNothingThatChangesPlay()
    {
        using var mod = new LookFolder("""{ "of": "rooms", "pens": {}, "code": "looks/counting/look.luau" }""", """
            return { step = function(self) self:room():tell("Gate", "open") end }
            """);
        using StandInGame game = Begun(mod);
        string failure = FailureOf(() => game.Step(1));
        Expect.True(failure.Contains("looks/counting/look.luau:1: attempt to call missing method 'tell'", StringComparison.Ordinal), failure);
    }

    /// <summary>A look that requires a file of its mod's other code is an error that says the file is no look's.</summary>
    [Check]
    public void ItsCodeRequiresNoCodeOutsideTheLooks()
    {
        using var mod = new LookFolder("""{ "of": "rooms", "pens": {}, "code": "looks/counting/look.luau" }""", """
            local shared = require("code/shared.luau")
            return {}
            """);
        File.WriteAllText(Path.Combine(mod.Folder, "code", "shared.luau"), "return {}");
        using var game = new StandInGame(static () => new PlayAfterLaying());
        game.Session.Content.LayOver([mod.Folder]);
        string failure = FailureOf(() => game.Step(1));
        Expect.True(failure.Contains("code/shared.luau: is no look's code", StringComparison.Ordinal), failure);
    }

    /// <summary>One look draws the same numbers each time in one room and others in another, each from 0 to under 1.</summary>
    [Check]
    public void ItsChanceIsTheSameInTheSameRoomAndItsOwnInEach()
    {
        static double[] Drawn(string room, string look)
        {
            var chance = new LookChance(room, look);
            return [chance.Next(), chance.Next(), chance.Next(), chance.Below(6)];
        }

        Expect.Equal(string.Join(" ", Drawn("rooms/a.room", "looks/rain/look.json")), string.Join(" ", Drawn("rooms/a.room", "looks/rain/look.json")));
        Expect.True(string.Join(" ", Drawn("rooms/a.room", "looks/rain/look.json")) != string.Join(" ", Drawn("rooms/b.room", "looks/rain/look.json")), "another room draws otherwise");
        Expect.True(Drawn("rooms/a.room", "looks/rain/look.json").Take(3).All(number => number is >= 0 and < 1), "a number is from 0 to under 1");
    }

    /// <summary>The look "a", whose pen reads the picture beneath as copied just behind the room's tiles in front, over them.</summary>
    private const string ReadsBehindTilesInFront = """{ "of": "rooms", "pens": { "veil": { "depth": "tiles_in_front", "reads_beneath_at": "behind_tiles_in_front" } } }""";

    /// <summary>A look drawn before or after "a", whose pen at the depth named <paramref name="depth"/> copies the picture beneath, shown while the display is lit.</summary>
    /// <param name="depth">The depth, by the name a pen's data gives it.</param>
    private static string CopiesAt(string depth) => $$"""{ "of": "rooms", "display": { "lit": true }, "pens": { "copier": { "depth": "{{depth}}", "reads_beneath": true } } }""";

    /// <summary>Two pens that read one named depth have one copy between them, just behind it and before the first of them; a pen that reads beneath itself has its own.</summary>
    [Check]
    public void APenThatReadsANamedDepthIsHandedThePictureCopiedThereSharedByItsLooksPensThatReadIt()
    {
        using var mod = new LookFolders(("a", """
            { "of": "rooms", "pens": {
                "veil": { "depth": "tiles_in_front", "reads_beneath_at": "behind_tiles_in_front" },
                "second_veil": { "depth": "overlay", "reads_beneath_at": "behind_tiles_in_front" },
                "over": { "depth": "overlay", "reads_beneath": true } } }
            """));
        using var game = new StandInGame(static () => new PlayAfterLaying());
        game.Session.Content.LayOver([mod.Folder]);
        game.Step(1);
        game.Session.DrawLooks();
        Expect.True(game.Mode is PlayingMode, $"play goes on, under {game.Mode.GetType().Name}");
        Godot.Node look = game.Session.RoomInPlay!.FindChild("looks_a_look_json", recursive: true, owned: false) ?? throw new CheckFailedException("the look is made");
        // One copy just behind the room's tiles in front, before the first pen that reads it, and none of the pens' own; the pen that
        // reads beneath at its own depth has its own.
        Expect.Equal("behind_tiles_in_frontBeneath veil second_veil overBeneath over", string.Join(" ", look.GetChildren().Select(child => child.Name.ToString())));
        Expect.Equal(Engine.World.RoomDepth.TilesInFront - 1, look.GetNode<Godot.BackBufferCopy>("behind_tiles_in_frontBeneath").ZIndex);
        Expect.Equal(Godot.BackBufferCopy.CopyModeEnum.Viewport, look.GetNode<Godot.BackBufferCopy>("behind_tiles_in_frontBeneath").CopyMode);
        // The shared copy is kept, and each pen that reads it puts it back; the pen that reads beneath itself reads its own at once.
        string kept = look.GetNode<Godot.BackBufferCopy>("behind_tiles_in_frontBeneath").KeptName.ToString();
        Expect.True(kept.Length > 0, "the shared copy is kept by a name");
        foreach (string pen in new[] { "veil", "second_veil" })
            Expect.Equal(kept, look.GetNode<Godot.BackBufferCopy>($"{pen}/Beneath").KeptName.ToString());
        Expect.Equal("", look.GetNode<Godot.BackBufferCopy>("overBeneath").KeptName.ToString());
        Expect.True(look.GetNodeOrNull("over/Beneath") is null, "the pen that reads beneath itself puts nothing back");
    }

    /// <summary>
    /// The picture beneath is copied only in a frame a pen that reads the copy draws in: not while each covers nothing, was asked
    /// for nothing or is hidden, and for a copy pens share, where any one of them draws.
    /// </summary>
    [Check]
    public void ThePictureBeneathIsCopiedOnlyInAFrameAPenThatReadsItDrawsIn()
    {
        using var mod = new LookFolder("""
            { "of": "rooms", "code": "looks/counting/look.luau", "pens": {
                "veil": { "depth": "tiles_in_front", "reads_beneath_at": "behind_tiles_in_front" },
                "second_veil": { "depth": "overlay", "reads_beneath_at": "behind_tiles_in_front" },
                "over": { "depth": "overlay", "reads_beneath": true },
                "whole": { "depth": "overlay", "covers": "view", "reads_beneath": true } } }
            """, """
            local Look = {}
            function Look.draw(self)
                self.frames = (self.frames or 0) + 1
                if self.frames == 2 then self:pen("second_veil"):rect(0, 0, 8, 8) end
                if self.frames >= 3 then self:pen("over"):rect(0, 0, 8, 8) end
                self:pen("over"):set_shown(self.frames ~= 4)
                self:pen("whole"):set_shown(self.frames ~= 4)
            end
            return Look
            """);
        using var game = new StandInGame(static () => new PlayAfterLaying());
        game.Session.Content.LayOver([mod.Folder]);
        game.Step(1);
        Godot.Node look = game.Session.RoomInPlay!.FindChild("looks_counting_look_json", recursive: true, owned: false) ?? throw new CheckFailedException("the look is made");
        // A pen that reads the shared copy puts it back only in a frame it draws in.
        foreach ((string copied, string putBack) in new[] { ("wholeBeneath", ""), ("behind_tiles_in_frontBeneath wholeBeneath", "second_veil"), ("overBeneath wholeBeneath", ""), ("", ""), ("overBeneath wholeBeneath", "") })
        {
            game.Session.DrawLooks();
            Expect.Equal(copied, string.Join(" ", look.GetChildren().OfType<Godot.BackBufferCopy>().Where(copy => copy.Visible).Select(copy => copy.Name.ToString())));
            Expect.Equal(putBack, string.Join(" ", new[] { "veil", "second_veil" }.Where(pen => look.GetNode<Godot.BackBufferCopy>($"{pen}/Beneath").Visible)));
        }
    }

    /// <summary>
    /// Another look's pen that copies the picture beneath stops nothing, between a named depth's copy and the pen that reads it or
    /// outside them: the copy is kept by a name, and the pen puts it back just before it is drawn (#5976).
    /// </summary>
    [Check]
    public void APenThatReadsANamedDepthPutsItsKeptCopyBackWhateverCopiesThePictureBetween()
    {
        // Between them: "b", drawn after "a", just behind the room's tiles in front, after "a"'s copy there; and "0", drawn before
        // "a", over the room's tiles in front, before "a"'s pen there. Outside them: behind the room's tiles, before the copy; and
        // over the room's tiles in front, after "a"'s pen there.
        foreach ((string other, string depth) in new[] { ("b", "behind_tiles_in_front"), ("0", "tiles_in_front"), ("b", "tiles"), ("b", "launched"), ("b", "tiles_in_front"), ("b", "overlay") })
        {
            using var mod = new LookFolders(("a", ReadsBehindTilesInFront), (other, CopiesAt(depth)));
            using var game = new StandInGame(static () => new PlayAfterLaying());
            game.Session.Content.LayOver([mod.Folder]);
            game.Step(2);
            game.Session.DrawLooks();
            Expect.True(game.Mode is PlayingMode, $"{other} at {depth}: play goes on, under {game.Mode.GetType().Name}");
            Godot.Node look = game.Session.RoomInPlay!.FindChild("looks_a_look_json", recursive: true, owned: false) ?? throw new CheckFailedException("the look is made");
            var copy = look.GetNode<Godot.BackBufferCopy>("behind_tiles_in_frontBeneath");
            var putBack = look.GetNode<Godot.BackBufferCopy>("veil/Beneath");
            Expect.True(copy.KeptName.ToString().Length > 0, "the copy is kept by a name");
            Expect.Equal(Godot.BackBufferCopy.CopyModeEnum.Kept, putBack.CopyMode);
            Expect.Equal(copy.KeptName.ToString(), putBack.KeptName.ToString());
            Expect.True(putBack.ShowBehindParent, "it is put back just before the pen is drawn");
        }
    }

    /// <summary>A game whose first update lays <paramref name="mod"/> and then plays the room "a", the look made as it is entered.</summary>
    /// <param name="mod">The mod, which must outlast the game.</param>
    private static StandInGame Begun(LookFolder mod)
    {
        var game = new StandInGame(static () => new PlayAfterLaying());
        game.Session.Content.LayOver([mod.Folder]);
        game.Step(1);
        Expect.True(game.Mode is PlayingMode, $"play is in control, not {game.Mode.GetType().Name}");
        return game;
    }

    /// <summary>
    /// What the failure of a mod's look says as <paramref name="play"/> plays, which the game tells the player of: the stand-in's
    /// game holds no mod installed to tell of, and lets it go on out.
    /// </summary>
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

    /// <summary>A throwaway mod's folder holding looks of data alone, <c>looks/&lt;name&gt;/</c> each.</summary>
    private sealed class LookFolders : IDisposable
    {
        /// <summary>The mod's folder, by its whole path.</summary>
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "engine-checks", "looks-" + Guid.NewGuid().ToString("N"));

        /// <summary>Writes the looks.</summary>
        /// <param name="looks">Each look's name, by whose order they are drawn, and its data.</param>
        public LookFolders(params (string Name, string Data)[] looks)
        {
            foreach ((string name, string data) in looks)
            {
                string look = Path.Combine(Folder, "looks", name);
                Directory.CreateDirectory(look);
                File.WriteAllText(Path.Combine(look, "look.json"), data);
            }
        }

        /// <summary>Deletes the folder and everything in it.</summary>
        public void Dispose() => Directory.Delete(Folder, recursive: true);
    }

    /// <summary>A throwaway mod's folder holding one look, <c>looks/counting/</c>: its data and its code.</summary>
    private sealed class LookFolder : IDisposable
    {
        /// <summary>The mod's folder, by its whole path.</summary>
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "engine-checks", "look-" + Guid.NewGuid().ToString("N"));

        /// <summary>Writes the look, and an empty folder for the mod's other code.</summary>
        /// <param name="data">The look's data, which names the code by its path in the mod.</param>
        /// <param name="code">The look's code.</param>
        public LookFolder(string data, string code)
        {
            string look = Path.Combine(Folder, "looks", "counting");
            Directory.CreateDirectory(look);
            Directory.CreateDirectory(Path.Combine(Folder, "code"));
            File.WriteAllText(Path.Combine(look, "look.json"), data);
            File.WriteAllText(Path.Combine(look, "look.luau"), code);
        }

        /// <summary>Deletes the folder and everything in it.</summary>
        public void Dispose() => Directory.Delete(Folder, recursive: true);
    }
}
