using Engine.Collision;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The small bits a splash throws about a room, each a pixel of the game: the droplets of a raindrop (<see cref="ParticleRain"/>)
/// and of a falling drip (<see cref="DrippingWater"/>). Each falls back faster and faster, is gone where it strikes the ground, and
/// steps through its kind's colours, going out over its last updates. What throws them moves them once for each update of the look
/// clock and has them drawn once for each frame shown. Presentation alone: nothing of play reads it.
/// </summary>
internal sealed partial class PixelBits : Node2D
{
    /// <summary>How a kind of bit looks and falls.</summary>
    /// <param name="Colours">The colours it steps through, first to last.</param>
    /// <param name="Holds">How many updates it holds each colour.</param>
    /// <param name="Gravity">How much faster it falls each update, in pixels an update.</param>
    internal sealed record Kind(Color[] Colours, int Holds, float Gravity);

    /// <summary>Over how many of its last updates a bit goes out, in quarter steps.</summary>
    private const int GoesOutOver = 8;

    /// <summary>
    /// One bit: where it is and how fast it moves, in the room's pixels; how many updates it has lived and lives; and whether it
    /// has been out in the open, as it may be thrown from within the ground it came off.
    /// </summary>
    private struct Bit
    {
        public Vector2 At;
        public Vector2 Speed;
        public int Age;
        public int Life;
        public bool Out;
    }

    private readonly Kind _kind;
    private readonly List<Bit> _bits = [];

    /// <summary>Bits of <paramref name="kind"/>, drawn in front of what stands in front of the player and lit as what throws them is, by <paramref name="lightMask"/>.</summary>
    public PixelBits(Kind kind, int lightMask)
    {
        _kind = kind;
        LightMask = lightMask;
        (ZIndex, ZAsRelative) = (RoomDepth.InFrontOfThings + 1, false);
    }

    /// <summary>Throws one at <paramref name="at"/>, moving at <paramref name="speed"/>, in the room's pixels and pixels an update, to live <paramref name="life"/> updates at most.</summary>
    public void Throw(Vector2 at, Vector2 speed, int life) => _bits.Add(new Bit { At = at, Speed = speed, Life = life });

    /// <summary>Lets go of every bit.</summary>
    public void Clear() => _bits.Clear();

    /// <summary>Moves each one update on in <paramref name="terrain"/>; one whose life is out, or that strikes the ground, is gone.</summary>
    public void Step(Terrain terrain)
    {
        for (int at = _bits.Count - 1; at >= 0; at--)
        {
            Bit bit = _bits[at];
            bit.Age++;
            if (bit.Age >= bit.Life || !Move(ref bit, terrain))
                _bits.RemoveAt(at);
            else
                _bits[at] = bit;
        }
    }

    /// <summary>Moves a bit one update on, a pixel at a time so that none passes through the ground between; false where it strikes it.</summary>
    private bool Move(ref Bit bit, Terrain terrain)
    {
        bit.Speed.Y += _kind.Gravity;
        int steps = Math.Max(1, (int)MathF.Ceiling(bit.Speed.Length()));
        for (int step = 0; step < steps; step++)
        {
            Vector2 next = bit.At + bit.Speed / steps;
            bool solid = IsSolidAt(terrain, next);
            if (solid && bit.Out)
                return false;
            bit.Out |= !solid;
            bit.At = next;
        }

        return true;
    }

    /// <summary>Whether <paramref name="terrain"/> is solid at a point in the room's pixels; outside the room nothing is.</summary>
    internal static bool IsSolidAt(Terrain terrain, Vector2 at)
    {
        int x = (int)MathF.Floor(at.X), y = (int)MathF.Floor(at.Y);
        return x >= 0 && y >= 0 && x < terrain.WidthInPixels && y < terrain.HeightInPixels
            && terrain.IsSolidIn(new PixelRect(x, y, 1, 1), SlopeTreatment.Wall);
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        foreach (Bit bit in _bits)
            DrawRect(new Rect2(bit.At.Floor(), Vector2.One), ColourOf(bit));
    }

    /// <summary>A bit's colour as it has aged: held so long each, going out in quarter steps over its last updates.</summary>
    private Color ColourOf(in Bit bit)
    {
        Color colour = _kind.Colours[Math.Min(bit.Age / _kind.Holds, _kind.Colours.Length - 1)];
        int left = bit.Life - bit.Age;
        return left >= GoesOutOver ? colour : colour with { A = colour.A * MathF.Ceiling(left / (float)GoesOutOver * 4) / 4 };
    }
}
