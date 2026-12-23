using Engine.Core;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// A sheet of rain as it is drawn: each drop a streak a pixel of the game wide, stepping across in whole pixels as the wind slants
/// it, from a faint tail to its tip on a whole pixel, all of them drawn at once. The whole sheet whitens as the room's lightning
/// flashes. Its drops are laid by what moves them: <see cref="ParticleRain"/>'s two sheets, and the far one, which moves its own
/// (<see cref="DistantRain"/>).
/// </summary>
/// <remarks>
/// Each drop is one rectangle about its tip, wide enough for the slant either way, whose shader steps the streak down it. A sheet
/// drawn beneath the storm sky's lift (<see cref="SkyLift"/>) is drawn as much darker as the lift brightens it again, so that it
/// shows unlifted.
/// </remarks>
public partial class RainSheet : Node2D
{
    private const string Code = """
        shader_type canvas_item;
        uniform vec4 colour = vec4(1.0);
        uniform float whole = 1.0;
        // How far back across a streak's tail lies from its tip, and how many columns either side of the tip its rectangle reaches.
        uniform float slant = 0.0;
        uniform float reach = 1.0;
        // How much of the world's dark the storm sky lifts over the sheet, and the colour that undoes all of it.
        uniform float far_lit = 0.0;
        uniform vec4 light_shining = vec4(1.0);
        // How bright each of a streak's four runs is, from its tail to its tip, as a share of its colour.
        const float RUN_SHADE[4] = {0.25, 0.45, 0.7, 1.0};
        void fragment() {
            vec2 at = floor(UV * vec2(2.0 * reach + 1.0, whole));
            float across = at.x - reach;
            vec4 shown = vec4(0.0);
            // Each run lies straight down a column, a column further across for each step the wind slants it.
            for (int run = 0; run < 4; run++) {
                float top = roundEven(whole * float(run) / 4.0);
                float bottom = roundEven(whole * float(run + 1) / 4.0);
                if (at.y >= top && at.y < bottom && across == -roundEven(slant * (1.0 - (float(run) + 0.5) / 4.0))) {
                    shown = vec4(colour.rgb, colour.a * RUN_SHADE[run]);
                }
            }
            COLOR = vec4(shown.rgb / (1.0 + (light_shining.r - 1.0) * far_lit), shown.a);
        }
        """;

    private static readonly Shader Streaks = KeptShaders.Of(Code);

    /// <summary>Its look's uniforms, each named once.</summary>
    private static readonly StringName ColourUniform = "colour", WholeUniform = "whole", SlantUniform = "slant", ReachUniform = "reach",
        FarLitUniform = "far_lit", ShiningUniform = "light_shining";

    /// <summary>What colour the drops take at the lightning's height: near white.</summary>
    private static readonly Color FlashColour = new(0.94f, 0.96f, 1f, 0.95f);

    private readonly ShaderMaterial _look = new() { Shader = Streaks };
    private readonly Color _colour;
    private readonly int _length;

    /// <summary>The drops' rectangles as drawn, four corners each, with where each corner lies in its rectangle and the two triangles of each.</summary>
    private readonly Vector2[] _corners, _within;
    private readonly int[] _triangles;

    /// <summary>How many columns either side of a tip the rectangles being laid reach.</summary>
    private int _reach = 1;

    /// <summary>A sheet of <paramref name="drops"/> drops, in <paramref name="colour"/>, each streak <paramref name="length"/> pixels long.</summary>
    internal RainSheet(int drops, Color colour, int length)
    {
        (_colour, _length) = (colour, length);
        _corners = new Vector2[drops * 4];
        _within = [.. Enumerable.Range(0, drops).SelectMany(static _ => new Vector2[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) })];
        _triangles = [.. Enumerable.Range(0, drops).SelectMany(static drop => new[] { drop * 4, drop * 4 + 1, drop * 4 + 2, drop * 4, drop * 4 + 2, drop * 4 + 3 })];
        _look.SetShaderParameter(WholeUniform, (float)length);
        Material = _look;
        ZAsRelative = false;
    }

    /// <summary>
    /// Begins a frame's drawing: its drops slanted <paramref name="wind"/> across for each pixel down, as white as the lightning's
    /// <paramref name="flash"/> has them, the storm sky lifting <paramref name="farLit"/> of the dark over it, which
    /// <paramref name="shining"/> undoes. Each drop is then laid (<see cref="Lay"/>).
    /// </summary>
    internal void Begin(float wind, float flash, float farLit, Color shining)
    {
        float slant = wind * _length;
        _reach = (int)MathF.Ceiling(MathF.Abs(slant)) + 1;
        Color colour = _colour.Lerp(FlashColour, flash);
        _look.SetShaderParameter(ColourUniform, new Vector4(colour.R, colour.G, colour.B, colour.A));
        _look.SetShaderParameter(SlantUniform, slant);
        _look.SetShaderParameter(ReachUniform, (float)_reach);
        _look.SetShaderParameter(FarLitUniform, farLit);
        _look.SetShaderParameter(ShiningUniform, shining);
        QueueRedraw();
    }

    /// <summary>Lays the drop numbered <paramref name="drop"/> with its tip at <paramref name="tip"/>, in the room's pixels; none of it is drawn where there is no tip.</summary>
    internal void Lay(int drop, Vector2? tip)
    {
        Rect2 about = tip is { } at ? new Rect2(MathF.Floor(at.X) - _reach, MathF.Floor(at.Y) + 1 - _length, 2 * _reach + 1, _length) : default;
        (Vector2 from, Vector2 to) = (about.Position, about.End);
        (_corners[drop * 4], _corners[drop * 4 + 1], _corners[drop * 4 + 2], _corners[drop * 4 + 3]) = (from, new Vector2(to.X, from.Y), to, new Vector2(from.X, to.Y));
    }

    /// <inheritdoc/>
    public override void _Draw() => RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), _triangles, _corners, [Colors.White], _within);
}
