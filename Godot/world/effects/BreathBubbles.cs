using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The bubbles the player breathes out under water drawn in depth (<see cref="RealWater"/>), in place of the game's
/// plain ones: with each breath the game has them take, a puff of four small bubbles from where it breathed them out,
/// one after another, the first the biggest, the way they face, wobbling up faster and faster, each gone at the
/// surface. They are drawn on the game's own pixels in the
/// water's own colour, just over the liquid, and move by the look clock. Presentation alone: nothing of play reads it.
/// </summary>
internal sealed partial class BreathBubbles : Node2D
{
    /// <summary>What it is named in its room.</summary>
    internal const string NodeName = "BreathBubbles";

    /// <summary>How many breaths are drawn at once, and how many bubbles each is.</summary>
    private const int Most = 4, InBreath = 4;

    /// <summary>How long a bubble rises at the most, and how much later a breath's last leaves the player than its
    /// first, in updates.</summary>
    private const int Rises = 110, Spread = 18;

    /// <summary>A breath: where the game breathed it out, when by the look clock, and which way the player faced, -1
    /// for left and 1 for right; none for nought.</summary>
    private readonly record struct Breath(float X, float Y, float At, float Way);

    private readonly Breath[] _breaths = new Breath[Most];
    private int _next;
    private float _until = -1;

    /// <summary>The bubbles' pixels as they are drawn now, each with how bright it is.</summary>
    private readonly Dictionary<Vector2I, float> _lit = [];

    /// <summary>What they are drawn in and under, as they were last moved.</summary>
    private InWater _water;

    /// <summary>The water bubbles rise through.</summary>
    /// <param name="Surface">How far down the room its surface lies, in whole pixels; none where it fills the room to its top.</param>
    /// <param name="Shallow">Its colour just under its surface.</param>
    /// <param name="Deep">Its colour deep down.</param>
    /// <param name="Daylight">How bright it is lit.</param>
    internal readonly record struct InWater(int? Surface, Color Shallow, Color Deep, float Daylight);

    /// <summary>Bubbles just over the liquid, in their own colour whatever the room's lights and its dark.</summary>
    public BreathBubbles()
    {
        Name = NodeName;
        (ZIndex, ZAsRelative, LightMask) = (RoomDepth.Liquid + 1, false, 0);
        Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
    }

    /// <summary>The bubbles' pixels as they are drawn now, each with how bright it is.</summary>
    internal IReadOnlyDictionary<Vector2I, float> Lit => _lit;

    /// <summary>The player breathes out at <paramref name="at"/>, at <paramref name="now"/> by the look clock, facing
    /// left or right, in the place of the oldest breath.</summary>
    public void Breathe(Vector2 at, float now, bool left)
    {
        _breaths[_next] = new Breath(at.X, at.Y, now, left ? -1 : 1);
        _next = (_next + 1) % Most;
        _until = now + Rises / 60f + Spread / 60f;
    }

    /// <summary>Puts the bubbles where they have come to at <paramref name="now"/> by the look clock, for a frame about to be shown; none where they are not <paramref name="shown"/>.</summary>
    public void Show(float now, bool shown, in InWater water)
    {
        bool had = _lit.Count > 0;
        _lit.Clear();
        _water = water;
        if (shown && now <= _until)
        {
            foreach (Breath breath in _breaths)
                Light(breath, now, water.Surface);
        }

        if (had || _lit.Count > 0)
            QueueRedraw();
    }

    /// <summary>Lights the pixels of <paramref name="breath"/>'s bubbles at <paramref name="now"/>.</summary>
    private void Light(in Breath breath, float now, int? surface)
    {
        float age = (now - breath.At) * 60;
        if (breath.Way == 0 || age < 0 || age > Rises)
            return;
        for (int bubble = 0; bubble < InBreath; bubble++)
        {
            float own = EffectNoise.HashOf(MathF.Floor(breath.At * 60 + 0.5f) + bubble * 13, 7);
            float risen = age - bubble * 5 - own * 3;
            if (risen < 0)
                continue;
            var at = new Vector2I(
                Mathf.FloorToInt(breath.X + breath.Way * (1 + bubble * 0.4f) + MathF.Sin(risen * 0.2f + own * 6.28f) * (0.6f + risen * 0.015f)),
                Mathf.FloorToInt(breath.Y - (0.35f + 0.2f * own) * risen - 0.003f * risen * risen));
            if (at.Y < surface + 2)
                continue;
            if (bubble > 0)
            {
                Light(at, 0.9f);
                continue;
            }

            // The first is two pixels across, its corner catching the light.
            Light(at, 1);
            foreach (Vector2I rest in new[] { Vector2I.Right, Vector2I.Down, Vector2I.One })
                Light(at + rest, 0.55f);
        }
    }

    /// <summary>Lights a pixel, as bright as the brightest bubble there.</summary>
    private void Light(Vector2I at, float bright) => _lit[at] = Math.Max(_lit.GetValueOrDefault(at), bright);

    /// <inheritdoc/>
    public override void _Draw()
    {
        foreach ((Vector2I at, float bright) in _lit)
        {
            // Paler than the water as deep as it lies, down to a display's height, past which the water is no darker.
            float soaked = _water.Surface is { } surface ? Math.Clamp(at.Y - surface, 0, 240) : 240;
            Color colour = _water.Shallow.Lerp(_water.Deep, soaked / 240).Lerp(Colors.White, 0.75f) * Math.Max(_water.Daylight, 0.6f);
            DrawRect(new Rect2(at, Vector2.One), colour with { A = bright * 0.8f });
        }
    }
}
