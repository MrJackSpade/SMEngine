using Engine.Core;
using Godot;

namespace Engine.World;

/// <summary>
/// The air over the pieces of a room's tiles drawn in front of the room's things (the experiment of #3999), whose
/// pictures hold some of the cave wall's open pixels beside the rock: there the air glows as the room's air does over
/// the wall beside them (<see cref="AirLight"/>), none within rock (<see cref="TerrainShadows.Depth"/>). Its terrain
/// makes it, at the depth of the tiles in front, drawn in pieces beneath it (<see cref="TileChunks"/>). Only the lights
/// that reach it show in it (<see cref="AirLight.FrontMask"/>), handed to it by Godot as every lit thing's are, their
/// shadows with them: it lit 1.2% of a display's pixels at most and cost nothing measurable (#4716), so the room's
/// air's own pass (#4737) leaves it as it was. Presentation alone: nothing of play reads it.
/// </summary>
public partial class FrontAirLight : Node2D
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName DepthUniform = "depth";

    /// <summary>The uniform that holds how much of a light the air gives back.</summary>
    private static readonly StringName GlowUniform = "glow";

    /// <summary>The uniform that holds the room's size, in its pixels.</summary>
    private static readonly StringName RoomSizeUniform = "room_size";

    /// <summary>The shader that gives back a share of each light where a tile in front is drawn over the open room.</summary>
    private const string Code = """
        shader_type canvas_item;
        render_mode blend_add;
        uniform float glow;
        global uniform float light_given;
        uniform sampler2D depth : filter_linear, repeat_disable;
        uniform vec2 room_size;
        uniform vec2 shown_at;
        uniform vec2 shown_scale;
        uniform vec2 display_size;
        uniform vec2 unturn_x = vec2(1.0, 0.0);
        uniform vec2 unturn_y = vec2(0.0, 1.0);
        uniform vec2 unturn_o = vec2(0.0, 0.0);
        // How much of a light this pixel's air takes, whichever light it is: worked out once a pixel, not once a light
        // (#4608).
        varying float takes;
        void fragment() {
            // Only where something is drawn: the pictures it is drawn over.
            float drawn = texture(TEXTURE, UV).a;
            // Only the open room has air: none glows within rock, behind a tile's rough edge.
            vec2 shown = (SCREEN_UV * display_size - shown_at) / shown_scale;
            vec2 room = unturn_x * shown.x + unturn_y * shown.y + unturn_o;
            float open = 1.0 - smoothstep(0.0, 0.04, texture(depth, room / room_size).r);
            // As much as every light is given (WorldLight.Given, #4673).
            takes = glow * open * drawn * light_given;
            // Air that takes none of any light adds nothing: it is let go before the lights are worked out for it (#4608).
            if (takes == 0.0) {
                discard;
            }
            COLOR = vec4(0.0, 0.0, 0.0, drawn);
        }
        void light() {
            LIGHT = vec4(LIGHT_COLOR.rgb * takes, LIGHT_COLOR.a);
        }
        """;

    /// <summary>The shader of <see cref="Code"/>, one for every room's.</summary>
    private static readonly Shader Look = KeptShaders.Of(Code);

    /// <summary>The way this room's is drawn.</summary>
    private readonly ShaderMaterial _look = new() { Shader = Look };

    /// <summary>The air over the tiles in front, with nothing drawn on it until its terrain draws it.</summary>
    public FrontAirLight()
    {
        _look.SetShaderParameter(GlowUniform, AirLight.Glow);
        Material = _look;
        LightMask = AirLight.FrontMask;
        ZAsRelative = false;
        ZIndex = RoomDepth.TilesInFront;
    }

    /// <summary>Takes how deep each of the room's pixels lies in rock, over a room <paramref name="size"/> pixels across: none of it is air.</summary>
    /// <param name="depth">The picture of it, stretched over the room: none in the open, more the deeper in.</param>
    /// <param name="size">The room's size.</param>
    internal void Follow(Texture2D depth, Vector2 size)
    {
        _look.SetShaderParameter(DepthUniform, depth);
        _look.SetShaderParameter(RoomSizeUniform, size);
    }

    /// <summary>Has it read the rock where a pixel of the room, shown turned by <paramref name="turn"/>, lies with the room level.</summary>
    /// <param name="turn">Where the turn puts each place of the level room, in the room's pixels.</param>
    internal void Turn(Transform2D turn) => TerrainLight.ShowUnturn(_look, turn.AffineInverse());

    /// <inheritdoc/>
    public override void _Process(double delta) => TerrainLight.ShowRoomPlace(this, _look);
}
