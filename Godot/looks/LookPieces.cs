using Engine.Content;

namespace Engine.Looks;

/// <summary>
/// The parts of shaders every look's shader may take in (#5311), each by its name in a line <c>#include "look:&lt;name&gt;"</c>,
/// which is put in that line's place (<see cref="LookShaders"/>). A part is taken in once however many times it is named,
/// and takes in the parts it is written with before itself. Beside these a game may offer parts of its own
/// (<see cref="Core.GameDefinition.LookPieces"/>).
/// </summary>
public static class LookPieces
{
    /// <summary>What a line that takes in a part begins with, before the part's name.</summary>
    public const string Prefix = "look:";

    /// <summary>The look clock in seconds, <c>game_time</c> (<see cref="Core.GameSession.PlaySeconds"/>).</summary>
    public const string Time = """
        global uniform highp float game_time;
        """;

    /// <summary>A smooth value noise from 0 to 1 in two dimensions and in three: <c>noise(vec2)</c> and <c>noise(vec3)</c>.</summary>
    public const string Noise = """
        float look_hash2(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(look_hash2(i), look_hash2(i + vec2(1.0, 0.0)), u.x), mix(look_hash2(i + vec2(0.0, 1.0)), look_hash2(i + vec2(1.0, 1.0)), u.x), u.y);
        }
        float look_hash3(vec3 p) {
            p = fract(p * 0.3183099 + 0.1);
            p *= 17.0;
            return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
        }
        float noise(vec3 x) {
            vec3 i = floor(x);
            vec3 f = fract(x);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(look_hash3(i), look_hash3(i + vec3(1, 0, 0)), f.x), mix(look_hash3(i + vec3(0, 1, 0)), look_hash3(i + vec3(1, 1, 0)), f.x), f.y),
                       mix(mix(look_hash3(i + vec3(0, 0, 1)), look_hash3(i + vec3(1, 0, 1)), f.x), mix(look_hash3(i + vec3(0, 1, 1)), look_hash3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
        }
        """;

    /// <summary>
    /// The picture beneath the pen at its depth, read by whole game pixels: <c>beneath_at(screen_uv, screen_pixel)</c> is
    /// the colour of the game's pixel the point <c>screen_uv</c> of the screen lies in, the screen's pixel
    /// <c>screen_pixel</c> in size (<c>SCREEN_PIXEL_SIZE</c>). The pen's data says it reads beneath it, and the picture is copied
    /// for it at its depth; a pen whose data does not reads it as it was last copied, for the pen before it that does. What it reads is lit
    /// already, and what the pen draws is lit again as it is drawn: a pen that draws it again multiplies it by
    /// <c>light_shining</c>, which undoes the second.
    /// </summary>
    public const string Beneath = """
        uniform sampler2D look_beneath : hint_screen_texture, filter_nearest;
        vec4 beneath_at(vec2 screen_uv, vec2 screen_pixel) {
            return texture(look_beneath, (floor(screen_uv / screen_pixel) + 0.5) * screen_pixel);
        }
        """;

    /// <summary>
    /// How a liquid bends what lies behind it as it moves: <c>liquid_bend(at, below, screen_pixel)</c> is how far to move
    /// where the screen is read, for a point <c>at</c> in the room's pixels, <c>below</c> pixels under its surface, the
    /// screen's pixel <c>screen_pixel</c> in size; less so right at the surface. It moves by the look clock.
    /// </summary>
    public const string LiquidBend = """
        #include "look:time"
        #include "look:noise"
        vec2 liquid_bend(vec2 at, float below, vec2 screen_pixel) {
            float t = game_time * 3.0;
            vec2 drift = vec2(noise(at * 0.07 + vec2(t * 0.35, t * 0.2)),
                noise(at * 0.07 + vec2(17.0 - t * 0.25, t * 0.4))) - 0.5;
            return drift * screen_pixel * 10.5 * smoothstep(0.0, 4.0, below);
        }
        """;

    /// <summary>
    /// Where the room's terrain is solid (<see cref="LookSolid"/>), for a pen or pass whose data says it reads it
    /// (<c>reads_solid</c>): <c>look_solid</c>, a texel a tile, and <c>look_tile_size</c>, how many of the room's pixels a tile
    /// is across; <c>solid_tile_at(at)</c> is whether the tile the point <c>at</c> of the room lies in is solid, as a look's
    /// code is told at any of its pixels, past the room's edges as solid.
    /// </summary>
    public const string Solid = """
        #include "look:tile_size"
        uniform sampler2D look_solid : filter_nearest, repeat_disable;
        bool solid_tile_at(vec2 at) {
            ivec2 tiles = textureSize(look_solid, 0);
            ivec2 tile = ivec2(floor(at / look_tile_size));
            if (tile.x < 0 || tile.y < 0 || tile.x >= tiles.x || tile.y >= tiles.y) {
                return true;
            }
            return texelFetch(look_solid, tile, 0).r > 0.5;
        }
        """;

    /// <summary>How many of the room's pixels a tile is across, <c>look_tile_size</c>, which the parts that read the room by tiles share.</summary>
    public const string TileSize = """
        uniform float look_tile_size;
        """;

    /// <summary>
    /// The room's tiles and the picture laid behind it as the game draws them (<see cref="LookTiles"/>), for a pass whose data says
    /// it reads them (<c>reads_tiles</c>): <c>tile_picture_at(at)</c> is the colour of the pixel of the room the point
    /// <c>at</c> lies in, in the picture its tile was last drawn with, and <c>tile_front_at(at)</c> in the part of that picture
    /// drawn in front of the room's things, each wholly clear where there is none, past the room's edges too; and
    /// <c>backdrop_at(at)</c> and <c>backdrop_front_at(at)</c> the same of the picture laid behind the room that scrolls with
    /// it, where the room has one. They read the pictures the game draws with, each pixel as its file has it, before the room's
    /// light and changes of colour fall on it.
    /// </summary>
    public const string Tiles = """
        #include "look:tile_size"
        uniform sampler2D look_tile_map : filter_nearest, repeat_disable;
        uniform sampler2D look_tile_front_map : filter_nearest, repeat_disable;
        uniform sampler2D look_tile_page0 : filter_nearest, repeat_disable;
        uniform sampler2D look_tile_page1 : filter_nearest, repeat_disable;
        uniform sampler2D look_tile_page2 : filter_nearest, repeat_disable;
        uniform sampler2D look_tile_page3 : filter_nearest, repeat_disable;
        uniform vec4 look_tile_pages;
        uniform vec2 look_tile_cell;
        uniform sampler2D look_backdrop : filter_nearest, repeat_disable;
        uniform sampler2D look_backdrop_front : filter_nearest, repeat_disable;
        uniform vec4 look_backdrop_laid;
        uniform vec3 look_backdrop_shows;
        vec4 look_tile_on_page(vec4 place, vec2 at) {
            if (place.b == 0.0) {
                return vec4(0.0);
            }
            int page = int(round(place.b * 255.0)) - 1;
            vec2 corner = round(place.rg * 255.0) * look_tile_cell.x + look_tile_cell.y;
            vec2 inside = at - floor(at / look_tile_size) * look_tile_size;
            vec2 texel = corner + inside + 0.5;
            if (page == 0) {
                return texture(look_tile_page0, texel / look_tile_pages.x);
            } else if (page == 1) {
                return texture(look_tile_page1, texel / look_tile_pages.y);
            } else if (page == 2) {
                return texture(look_tile_page2, texel / look_tile_pages.z);
            }
            return texture(look_tile_page3, texel / look_tile_pages.w);
        }
        ivec2 look_tile_of(vec2 at) {
            ivec2 tiles = textureSize(look_tile_map, 0);
            ivec2 tile = ivec2(floor(at / look_tile_size));
            return tile.x < 0 || tile.y < 0 || tile.x >= tiles.x || tile.y >= tiles.y ? ivec2(-1) : tile;
        }
        vec4 tile_picture_at(vec2 at) {
            at = floor(at);
            ivec2 tile = look_tile_of(at);
            return tile.x < 0 ? vec4(0.0) : look_tile_on_page(texelFetch(look_tile_map, tile, 0), at);
        }
        vec4 tile_front_at(vec2 at) {
            at = floor(at);
            ivec2 tile = look_tile_of(at);
            return tile.x < 0 ? vec4(0.0) : look_tile_on_page(texelFetch(look_tile_front_map, tile, 0), at);
        }
        vec2 look_backdrop_texel(vec2 at) {
            vec2 from = floor(at) - look_backdrop_laid.xy;
            if (look_backdrop_shows.z > 0.5) {
                from = mod(from, look_backdrop_laid.zw);
            } else if (from.x < 0.0 || from.y < 0.0 || from.x >= look_backdrop_laid.z || from.y >= look_backdrop_laid.w) {
                return vec2(-1.0);
            }
            return (from + 0.5) / look_backdrop_laid.zw;
        }
        vec4 backdrop_at(vec2 at) {
            vec2 uv = look_backdrop_texel(at);
            return look_backdrop_shows.x < 0.5 || uv.x < 0.0 ? vec4(0.0) : texture(look_backdrop, uv);
        }
        vec4 backdrop_front_at(vec2 at) {
            vec2 uv = look_backdrop_texel(at);
            return look_backdrop_shows.y < 0.5 || uv.x < 0.0 ? vec4(0.0) : texture(look_backdrop_front, uv);
        }
        """;

    /// <summary>Every part, the engine's and <paramref name="games"/>, by its name.</summary>
    /// <exception cref="ContentException">One of the game's has the name of one of the engine's.</exception>
    internal static IReadOnlyDictionary<string, string> With(IReadOnlyDictionary<string, string> games)
    {
        ArgumentNullException.ThrowIfNull(games);
        var all = new Dictionary<string, string>(All, StringComparer.Ordinal);
        foreach ((string name, string piece) in games)
        {
            if (!all.TryAdd(name, piece))
                throw new ContentException(Prefix + name, "is a part of the engine's that a look's shader may take in, and the game offers another by that name.");
        }

        return all;
    }

    /// <summary>Every part of the engine's, by its name.</summary>
    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["time"] = Time,
        ["noise"] = Noise,
        ["beneath"] = Beneath,
        ["liquid_bend"] = LiquidBend,
        ["tile_size"] = TileSize,
        ["solid"] = Solid,
        ["tiles"] = Tiles,
    };
}
