using Engine.Content;
using Engine.Looks;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// Water dripping from a ceiling, drawn on the game's own pixels, in place of the drips a room draws there as blocks
/// (#4389). Of the places the drips hung (<see cref="DripsFile"/>, written by the asset extractor beside the room's layout: the
/// ceiling's tile edge each hung from) every other one drips, the first, the third and on, each at its own pace. There a bead of
/// water swells from a wet pixel to a teardrop with a glint, lets go and falls, faster as it falls, its glinting head trailing
/// clear water, and splashes where it comes down on solid ground: a thin splat spreading on the ground and gone, a crown of
/// droplets thrown low to either side and one rebounding straight up, each a pixel (<see cref="PixelBits"/>). A drip that hangs
/// within rock falls clear of it first. The water is lit by the room's lights, the player's visor's too, like anything
/// in the room. How long each bead takes to swell is drawn from a chance of the effect's own, never the game's random
/// number. With effects in depth switched off (<see cref="Engine.World.Look.InDepth"/>) no water drips, and the
/// drip blocks, which the file lists too, are drawn where they hung (#4641). Presentation alone: nothing of
/// play reads it.
/// </summary>
/// <remarks>
/// It is one of the game's own looks (#5311), driven by the room's looks as a mod's is, as 3D EFFECTS has it: it moves once for
/// each update of the look clock, and is drawn once for each frame shown. A room places it by kind, and a mod's look takes its place, the
/// drip blocks with it, by <c>load_dripping_water</c>, calling <c>draw_base()</c> to have it made too, and is handed
/// where its drips hang (<see cref="SeenDrips"/>).
/// </remarks>
public partial class DrippingWater : Node2D, ISeenInItsPlace, ISteppedLook, IDrawnLook
{
    /// <summary>One place a drip hangs: where, the bead swelling there and how long it takes, and its falling drop.</summary>
    private sealed class Drip
    {
        /// <summary>Where it hangs, in the room's pixels.</summary>
        public Vector2 From;

        /// <summary>How long its bead has swollen, and how long it swells before it lets go, in seconds.</summary>
        public float Swelling, SwellsFor;

        /// <summary>Where its falling drop is, in the room's pixels; null while the bead swells.</summary>
        public Vector2? Falling;

        /// <summary>How fast the drop falls, in pixels a second.</summary>
        public float Speed;

        /// <summary>Whether the drop has come clear of the rock it hung in, and so splashes on the next it meets.</summary>
        public bool Cleared;
    }

    /// <summary>The splat a drop leaves lying on the ground where it came down, and how many updates it has lain.</summary>
    private struct Splat
    {
        /// <summary>Where it is, in the room's pixels.</summary>
        public Vector2 At;
        public int Age;
    }

    /// <summary>The data file of the places the drips hang, in the room's pixels: the asset extractor's, beside the layout.</summary>
    [Export]
    public string DripsFile { get; set; } = "";

    /// <summary>How long a bead takes to swell before it lets go, at least and at most, in seconds.</summary>
    private const float SwellLeast = 1.2f, SwellMost = 4.5f;

    /// <summary>How fast a drop falls faster, in pixels a second each second, and the fastest it falls.</summary>
    private const float Gravity = 520, Fastest = 420;

    /// <summary>How long a falling drop's trail grows at most, in pixels, at its fastest.</summary>
    private const int TrailMost = 6;

    /// <summary>How long a droplet of a splash lasts at most, and how long a splat lies on the ground, in updates.</summary>
    private const int DropletLife = 20, SplatLasts = 10;

    /// <summary>Water as the game draws it: a pale see-through blue, and a near white glint where the light catches a drop's round top.</summary>
    private static readonly Color Water = new(0.62f, 0.82f, 1f, 0.6f), Glint = new(0.92f, 0.98f, 1f, 0.95f);

    /// <summary>A splash's droplet: glinting and then clear water, falling back.</summary>
    private static readonly PixelBits.Kind Droplet = new([Glint, Water, Water with { A = 0.35f }], Holds: 6, 7 / 60f);

    /// <summary>
    /// The bead as it swells, in whole pixels from where it hangs, each water or its glint: first a wet pixel, then a bead, then a
    /// full drop pulled into a teardrop by its weight, the moment before it lets go. Each shows from a share of its swelling on.
    /// </summary>
    private static readonly (float From, (int Across, int Down, bool Glints)[] Pixels)[] Bead =
    [
        (0.85f, [(0, 0, false), (-1, 1, true), (0, 1, false), (1, 1, false), (-1, 2, false), (0, 2, false), (1, 2, false), (0, 3, false)]),
        (0.6f, [(0, 0, false), (-1, 1, false), (0, 1, true), (1, 1, false)]),
        (0.3f, [(0, 0, false)]),
    ];

    /// <summary>What draws the beads, the drops and the splats, in front of the room's things and behind the player; and the splashes' droplets.</summary>
    private readonly Node2D _water = new() { Name = "Water", ZAsRelative = false, ZIndex = RoomDepth.Things + 1, LightMask = BehindFront.Lit };
    private readonly PixelBits _droplets = new(Droplet, BehindFront.Lit) { Name = "Droplets" };

    /// <summary>Its own chance, begun as it finds its room.</summary>
    private LookChance? _chance;

    /// <summary>The places that drip; none until it has found its room.</summary>
    private readonly List<Drip> _drips = [];
    private readonly List<Splat> _splats = [];

    /// <summary>The drip blocks, drawn in the drips' place: each one's corner in the room's pixels and its
    /// picture.</summary>
    private readonly List<(Vector2 At, Texture2D Picture)> _blocks = [];

    /// <summary>The room it is in; null until it is first asked for (<see cref="Begin"/>).</summary>
    private Room? _room;

    /// <summary>Lit as the room's things are, by every light, the player's visor's too.</summary>
    public DrippingWater()
    {
        LightMask = BehindFront.Lit;
        _water.Draw += DrawWater;
        // Its own, made by it: not things of the room, which a room's file would be asked to hold.
        AddChild(_water, @internal: InternalMode.Front);
        AddChild(_droplets, @internal: InternalMode.Front);
    }

    /// <summary>Whether its drips were shown as the last frame settled, not the drip blocks; none before the
    /// first.</summary>
    private bool? _dripsShown;

    /// <summary>A mod's look takes its place by <c>load_dripping_water</c>.</summary>
    public string LookName => "dripping_water";

    /// <inheritdoc/>
    public int Rank => ILook.GamesOwn;

    /// <summary>It is shown while the effects are drawn in depth (3D EFFECTS); with them off, the drip blocks are drawn
    /// where they hung.</summary>
    public bool IsShown => (_room ?? Begin()).Session.Light.Shows(Engine.World.Look.InDepth);

    /// <summary>It gives no function in the place of another's.</summary>
    /// <param name="name">The function's name, as a mod's look would give it.</param>
    public LookFunction? Gives(string name) => null;

    /// <summary>A frame is about to be shown: the drips are drawn where they have come to.</summary>
    /// <param name="frame">The frame about to be shown, not used.</param>
    public void DrawLook(in LookFrame frame)
    {
        _water.QueueRedraw();
        _droplets.QueueRedraw();
    }

    /// <summary>Its drips are drawn while it is shown, and the drip blocks otherwise: drawn again only as that changes,
    /// but for the drips' moving.</summary>
    /// <param name="shown">Whether it is shown: whether water drips.</param>
    public void SettleLook(bool shown)
    {
        if (_dripsShown == shown)
            return;
        _dripsShown = shown;
        (_water.Visible, _droplets.Visible) = (shown, shown);
        QueueRedraw();
    }

    /// <summary>An update of the look clock: the beads swell, the drops fall, the splats spread and go, and the splashes' droplets fly on.</summary>
    /// <param name="terrain">The room's terrain, whose rock the drops come down on.</param>
    public void Step(Terrain terrain)
    {
        LookChance chance = _chance ?? throw new InvalidOperationException($"The dripping water \"{Name}\" moves before it has found its room.");
        foreach (Drip drip in _drips)
            Step(terrain, drip, chance);
        for (int at = _splats.Count - 1; at >= 0; at--)
        {
            Splat splat = _splats[at];
            splat.Age++;
            if (splat.Age < SplatLasts)
                _splats[at] = splat;
            else
                _splats.RemoveAt(at);
        }

        _droplets.Step(terrain);
    }

    /// <summary>Finds its room and reads where the drips hang, each bead part swollen, and answers its room.</summary>
    /// <exception cref="InvalidOperationException">It is in no room, or is given no drips file.</exception>
    private Room Begin()
    {
        for (Node? node = GetParent(); node is not null; node = node.GetParent())
        {
            if (node is Room room)
            {
                _room = room;
                break;
            }
        }

        Room found = _room ?? throw new InvalidOperationException($"The dripping water \"{Name}\" is in no room.");
        if (DripsFile.Length == 0)
            throw new InvalidOperationException($"The dripping water \"{Name}\" is given no file of where its drips hang.");
        DripsData drips = found.Content.Data<DripsData>(DripsFile);
        foreach (DripBlockData block in drips.Blocks)
            _blocks.Add((new Vector2(block.X, block.Y), found.Content.LoadTexture(block.Picture)));

        _chance = new LookChance(found.Scene, LookName);
        foreach (Vector2 place in DrippingFrom(drips))
        {
            float swellsFor = Between(_chance, SwellLeast, SwellMost);
            _drips.Add(new Drip { From = place, SwellsFor = swellsFor, Swelling = Between(_chance, 0, swellsFor) });
        }

        return found;
    }

    /// <summary>
    /// Where water drips from, of the places <paramref name="drips"/> says the drips hung, in the room's pixels: every other one,
    /// the first, the third and on.
    /// </summary>
    /// <param name="drips">What the drips' file says.</param>
    internal static IEnumerable<Vector2> DrippingFrom(DripsData drips)
    {
        for (int index = 0; index < drips.Drips.Count; index += 2)
            yield return new Vector2(drips.Drips[index][0], drips.Drips[index][1]);
    }

    /// <summary>What a look that takes its place sees of it in <paramref name="room"/>: where its drips hang.</summary>
    /// <param name="room">The room it is placed in, whose content its file is read from.</param>
    /// <exception cref="InvalidOperationException">It is given no drips file.</exception>
    public object SeenIn(Room room)
    {
        if (DripsFile.Length == 0)
            throw new InvalidOperationException($"The dripping water \"{Name}\" is given no file of where its drips hang.");
        return new SeenDrips([.. DrippingFrom(room.Content.Data<DripsData>(DripsFile)).Select(place => new DripPlace(place.X, place.Y))]);
    }

    /// <summary>Swells a drip's bead, lets it go once swollen, and moves its drop down until it splashes.</summary>
    /// <param name="terrain">The room's terrain, whose rock the drop comes down on.</param>
    /// <param name="drip">The one hanging place that is moved on, its bead or its falling drop.</param>
    /// <param name="chance">The water's own chance.</param>
    private void Step(Terrain terrain, Drip drip, LookChance chance)
    {
        const float seconds = Engine.Core.GameSession.LookClockStep;
        if (drip.Falling is not { } at)
        {
            drip.Swelling += seconds;
            if (drip.Swelling < drip.SwellsFor)
                return;
            (drip.Falling, drip.Speed, drip.Cleared) = (drip.From, 0, false);
            (drip.Swelling, drip.SwellsFor) = (0, Between(chance, SwellLeast, SwellMost));
            return;
        }

        drip.Speed = Math.Min(Fastest, drip.Speed + Gravity * seconds);
        Vector2 next = at + new Vector2(0, drip.Speed * seconds);
        if (next.Y >= terrain.HeightInPixels)
        {
            drip.Falling = null;
            return;
        }

        // A drip hanging within rock falls clear of it before it can come down on anything.
        for (float y = at.Y + 1; y <= next.Y; y++)
        {
            bool solid = PixelBits.IsSolidAt(terrain, new Vector2(at.X, y));
            if (!solid)
            {
                drip.Cleared = true;
                continue;
            }

            if (!drip.Cleared)
                continue;
            Splash(new Vector2(at.X, MathF.Floor(y)), chance);
            drip.Falling = null;
            return;
        }

        drip.Falling = next;
    }

    /// <summary>
    /// A splash where a drop came down: a splat spreading flat on the ground, a crown of droplets thrown low and out to either
    /// side, and one rebounding straight up from the middle. Their speeds are in pixels a second, made pixels an update.
    /// </summary>
    /// <param name="at">Where it came down, in the room's pixels.</param>
    /// <param name="chance">The water's own chance.</param>
    private void Splash(Vector2 at, LookChance chance)
    {
        _splats.Add(new Splat { At = at });
        int count = 3 + chance.Below(3);
        for (int i = 0; i < count; i++)
        {
            int side = i % 2 == 0 ? -1 : 1;
            _droplets.Throw(at + Vector2.Up, new Vector2(side * Between(chance, 35, 80), -Between(chance, 45, 95)) / 60, (int)Between(chance, DropletLife / 2, DropletLife));
        }

        _droplets.Throw(at + Vector2.Up, new Vector2(Between(chance, -6, 6), -Between(chance, 100, 130)) / 60, DropletLife);
    }

    /// <summary>A number by chance, evenly between two.</summary>
    /// <param name="chance">The water's own chance.</param>
    /// <param name="least">The least it may be.</param>
    /// <param name="most">What it stays below.</param>
    private static float Between(LookChance chance, float least, float most) => least + (float)chance.Next() * (most - least);

    /// <summary>With its drips not shown, the drip blocks are drawn where they hung.</summary>
    public override void _Draw()
    {
        if (_dripsShown != false)
            return;
        foreach ((Vector2 at, Texture2D picture) in _blocks)
            DrawTexture(picture, at);
    }

    /// <summary>Draws each falling drop, each bead swelling under where it hangs, and each splat, all of whole pixels.</summary>
    private void DrawWater()
    {
        foreach (Drip drip in _drips)
        {
            if (drip.Falling is { } at)
            {
                // Its round head glints, and a trail of clear water fades up behind it, longer the faster it falls.
                Vector2 head = at.Floor();
                int trail = (int)MathF.Round(TrailMost * drip.Speed / Fastest, MidpointRounding.AwayFromZero);
                for (int up = 1; up <= trail; up++)
                    _water.DrawRect(new Rect2(head + Vector2.Up * up, Vector2.One), Water with { A = Water.A * (1 - (up - 1) / (float)trail) });
                _water.DrawRect(new Rect2(head, Vector2.One), Glint);
                continue;
            }

            float swollen = drip.Swelling / drip.SwellsFor;
            foreach ((int across, int down, bool glints) in Bead.FirstOrDefault(stage => swollen >= stage.From).Pixels ?? [])
                _water.DrawRect(new Rect2(drip.From.Floor() + new Vector2(across, down), Vector2.One), glints ? Glint : Water);
        }

        foreach (Splat splat in _splats)
        {
            // A thin sheet three pixels across on the ground, spreading to five and thinning away.
            int reach = splat.Age < SplatLasts / 2 ? 1 : 2;
            _water.DrawRect(new Rect2(splat.At.Floor() - new Vector2(reach, 1), reach * 2 + 1, 1), Water with { A = Water.A * (1 - splat.Age / (float)SplatLasts) });
        }
    }
}
