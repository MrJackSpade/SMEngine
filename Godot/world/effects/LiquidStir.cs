using Engine.Actors;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The splashes thrown up of a liquid drawn in depth (<see cref="RealWater"/>, <see cref="BoilingLiquid"/>), in the game's pixels, in
/// place of the game's plain splash and spray: where the player's feet or an enemy's go in, a crown of two lips, a jet
/// from a deep liquid's plunge and drops flung up out of it, as high as they went fast; a lower one where a head breaks
/// out; a little spray as feet come out and at the player's front as they wade, where the liquid throws any; and foam
/// where each broke the surface. Each liquid has its own <see cref="Feel"/>. It watches them once for each update of
/// the look clock, whoever draws the liquid, and hands the liquid's shader what it draws the splashes by (<see
/// cref="Code"/>), and a mod's look of the liquid the same (<see cref="Engine.Looks.SeenLiquid"/>), with where what the
/// splashes throw up lands and where the bodies lie in the liquid; and, of water, the player's way under it (<see
/// cref="SwimTrail"/>). Presentation alone: nothing of play reads it.
/// </summary>
/// <remarks>
/// A splash of the player's feet stands where the game leaves its own, and is thrown as the game says their feet have
/// crossed the surface (<see cref="Crossed"/>). The game takes their feet to be the lowest row of their body and this
/// its foot, a pixel lower, so that the game's may come an update after this one has begun, which is then drawn as far
/// on as it is. The game's own look draws it only where it
/// </remarks>
internal sealed class LiquidStir(LiquidStir.Feel feel, SwimTrail? way) : Engine.Looks.ILiquidStirred
{
    /// <summary>How a liquid is thrown up.</summary>
    /// <param name="Splash">How high its splashes stand, as a share of water's.</param>
    /// <param name="Wakes">Whether wading and coming out throw up spray.</param>
    /// <param name="Crown">How tall a splash's crown stands, as a share of water's.</param>
    /// <param name="Drops">How many drops a splash throws, as a share of water's.</param>
    /// <param name="Jets">Whether a plunge throws up a jet.</param>
    /// <param name="Cools">Whether its drops are big and cool as they fall.</param>
    internal sealed record Feel(double Splash, bool Wakes, float Crown, float Drops, bool Jets, bool Cools);

    /// <summary>Water: a tall crown, many drops and a jet.</summary>
    internal static readonly Feel Water = new(1, true, 1, 1, true, false);

    /// <summary>Lava: a low, heavy crown and a couple of big blobs that cool as they fall, no jet, and no spray from wading.</summary>
    internal static readonly Feel Lava = new(0.4, false, 0.45f, 0.2f, false, true);

    /// <summary>Acid: thin as water, its splash a little lower.</summary>
    internal static readonly Feel Acid = new(0.8, true, 0.9f, 0.8f, true, false);

    /// <summary>How many splashes are drawn at once, the first few kept for plunges and the rest for spray, so that a long wade never cuts a plunge's splash short.</summary>
    private const int Most = 16, KeptForPlunges = 4;

    /// <summary>How long a splash is drawn, in seconds of the look clock (90 updates).</summary>
    private const double Lasts = 90 / 60.0;

    /// <summary>How high a splash throws at the least and the most, and for each pixel an update the surface is crossed at, before its liquid's feel.</summary>
    private const double Least = 6, Highest = 40, PerSpeed = 7;

    /// <summary>How many pixels apart along the player's way their wading throws spray.</summary>
    private const double WadeEvery = 6;

    /// <summary>How far above the surface a liquid is drawn, for what its splashes throw: their highest, and a little over.</summary>
    internal const int SplashRoom = (int)Highest + 8;

    /// <summary>How far above or below the surface an enemy may stand, in pixels, to be watched.</summary>
    private const double EnemyNear = 64;

    /// <summary>How many updates apart an enemy's size is looked up again, as its pose changes it; and how many updates may pass and an enemy seen before them still be followed.</summary>
    private const int Resize = 15, MostSkipped = 4;

    /// <summary>
    /// What a liquid's shader draws the splashes by: how bright what is thrown up is at a pixel over the surface (<c>splash_at</c>), and the
    /// foam just under it (<c>foam_at</c>): the part <c>look:liquid_splash</c> a mod's shader may take in (<see cref="LiquidParts"/>). It needs the look clock (<c>game_time</c>), the whole-number hash
    /// (<see cref="EffectNoise.WholeHashCode"/>) and what the liquids share (<see cref="LiquidCode.Code"/>) declared before it.
    /// </summary>
    internal const string Code = """
        // The splashes, the first four plunges and the rest spray: for each, where along the surface it started, when (by the look
        // clock), nought, and how high it throws, in the game's pixels (0 for none).
        uniform vec4 splash0;
        uniform vec4 splash1;
        uniform vec4 splash2;
        uniform vec4 splash3;
        uniform vec4 splash4;
        uniform vec4 splash5;
        uniform vec4 splash6;
        uniform vec4 splash7;
        uniform vec4 splash8;
        uniform vec4 splash9;
        uniform vec4 splash10;
        uniform vec4 splash11;
        uniform vec4 splash12;
        uniform vec4 splash13;
        uniform vec4 splash14;
        uniform vec4 splash15;
        // For each of them, how fast what threw it went along the surface as it went through it, in the game's pixels an update
        // (x), and how far its body reaches to each side of its middle (y): the crown stands just past the body, taller ahead of
        // it, and what is thrown up carries on its way.
        uniform vec2 crossing0;
        uniform vec2 crossing1;
        uniform vec2 crossing2;
        uniform vec2 crossing3;
        uniform vec2 crossing4;
        uniform vec2 crossing5;
        uniform vec2 crossing6;
        uniform vec2 crossing7;
        uniform vec2 crossing8;
        uniform vec2 crossing9;
        uniform vec2 crossing10;
        uniform vec2 crossing11;
        uniform vec2 crossing12;
        uniform vec2 crossing13;
        uniform vec2 crossing14;
        uniform vec2 crossing15;
        // Each splash is asked for by its place in a loop, and never by a local array, which an Adreno 740 misread (#5741), nor
        // written out one by one, which made the shader so long that the same card drew it at ten frames a second.
        // The splash in the place n.
        vec4 splash_at_place(int n) {
            switch (n) {
                case 0: return splash0;
                case 1: return splash1;
                case 2: return splash2;
                case 3: return splash3;
                case 4: return splash4;
                case 5: return splash5;
                case 6: return splash6;
                case 7: return splash7;
                case 8: return splash8;
                case 9: return splash9;
                case 10: return splash10;
                case 11: return splash11;
                case 12: return splash12;
                case 13: return splash13;
                case 14: return splash14;
                default: return splash15;
            }
        }
        // How what threw the splash in the place n went.
        vec2 crossing_at(int n) {
            switch (n) {
                case 0: return crossing0;
                case 1: return crossing1;
                case 2: return crossing2;
                case 3: return crossing3;
                case 4: return crossing4;
                case 5: return crossing5;
                case 6: return crossing6;
                case 7: return crossing7;
                case 8: return crossing8;
                case 9: return crossing9;
                case 10: return crossing10;
                case 11: return crossing11;
                case 12: return crossing12;
                case 13: return crossing13;
                case 14: return crossing14;
                default: return crossing15;
            }
        }
        // The time of the look clock the last of them is over by, past which none needs looking at.
        uniform float rings_until = -1.0;
        // The liquid's feel: how tall a crown, how many drops, 1 where a plunge throws a jet, and 1 where its drops cool as they
        // fall.
        uniform float splash_crown = 1.0;
        uniform float splash_drops = 1.0;
        uniform float splash_jet = 1.0;
        uniform float splash_cools = 0.0;
        // How fast what is thrown up falls back, in the game's pixels an update an update.
        const float FALL = 0.16;
        // How bright what the splash r, crossing as c says, throws up is at the game pixel p, row being its height over the surface's
        // row, 0 for none. A splash is a crown of two thin lips standing up either side of where the player went
        // through and sinking back, and drops flung up and out of it, each a pixel (the first few, or all that cool,
        // two) that arcs and falls back; all as high as the splash's height; and for a real plunge into a liquid that
        // throws one, a jet. A cooling drop dims as it goes.
        float splash_of(vec4 r, vec2 c, vec2 p, float row) {
            float lit = 0.0;
            float u = (game_time - r.y) * 60.0;
            if (r.w <= 0.0 || u < 0.0 || u > 90.0) {
                return lit;
            }
            float dx = p.x - r.x;
            // Nothing it throws goes further to the side than its fastest drop has flown by now, or its crown leans, nor is in the air
            // once its highest drop has landed: elsewhere it is not gone through.
            float aloft = 2.0 * sqrt(2.0 * r.w / FALL);
            float flung = min(u, aloft) * (1.35 * (0.5 + r.w / 40.0) + 0.7 * abs(c.x));
            if (u > aloft + 6.0 || abs(dx) > c.y + 3.0 + max(flung, 3.0 + r.w * 0.35)) {
                return lit;
            }
            // The crown: a lip either side of where the player goes through, just past their body, leaning outward
            // as it stands up, two pixels thick at its foot, rising and sinking back over its first updates as it
            // moves outward; taller on the side they go toward, which they push the liquid up against.
            float ahead = clamp(c.x * sign(dx) * 0.35, -0.4, 0.4);
            float rise = 3.0 + r.w * 0.15;
            if (u < rise * 2.0) {
                float tall = floor(r.w * 0.4 * splash_crown * (1.0 + ahead) * sin(3.14159 * u / (rise * 2.0)) + 0.5);
                float lean = c.y + 1.0 + floor(u * 0.12) + floor(r.w / 16.0) + floor(row * 0.45);
                float off = abs(dx) - lean;
                if (off >= 0.0 && off < (row < 2.0 ? 2.0 : 1.0) && row < tall) {
                    lit = max(lit, row > tall - 2.0 ? 0.9 : 0.5);
                }
            }
            // Then, for a real plunge, the jet: a column thrown straight up where the player went in as the crown
            // falls back, three pixels wide at its foot and narrowing to one at its top, and falling back itself as
            // quickly; at its height its top breaks off as a drop that rises a little further and falls back on its
            // own.
            float jet_from = rise * 1.4;
            float jet_for = 6.0 + r.w * 0.2;
            if (splash_jet > 0.5 && r.w >= 10.0 && u > jet_from && u < jet_from + jet_for) {
                float jet = floor(r.w * 0.45 * sin(3.14159 * (u - jet_from) / jet_for) + 0.5);
                float half_wide = mix(2.1, 0.6, clamp(row / max(jet, 1.0), 0.0, 1.0));
                if (abs(dx) < half_wide && row < jet) {
                    lit = max(lit, row > jet - 2.0 ? 0.85 : 0.55);
                }
            }
            if (splash_jet > 0.5 && r.w >= 10.0 && u > jet_from + jet_for * 0.5) {
                float t = u - jet_from - jet_for * 0.5;
                float top = floor(r.w * 0.45 + 2.0 + 0.6 * t - 0.5 * FALL * t * t);
                if (top > 0.0 && abs(dx) < 1.0 && row >= top && row < top + 2.0) {
                    lit = max(lit, 0.9);
                }
            }
            // The drops: each flung up at its own speed and slant, more of them the higher the splash.
            float seed = floor(r.y * 60.0 + 0.5) + r.x * 7.0;
            int drops = int(clamp(r.w * 0.6 * splash_drops, 3.0, 16.0));
            for (int i = 0; i < 16; i++) {
                if (i >= drops) {
                    break;
                }
                float a = whole_hash(vec2(float(i), seed));
                float b = whole_hash(vec2(seed, float(i) + 31.0));
                float side = (i % 2 == 0) ? -1.0 : 1.0;
                float up = sqrt(2.0 * FALL * r.w) * (0.55 + 0.45 * a);
                float across = side * (0.25 + 1.1 * b) * (0.5 + r.w / 40.0) + c.x * (0.3 + 0.4 * a);
                float t = u - 2.0 - float(i % 4);
                float h = up * t - 0.5 * FALL * t * t;
                if (t < 0.0 || h < 0.0) {
                    continue;
                }
                float size = i < 3 || splash_cools > 0.5 ? 2.0 : 1.0;
                vec2 d = vec2(r.x + side * c.y + across * t, h);
                if (p.x >= floor(d.x) && p.x < floor(d.x) + size && row >= floor(d.y) && row < floor(d.y) + size) {
                    // A cooling drop dims from its glow over its flight; any other goes out over its last few updates, as it comes
                    // back down.
                    float flight = 2.0 * up / FALL;
                    lit = max(lit, splash_cools > 0.5 ? mix(1.0, 0.3, clamp(t / flight, 0.0, 1.0)) : h < 3.0 ? 0.4 : i < 3 ? 0.9 : 0.6);
                }
            }
            return lit;
        }
        // How bright what any splash throws up over the surface is at the game pixel p, row above the surface's row, 0 for none.
        float splash_at(vec2 p, float row) {
            float lit = 0.0;
            if (steady > 0.5 || game_time > rings_until) {
                return lit;
            }
            for (int n = 0; n < 16; n++) {
                // One that is none, or throws nothing as high as this, is passed over before anything more is asked of it: gone through
                // for every pixel over the surface, they halved a handheld's frame rate (#5763).
                vec4 r = splash_at_place(n);
                if (r.w <= 0.0 || row > r.w + 2.0) {
                    continue;
                }
                lit = max(lit, splash_of(r, crossing_at(n), p, row));
            }
            return lit;
        }
        // How long, in updates, foam lasts where a splash went in.
        const float FROTHING = 24.0;
        // How bright the foam the splash r left is at p, below whole rows under the surface's, 0 for none.
        float foam_of(vec4 r, vec2 p, float below) {
            float u = (game_time - r.y) * 60.0;
            float reach = 2.0 + r.w * 0.08 + u * 0.05;
            float dx = abs(p.x - r.x);
            if (r.w <= 0.0 || u < 0.0 || u > FROTHING || dx >= reach) {
                return 0.0;
            }
            float left = 1.0 - u / FROTHING;
            float n = whole_hash(vec2(p.x, floor(u / 6.0) + below * 13.0 + r.x));
            return n < left * (1.0 - dx / reach) * (0.7 - below * 0.25) ? left : 0.0;
        }
        // Foam left on the liquid where a splash went in: a few pixels just under the surface about where it broke, thinning and gone
        // within a few tenths of a second.
        float foam_at(vec2 p, float below) {
            float lit = 0.0;
            if (steady > 0.5 || below > 2.0 || game_time > rings_until) {
                return lit;
            }
            for (int n = 0; n < 16; n++) {
                lit = max(lit, foam_of(splash_at_place(n), p, below));
            }
            return lit;
        }

        """;

    /// <summary>The shader's uniforms, each named once.</summary>
    private static readonly StringName SteadyUniform = "steady", UntilUniform = "rings_until",
        CrownUniform = "splash_crown", DropsUniform = "splash_drops", JetUniform = "splash_jet", CoolsUniform = "splash_cools";

    private static readonly StringName[] SplashUniforms = [.. Enumerable.Range(0, Most).Select(static at => new StringName($"splash{at}"))];
    private static readonly StringName[] CrossingUniforms = [.. Enumerable.Range(0, Most).Select(static at => new StringName($"crossing{at}"))];

    /// <summary>A body going through the liquid, as it is kept from one update to the next: where its feet and its head were, none where it was not watched.</summary>
    private sealed class Body
    {
        public (double X, double Y)? Feet;
        public double Head;

        /// <summary>Where it lies in the liquid now, and where it lay as the last frame was settled; null where it was not watched.</summary>
        public Lying? Now, Drawn;

        /// <summary>For an enemy, the update it was last watched on, the update its size was last looked up on, and that size, about where it stands; none for one with no body.</summary>
        public long? Seen;
        public long? SizedAt;
        public (double X, double Y, double Width, double Height)? Size;
    }

    /// <summary>Where a body lies in the liquid: its middle, how far it reaches to each side, how much of it lies under the surface and how far its top does.</summary>
    private readonly record struct Lying(double X, double Reach, double Under, double Deep);

    /// <summary>
    /// A splash: where along the surface, when, how high, how fast along the surface, how far to each side the body reached, how fast it
    /// went down through the surface, whether it is spray, and the update it began on.
    /// </summary>
    private readonly record struct Splash(double X, double At, double High, double Along, double Reach, double Down, bool Spray, long Update);

    /// <summary>A plunge whose drops may yet land, and where they do, worked out as a look first asks.</summary>
    private sealed class Plunge(Splash splash)
    {
        /// <summary>The splash.</summary>
        public Splash Thrown { get; } = splash;

        /// <summary>What it threw up, and where that lands; null until a look has asked.</summary>
        public Engine.Looks.LiquidDrop[]? Drops { get; set; }
    }

    /// <summary>The last splashes thrown, each in the place the shader takes it.</summary>
    private readonly Splash[] _splashes = new Splash[Most];

    /// <summary>The plunges whose drops may yet land.</summary>
    private readonly List<Plunge> _plunges = [];

    /// <summary>The places of the splashes of the player's feet thrown since the last frame.</summary>
    private readonly List<int> _playerSplashesThrown = [];

    /// <summary>Which places hold a splash the game's own look leaves out, a mod's look having the game's splash.</summary>
    private readonly bool[] _leftOut = new bool[Most];

    /// <summary>When the game last said the player's feet went in, and came out, by the look clock; null where a splash
    /// has been thrown for it, or it never has.</summary>
    private double? _wentIn, _cameOut;

    /// <summary>The update of the look clock last watched.</summary>
    private long _update;

    private int _nextPlunge, _nextSpray = KeptForPlunges;
    private double _until = -1;

    /// <summary>Whether the splashes changed since the shader was last handed them.</summary>
    private bool _changed = true;

    /// <summary>The splashes of the player's feet yet to be thrown as the game says they crossed, none that would be
    /// over by now.</summary>
    private readonly List<Splash> _playerSplashesDue = [];

    private Body _player = new();
    private readonly Dictionary<Enemy, Body> _enemies = [];

    /// <summary>How far the player has waded since their wading last threw spray.</summary>
    private double _waded;

    /// <summary>Forgets every body watched: none splashes until it has been watched afresh.</summary>
    public void Forget()
    {
        ForgetPlayer();
        _enemies.Clear();
    }

    /// <summary>Forgets the player alone: they stir nothing until they have been watched afresh.</summary>
    private void ForgetPlayer()
    {
        (_player, _waded) = (new Body(), 0);
        _playerSplashesDue.Clear();
        (_wentIn, _cameOut) = (null, null);
        way?.Forget();
    }

    /// <summary>The game says the player's feet crossed the surface, going in (<paramref name="wentIn"/>) or coming
    /// out, on the update played at <paramref name="now"/> by the look clock.</summary>
    public void Crossed(bool wentIn, double now)
    {
        if (wentIn)
            _wentIn = now;
        else
            _cameOut = now;
    }

    /// <summary>An update of the look clock has been played: the player and the enemies near the surface of <paramref
    /// name="liquid"/> in <paramref name="room"/> are watched going through it, the player only where they meet it.</summary>
    public void Watch(Liquid liquid, Engine.World.Room room)
    {
        double surface = liquid.Surface.ToNumber(), now = room.Session.PlaySeconds;
        _update = room.Session.PlayedUpdates;
        _playerSplashesDue.RemoveAll(splash => splash.At + Lasts < now);
        _plunges.RemoveAll(plunge => plunge.Thrown.At + Lasts < now);
        if (_wentIn + Lasts < now)
            _wentIn = null;
        if (_cameOut + Lasts < now)
            _cameOut = null;
        if (liquid.IsMet)
        {
            PixelRect body = room.Player.BodyRect;
            PixelPosition at = room.Player.Position;
            WatchPlayer(at.X.ToNumber(), at.Y.ToNumber() + body.Height / 2.0, body.Height, body.Width / 2.0, surface, now);
            ThrowPlayerSplashes();
            way?.Watch(liquid, room);
        }
        else
        {
            // Held back from the player, as behind glass, it is not stirred by them wherever they go.
            ForgetPlayer();
        }

        WatchEnemies(room, surface, now);
    }

    /// <summary>Watches the player, their feet at <paramref name="x"/> and <paramref name="feet"/>: their crossings,
    /// and every few pixels they wade a little spray at their front, where the liquid throws spray.</summary>
    private void WatchPlayer(double x, double feet, double tall, double reach, double surface, double now)
    {
        if (Through(_player, x, feet, tall, reach, surface, now, following: true, isPlayer: true) is not { } moved)
            return;
        bool wading = feet - tall < surface && feet > surface;
        _waded = wading ? _waded + Math.Abs(moved) : 0;
        if (!feel.Wakes || !wading || _waded < WadeEvery)
            return;
        Throw(new Splash(x + Math.Sign(moved) * reach, now, Math.Clamp(2 + Math.Abs(moved) * 2, 2, 8), moved, 1, Down: 0, Spray: true, _update));
        _waded = 0;
    }

    /// <summary>
    /// Watches the enemies standing near the surface, each going through it as the player's body does, followed where
    /// it was watched a few updates before at the most; those no longer near it, or gone, are forgotten.
    /// </summary>
    private void WatchEnemies(Engine.World.Room room, double surface, double now)
    {
        long update = room.Session.PlayedUpdates;
        foreach (Enemy enemy in room.Enemies)
        {
            double x = enemy.Position.X.ToNumber(), y = enemy.Position.Y.ToNumber();
            if (Math.Abs(y - surface) > EnemyNear)
                continue;
            if (!_enemies.TryGetValue(enemy, out Body? body))
                _enemies[enemy] = body = new Body();
            if (body.SizedAt is not { } sized || update >= sized + Resize)
            {
                body.SizedAt = update;
                body.Size = enemy.OwnRect is { Width: > 0, Height: > 0 } own ? (own.Left - x, own.Top - y, own.Width, own.Height) : null;
            }

            bool following = body.Seen is { } seen && seen >= update - MostSkipped && seen < update;
            body.Seen = update;
            if (body.Size is { } size)
                Through(body, x + size.X + size.Width / 2, y + size.Y + size.Height, size.Height, size.Width / 2, surface, now, following, isPlayer: false);
        }

        foreach ((Enemy enemy, Body body) in _enemies)
        {
            if (body.Seen != update)
                _enemies.Remove(enemy);
        }
    }

    /// <summary>
    /// Watches <paramref name="body"/> go through the surface over the update just played. Going in, it splashes where its feet broke the
    /// surface, and coming up where its head broke it, as high as it went fast, at the share of the update the surface lay along its
    /// way; its feet coming out throw a little spray, where the liquid throws any. Answers how far it moved across, where it was
    /// followed from the update before.
    /// </summary>
    private double? Through(Body body, double x, double feet, double tall, double reach, double surface, double now, bool following, bool isPlayer)
    {
        double head = feet - tall, headBefore = body.Head;
        (double X, double Y)? before = following ? body.Feet : null;
        (body.Feet, body.Head) = ((x, feet), head);
        body.Now = new Lying(x, reach, Math.Clamp(feet - surface, 0, tall), Math.Max(head - surface, 0));
        if (before is not { } were)
            return null;
        double movedX = x - were.X, movedY = feet - were.Y;
        bool cameIn = were.Y <= surface && feet > surface;
        bool cameOut = were.Y > surface && feet <= surface;
        // Breaking out takes going up: standing from a crouch lifts the head through the surface without leaving it.
        bool brokeOut = headBefore > surface && head <= surface && movedY < 0;
        if (cameIn || brokeOut)
        {
            double share = Math.Clamp((surface - (cameIn ? were.Y : headBefore)) / movedY, 0, 1);
            double high = Math.Clamp(Least + Math.Abs(movedY) * PerSpeed, Least, Highest) * (cameIn ? 1 : 0.6) * feel.Splash;
            Leave(new Splash(were.X + movedX * share, now - (1 - share) / 60, high, movedX, reach, movedY, Spray: false, _update), ofPlayersFeet: isPlayer && cameIn);
        }
        else if (cameOut && feel.Wakes)
        {
            double share = Math.Clamp((surface - were.Y) / movedY, 0, 1);
            Leave(new Splash(were.X + movedX * share, now - (1 - share) / 60, 4, movedX, reach, movedY, Spray: true, _update), ofPlayersFeet: isPlayer);
        }

        return movedX;
    }

    /// <summary>Throws <paramref name="splash"/>, one of the player's feet only as the game says they
    /// crossed.</summary>
    private void Leave(in Splash splash, bool ofPlayersFeet)
    {
        if (ofPlayersFeet)
            _playerSplashesDue.Add(splash);
        else
            Throw(splash);
    }

    /// <summary>Throws the splashes of the player's feet the game has said they crossed for, one for each time it
    /// has.</summary>
    private void ThrowPlayerSplashes()
    {
        for (int at = 0; at < _playerSplashesDue.Count; at++)
        {
            Splash splash = _playerSplashesDue[at];
            if ((splash.Spray ? _cameOut : _wentIn) is null)
                continue;
            if (splash.Spray)
                _cameOut = null;
            else
                _wentIn = null;
            _playerSplashesThrown.Add(Throw(splash));
            _playerSplashesDue.RemoveAt(at--);
        }
    }

    /// <summary>Sets <paramref name="splash"/> going, in the place of the oldest of its sort, which it answers.</summary>
    private int Throw(in Splash splash)
    {
        int slot = splash.Spray ? _nextSpray : _nextPlunge;
        _splashes[slot] = splash with { Along = Math.Clamp(splash.Along, -4, 4) };
        _leftOut[slot] = false;
        _playerSplashesThrown.Remove(slot);
        if (!splash.Spray)
            _plunges.Add(new Plunge(_splashes[slot]));
        if (splash.Spray)
            _nextSpray = _nextSpray + 1 < Most ? _nextSpray + 1 : KeptForPlunges;
        else
            _nextPlunge = (_nextPlunge + 1) % KeptForPlunges;
        _until = Math.Max(_until, splash.At + Lasts);
        _changed = true;
        return slot;
    }

    /// <summary>Gives <paramref name="look"/>, a liquid's shader just made, the liquid's feel.</summary>
    public void Begin(ShaderMaterial look)
    {
        look.SetShaderParameter(CrownUniform, feel.Crown);
        look.SetShaderParameter(DropsUniform, feel.Drops);
        look.SetShaderParameter(JetUniform, feel.Jets ? 1f : 0f);
        look.SetShaderParameter(CoolsUniform, feel.Cools ? 1f : 0f);
    }

    /// <summary>
    /// The frame settled (<see cref="Settle"/>) draws the liquid by <paramref name="look"/>, the game's own shader: it is handed the splashes, where they
    /// changed, but those left out, and whether REDUCED MOTION holds them back (<paramref name="steady"/>); and of
    /// water, the player's way, as it shows at <paramref name="now"/> by the look clock.
    /// </summary>
    public void Hand(ShaderMaterial look, bool steady, float now)
    {
        look.SetShaderParameter(SteadyUniform, steady ? 1f : 0f);
        way?.Settle(look, now);
        if (!_changed)
            return;
        for (int at = 0; at < Most; at++)
        {
            Splash splash = _splashes[at];
            look.SetShaderParameter(SplashUniforms[at], new Vector4((float)splash.X, (float)splash.At, 0, _leftOut[at] ? 0 : (float)splash.High));
            look.SetShaderParameter(CrossingUniforms[at], new Vector2((float)splash.Along, (float)splash.Reach));
        }

        look.SetShaderParameter(UntilUniform, (float)_until);
        _changed = false;
    }

    /// <summary>
    /// A frame is settled, whoever drew the liquid: where each body lies now is where it lay as the last frame was drawn, from here on,
    /// and the splashes of the player's feet thrown since are left out of the game's own drawing where its look was not
    /// <paramref name="asked"/> to draw the game's splash.
    /// </summary>
    public void Settle(bool asked)
    {
        _player.Drawn = _player.Now;
        foreach (Body body in _enemies.Values)
            body.Drawn = body.Now;
        foreach (int slot in _playerSplashesThrown)
            _leftOut[slot] = !asked;
        _playerSplashesThrown.Clear();
    }

    /// <inheritdoc/>
    public Engine.Looks.LiquidSplashing Splashing => new(feel.Crown, feel.Drops, feel.Jets, feel.Cools);

    /// <inheritdoc/>
    public IReadOnlyList<Engine.Looks.LiquidSplash> Splashes =>
        [.. _splashes.Select(static splash => new Engine.Looks.LiquidSplash(splash.X, splash.At, splash.High, splash.Along, splash.Reach, splash.Down, splash.Spray, splash.Update))];

    /// <inheritdoc/>
    public double SplashesUntil => _until;

    /// <inheritdoc/>
    public IReadOnlyList<Engine.Looks.LiquidDrop> Drops =>
        [.. _plunges.SelectMany(plunge => plunge.Drops ??= DropsOf(plunge.Thrown)).Where(drop => drop.Lands >= _update - MostSkipped)];

    /// <inheritdoc/>
    public IReadOnlyList<Engine.Looks.LiquidBody> Bodies
    {
        get
        {
            var told = new List<Engine.Looks.LiquidBody>();
            foreach (Body body in _enemies.Values.Prepend(_player))
            {
                if (body.Now is { } now && body.Drawn is { } was)
                    told.Add(new Engine.Looks.LiquidBody(now.X, now.Reach, now.Under, now.Deep, was.X, was.Reach, was.Under));
            }

            return told;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<Engine.Looks.LiquidWayPoint> Way => way?.Told ?? [];

    /// <inheritdoc/>
    public double WayUntil => way?.Until ?? -1;

    /// <summary>How fast what is thrown up falls back, in pixels an update an update, as the shader has it (<c>FALL</c>).</summary>
    private const float Fall = 0.16f;

    /// <summary>How heavily what a splash throws up lands: a plunge's jet, the drop its top breaks off as, a drop two pixels across and one of a pixel.</summary>
    private const double JetWeight = 0.6, TopWeight = 0.25, BigWeight = 0.35, SmallWeight = 0.18;

    /// <summary>
    /// Where and when what <paramref name="splash"/> throws up lands back on the surface, worked out in the numbers the shader draws it by
    /// (<c>splash_at</c>, the same hash of the same numbers): each drop, and a plunge's jet and the drop its top breaks off as.
    /// </summary>
    private Engine.Looks.LiquidDrop[] DropsOf(in Splash splash)
    {
        float x = (float)splash.X, high = (float)splash.High, along = (float)splash.Along, reach = (float)splash.Reach;
        float began = splash.Update - 1, rise = 3 + high * 0.15f;
        var lands = new List<Engine.Looks.LiquidDrop>();
        if (feel.Jets && high >= 10)
        {
            float jetFrom = began + rise * 1.4f, jetFor = 6 + high * 0.2f, top = high * 0.45f + 2;
            lands.Add(new Engine.Looks.LiquidDrop(x, (long)MathF.Round(jetFrom + jetFor), JetWeight));
            float down = (0.6f + MathF.Sqrt(0.36f + 2 * Fall * top)) / Fall;
            lands.Add(new Engine.Looks.LiquidDrop(x, (long)MathF.Round(jetFrom + jetFor * 0.5f + down), TopWeight));
        }

        float seed = MathF.Floor((float)splash.At * 60 + 0.5f) + x * 7;
        int drops = (int)Math.Clamp(high * 0.6f * feel.Drops, 3, 16);
        for (int drop = 0; drop < drops; drop++)
        {
            float a = EffectNoise.HashOf(drop, seed), b = EffectNoise.HashOf(seed, drop + 31f);
            float side = drop % 2 == 0 ? -1 : 1;
            float up = MathF.Sqrt(2 * Fall * high) * (0.55f + 0.45f * a);
            float across = side * (0.25f + 1.1f * b) * (0.5f + high / 40) + along * (0.3f + 0.4f * a);
            float flight = 2 * up / Fall;
            lands.Add(new Engine.Looks.LiquidDrop(x + side * reach + across * flight, (long)MathF.Round(began + 2 + drop % 4 + flight), drop < 3 || feel.Cools ? BigWeight : SmallWeight));
        }

        return [.. lands];
    }
}
