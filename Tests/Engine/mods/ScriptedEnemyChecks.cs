using Engine.Collision;
using Engine.Mods;
using Engine.Shared;
using Engine.Tests.World;
using Engine.Scripting;

namespace Engine.Tests.Mods;

/// <summary>Checks of an enemy whose behaviour is a mod's code (#4979).</summary>
public sealed class ScriptedEnemyChecks
{
    /// <summary>A room with ground from 80 down.</summary>
    private static readonly string[] OpenRoom = ["................", "................", "................", "................", "................", "################"];

    /// <summary>The enemy's data: the file of its code, and a speed of one and a half pixels an update for the code to read.</summary>
    private const string Values = """{"health": 20, "contact_damage": 0, "code": "code/drifter.luau", "numbers": {"speed": 1.5}}""";

    /// <summary>An enemy whose code moves it by its data's speed on each update is three pixels on after two.</summary>
    [Check]
    public void AnEnemyOfAModMovesAsItsCodeSays()
    {
        using var mod = new CodeFolder("""
            local Drifter = {}
            function Drifter.behave(self) self:move_across(self:number("speed")) end
            return Drifter
            """);
        using var world = new StandInWorld(OpenRoom).StartAt(40, 40);
        ScriptedEnemy enemy = Placed(world, mod);
        Pixels start = enemy.Position.X;

        world.Step(2);

        Expect.Equal(start + Pixels.FromWhole(3), enemy.Position.X);
    }

    /// <summary>Code that asks for a number the data has not stops the update with an error that begins with the mod's folder, the file and the line.</summary>
    [Check]
    public void AnErrorInItsCodeNamesTheModTheFileAndTheLine()
    {
        using var mod = new CodeFolder("return { behave = function(self)\n self:move_across(self:number(\"none\")) end }");
        using var world = new StandInWorld(OpenRoom).StartAt(40, 40);
        Placed(world, mod);

        string said = "";
        try
        {
            world.Step(1);
        }
        catch (ModCodeException error)
        {
            said = error.Message;
        }

        Expect.True(said.StartsWith($"{mod.Folder}: code/drifter.luau:2:", StringComparison.Ordinal), said);
    }

    /// <summary>Lays a mod over a world's assets, places an enemy whose behaviour is its code at 160, 40, and sets the room up.</summary>
    /// <param name="world">The world, not set up yet.</param>
    /// <param name="mod">The mod, which must outlast the world.</param>
    private static ScriptedEnemy Placed(StandInWorld world, CodeFolder mod)
    {
        world.Assets.With("drifter.json", Values);
        // The session lays the mods installed as it begins, so the folder is laid once it has begun.
        world.Session.Content.LayOver([mod.Folder]);
        // Made as the game makes a thing whose data names code.
        var enemy = (ScriptedEnemy)ModApi.ClassFor(typeof(ScriptedEnemy))!.Make();
        (enemy.Name, enemy.DataFile) = ("Drifter", "drifter.json");
        StandInWorld.AddCollider(enemy, ColliderRole.Body, new PixelRect(-8, -8, 16, 16));
        StandInWorld.AddCollider(enemy, ColliderRole.Hurtbox, new PixelRect(-8, -8, 16, 16));
        world.Place(enemy, 160, 40);
        world.Setup();
        return enemy;
    }

    /// <summary>A throwaway mod's folder holding one file of code.</summary>
    private sealed class CodeFolder : IDisposable
    {
        /// <summary>The mod's folder, by its whole path, which its errors name it by.</summary>
        public string Folder { get; } = Path.Combine(Path.GetTempPath(), "engine-checks", "code-" + Guid.NewGuid().ToString("N"));

        /// <summary>Writes the mod's one file, <c>code/drifter.luau</c>.</summary>
        /// <param name="code">What the file holds.</param>
        public CodeFolder(string code)
        {
            Directory.CreateDirectory(Path.Combine(Folder, "code"));
            File.WriteAllText(Path.Combine(Folder, "code", "drifter.luau"), code);
        }

        /// <summary>Deletes the folder and everything in it.</summary>
        public void Dispose() => Directory.Delete(Folder, recursive: true);
    }
}
