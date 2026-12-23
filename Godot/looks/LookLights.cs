using Engine.Actors.Components;
using Engine.World;
using Godot;

namespace Engine.Looks;

/// <summary>
/// The lights a look makes as it draws (#5311), a mod's through a pen (<c>pen:light</c>) or one of the game's own written in
/// C#: each frame it is to shine, a light is asked for (<see cref="Light"/>), as a pen's rectangle is drawn. The light nodes
/// are kept here, under the node given: made the first time a frame asks for so many, kept and used again frame after frame,
/// each value written only where it changed, and switched off where a frame asks for fewer; they go with that node. They are
/// lights of the room as the game's own lamps are, by the same route: the world's light shows them while LIGHTING is on
/// (<see cref="WorldLight"/>), each is given at the share every light is (<see cref="WorldLight.Given"/>), and the light's
/// fields add them up for the rock and the air as they do every light (<see cref="LightFields"/>). A light has no depth among
/// the room's pictures: the fields light every depth alike, and refuse a light that lights only some.
/// <para>
/// SOFT FLASHES steadies them without the look asking: each light keeps its place among them by the order it is asked for
/// in a frame (the first asked in this frame is the first asked in the last), and moves by <see cref="SteadyLight"/> once
/// for each update of the look clock, its peak the strongest it has been asked at since it last went out. One no longer
/// asked for fades out by the same rule, or with SOFT FLASHES off goes out at once. Presentation alone: nothing of play
/// reads it.
/// </para>
/// </summary>
/// <param name="under">The node the lights are kept under, whose place in the room theirs are measured from.</param>
/// <param name="world">The world's light, which says whether they are shown, the share each is given and whether they are steadied.</param>
public sealed class LookLights(Node2D under, WorldLight world)
{
    /// <summary>How high over the room each light stands, as the game's own lamps do: how it falls on the rock depends on it.</summary>
    private const float Height = 40;

    /// <summary>One light: its node, how it is steadied, and what was last written to it, as Godot makes a light until then.</summary>
    /// <param name="node">The light's node, as it was just made.</param>
    private sealed class Kept(PointLight2D node)
    {
        /// <summary>The light's node.</summary>
        public PointLight2D Node { get; } = node;

        /// <summary>How its strength and its colour are steadied with SOFT FLASHES on.</summary>
        public SteadyLight Steady { get; } = new();

        /// <summary>The strongest it has been asked at, given, since it last went out.</summary>
        public float Peak;

        /// <summary>Whether it is switched on.</summary>
        public bool Enabled;

        /// <summary>Where its middle is, in the pixels of the node it is kept under.</summary>
        public Vector2 Position;

        /// <summary>The colour it shines in, as steadied.</summary>
        public Color Colour = Colors.White;

        /// <summary>How strong it shines, as given and steadied.</summary>
        public float Energy = 1;

        /// <summary>The picture of its light, round or for a flat oval; null until it first shines.</summary>
        public Texture2D? Picture;

        /// <summary>How many times its picture's own size that is drawn, for its reach across.</summary>
        public float PictureScale = 1;

        /// <summary>How much it is stretched each way: only down, and less than whole, for a flat oval.</summary>
        public Vector2 Stretch = Vector2.One;

        /// <summary>Whether the room casts shadows in it.</summary>
        public bool Shadows;

        /// <summary>The light mask of what it lights.</summary>
        public int Lights = 1;

        /// <summary>The light mask of what casts shadows in it.</summary>
        public int Shadowed = 1;
    }

    /// <summary>The lights made so far, in the order a frame asks for them; those past what the frame asked for are out or fading.</summary>
    private readonly List<Kept> _lights = [];

    /// <summary>How many lights have been asked for in the frame being drawn.</summary>
    private int _asked;

    /// <summary>The update of the look clock the frame being drawn was drawn at.</summary>
    private long _update;

    /// <summary>A frame begins, drawn at update <paramref name="update"/> of the look clock: no light has been asked for in it yet.</summary>
    /// <param name="update">The updates of the look clock so far (<see cref="Core.GameSession.PlayedUpdates"/>).</param>
    public void Begin(long update) => (_update, _asked) = (update, 0);

    /// <summary>
    /// Has a light shine this frame at <paramref name="at"/>, in the room's pixels, in <paramref name="colour"/>, as strong as
    /// <paramref name="strength"/> before the share every light is given, reaching <paramref name="reach"/> pixels from its
    /// middle (across, for a flat oval), with what <paramref name="options"/> gives it.
    /// </summary>
    /// <param name="at">Where its middle is.</param>
    /// <param name="colour">The colour asked for this frame, which it is shown nearing by steps where flashes are softened.</param>
    /// <param name="strength">How strong it is, 1 for a light at its own colour.</param>
    /// <param name="reach">How far it reaches, more than nothing.</param>
    /// <param name="options">How far it reaches down, for a flat oval, whether the room casts shadows in it and whether it shows in the air; null for a round light with none of these.</param>
    public void Light(Vector2 at, Color colour, float strength, float reach, LightOptions? options)
    {
        if (_asked == _lights.Count)
            _lights.Add(Made());
        Kept kept = _lights[_asked++];
        PointLight2D light = kept.Node;

        float wanted = strength * world.Given;
        kept.Peak = Math.Max(kept.Peak, wanted);
        float energy = kept.Steady.Energy(world, _update, wanted, kept.Peak);
        Color shown = kept.Steady.Colour(world, _update, colour);
        bool flat = options?.Down is not null;
        Texture2D picture = flat ? LightPictures.Flat : LightPictures.Round;
        float scale = reach / (picture.GetWidth() / 2f);
        Vector2 stretch = flat ? new Vector2(1, (float)options!.Down!.Value / reach) : Vector2.One;
        bool shadows = options?.Shadows == true, air = options?.Air == true;
        int lights = air ? 1 | AirLight.Mask | AirLight.FrontMask : 1;
        int shadowed = air ? 1 | BlocksLight.Mask | AirLight.Mask | AirLight.FrontMask : 1 | BlocksLight.Mask;

        if (!kept.Enabled)
            light.Enabled = kept.Enabled = true;
        if (kept.Position != at)
            light.Position = kept.Position = at;
        if (kept.Colour != shown)
            light.Color = kept.Colour = shown;
        if (kept.Energy != energy)
            light.Energy = kept.Energy = energy;
        if (kept.Picture != picture)
            light.Texture = kept.Picture = picture;
        if (kept.PictureScale != scale)
            light.TextureScale = kept.PictureScale = scale;
        if (kept.Stretch != stretch)
            light.Scale = kept.Stretch = stretch;
        if (kept.Shadows != shadows)
            light.ShadowEnabled = kept.Shadows = shadows;
        if (kept.Lights != lights)
            light.RangeItemCullMask = kept.Lights = lights;
        if (kept.Shadowed != shadowed)
            light.ShadowItemCullMask = kept.Shadowed = shadowed;
    }

    /// <summary>
    /// The frame has been drawn: each light not asked for in it fades out by a fifth of its peak an update with SOFT FLASHES on,
    /// and goes out at once with it off.
    /// </summary>
    public void Settle()
    {
        for (int at = _asked; at < _lights.Count; at++)
        {
            Kept kept = _lights[at];
            if (!kept.Enabled)
                continue;
            float left = kept.Steady.Energy(world, _update, 0, kept.Peak);
            if (left > 0)
            {
                if (kept.Energy != left)
                    kept.Node.Energy = kept.Energy = left;
                continue;
            }

            kept.Node.Enabled = kept.Enabled = false;
            kept.Steady.Dark();
            kept.Peak = 0;
        }
    }

    /// <summary>A light made as a frame first asks for so many, off until it is shown, casting its shadows as the game's own lamps do where it casts any.</summary>
    private Kept Made()
    {
        var light = new PointLight2D { Name = $"Light{_lights.Count}", Height = Height, ShadowFilter = Light2D.ShadowFilterEnum.Pcf5, Enabled = false };
        under.AddChild(light);
        return new Kept(light);
    }
}
