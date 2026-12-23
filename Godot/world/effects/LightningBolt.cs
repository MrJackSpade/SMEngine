using Engine.Core;
using Engine.Looks;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The lightning's bolt, far off in the storm's sky, part of <see cref="ParticleRain"/>: as the room's lightning flashes from dark to
/// bright, a jagged bolt a pixel of the game wide strikes from the top of the display down to somewhere about the far hills, where
/// the most sky shows down its length, forking once or twice, its trunk near white and its forks a fainter violet, each edged a
/// pixel either side in a pale violet glow. It is drawn as bright as the flash and gone as the flash dies, and strikes only while
/// the rain falls. It lies just in front of the backdrop, behind the far rain, the rock and the ship, gives off light of its own,
/// which the world's dark does not darken, and is out of reach of the room's lights. Presentation alone: nothing of play reads it.
/// </summary>
internal sealed partial class LightningBolt : Node2D
{
    private const string Code = """
        shader_type canvas_item;
        render_mode unshaded;
        // Beneath the storm sky's lift it is drawn as much darker as the lift brightens it again, and shows as bright as it is.
        uniform vec4 light_shining = vec4(1.0);
        uniform float far_lit = 0.0;
        void fragment() {
            COLOR = vec4(COLOR.rgb / (1.0 + (light_shining.r - 1.0) * far_lit), COLOR.a);
        }
        """;

    private static readonly Shader Look = KeptShaders.Of(Code);
    private static readonly StringName FarLitUniform = "far_lit", ShiningUniform = "light_shining";

    /// <summary>How bright the flash must have fallen to for the next rise to be a new strike, and risen to for a bolt to strike.</summary>
    private const float Dark = 0.1f, Struck = 0.5f;

    /// <summary>How many places across the display a strike weighs, and how many rows apart it looks for sky down each.</summary>
    private const int Tries = 12, RowsApart = 4;

    /// <summary>Where the bolt may come down, as shares of the display: across, and how far down it reaches, at least and at most.</summary>
    private const float AcrossLeast = 0.08f, AcrossMost = 0.92f, ReachLeast = 0.55f, ReachMost = 0.8f;

    private static readonly Color Trunk = new(0.96f, 0.97f, 1f), Fork = new(0.86f, 0.84f, 1f), Edge = new(0.66f, 0.58f, 0.96f);

    private readonly ShaderMaterial _look = new() { Shader = Look };

    /// <summary>The bolt's pixels on the display, the trunk's then each fork's, and how many are the trunk's.</summary>
    private readonly List<Vector2I> _pixels = [];
    private int _trunk;

    /// <summary>Whether it has been dark since the last strike.</summary>
    private bool _dark = true;

    /// <summary>The display's corner in the room, and how bright the flash is, as it is to be drawn.</summary>
    private Vector2 _corner;
    private float _flash;

    public LightningBolt()
    {
        (ZIndex, ZAsRelative) = (RoomDepth.Backdrop + 1, false);
        Material = _look;
    }

    /// <summary>None strikes: the rain begins in a room.</summary>
    public void Clear()
    {
        _pixels.Clear();
        (_trunk, _dark, _flash) = (0, true, 0);
    }

    /// <summary>
    /// An update of the look clock, the rain <paramref name="falling"/> or not over <paramref name="shown"/>, the display in
    /// <paramref name="room"/>, and the lightning as bright as <paramref name="flash"/>, from none to one at its height: a new bolt
    /// strikes, where <paramref name="chance"/> has it, as the flash rises from dark while the rain falls.
    /// </summary>
    public void Step(Room room, PixelRect shown, bool falling, float flash, LookChance chance)
    {
        if (!falling || flash <= Dark)
            _dark = true;
        else if (_dark && flash >= Struck)
        {
            _dark = false;
            Strike(room, shown, chance);
        }
    }

    /// <summary>A new bolt: a jagged trunk from the top of the display down toward the hills, and a fork or two off it, where the most sky shows between the room's scenery down its length.</summary>
    private void Strike(Room room, PixelRect shown, LookChance chance)
    {
        _pixels.Clear();
        int bottom = (int)(shown.Height * Between(ReachLeast, ReachMost));
        int across = 0, open = -1;
        for (int tried = 0; tried < Tries; tried++)
        {
            int at = (int)(shown.Width * Between(AcrossLeast, AcrossMost)), sky = 0;
            for (int y = 0; y < bottom; y += RowsApart)
            {
                if (room.Terrain.PictureDrawnAt(shown.Left + at, shown.Top + y).Length == 0)
                    sky++;
            }

            if (sky > open)
                (across, open) = (at, sky);
        }

        List<Vector2I> joints = Jagged(new Vector2I(across, 0), bottom, 0, chance);
        _trunk = _pixels.Count;
        int forks = 1 + chance.Below(2);
        for (int fork = 0; fork < forks && joints.Count > 3; fork++)
        {
            // A fork leaves from a bend of the upper two thirds of the trunk, leaning away to one side, a third to half as long.
            Vector2I from = joints[1 + chance.Below(Math.Max(1, joints.Count * 2 / 3 - 1))];
            int to = from.Y + (int)((bottom - from.Y) * Between(0.33, 0.5));
            Jagged(from, to, chance.Below(2) == 0 ? -2 : 2, chance);
        }

        double Between(double least, double most) => least + chance.Next() * (most - least);
    }

    /// <summary>
    /// Lays a jagged line of whole pixels from <paramref name="from"/> down to the row <paramref name="to"/>: straight runs a few
    /// pixels down, each stepping a few across either way, leaning <paramref name="lean"/> pixels a run on the whole. Answers where
    /// its runs meet.
    /// </summary>
    private List<Vector2I> Jagged(Vector2I from, int to, int lean, LookChance chance)
    {
        List<Vector2I> joints = [from];
        Vector2I at = from;
        while (at.Y < to)
        {
            var next = new Vector2I(at.X + lean + chance.Below(9) - 4, Math.Min(to, at.Y + 3 + chance.Below(7)));
            // A pixel a row, but the run's first, as a sprite's line is drawn.
            int rows = next.Y - at.Y;
            for (int row = 1; row <= rows; row++)
                _pixels.Add(new Vector2I(at.X + (int)Math.Round((next.X - at.X) * row / (double)rows, MidpointRounding.AwayFromZero), at.Y + row));
            joints.Add(at = next);
        }

        return joints;
    }

    /// <summary>Has it drawn over <paramref name="shown"/>, the display, as bright as <paramref name="flash"/>, under a sky that lifts <paramref name="farLit"/> of the dark, which <paramref name="shining"/> undoes.</summary>
    public void DrawOver(PixelRect shown, float flash, float farLit, Color shining)
    {
        _look.SetShaderParameter(FarLitUniform, farLit);
        _look.SetShaderParameter(ShiningUniform, shining);
        (_corner, _flash) = (new Vector2(shown.Left, shown.Top), flash);
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_dark || _flash <= Dark)
            return;

        // Its glow a pixel either side first and the bolt over it, both at full strength from half the flash, so that it stays
        // whiter than the sky as the sky dims.
        float lit = Math.Min(1, 2 * _flash);
        foreach (Vector2I pixel in _pixels)
        {
            DrawRect(new Rect2(_corner + pixel + Vector2.Left, Vector2.One), Edge with { A = 0.5f * lit });
            DrawRect(new Rect2(_corner + pixel + Vector2.Right, Vector2.One), Edge with { A = 0.5f * lit });
        }

        for (int at = 0; at < _pixels.Count; at++)
            DrawRect(new Rect2(_corner + _pixels[at], Vector2.One), at < _trunk ? Trunk with { A = lit } : Fork with { A = 0.85f * lit });
    }
}
