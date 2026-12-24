using Engine.Content;
using Engine.Looks;

namespace Engine.Tests.Looks;

/// <summary>Checks of how a look's shader takes in the parts every look's may (#5311).</summary>
public sealed class LookShadersChecks
{
    /// <summary>A shader that takes in two parts, one of which takes in the other, has each once, the part of time both are written with once too, and no include left.</summary>
    [Check]
    public void APartIsTakenInOnceWithThePartsItIsWrittenWith()
    {
        LookShaders.Expanded expanded = LookShaders.Expand("looks/water/water.gdshader", """
            shader_type canvas_item;
            #include "look:noise"
            #include "look:liquid_bend"
            void fragment() {}
            """, LookPieces.All);

        Expect.Equal(1, Count(expanded.Text, "global uniform highp float game_time;"));
        Expect.Equal(1, Count(expanded.Text, "float noise(vec2 p)"));
        Expect.Equal(1, Count(expanded.Text, "vec2 liquid_bend("));
        Expect.False(expanded.Text.Contains("#include", StringComparison.Ordinal), "no line that takes in a part is left");
    }

    /// <summary>A line after an include is known by its own number in the file, and one the include brought in by the include's.</summary>
    [Check]
    public void EachLineIsKnownByTheLineOfTheFileItCameFrom()
    {
        LookShaders.Expanded expanded = LookShaders.Expand("looks/water/water.gdshader", "shader_type canvas_item;\n#include \"look:time\"\nvoid fragment() {}\n", LookPieces.All);
        string[] lines = expanded.Text.Split('\n');
        int fragment = Array.FindIndex(lines, line => line.StartsWith("void fragment", StringComparison.Ordinal));
        int time = Array.FindIndex(lines, line => line.Contains("game_time", StringComparison.Ordinal));
        Expect.Equal(3, expanded.Lines[fragment]);
        Expect.Equal(2, expanded.Lines[time]);
    }

    /// <summary>A shader that includes a file of the game's own is an error that gives the shader, the line and the file.</summary>
    [Check]
    public void TakingInWhatIsNoPartOfALooksNamesTheLine()
    {
        string said = "";
        try
        {
            LookShaders.Expand("looks/water/water.gdshader", "shader_type canvas_item;\n\n#include \"res://engine/secret.gdshaderinc\"\n", LookPieces.All);
        }
        catch (ContentException wrong)
        {
            said = wrong.Message;
        }

        Expect.True(said.StartsWith("looks/water/water.gdshader: line 3 takes in \"res://engine/secret.gdshaderinc\"", StringComparison.Ordinal), said);
    }

    [Check]
    public void APartOfTheGamesIsTakenInWithTheEnginesAndTheGamesItIsWrittenWithEachOnce()
    {
        var definition = new Core.StandInDefinition();
        definition.Pieces["mud"] = "#include \"look:time\"\nfloat mud() { return game_time; }";
        definition.Pieces["swamp"] = "#include \"look:mud\"\nfloat swamp() { return mud(); }";
        LookShaders.Expanded expanded = LookShaders.Expand("looks/water/water.gdshader", "shader_type canvas_item;\n#include \"look:swamp\"\n#include \"look:mud\"\n#include \"look:time\"\nvoid fragment() {}\n", definition.AllLookPieces);
        Expect.Equal("shader_type canvas_item;\nglobal uniform highp float game_time;\nfloat mud() { return game_time; }\nfloat swamp() { return mud(); }\nvoid fragment() {}", expanded.Text.Trim());
    }

    [Check]
    public void APartOfTheGamesByTheNameOfOneOfTheEnginesIsRefused()
    {
        var definition = new Core.StandInDefinition();
        definition.Pieces["noise"] = "float noise() { return 0.0; }";
        string said = "";
        try
        {
            _ = definition.AllLookPieces;
        }
        catch (ContentException wrong)
        {
            said = wrong.Message;
        }

        Expect.True(said.StartsWith("look:noise: is a part of the engine's", StringComparison.Ordinal), said);
    }

    /// <summary>A shader made as the mods were laid is found again with no file read, its file gone from the disk; laid again changed, it is the changed one.</summary>
    [Check]
    public void AShaderMadeAsTheModsWereLaidIsFoundWithoutReadingItsFileUntilTheyAreLaidAgain()
    {
        const string Path = "looks/passes/waves.gdshader";
        using var mod = new LookMod("passes", """{ "of": "rooms", "pens": {} }""", "return {}");
        using var assets = new Content.TempAssets();
        ContentLibrary library = assets.Library;
        string file = System.IO.Path.Combine(mod.Look, "waves.gdshader");
        library.LayOver([mod.Folder]);
        LookShaders.Check(library, LookPieces.All);
        Godot.Shader made = LookShaders.Kept(library, Path, LookPieces.All);
        File.Delete(file);
        Expect.True(ReferenceEquals(made, LookShaders.Kept(library, Path, LookPieces.All)), "it is the shader made as the mods were laid");

        File.WriteAllText(file, "shader_type canvas_item;\nvoid fragment() { COLOR = vec4(1.0); }\n");
        library.LayOverChanged([mod.Folder]);
        LookShaders.Check(library, LookPieces.All);
        Expect.True(LookShaders.Kept(library, Path, LookPieces.All).Code.Contains("COLOR", StringComparison.Ordinal), "laid again, it is the changed file's");
    }

    /// <summary>How many times one text is in another.</summary>
    /// <param name="text">The text looked through.</param>
    /// <param name="part">What is looked for, not empty.</param>
    private static int Count(string text, string part) => (text.Length - text.Replace(part, "", StringComparison.Ordinal).Length) / part.Length;
}
