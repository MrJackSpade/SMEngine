using Engine.Core;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// What the experiment's 3D effects (#3999) share to look organic rather than sterile, as the owner found a spitting
/// enemy's fireball (<see cref="SpitInDepth"/>) does: a smooth 3D value noise for shaders, and the shaping a surface
/// takes from it, an outline that is not a mesh's clean edge but pushed in and out by noise that moves with time, so a
/// form is amorphous and alive. What moves with time moves by the look clock (<c>game_time</c>, #5311), holding while
/// play is held.
/// </summary>
public static class EffectNoise
{
    /// <summary>A smooth 3D value noise, <c>noise(vec3)</c>, from 0 to 1, for a shader, with the look clock it moves by declared.</summary>
    public const string Code = """
        global uniform highp float game_time;
        float hash(vec3 p) {
            p = fract(p * 0.3183099 + 0.1);
            p *= 17.0;
            return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
        }
        float noise(vec3 x) {
            vec3 i = floor(x);
            vec3 f = fract(x);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
                       mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
        }
        // Two octaves of it moving with time, from about -0.5 to 0.5: what pushes a surface in and out.
        float churn(vec3 where, float offset) {
            return noise(where + vec3(offset, offset * 0.7, game_time * 3.0)) * 0.65 + noise(where * 2.3 - vec3(game_time * 4.0, offset, 0.0)) * 0.35 - 0.5;
        }
        """;

    /// <summary>A whole-number hash from 0 to 1 of a place, <c>whole_hash(vec2)</c>, for a shader: the same on any graphics card (<see cref="HashOf"/>).</summary>
    public const string WholeHashCode = """
        // A whole-number hash of a place of the noise's lattice (#4850): exact on any graphics card however far from nought the
        // place lies, where the sine of a great number is not on a phone's.
        float whole_hash(highp vec2 p) {
            highp uint h = uint(int(p.x)) * 1597334677u ^ uint(int(p.y)) * 3812015801u;
            h = (h ^ (h >> 16u)) * 2246822519u;
            h ^= h >> 13u;
            return float(h & 16777215u) / 16777215.0;
        }

        """;

    /// <summary>A smooth 2D value noise, <c>whole_noise(vec2)</c>, from 0 to 1, for a shader, by the whole-number hash.</summary>
    public const string WholeNoiseCode = WholeHashCode + """
        // A smooth value noise from 0 to 1.
        float whole_noise(highp vec2 p) {
            highp vec2 i = floor(p);
            highp vec2 f = fract(p);
            highp vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(whole_hash(i), whole_hash(i + vec2(1.0, 0.0)), u.x), mix(whole_hash(i + vec2(0.0, 1.0)), whole_hash(i + vec2(1.0, 1.0)), u.x), u.y);
        }

        """;

    /// <summary>The whole-number hash of <see cref="WholeHashCode"/>, the same number for the same two, for what is drawn from the computer.</summary>
    public static float HashOf(float x, float y)
    {
        uint h = unchecked((uint)(int)x * 1597334677u ^ (uint)(int)y * 3812015801u);
        h = unchecked((h ^ (h >> 16)) * 2246822519u);
        h ^= h >> 13;
        return (h & 16777215u) / 16777215f;
    }

    /// <summary>
    /// A flame's shader, on a strip its head (along 0) at what burns and its tip (along 1) behind it: round at its head,
    /// narrowing to its tip, its edge licked ragged by two layers of noise that move along it, breaking up toward the
    /// tip, its colour a heat from <c>deep</c> at its edge through <c>mid</c> to <c>hot</c> near its head. A spitting
    /// enemy's fireball's (<see cref="SpitInDepth"/>), which the owner took for a perfect reimagining.
    /// </summary>
    public const string FlameCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, cull_disabled, depth_draw_never;
        uniform vec4 hot : source_color;
        uniform vec4 mid : source_color;
        uniform vec4 deep : source_color;
        uniform float seed;
        global uniform highp float game_time;
        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
        float noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
        }
        void fragment() {
            // Along it from its head (0) to its tip (1), and across it from its middle.
            float along = UV.x;
            float across = (UV.y - 0.5) * 2.0;
            float t = game_time * 7.0 + seed;
            float n = noise(vec2(along * 5.0 + t, across * 2.5 + seed)) * 0.6 + noise(vec2(along * 11.0 + t * 1.6, across * 6.0 - t * 0.4)) * 0.4;
            // The flame is round at its head, about the core, and narrows to its tip, its edge licked ragged by the
            // noise, breaking up toward the tip.
            float cap = 0.22;
            float envelope = along < cap ? sqrt(max(0.0, 1.0 - pow((cap - along) / cap, 2.0)))
                : mix(1.0, 0.05, pow((along - cap) / (1.0 - cap), 0.7));
            float width = 0.95 * envelope;
            float body = 1.0 - smoothstep(width * 0.55, width, abs(across) + (n - 0.5) * 0.45);
            body *= 1.0 - smoothstep(0.45, 1.0, along + (n - 0.5) * 0.5);
            float heat = body * (1.0 - along * 0.9) * (0.75 + 0.5 * n);
            vec3 colour = mix(deep.rgb, mid.rgb, smoothstep(0.05, 0.45, heat));
            colour = mix(colour, hot.rgb, smoothstep(0.55, 0.95, heat));
            // The scene is brightened as it is laid over the room (the world's dark undone), so it is drawn at half.
            ALBEDO = colour * body * 0.5;
        }
        """;

    /// <summary>
    /// A form glowing in one colour, added on (<c>colour</c>, its alpha how much of it), its surface pushed in and out by
    /// the moving noise as far as <c>rough_px</c> game pixels, the noise as fine as a shot's: a spit's ring
    /// and orb.
    /// </summary>
    public const string RoughGlowCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_back;
        uniform vec4 colour : source_color;
        uniform float rough_px = 0.0;
        uniform float drift = 0.0;
        """ + Code + """
        void vertex() {
            VERTEX += NORMAL * churn(VERTEX * 0.6, drift) * rough_px;
        }
        void fragment() {
            ALBEDO = colour.rgb * colour.a;
        }
        """;

    /// <summary>The rough glow's shader, compiled once.</summary>
    public static readonly Shader RoughGlow = KeptShaders.Of(RoughGlowCode);

    /// <summary>The flame's shader, compiled once.</summary>
    public static readonly Shader Flame = KeptShaders.Of(FlameCode);
}
