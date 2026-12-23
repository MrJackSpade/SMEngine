using Engine.Core;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The storm sky lifting the world's dark off what lies far behind the room and off the room's mid-ground, part of
/// <see cref="ParticleRain"/>: all the room has drawn behind its wall tiles is drawn again just in front of its mid-ground, as much
/// brighter as the sky lifts, half the dark and all of it as the lightning flashes. The sky and the mid-ground themselves are drawn
/// as ever, and no light is changed. Presentation alone: nothing of play reads it.
/// </summary>
internal sealed partial class SkyLift : Node2D
{
    private const string Code = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D screen : hint_screen_texture, filter_nearest;
        // The colour that undoes the whole of the world's dark, and how much of it the sky lifts.
        uniform vec4 light_shining = vec4(1.0);
        uniform float far_lit = 0.0;
        void fragment() {
            // What lies beneath is lit and darkened already, and this, unshaded, is not darkened again.
            float lift = 1.0 + (light_shining.r - 1.0) * far_lit;
            COLOR = vec4(texture(screen, (floor(SCREEN_UV / SCREEN_PIXEL_SIZE) + 0.5) * SCREEN_PIXEL_SIZE).rgb * lift, 1.0);
        }
        """;

    private static readonly Shader Lift = KeptShaders.Of(Code);
    private static readonly StringName FarLitUniform = "far_lit", ShiningUniform = "light_shining";

    /// <summary>What it is drawn from, copied just before it is drawn; and what draws it.</summary>
    private readonly BackBufferCopy _read = new()
    {
        Name = "ReadScreen", CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZAsRelative = false, ZIndex = RoomDepth.MidGround + 1,
    };

    private readonly ShaderMaterial _look = new() { Shader = Lift };
    private readonly Node2D _area = new() { Name = "Area", ZAsRelative = false, ZIndex = RoomDepth.MidGround + 1 };
    private Rect2 _over;

    public SkyLift()
    {
        AddChild(_read);
        _area.Material = _look;
        _area.Draw += () => _area.DrawRect(_over, Colors.White);
        AddChild(_area);
    }

    /// <summary>Has it drawn over <paramref name="shown"/>, the display, lifting <paramref name="farLit"/> of the dark, which <paramref name="shining"/> undoes.</summary>
    public void DrawOver(PixelRect shown, float farLit, Color shining)
    {
        _look.SetShaderParameter(FarLitUniform, farLit);
        _look.SetShaderParameter(ShiningUniform, shining);
        _over = new Rect2(shown.Left, shown.Top, shown.Width, shown.Height);
        _area.QueueRedraw();
    }
}
