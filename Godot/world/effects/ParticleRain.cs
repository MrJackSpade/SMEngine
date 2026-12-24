using Engine.Looks;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// Rain, as falling drops drawn on the game's own pixels, in place of the overlay's tiled rain
/// picture: streaks a pixel wide (<see cref="RainSheet"/>) in two sheets, a nearer one fast and bright and a further one slower
/// and fainter, driven a little sideways by the wind, which now and then gusts and swings them for a moment, falling through
/// the room across whatever the display shows; and a third far off, behind the room (<see cref="DistantRain"/>). A drop that
/// comes down onto solid ground stops there and splashes: a small crown of droplets, a pixel each, thrown up and out, that fall
/// back (<see cref="PixelBits"/>). Every sheet whitens as the room's lightning flashes, step for step with the room's own
/// colours, and as it flashes a jagged bolt strikes far off in the sky (<see cref="LightningBolt"/>); while the rain falls the
/// storm sky lifts half the world's dark off what lies far behind the room, and all of it as the lightning flashes
/// (<see cref="SkyLift"/>). With SOFT FLASHES on (<see cref="WorldLight.SoftensFlashes"/>) all of it rises and falls by a fifth
/// an update at most. The drops are lit by the room's lights like anything else in it. Where they start is chosen by a chance
/// of the effect's own, never the game's random number. It falls always while <see cref="AlwaysWhen"/> holds (the beginning,
/// #4331), and otherwise as the session's weather has it (<see cref="Weather"/>); the room has it only where it may rain (never
/// in the escape). With rain switched off (<see cref="Look.InDepth"/>) the rain overlay's own pictures show, while
/// <see cref="OwnPicturesWhen"/> holds. Presentation alone: nothing of play reads it.
/// </summary>
/// <remarks>
/// It is one of the game's own looks (#5311), driven by the room's looks as a mod's is, as 3D EFFECTS has it: it moves once for
/// each update of the look clock, and is drawn once for each frame shown. A mod's look takes its place, the overlay's
/// pictures with it, by <c>load_particle_rain</c>, calling <c>draw_base()</c> to have it made too, and is handed the
/// rain as it sees it (<see cref="SeenRain"/>).
/// </remarks>
public partial class ParticleRain : OverlayEffect, ISeenInItsPlace, ISteppedLook, IDrawnLook
{
    /// <summary>What a look takes the rain's place by, after <c>load_</c>.</summary>
    internal const string Named = "particle_rain";

    /// <summary>A look takes the rain's place by <c>load_particle_rain</c> (#5311), and the rain is never made in its room.</summary>
    public string LookName => Named;

    /// <summary>One falling drop: where its tip is, how fast it falls, and whether it is of the nearer sheet.</summary>
    private struct Drop
    {
        /// <summary>Where its tip is, in the room's pixels.</summary>
        public Vector2 At;

        /// <summary>How fast it falls, in pixels a second.</summary>
        public float Speed;

        /// <summary>Whether it is of the nearer sheet.</summary>
        public bool Near;
    }

    /// <summary>How many drops of each sheet fall at once.</summary>
    private const int NearDrops = 600, FarDrops = 450;

    /// <summary>How far the steady wind carries a drop across for each pixel it falls.</summary>
    private const float SteadyWind = 0.16f;

    /// <summary>
    /// The gusts: the seconds between one and the next, at least and at most; how long one lasts; and how far it may
    /// carry a drop across for each pixel it falls, beyond the steady wind, either way, at most. A gust eases in and
    /// back out.
    /// </summary>
    private const float GustsApartLeast = 2.5f, GustsApartMost = 7f, GustLastsLeast = 0.8f, GustLastsMost = 1.8f, GustMost = 0.75f;

    /// <summary>The wind now, across for each pixel fallen: the steady wind and the gust blowing, if one is.</summary>
    private float _wind = SteadyWind;

    /// <summary>Seconds until the next gust; the gust blowing, its strength, how long it lasts and how far into it.</summary>
    private float _untilGust = GustsApartLeast, _gust, _gustLasts = 1, _gustGone;

    /// <summary>How fast each sheet falls, in pixels a second, and how long its streaks are.</summary>
    private const float NearSpeed = 560, FarSpeed = 380;
    private const int NearLength = 12, FarLength = 7;

    /// <summary>How far above the display and past its sides the drops start, in pixels.</summary>
    private const int Above = 40, Aside = 48;

    /// <summary>How long a splash's droplet lasts at most, in updates.</summary>
    private const int DropletLife = 19;

    /// <summary>The colour of the nearer sheet's tips, and of the splashes.</summary>
    private static readonly Color NearColour = new(0.8f, 0.86f, 1f, 0.75f);

    /// <summary>The colour of the further sheet's tips, fainter.</summary>
    private static readonly Color FarColour = new(0.7f, 0.76f, 0.92f, 0.4f);

    /// <summary>A splash's droplet: a pixel of the nearer sheet's colour, falling back.</summary>
    private static readonly PixelBits.Kind Droplet = new([NearColour], DropletLife, 1 / 6f);

    private readonly LightningBolt _bolt = new() { Name = "Bolt" };

    /// <summary>The rain far off behind the room, which this steps and shows.</summary>
    private readonly DistantRain _distant = new() { Name = "Distant" };

    private readonly SkyLift _lift = new() { Name = "Lift" };
    private readonly RainSheet _near = new(NearDrops, NearColour, NearLength) { Name = "Near", ZIndex = RoomDepth.Overlay, LightMask = BehindFront.Lit };
    private readonly RainSheet _far = new(FarDrops, FarColour, FarLength) { Name = "Far", ZIndex = RoomDepth.Overlay, LightMask = BehindFront.Lit };
    private readonly PixelBits _droplets = new(Droplet, BehindFront.Lit) { Name = "Droplets" };

    /// <summary>What of it is shown only while it falls: all but the droplets, which fall back whether or not it still does.</summary>
    private readonly Node2D[] _falling;

    /// <summary>The drops falling, the nearer sheet's first.</summary>
    private readonly Drop[] _drops = new Drop[NearDrops + FarDrops];

    /// <summary>Its own chance, begun anew in each room.</summary>
    private LookChance _chance = new("", Named);

    /// <summary>The room it rains in; null until it is set up.</summary>
    private Room? _room;

    /// <summary>The room's colour effects of lightning, found as the rain first moves.</summary>
    private ColourEffect[]? _lightning;

    /// <summary>How bright the lightning flashes, nought for none to one at its height, as steadied with SOFT FLASHES.</summary>
    private float _flash;

    /// <summary>The display the drops were last laid over or fell across; none before the first lie over one.</summary>
    private PixelRect? _over;

    /// <summary>
    /// Each drop shown falling now, for whatever draws light the rain falls through to catch: where its tip is in the room,
    /// the way it falls, one pixel long, and how many pixels long it is, drawn back from its tip. None while the overlay's own pictures of rain show
    /// in its place, and none past the room's sides.
    /// </summary>
    public IEnumerable<(Vector2 Tip, Vector2 Falls, float Length)> FallingDrops()
    {
        if (!IsActive || _over is null || !ShowsOwn || _room is not { } room)
            yield break;
        Vector2 falls = new Vector2(_wind, 1).Normalized();
        foreach (Drop drop in _drops)
        {
            if (AcrossRoom(room, drop.At.X))
                yield return (drop.At, falls, drop.Near ? NearLength : FarLength);
        }
    }

    /// <summary>When it always falls, whatever the weather: the beginning of the game, say.</summary>
    [Export]
    public Condition? AlwaysWhen { get; set; }

    /// <summary>When the overlay's own pictures of rain are shown, with rain's look switched off.</summary>
    [Export]
    public Condition? OwnPicturesWhen { get; set; }

    /// <summary>The room's colour effects of lightning, by the name they are given (<see cref="ColourEffect.EffectName"/>): empty for rain with no lightning.</summary>
    [Export]
    public string LightningEffect { get; set; } = "";

    /// <summary>Whether, in the room's version, it always falls; and whether the overlay's own pictures show in
    /// it.</summary>
    private bool _always, _ownPictures;

    /// <summary>The rain, with the rain far off behind the room under it.</summary>
    public ParticleRain()
    {
        // The bolt first, so that the far rain falls in front of it.
        _falling = [_bolt, _distant, _lift, _near, _far];
        foreach (Node2D part in _falling)
            AddChild(part, @internal: InternalMode.Front);
        AddChild(_droplets, @internal: InternalMode.Front);
    }

    /// <inheritdoc/>
    protected override void OnSetup(Room room)
    {
        _room = room;
        _over = null;
        _chance = new LookChance(room.Scene, Named);
        (_lightning, _flash) = (null, 0);
        (_wind, _untilGust, _gust, _gustLasts, _gustGone) = (SteadyWind, GustsApartLeast, 0, 1, 0);
        _bolt.Clear();
        _droplets.Clear();
        // What it is made of is drawn in the room's own pixels, wherever the rain is put in it.
        foreach (Node2D part in _falling.Append(_droplets))
            part.Position = -Position;
        _always = (AlwaysWhen ?? throw new InvalidOperationException("The rain does not say when it always falls.")).IsTrue(room);
        _ownPictures = (OwnPicturesWhen ?? throw new InvalidOperationException("The rain does not say when its own pictures show.")).IsTrue(room);
        base.OnSetup(room);
        Fall(room);
    }

    /// <inheritdoc/>
    protected override Look? Own => Look.InDepth;

    /// <summary>
    /// The drops are lit by the room's lights like anything else in it, the player's visor's too, thrown from behind
    /// the front (<see cref="BehindFront"/>), which without it passed through the rain unseen (#4690).
    /// </summary>
    protected override int OwnLightMask => BehindFront.Lit;

    /// <inheritdoc/>
    public int Rank => ILook.GamesOwn;

    /// <summary>It is shown while rain's look is (3D EFFECTS); with it off, the rain overlay's own pictures show where
    /// the room has them.</summary>
    public bool IsShown => ShowsOwn;

    /// <summary>It gives no function in the place of another's.</summary>
    /// <param name="name">The function's name, as a mod's look would give it.</param>
    public LookFunction? Gives(string name) => null;

    /// <summary>
    /// A frame is about to be shown: the rain is drawn where it has fallen to, lying over the display as it is now, in a room not
    /// played yet and one whose view a door's passage moves with play held too.
    /// </summary>
    /// <param name="frame">The frame about to be shown, not used.</param>
    public void DrawLook(in LookFrame frame)
    {
        if (_room is not { } room)
            return;
        PixelRect shown = room.Session.Shown.RectOf(room.Session.Camera);
        if (_over != shown)
        {
            LieOver(room, shown);
            _distant.Step(shown, 0, _chance);
        }

        _droplets.QueueRedraw();
        if (!IsActive)
            return;
        float farLit = Math.Min(1, 0.5f + _flash);
        Color shining = room.Session.Light.Shining;
        _bolt.DrawOver(shown, _flash, farLit, shining);
        _distant.DrawAs(_flash, farLit, shining);
        _lift.DrawOver(shown, farLit, shining);
        // The two sheets fall in front of the room, over what is lifted.
        _near.Begin(_wind, _flash, 0, shining);
        _far.Begin(_wind, _flash, 0, shining);
        for (int i = 0; i < _drops.Length; i++)
        {
            // A drop past the room's side is not drawn: nothing of the room lies there to rain in.
            Vector2? tip = AcrossRoom(room, _drops[i].At.X) ? _drops[i].At : null;
            if (i < NearDrops)
                _near.Lay(i, tip);
            else
                _far.Lay(i - NearDrops, tip);
        }
    }

    /// <summary>
    /// It falls now or not as the display and the weather have it, and what it is made of is shown while it is and falls: written
    /// only as that changes.
    /// </summary>
    /// <param name="shown">Whether it is shown, no other look having its place.</param>
    public void SettleLook(bool shown)
    {
        if (_room is not { } room)
            return;
        Fall(room);
        foreach (Node2D part in _falling)
            ShowPart(part, shown && IsActive);
        ShowPart(_droplets, shown);

        static void ShowPart(Node2D part, bool shows)
        {
            if (part.Visible != shows)
                part.Visible = shows;
        }
    }

    /// <summary>
    /// An update of the look clock: the flash follows the room's lightning, a bolt striking as it rises, and the drops, the far
    /// rain, the wind and the splashes move on.
    /// </summary>
    /// <param name="terrain">The room's terrain, which the splashes' droplets fall in.</param>
    public void Step(Terrain terrain)
    {
        if (_room is not { } room)
            return;
        PixelRect shown = room.Session.Shown.RectOf(room.Session.Camera);
        const float seconds = Engine.Core.GameSession.LookClockStep;
        Fall(room);
        _lightning ??= [.. room.GetChildren().OfType<ColourEffect>().Where(effect => LightningEffect.Length > 0 && effect.EffectName == LightningEffect)];
        float flash = Array.Find(_lightning, static effect => effect.IsActive)?.Brightness ?? 0;
        _flash = room.Session.Light.SoftensFlashes ? SoftFlashes.Steadied(_flash, flash, peak: 1) : flash;
        _bolt.Step(room, shown, IsActive, _flash, _chance);
        if (_over is null)
            LieOver(room, shown);
        _over = shown;
        _distant.Step(shown, seconds, _chance);
        Blow(seconds);
        for (int i = 0; i < _drops.Length; i++)
        {
            ref Drop drop = ref _drops[i];
            Vector2 next = drop.At + new Vector2(_wind, 1) * (drop.Speed * seconds);
            // A drop that starts within solid ground (above the display, in a ceiling of rock) is not rain anyone sees:
            // it starts again, unseen. One that comes down onto ground splashes there.
            if (PixelBits.IsSolidAt(room.Terrain, drop.At))
            {
                drop = NewDrop(shown, drop.Near, anywhere: false);
                continue;
            }

            if (IsActive && HitsGround(room, drop.At, next) is { } ground)
            {
                // Only a drop falling within the room splashes: one blown in from past its side, into the wall there,
                // starts again unseen.
                if (InRoom(room, drop.At))
                    Splash(ground, drop.Near);
                drop = NewDrop(shown, drop.Near, anywhere: false);
                continue;
            }

            // Rain falls only in the room: a drop blown in from past its side, through a doorway there, starts again unseen.
            if (!AcrossRoom(room, drop.At.X) && AcrossRoom(room, next.X) && next.Y >= 0)
            {
                drop = NewDrop(shown, drop.Near, anywhere: false);
                continue;
            }

            drop.At = next;
            float past = (shown.Height + Above) * (SteadyWind + GustMost);
            if (drop.At.Y > shown.Top + shown.Height + Above || drop.At.X > shown.Left + shown.Width + Aside + past || drop.At.X < shown.Left - Aside - past)
                drop = NewDrop(shown, drop.Near, anywhere: false);
        }

        _droplets.Step(terrain);
    }

    /// <summary>
    /// Lays the drops over <paramref name="shown"/>, the display, without their falling: the first are spread down the whole of
    /// it, as though it had been raining all along, and those the display has moved away from come round to its other side, so
    /// that the rain never thins. One no rain would come down to, in solid ground or under a roof, starts again above the
    /// display, unseen.
    /// </summary>
    /// <param name="room">The room it rains in, whose ground and roofs keep rain out.</param>
    /// <param name="shown">What the display shows of the room, in the room's pixels.</param>
    private void LieOver(Room room, PixelRect shown)
    {
        float reach = Aside + (shown.Height + Above) * (SteadyWind + GustMost);
        var band = new Rect2(shown.Left - reach, shown.Top - Above, shown.Width + 2 * reach, shown.Height + Above);
        for (int i = 0; i < _drops.Length; i++)
        {
            ref Drop drop = ref _drops[i];
            if (_over is null)
                drop = NewDrop(shown, i < NearDrops, anywhere: true);
            else if (band.HasPoint(drop.At))
                continue;
            else
                drop.At = band.Position + (drop.At - band.Position).PosMod(band.Size);
            if (!RainsOn(room, drop.At, shown.Top - Above))
                drop = NewDrop(shown, drop.Near, anywhere: false);
        }

        _over = shown;
    }

    /// <summary>
    /// Whether a drop falling on the wind as it blows now comes down to <paramref name="at"/> from <paramref name="top"/>, asked
    /// every half tile of its way: past no solid ground, and into the room by no side of it, as none that falls does (<see cref="Step"/>).
    /// </summary>
    /// <param name="room">The room it rains in.</param>
    /// <param name="at">The place, in the room's pixels.</param>
    /// <param name="top">The height the drop would have started at, in the room's pixels.</param>
    private bool RainsOn(Room room, Vector2 at, float top)
    {
        float apart = room.Terrain.TileSize / 2f;
        for (float up = 0; up <= at.Y - top; up += apart)
        {
            Vector2 from = at - new Vector2(_wind, 1) * up;
            if (PixelBits.IsSolidAt(room.Terrain, from) || (from.Y >= 0 && AcrossRoom(room, at.X) && !AcrossRoom(room, from.X)))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Has it fall now or not: with its own look shown, always at the beginning and otherwise as the weather has it;
    /// with rain's look switched off, where the room has the overlay's own pictures shown.
    /// </summary>
    /// <param name="room">The room it rains in, whose session has the weather.</param>
    private void Fall(Room room) => SetActive(ShowsOwn ? Falls(_always, room) : _ownPictures);

    /// <summary>Whether rain that always falls in its room's version or not (<paramref name="always"/>) falls now in <paramref name="room"/>: always, or as the session's weather has it.</summary>
    /// <param name="always">Whether it always falls in the room's version.</param>
    /// <param name="room">The room, whose session has the weather.</param>
    internal static bool Falls(bool always, Room room) => always || room.Session.Weather.Raining;

    /// <summary>What a look that takes its place sees of it in <paramref name="room"/>: whether it falls now, by its own conditions.</summary>
    /// <param name="room">The room it is placed in.</param>
    public object SeenIn(Room room) => new SeenRain((AlwaysWhen ?? throw new InvalidOperationException("The rain does not say when it always falls.")).IsTrue(room), room);

    /// <summary>
    /// Moves the wind on: between gusts it is the steady wind; a gust, due after a wait of its own, takes a strength and
    /// a length of its own, mostly with the steady wind and now and then against it, and eases in and back out.
    /// </summary>
    /// <param name="seconds">How long it blows for, in seconds.</param>
    private void Blow(float seconds)
    {
        if (_gust == 0)
        {
            _untilGust -= seconds;
            if (_untilGust <= 0)
            {
                float strength = GustMost * (0.45f + 0.55f * (float)_chance.Next());
                _gust = _chance.Next() < 0.7 ? strength : -strength;
                _gustLasts = GustLastsLeast + (GustLastsMost - GustLastsLeast) * (float)_chance.Next();
                _gustGone = 0;
            }
        }
        else
        {
            _gustGone += seconds;
            if (_gustGone >= _gustLasts)
            {
                _gust = 0;
                _untilGust = GustsApartLeast + (GustsApartMost - GustsApartLeast) * (float)_chance.Next();
            }
        }

        // Eased in and out: nothing at a gust's start and end, all of it at its middle.
        float through = _gust == 0 ? 0 : Mathf.Sin(Mathf.Pi * Math.Clamp(_gustGone / _gustLasts, 0f, 1f));
        _wind = SteadyWind + _gust * through;
    }

    /// <summary>Whether a place across lies within the room's sides.</summary>
    /// <param name="room">The room it rains in, whose width alone is asked.</param>
    /// <param name="x">The place across, in the room's pixels.</param>
    private static bool AcrossRoom(Room room, float x) => x >= 0 && x < room.Terrain.WidthInPixels;

    /// <summary>Whether a place lies within the room's pixels.</summary>
    /// <param name="room">The room it rains in, whose width and height are asked.</param>
    /// <param name="at">The place, in the room's pixels.</param>
    private static bool InRoom(Room room, Vector2 at) =>
        at.X >= 0 && at.Y >= 0 && at.X < room.Terrain.WidthInPixels && at.Y < room.Terrain.HeightInPixels;

    /// <summary>
    /// Where a drop going from <paramref name="from"/> to <paramref name="to"/> first comes onto solid ground, a pixel
    /// at a time down its way; none where it meets none, or is outside the room.
    /// </summary>
    /// <param name="room">The room it rains in, whose ground the drop may come down on.</param>
    /// <param name="from">Where the drop's tip is, in the room's pixels.</param>
    /// <param name="to">Where it would come to.</param>
    /// <returns>The place on the ground's top row it reached; null for none.</returns>
    private static Vector2? HitsGround(Room room, Vector2 from, Vector2 to)
    {
        int steps = Math.Max(1, (int)Math.Ceiling(to.Y - from.Y));
        for (int step = 1; step <= steps; step++)
        {
            Vector2 at = from.Lerp(to, (float)step / steps);
            if (PixelBits.IsSolidAt(room.Terrain, at))
                return new Vector2(at.X, (float)Math.Floor(at.Y));
        }

        return null;
    }

    /// <summary>
    /// A splash where a drop came down: droplets thrown no more than a pixel or three up, a crown about where it came down, the
    /// nearer sheet's more and higher. Their speeds are in pixels a second, made pixels an update.
    /// </summary>
    /// <param name="at">Where it came down, in the room's pixels.</param>
    /// <param name="near">Whether the drop was of the nearer sheet.</param>
    private void Splash(Vector2 at, bool near)
    {
        int count = near ? 4 : 2;
        float strength = near ? 1f : 0.6f;
        for (int i = 0; i < count; i++)
        {
            float across = ((float)_chance.Next() * 2 - 1) * 30 * strength;
            float up = -(25 + (float)_chance.Next() * 35) * strength;
            _droplets.Throw(at + Vector2.Up, new Vector2(across + _wind * 120, up) / 60, (int)(DropletLife * (0.5 + _chance.Next() * 0.5)));
        }
    }

    /// <summary>A new drop: above the display, or anywhere down it at the start.</summary>
    /// <param name="shown">What the display shows of the room, in the room's pixels.</param>
    /// <param name="near">Whether it is of the nearer sheet.</param>
    /// <param name="anywhere">Whether it may be anywhere down the display, or above it.</param>
    private Drop NewDrop(PixelRect shown, bool near, bool anywhere)
    {
        // They start across the display and far enough past it either way that wind of any strength blows drops in.
        float reach = (shown.Height + Above) * (SteadyWind + GustMost);
        float x = shown.Left - Aside - reach + (float)_chance.Next() * (shown.Width + 2 * Aside + 2 * reach);
        float y = anywhere
            ? shown.Top - Above + (float)_chance.Next() * (shown.Height + Above)
            : shown.Top - Above - (float)_chance.Next() * Above * 2;
        float speed = (near ? NearSpeed : FarSpeed) * (0.9f + (float)_chance.Next() * 0.2f);
        return new Drop { At = new Vector2(x, y), Speed = speed, Near = near };
    }
}
