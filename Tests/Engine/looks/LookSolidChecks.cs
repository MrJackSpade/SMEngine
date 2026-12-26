using Engine.Looks;
using Engine.Shared;
using Engine.Tests.World;
using Engine.World;
using Godot;

namespace Engine.Tests.Looks;

/// <summary>
/// Where the room is solid, handed to the shaders of the looks that ask for it (#5311, <see cref="LookSolid"/>,
/// <c>reads_solid</c>, <c>look:solid</c>): a texel a tile agreeing with what a look's code is told, written again only when
/// the room's solid tiles change, made for no look that does not ask, and one for every look of the room that does.
/// </summary>
public sealed class LookSolidChecks
{
    /// <summary>A small room: a floor with a block that gives way when stood on, slopes either way, a pillar and a ledge.</summary>
    private static readonly string[] Rows =
    [
        "................",
        "..........##....",
        "................",
        "....#...........",
        "....#..../\\.....",
        "##C#############",
        "################",
    ];

    /// <summary>A shader that takes in where the room is solid.</summary>
    private const string Reads = "shader_type canvas_item;\n#include \"look:solid\"\nvoid fragment() { COLOR = solid_tile_at(vec2(0.0)) ? vec4(1.0) : vec4(0.0); }\n";

    /// <summary>A look's data with one pen, which reads where the room is solid where <paramref name="reads"/>.</summary>
    /// <param name="name">The look's name, whose folder holds the pen's shader.</param>
    /// <param name="reads">Whether the pen asks for where the room is solid.</param>
    private static string PenLook(string name, bool reads) =>
        $$"""{ "of": "rooms", "pens": { "ground": { "depth": "overlay", "shader": "looks/{{name}}/waves.gdshader", "covers": "view"{{(reads ? ", \"reads_solid\": true" : "")}} } } }""";

    /// <summary>The pen's shader is handed a picture of a texel a tile and a tile's sixteen pixels, and every texel agrees with what a look's code is told of that tile's pixels.</summary>
    [Check]
    public void APenThatAsksIsHandedATexelATileWhereALooksCodeIsToldTheRoomIsSolidAndHowWideATileIs()
    {
        using var mod = Reading("ground", PenLook("ground", reads: true));
        using var world = new StandInWorld(Rows).StartAt(72, 80);
        Begin(world, mod);
        world.Room.Looks!.DrawFrame();

        LookSolid solid = SolidOf(world.Room);
        var shader = (ShaderMaterial)PenOf(world.Room, "ground").Material;
        var given = (Texture2D)shader.GetShaderParameter(LookSolid.TextureUniform);
        Expect.Equal(new Vector2(16, 7), given.GetSize());
        Expect.Equal(16f, (float)shader.GetShaderParameter(LookSolid.TileUniform));
        Expect.Equal(Expected(world.Room), Shown(solid.Tiles));
    }

    /// <summary>What the picture says of the open about each tile is what going along the column from it finds, past the room's edges as solid.</summary>
    [Check]
    public void TheOpenAboveAndBelowEachTileIsWhatGoingAlongItsColumnFinds()
    {
        string[] room = [".#.#", "...#", ".#.#", "##.#", "...#"];
        int columns = room[0].Length;
        float[] runs = LookSolid.Runs([.. string.Concat(room).Select(tile => tile == '#' ? (byte)255 : (byte)0)], columns);
        bool Solid(int row, int column) => row < 0 || row >= room.Length || room[row][column] == '#';
        for (int row = 0; row < room.Length; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                int above = row, below = row, lowest = room.Length;
                while (!Solid(above, column))
                    above--;
                while (!Solid(below, column))
                    below++;
                while (lowest > 0 && Solid(lowest - 1, column))
                    lowest--;
                string found = Solid(row, column) ? $"1 0 0 {lowest}" : $"0 {above + 2} {below} {lowest}";
                Expect.Equal(found, string.Join(" ", runs.Skip((row * columns + column) * 4).Take(4)), $"the tile at row {row}, column {column}");
            }
        }
    }

    /// <summary>It is written once more, the block's tile open, on the frame after the update a block gives way on, and neither on the frames before nor on thirty after.</summary>
    [Check]
    public void ItIsWrittenAgainWhenABlockBreaksAndNeverOtherwise()
    {
        using var mod = Reading("ground", PenLook("ground", reads: true));
        // The player stands on the block that gives way, the tile from 32 to 48 across under their feet.
        using var world = new StandInWorld(Rows).StartAt(40, 80);
        Begin(world, mod);
        LookHost looks = world.Room.Looks!;
        looks.DrawFrame();
        LookSolid solid = SolidOf(world.Room);
        byte[] first = solid.Tiles;
        string before = Shown(first);
        var tile = new PixelRect(32, 80, 16, 16);

        // Frame after frame as the player stands on it, nothing is written, the tiles last written kept; the frame
        // after the update it breaks on, it is written once more, and shows the tile open.
        bool stood = true;
        for (int updates = 0; ReferenceEquals(first, solid.Tiles); updates++)
        {
            Expect.True(updates < 60, "it is written again as the block breaks under the player");
            stood = world.Room.Terrain.BlocksIn(tile).Count > 0;
            world.Step(1);
            looks.AfterUpdate(played: true);
            looks.DrawFrame();
        }

        Expect.True(stood && world.Room.Terrain.BlocksIn(tile).Count == 0, "written on the frame after the update the block broke on");
        byte[] second = solid.Tiles;
        Expect.Equal(Expected(world.Room), Shown(second));
        Expect.True(Shown(solid.Tiles) != before, "the tile it broke from is open now");
        Expect.Equal('.', Shown(solid.Tiles).Split('\n')[5][2]);
        // Played on, update after update and frame after frame, nothing of it changes and nothing is written.
        for (int frame = 0; frame < 30; frame++)
        {
            world.Step(1);
            looks.AfterUpdate(played: true);
            looks.DrawFrame();
            Expect.True(ReferenceEquals(second, solid.Tiles), $"nothing is written on frame {frame}");
        }
    }

    /// <summary>With a look whose data does not ask, though its shader would read it, nothing is made for the room and the shader is handed nothing.</summary>
    [Check]
    public void ALookThatDoesNotAskHasNoneMadeAndItsPenIsHandedNone()
    {
        using var mod = Reading("ground", PenLook("ground", reads: false));
        using var world = new StandInWorld(Rows).StartAt(72, 80);
        Begin(world, mod);
        world.Room.Looks!.DrawFrame();
        Expect.True(world.Room.Looks.GetChildren().OfType<LookSolid>().FirstOrDefault() is null, "nothing of where the room is solid is made");
        var shader = (ShaderMaterial)PenOf(world.Room, "ground").Material;
        Expect.Equal(Variant.Type.Nil, shader.GetShaderParameter(LookSolid.TextureUniform).VariantType);
    }

    /// <summary>The pens of two mods' looks and a pass of one of them are all handed the same picture, the room having one.</summary>
    [Check]
    public void TwoLooksThatAskInOneRoomAndAPassAreHandedTheOneMadeForIt()
    {
        using var first = Reading("ground", PenLook("ground", reads: true));
        using var second = Reading("flow", """
            { "of": "rooms", "pens": { "ground": { "depth": "overlay", "shader": "looks/flow/waves.gdshader", "covers": "view", "reads_solid": true } },
              "passes": { "flow": { "shader": "looks/flow/waves.gdshader", "width": 8, "height": 8, "covers": "view", "reads_solid": true } } }
            """);
        using var world = new StandInWorld(Rows).StartAt(72, 80);
        world.Session.Content.LayOver([first.Folder, second.Folder]);
        LookShaders.Check(world.Session.Content, world.Session.Definition.AllLookPieces);
        world.Setup();
        // A pass is drawn once play has moved on.
        world.Step(1);
        world.Room.Looks!.AfterUpdate(played: true);
        world.Room.Looks.DrawFrame();

        Expect.Equal(1, world.Room.Looks.GetChildren().OfType<LookSolid>().Count());
        Texture2D[] given =
        [
            (Texture2D)((ShaderMaterial)PenOf(world.Room, "ground", "looks_ground_look_json").Material).GetShaderParameter(LookSolid.TextureUniform),
            (Texture2D)((ShaderMaterial)PenOf(world.Room, "ground", "looks_flow_look_json").Material).GetShaderParameter(LookSolid.TextureUniform),
            .. world.Room.FindChildren("Cells", "ColorRect", recursive: true, owned: false).Select(cells => ((ShaderMaterial)((ColorRect)cells).Material).GetShaderParameter(LookSolid.TextureUniform))
                .Where(value => value.VariantType != Variant.Type.Nil).Select(value => (Texture2D)value),
        ];
        Expect.Equal(3, given.Length);
        Expect.True(given.All(picture => ReferenceEquals(picture, given[0])), "every pen and the pass that reads it are handed the one picture");
    }

    /// <summary>A mod of one look, <paramref name="name"/>, of the data <paramref name="data"/> and no code, whose shader takes in where the room is solid.</summary>
    /// <param name="name">The look's name.</param>
    /// <param name="data">The look's data, which names its shader <c>waves.gdshader</c>.</param>
    private static LookMod Reading(string name, string data)
    {
        var mod = new LookMod(name, data, "return {}");
        File.WriteAllText(Path.Combine(mod.Look, "waves.gdshader"), Reads);
        return mod;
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

    /// <summary>Where a room is solid, as its looks hold it; it fails the check where they hold none.</summary>
    /// <param name="room">The room, a frame of whose looks has been drawn.</param>
    private static LookSolid SolidOf(Room room) =>
        room.Looks!.GetChildren().OfType<LookSolid>().SingleOrDefault() ?? throw new CheckFailedException("the room's looks hold where it is solid");

    /// <summary>A pen of a look of a room's.</summary>
    /// <param name="room">The room, set up.</param>
    /// <param name="name">The pen's name in the look's data.</param>
    /// <param name="look">The look's node, named for its data's path with every "/" and "." a "_".</param>
    private static LookPen PenOf(Room room, string name, string look = "looks_ground_look_json") =>
        (room.FindChild(look, recursive: true, owned: false) ?? throw new CheckFailedException($"{look} is a look of the room")).GetNode<LookPen>(name);

    /// <summary>Each tile of <paramref name="room"/>, a letter each, a row a line: "#" where a look's code is told the room is solid at any of its pixels, "." where at none.</summary>
    /// <param name="room">The room, each of whose pixels is asked of.</param>
    private static string Expected(Room room)
    {
        var seen = new SeenRoom(room);
        System.Reflection.MethodInfo solidAt = typeof(SeenRoom).GetMethod("SolidAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        int size = room.Terrain.TileSize;
        return string.Join("\n", Enumerable.Range(0, room.Terrain.HeightInPixels / size).Select(row => new string([.. Enumerable.Range(0, room.Terrain.WidthInPixels / size).Select(column =>
            Enumerable.Range(0, size * size).Any(at => (bool)solidAt.Invoke(seen, [(double)(column * size + at % size), (double)(row * size + at / size)])!) ? '#' : '.')])));
    }

    /// <summary>The tiles as <see cref="LookSolid.Tiles"/> holds them, written as <see cref="Expected"/> writes them.</summary>
    /// <param name="tiles">A byte a tile, row by row, sixteen to a row: 255 solid and 0 not, any other shown as "?".</param>
    private static string Shown(byte[] tiles) =>
        string.Join("\n", tiles.Chunk(16).Select(row => new string([.. row.Select(tile => tile switch { 255 => '#', 0 => '.', _ => '?' })])));
}
