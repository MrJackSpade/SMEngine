using Engine.Collision;
using Engine.Shared;
using Engine.World;
using Godot;
using Engine.Values;

namespace Engine.Looks;

/// <summary>
/// The bits of one kind a look has thrown (#5311): sparks, dust, drops. Each waits as its throw says, then moves once for
/// each update of the look clock, falling by its kind's gravity and slowed by its drag, meets the room's terrain as its
/// kind says, and cools through its colours, its kind's or its throw's, until its life is out. They are the engine's, so
/// that every look's bits meet the terrain one way and no look's code moves them; their chance is the look's, given as they
/// are thrown.
/// </summary>
public sealed partial class LookBits : Node2D
{
    /// <summary>Over how many of its last updates a bit whose colours step goes out, in quarter steps.</summary>
    private const int GoesOutOver = 8;

    /// <summary>How fast a bit sways back and forth: how far round its sway it goes each update.</summary>
    private const float SwayEachUpdate = 0.12f;

    /// <summary>
    /// One bit: where it is and how fast it moves, in the room's pixels; how many updates it has lived and lives; how many
    /// more it waits before it is thrown; its size, its sway and where in its sway it began; the line it is gone below; its
    /// colours; whether it has been out in the open, as it may be thrown from within the terrain it came off, and is resting;
    /// and the tag its look threw it with, to take it back by, none where it gave none.
    /// </summary>
    private struct Bit
    {
        /// <summary>Where it is, in the room's pixels, its sway left out.</summary>
        public Vector2 At;

        /// <summary>How far it moves each update, in pixels; down and right are more.</summary>
        public Vector2 Speed;

        /// <summary>How many updates it has lived since it was thrown.</summary>
        public int Age;

        /// <summary>How many updates it lives.</summary>
        public int Life;

        /// <summary>How many more updates it waits, unseen, before it is thrown.</summary>
        public int Wait;

        /// <summary>How many pixels across it is as it is thrown, before its kind's swelling.</summary>
        public int Size;

        /// <summary>How far to either side it sways as it flies, in pixels; 0 for no sway.</summary>
        public float Sway;

        /// <summary>Where in its sway it began, as an angle in radians.</summary>
        public float Phase;

        /// <summary>How far down the room the line is that it is gone below as it falls, where its kind goes by the line it was thrown from.</summary>
        public float Below;

        /// <summary>The colours it cools through, the first as it is thrown.</summary>
        public Color[] Colours;

        /// <summary>Whether it has been out in the open, from when the terrain may strike it.</summary>
        public bool Out;

        /// <summary>Whether it lies on the ground, moving no more.</summary>
        public bool Resting;

        /// <summary>The tag its look threw it with; null for none.</summary>
        public string? Tag;
    }

    /// <summary>What a strike of the room's terrain does to a bit of a kind.</summary>
    private enum Striking
    {
        /// <summary>Nothing: it flies on through.</summary>
        Pass,

        /// <summary>It lies on ground it falls onto, and is gone where it strikes the terrain any other way.</summary>
        Rest,

        /// <summary>It is taken away wherever and however it strikes.</summary>
        Gone,
    }

    /// <summary>The bits thrown and not gone, those still waiting among them, in the order they were thrown.</summary>
    private readonly List<Bit> _bits = [];

    /// <summary>The kind of bit they are.</summary>
    private readonly BitKindData _kind;

    /// <summary>The kind's colours, for a bit thrown with none of its own.</summary>
    private readonly Color[] _palette;

    /// <summary>The room they fly in, whose terrain and liquid they meet.</summary>
    private readonly Room _room;

    /// <summary>What a strike of the terrain does to them.</summary>
    private readonly Striking _strike;

    /// <summary>Bits of the kind <paramref name="kind"/> gives, thrown in <paramref name="room"/>.</summary>
    /// <param name="kind">The kind, as its data file gives it.</param>
    /// <param name="room">The room, whose terrain and liquid they meet.</param>
    /// <exception cref="ArgumentException">It has no colours, lives no time, steps in no time, a colour is not four numbers, what it does where it strikes the terrain, or the line it is gone below, is none of those there are, or it has a tail of fewer than one pixel, or one with no step of its colours to cool by, or with a streak beside it, or a kind of light it takes is none there is.</exception>
    public LookBits(BitKindData kind, Room room)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(room);
        if (kind.Palette.Count == 0)
            throw new ArgumentException("A kind of bit has at least one colour.");
        if (kind.Cooling <= 0)
            throw new ArgumentException($"A kind of bit lives {kind.Cooling} updates, and at least one.");
        if (kind.Step is <= 0)
            throw new ArgumentException($"A kind of bit holds each colour {kind.Step} updates, and at least one.");
        _kind = kind;
        _room = room;
        _palette = [.. kind.Palette.Select(colour => colour.Count == 4 ? new Color((float)colour[0], (float)colour[1], (float)colour[2], (float)colour[3])
            : throw new ArgumentException($"A colour of a bit is red, green, blue and how much of it is drawn, and one is given {colour.Count} numbers."))];
        _strike = kind.Strike switch
        {
            null or "pass" => Striking.Pass,
            "rest" => Striking.Rest,
            "gone" => Striking.Gone,
            _ => throw new ArgumentException($"Where a bit strikes the terrain it rests, is gone or passes (\"rest\", \"gone\", \"pass\"), not \"{kind.Strike}\"."),
        };
        if (kind.Tail is { } tail && (tail < 1 || kind.Step is null || kind.Streak is not null))
            throw new ArgumentException($"A bit's tail is at least a pixel, each a step of its colours cooler, and is drawn in place of a streak: it is given a tail of {tail}, {(kind.Step is null ? "no step" : "a step")} and {(kind.Streak is null ? "no streak" : "a streak")}.");
        if (kind.Below is not (null or "liquid" or "thrown"))
            throw new ArgumentException($"A bit is gone below the room's liquid or the line it was thrown from (\"liquid\", \"thrown\"), not \"{kind.Below}\".");
        ZIndex = LookDepths.Of(kind.Depth);
        LightMask = LookLightKinds.MaskOf(kind.LitBy);
        if (kind.Lit == false)
            Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
    }

    /// <summary>
    /// Throws one at <paramref name="at"/>, moving at <paramref name="speed"/>, in the room's pixels and pixels an update, with
    /// what <paramref name="own"/> gives in place of its kind's; <paramref name="phase"/>, from 0 to 1, is where in its sway it
    /// begins.
    /// </summary>
    /// <param name="at">Where it is thrown from.</param>
    /// <param name="speed">How far it moves each update as it is thrown.</param>
    /// <param name="own">What it has of its own; null for all as its kind has it.</param>
    /// <param name="phase">The share of a whole sway gone by already.</param>
    internal void Throw(Vector2 at, Vector2 speed, BitThrow? own, float phase)
    {
        _bits.Add(new Bit
        {
            At = at,
            Speed = speed,
            Life = own?.Life ?? _kind.Cooling,
            Wait = own?.Wait ?? 0,
            Size = (int)Math.Floor(own?.Size ?? _kind.Size),
            Sway = (float)(own?.Sway ?? 0),
            Phase = phase * Mathf.Tau,
            Below = _kind.Below == "thrown" ? at.Y + 1 : float.MaxValue,
            Colours = own?.Colours is { Count: > 0 } colours ? [.. colours.Select(colour => new Color((float)colour.Red, (float)colour.Green, (float)colour.Blue))] : _palette,
            Tag = own?.Tag,
        });
    }

    /// <summary>
    /// Takes each bit thrown with <paramref name="tag"/> out of the bits, to be drawn on as something else, adding to
    /// <paramref name="into"/>, in the order they were thrown, the whole pixel it lies at (where its sway does not take it) and
    /// its colour as it has cooled. One still waiting to be thrown is left as it is.
    /// </summary>
    /// <param name="tag">The word the look threw them with; bits thrown with another, or with none, stay.</param>
    /// <param name="into">What those taken are added to the end of.</param>
    internal void TakeBack(string tag, List<BitTaken> into)
    {
        int taken = into.Count;
        foreach (Bit bit in _bits)
        {
            if (bit.Wait > 0 || bit.Tag != tag)
                continue;
            Color colour = ColourOf(bit);
            into.Add(new BitTaken((int)MathF.Floor(bit.At.X), (int)MathF.Floor(bit.At.Y), LookColour.Of(colour), colour.A));
        }

        if (into.Count > taken)
            _bits.RemoveAll(bit => bit.Wait == 0 && bit.Tag == tag);
    }

    /// <summary>Moves each one update on, in its room; one whose life is out is gone.</summary>
    internal void Step()
    {
        float gravity = (float)(_kind.Gravity ?? 0), drag = (float)(_kind.Drag ?? 1);
        float liquid = _kind.Below == "liquid" && _room.Liquid is { LiesBelowRoom: false } surface ? (float)surface.Surface.ToNumber() : float.MaxValue;
        for (int at = _bits.Count - 1; at >= 0; at--)
        {
            Bit bit = _bits[at];
            if (bit.Wait > 0)
            {
                bit.Wait--;
                _bits[at] = bit;
                continue;
            }

            bit.Age++;
            bool gone = bit.Age >= bit.Life || (!bit.Resting && !Move(ref bit, gravity, drag, _kind.Below == "liquid" ? liquid : bit.Below));
            if (gone)
                _bits.RemoveAt(at);
            else
                _bits[at] = bit;
        }
    }

    /// <summary>Moves a bit one update on, a pixel at a time so that none passes through a wall between; false where it is gone.</summary>
    /// <param name="bit">The bit, thrown and not resting.</param>
    /// <param name="gravity">What is added to its speed down each update, in pixels an update.</param>
    /// <param name="drag">The share of its speed it keeps each update; 1 for all of it.</param>
    /// <param name="below">How far down the room the line is that it is gone at as it falls.</param>
    private bool Move(ref Bit bit, float gravity, float drag, float below)
    {
        bit.Speed = bit.Speed * drag + new Vector2(0, gravity);
        int steps = Math.Max(1, (int)MathF.Ceiling(bit.Speed.Length()));
        for (int step = 0; step < steps; step++)
        {
            Vector2 next = bit.At + bit.Speed / steps;
            bool solid = _strike != Striking.Pass && IsGround((int)MathF.Floor(next.X), (int)MathF.Floor(next.Y));
            if (solid && bit.Out)
            {
                // Falling onto the ground, one that rests lies there; striking it any other way, it is gone.
                if (_strike == Striking.Rest && bit.Speed.Y > 0)
                {
                    bit.Resting = true;
                    return true;
                }

                return false;
            }

            bit.Out |= !solid;
            bit.At = next;
            if (bit.Speed.Y > 0 && bit.At.Y >= below)
                return false;
        }

        return true;
    }

    /// <summary>Whether the room's terrain stands at a pixel, as a bit meets it: nothing stands outside the room.</summary>
    /// <param name="x">How far across the room the pixel is.</param>
    /// <param name="y">How far down the room the pixel is.</param>
    private bool IsGround(int x, int y)
    {
        Terrain terrain = _room.Terrain;
        return x >= 0 && y >= 0 && x < terrain.WidthInPixels && y < terrain.HeightInPixels && terrain.IsSolidIn(new PixelRect(x, y, 1, 1), SlopeTreatment.Climb);
    }

    /// <summary>
    /// Each bit shown now, as it is drawn: where its top left whole pixel is, how many whole pixels across it is, the colour it
    /// has cooled to, and whether it is drawn a round puff (past two across) or a streak along its way; and after a bit with a
    /// tail, each pixel of its tail, back along its way from where it is, a step of its colours cooler each.
    /// </summary>
    internal IEnumerable<(Vector2 At, int Size, Color Colour, bool Round, Vector2? StreakFrom)> Shown()
    {
        float swell = (float)(_kind.Swell ?? 0), streak = (float)(_kind.Streak ?? 0);
        int tail = _kind.Tail ?? 0;
        foreach (Bit bit in _bits)
        {
            if (bit.Wait > 0)
                continue;
            float x = bit.At.X + (bit.Resting ? 0 : MathF.Sin(bit.Age * SwayEachUpdate + bit.Phase) * bit.Sway);
            var at = new Vector2(MathF.Floor(x), MathF.Floor(bit.At.Y));
            int size = bit.Size + (int)(swell * bit.Age);
            Color colour = ColourOf(bit);
            if (streak > 0 && !bit.Resting)
                yield return (at, size, colour, false, at - bit.Speed * streak);
            else if (size > 2)
            {
                yield return (at - new Vector2(size / 2, size / 2), size, colour, true, null);
                continue;
            }
            else
                yield return (at, size, colour, false, null);
            if (tail == 0 || bit.Speed.LengthSquared() <= 0.01f)
                continue;
            Vector2 back = bit.Speed.Normalized();
            int every = _kind.Step!.Value;
            for (int k = 1; k <= tail; k++)
                yield return ((new Vector2(x, bit.At.Y) - back * k).Floor(), 1, StepColour(bit.Colours, bit.Age + k * every, bit.Life + k * every, every), false, null);
        }
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        foreach ((Vector2 at, int size, Color colour, bool round, Vector2? from) in Shown())
        {
            if (from is { } start)
                DrawLine(start, at, colour, size);
            else if (round)
                DrawTexture(DiscOf(size), at, colour);
            else
                DrawRect(new Rect2(at, size, size), colour);
        }
    }

    /// <summary>A bit's colour as it has cooled: stepping through its colours, going out over its last updates, or blended from one to the next.</summary>
    /// <param name="bit">The bit coloured, by its own colours, how long it has lived and how long it lives.</param>
    private Color ColourOf(in Bit bit)
    {
        Color[] colours = bit.Colours;
        if (_kind.Step is { } every)
            return StepColour(colours, bit.Age, bit.Life, every);

        if (colours.Length == 1)
            return colours[0];
        float along = Math.Clamp(bit.Age / (float)bit.Life, 0, 1) * (colours.Length - 1);
        int from = Math.Min((int)along, colours.Length - 2);
        return colours[from].Lerp(colours[from + 1], along - from);
    }

    /// <summary>The colour of <paramref name="colours"/> held <paramref name="every"/> updates each, <paramref name="age"/> updates into a life of <paramref name="life"/>, going out in quarter steps over its last updates.</summary>
    /// <param name="colours">The colours, the last held until the end.</param>
    /// <param name="age">How many updates it has lived.</param>
    /// <param name="life">How many updates it lives.</param>
    /// <param name="every">How many updates each colour is held.</param>
    private static Color StepColour(Color[] colours, int age, int life, int every)
    {
        Color colour = colours[Math.Clamp(age / every, 0, colours.Length - 1)];
        int left = life - age;
        return colour with { A = colour.A * (left >= GoesOutOver ? 1 : Math.Max(0, MathF.Ceiling(left / (float)GoesOutOver * 4) / 4)) };
    }

    /// <summary>The round puffs of whole pixels, white, by how many across, made as first drawn.</summary>
    private static readonly Dictionary<int, ImageTexture> Discs = [];

    /// <summary>A round puff <paramref name="across"/> whole pixels wide, white, hard edged, a pixel of the picture a pixel of the room.</summary>
    /// <param name="across">How many pixels wide and high it is.</param>
    private static ImageTexture DiscOf(int across)
    {
        if (Discs.TryGetValue(across, out ImageTexture? made))
            return made;
        var image = Image.CreateEmpty(across, across, false, Image.Format.Rgba8);
        float middle = across / 2f;
        for (int y = 0; y < across; y++)
        {
            for (int x = 0; x < across; x++)
            {
                float dx = x + 0.5f - middle, dy = y + 0.5f - middle;
                image.SetPixel(x, y, dx * dx + dy * dy <= middle * middle ? Colors.White : Colors.Transparent);
            }
        }

        return Discs[across] = ImageTexture.CreateFromImage(image);
    }
}
