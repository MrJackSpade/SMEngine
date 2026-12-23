using Engine.Core;
using Engine.Looks;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// How lava and acid are drawn (<see cref="BoilingLiquid"/>), each worked out once a pixel of the game, what lies behind them read by
/// whole pixels, so that they stay as sharp as the pixel art they lie over.
/// <list type="bullet">
/// <item>Lava is thick molten rock, its own colour added over what lies behind it, so that what is under its surface
/// (the player wading in it) shows through, its top glowing in four dithered bands of heat that step round one after
/// another. Its surface lies nearly still, a whole pixel high at each column. Each stretch of it has one bubble at a
/// time living one life: it rises through the top of the melt, swells into a dome that may spill into the next stretch,
/// bursts, flinging droplets of a single pixel, and the stretch rests.</item>
/// <item>Acid is a thin, restless, caustic liquid of a fluorescent green: clear at its top and thickening to a dithered murk, what
/// lies in it turned green, bright things the less so, a sparse fizz streaming off their tops and pouring off the
/// player while it hurts them. Small bubbles rise fast all through it, each born in open liquid and rising until it
/// meets the room's rock or the surface; now and then a vent pours a stream off a floor of rock, and rarely a big
/// bubble burps up and bursts. A faint crest a pixel high and ragged scum lie on it, the air just over it shimmers, and
/// its bubbles pop, hiss and give off wisps of fume.</item>
/// </list>
/// Over both stands what the player and the enemies throw up going through them (<see cref="LiquidStir.Code"/>). The
/// surface itself lies as the room's liquid does, and nothing pushes it aside.
/// </summary>
public static class HotLiquidLook
{
    /// <summary>
    /// The shader code of lava and acid (<c>lava_at</c>, <c>acid_at</c>), the part <c>look:hot_liquid</c> a mod's shader may take in
    /// (<see cref="LiquidParts"/>). It needs the picture beneath (<see cref="LookPieces.Beneath"/>), what the liquids share (<see cref="LiquidCode.Code"/>), the
    /// splashes' (<see cref="LiquidStir.Code"/>) and where the room is solid (<see cref="LookPieces.Solid"/>) declared before it.
    /// </summary>
    internal const string Body = """
        // The colours of the liquid: the one most of its picture is, and its brightest.
        uniform vec4 body : source_color;
        uniform vec4 hot : source_color;
        // 1 on each update acid hurts the player: it fizzes off them.
        uniform float burning = 0.0;
        // A number from 0 to 1 for a number n, the same each time, its fraction counted too: hash takes whole numbers, and seeds a
        // fraction apart (a bubble's stretch plus which of its lives it is times 0.61) fell on one whole number and shared one fate.
        float hash1(float n) {
            return whole_hash(vec2(n, floor(fract(n) * 4096.0) + 7.0));
        }
        // The 4x4 ordered (Bayer) dither: a threshold from 0 to 15/16 for the game's pixel a, the same every frame, so what is
        // dithered is dithered over the room's own pixels, never the display's.
        float bayer2(vec2 a) {
            a = floor(a);
            return fract(a.x / 2.0 + a.y * a.y * 0.75);
        }
        float bayer4(vec2 a) {
            return bayer2(0.5 * a) * 0.25 + bayer2(a);
        }
        // Lava's bubbles: each stretch of the surface has one bubble at a time, living one life. It rises through the top of the
        // melt, swells into a dome where it meets the surface, bursts and throws its spatter, and then the stretch rests before the
        // next. So every dome is a bubble seen coming up, and no bubble just ends at the top.
        const float STRETCH = 12.0;
        // How far under the surface a bubble starts rising, in pixels; it is drawn only after the first 15% of its rise, from about
        // 25 pixels down.
        const float REACH = 30.0;
        // How long a burst's spatter flies, in seconds: long enough for the fastest drop to fall back in.
        const float FLY = 1.1;
        // Where a stretch's bubble is in its life, if it has one in this life: seconds into the life (into), how long it rises (up)
        // and swells (swell), and where along the surface it comes up (middle). Lava is thick, so the rise and swell are slow; the
        // timing is the stretch's own, and whether a life has a bubble and where it comes up is drawn once for the whole life, so a
        // bubble never comes or goes partway through.
        bool bubble_life(float lane, float time, out float into, out float up, out float swell, out float middle, out float which) {
            up = REACH / (4.5 + 7.0 * hash1(lane));
            swell = 2.0 + 2.5 * hash1(lane + 13.0);
            float life = up + swell + FLY + 3.0 * hash1(lane + 17.0);
            float lived = time / life + hash1(lane + 7.0);
            which = floor(lived);
            into = fract(lived) * life;
            middle = (lane + 0.25 + 0.5 * hash1(lane + 3.0 + which * 0.61)) * STRETCH;
            return hash1(lane + 21.0 + which * 1.37) < 0.6;
        }
        float bubble_radius(float lane) {
            return 1.0 + 1.4 * hash1(lane + 9.0);
        }
        // The dome's height over the surface at x: it breaches at the risen bubble's size, swells, holds a moment full, and bursts.
        float dome_of(float lane, float x, float time) {
            float into, up, swell, middle, which;
            if (!bubble_life(lane, time, into, up, swell, middle, which) || into < up || into >= up + swell) {
                return 0.0;
            }
            float size = max(2.0 + 3.5 * hash1(lane + 11.0), bubble_radius(lane));
            float r = mix(bubble_radius(lane), size, smoothstep(0.0, 0.94, (into - up) / swell));
            float across = x - middle;
            return sqrt(max(0.0, r * r - across * across));
        }
        // The highest of its own stretch's dome and the nearer neighbour's, as a dome near a stretch's end spills over into the next,
        // where cut at the stretch's end it stood with straight sides.
        float dome(float x, float time) {
            float lane = floor(x / STRETCH);
            float nearer = fract(x / STRETCH) < 0.5 ? -1.0 : 1.0;
            return max(dome_of(lane, x, time), dome_of(lane + nearer, x, time));
        }
        // Whether a droplet a dome flung as it burst lies at the point: each a single hard-edged pixel of the game, as drawn two
        // across, as a cross, it read as a sparkle, not a drop.
        float droplets(vec2 at, float level, float time) {
            float lit = 0.0;
            float lane0 = floor(at.x / STRETCH);
            // Three stretches each way: a drop flies up to about 29 pixels aside before it falls back in.
            for (int k = -3; k <= 3; k++) {
                float lane = lane0 + float(k);
                float into, up, swell, middle, which;
                if (!bubble_life(lane, time, into, up, swell, middle, which)) {
                    continue;
                }
                float flown = into - up - swell;
                if (flown < 0.0 || flown > FLY) {
                    continue;
                }
                for (int d = 0; d < 4; d++) {
                    // Each life throws its own spatter.
                    float seed = lane * 13.0 + which * 7.31 + float(d);
                    vec2 speed = vec2((hash1(seed) - 0.5) * 55.0, -(38.0 + 40.0 * hash1(seed + 5.0)));
                    vec2 drop = vec2(middle, level) + speed * flown + vec2(0.0, 0.5 * 150.0 * flown * flown);
                    if (drop.y < level + 1.0 && all(equal(floor(at), floor(drop)))) {
                        lit = 1.0;
                    }
                }
            }
            return lit;
        }
        // The bubbles rising through the top of the melt, bright and round, hard-edged in the game's pixels: its own stretch's and the
        // nearer neighbour's, as a bubble near a stretch's end reaches over into the next.
        float rising(vec2 at, float level, float time) {
            float lane0 = floor(at.x / STRETCH);
            float nearer = fract(at.x / STRETCH) < 0.5 ? -1.0 : 1.0;
            float lit = 0.0;
            for (int n = 0; n < 2; n++) {
                float lane = lane0 + (n == 0 ? 0.0 : nearer);
                float into, up, swell, middle, which;
                if (!bubble_life(lane, time, into, up, swell, middle, which) || into >= up) {
                    continue;
                }
                float rise = into / up;
                vec2 bubble = vec2(middle, level + REACH * (1.0 - rise));
                lit = max(lit, length(at - floor(bubble) - 0.5) <= bubble_radius(lane) && rise > 0.15 ? 1.0 : 0.0);
            }
            return lit;
        }
        // The room's rock about a point, as #5233's acid reads it: for the tile the point lies in (one at the room's edge for a point
        // past it), nought where the tile is solid; where it is open, the row over the nearest solid tile above it (x, one more than
        // that row, so a run open to the room's top is one) and the row of the nearest solid tile under it (y). Two open tiles of a
        // column with the same x and y lie in one open run, nothing solid between them. Worked out from where the room is solid, a
        // texel a tile, past whose edges is solid.
        vec2 rock_at(vec2 p) {
            ivec2 tiles = textureSize(look_solid, 0);
            ivec2 tile = clamp(ivec2(floor(p / look_tile_size)), ivec2(0), tiles - 1);
            if (solid_tile_at((vec2(tile) + 0.5) * look_tile_size)) {
                return vec2(0.0);
            }
            int above = tile.y - 1;
            while (!solid_tile_at((vec2(float(tile.x), float(above)) + 0.5) * look_tile_size)) {
                above--;
            }
            int below = tile.y + 1;
            while (!solid_tile_at((vec2(float(tile.x), float(below)) + 0.5) * look_tile_size)) {
                below++;
            }
            return vec2(float(above + 2), float(below));
        }
        // The row under the lowest open tile of the column at x (as rock_at finds its tile): how deep the column goes.
        float lowest_of(float x) {
            ivec2 tiles = textureSize(look_solid, 0);
            int column = clamp(int(floor(x / look_tile_size)), 0, tiles.x - 1);
            int lowest = tiles.y;
            while (lowest > 0 && solid_tile_at((vec2(float(column), float(lowest - 1)) + 0.5) * look_tile_size)) {
                lowest--;
            }
            return float(lowest);
        }
        // Whether p and from lie open in the same open run of a column: a bubble born at from that rises to p has met no rock on the
        // way.
        bool same_run(vec2 p, vec2 from) {
            vec2 a = rock_at(p);
            vec2 b = rock_at(from);
            return a.x > 0.5 && a.x == b.x && a.y == b.y;
        }
        // How deep the liquid in the column at x goes under the level, in pixels: to the floor under its lowest open tile.
        float column_deep(float x, float level) {
            return lowest_of(x) * look_tile_size - level;
        }
        // Acid's bubbles, as the pull request #5233 has them: thin and quick, and all through it however deep. In lanes four pixels
        // wide, each lane is a track its bubbles rise up, evenly apart at its own speed, some of the track's places holding a bubble
        // and most not. Each bubble is born at its own depth in its column, some just under the surface and some down at the pool's
        // floor, and rises until it meets the room's rock or the surface, where it pops; one born under a ledge gathers under it, and
        // none is born in rock. Most stay a single pixel; some grow as they near the top, to a block two across and then a hollow ring
        // four across (an "o", corners off).
        const float FIZZ_LANE = 4.0;
        // How far apart a track's places are, in pixels.
        const float FIZZ_APART = 70.0;
        // The bubble nearest the depth below in a lane, if one is there, in the open run of its column at the height y: its depth now
        // (depth, below the surface; under nought once it has popped), its column (x, wobbling) and whether it grows (big). It is born
        // somewhere down that run and rises no higher than the run's top.
        bool fizz_at(float lane, float below, float y, float level, float time, out float depth, out float x, out bool big) {
            float speed = 38.0 + 34.0 * hash1(lane + 31.0);
            // Along the track a bubble keeps its place: below plus how far the track has risen.
            float along = below + time * speed - FIZZ_APART * hash1(lane + 41.0);
            float n = floor(along / FIZZ_APART + 0.5);
            depth = below - (along - n * FIZZ_APART);
            float seed = lane * 1.7 + n * 0.37;
            float still = floor((lane + 0.2 + 0.6 * hash1(seed + 43.0)) * FIZZ_LANE);
            vec2 run = rock_at(vec2(still, y));
            float top = max((run.x - 1.0) * look_tile_size - level, 0.0);
            float born = top + 4.0 + max(run.y * look_tile_size - level - top - 6.0, 0.0) * pow(hash1(seed + 59.0), 1.3);
            float wobble = floor(sin(time * 9.0 + lane * 2.3 + depth * 0.2) * 1.2 + 0.5);
            x = still + wobble;
            big = hash1(seed + 47.0) < 0.3;
            // Under a ledge it stops at the ledge; open to the surface it goes on, past it, once popped.
            return hash1(seed + 53.0) < 0.55 && run.x > 0.5 && depth <= born && (top <= 0.0 || depth >= top - 1.0);
        }
        // A vent: now and then a lane pours a stream of single pixels up off a floor of rock (the pool's own or a ledge's top), a
        // bubble every six pixels for a second or so, the whole stream rising until it meets rock or the surface after it stops.
        // Whether one passes here.
        float vent(vec2 at, float below, float time) {
            const float VENT_LANE = 23.0;
            const float SPEED = 70.0;
            // How far along the track one pouring lies from the next, and how long a stream is.
            const float POURS = 520.0;
            const float STREAM = 84.0;
            float lane = floor(at.x / VENT_LANE);
            float level = floor(at.y) - below;
            float along = below + time * SPEED + POURS * hash1(lane + 73.0);
            float which = floor(along / POURS);
            float into = along - which * POURS;
            float seed = lane * 2.9 + which * 1.13;
            float x = floor((lane + 0.3 + 0.4 * hash1(seed + 83.0)) * VENT_LANE);
            float wobble = floor(sin(time * 11.0 + below * 0.3 + lane) * 0.9 + 0.5);
            // Where it pours from: the floor of whatever open run a depth somewhere in its column lies in.
            vec2 run = rock_at(vec2(x, level + 4.0 + max(column_deep(x, level) - 8.0, 0.0) * hash1(seed + 87.0)));
            float source = run.y * look_tile_size - 1.0 - level;
            bool on = hash1(seed + 79.0) < 0.18 && run.x > 0.5 && floor(at.x) == x + wobble && into < STREAM
                && below <= source && below >= 1.0 && fract(into / 6.0) < 1.0 / 6.0
                && same_run(vec2(x, floor(at.y)), vec2(x, level + source));
            return on ? 1.0 : 0.0;
        }
        // A burp: now and then, rarely, a lane sends up one big bubble from some way down, slower than the fizz, a ring that swells as
        // it rises and bursts at the surface in a spray. The burp in a lane now, if there is one: its depth (under nought once burst),
        // its column, the depth it was born at, and its size.
        const float BURP_LANE = 64.0;
        const float BURP_EVERY = 7.0;
        bool burp_at(float lane, float level, float time, out float depth, out float x, out float from, out float size) {
            float t = time + BURP_EVERY * hash1(lane + 97.0);
            float which = floor(t / BURP_EVERY);
            float seed = lane * 3.1 + which * 0.71;
            from = 30.0 + 90.0 * hash1(seed + 101.0);
            depth = from - (t - which * BURP_EVERY) * 24.0;
            x = floor((lane + 0.25 + 0.5 * hash1(seed + 103.0)) * BURP_LANE);
            size = 1.5 + 1.5 * (1.0 - clamp(depth / from, 0.0, 1.0));
            return hash1(seed + 107.0) < 0.4 && same_run(vec2(x, level + 1.0), vec2(x, level + from));
        }
        // How bright a bubble rising through acid is here, nought to one: a little dimmer far down, as seen through the murk,
        // brightening as it nears the top; a single pixel bubble leaves a fainter pixel under it, its trail. Its burps and vents too.
        float fizz(vec2 at, float below, float time) {
            float lane0 = floor(at.x / FIZZ_LANE);
            vec2 here = floor(at);
            float level = here.y - below;
            float lit = 0.0;
            for (int k = -1; k <= 1; k++) {
                float lane = lane0 + float(k);
                float depth, x;
                bool big;
                if (!fizz_at(lane, below, here.y, level, time, depth, x, big) || depth < 0.0) {
                    continue;
                }
                float shine = mix(0.8, 1.0, 1.0 - clamp(depth / 160.0, 0.0, 1.0));
                vec2 bubble = vec2(x, floor(level + 1.0 + depth));
                if (big && depth < 9.0) {
                    // A ring four across, corners off and middle hollow.
                    vec2 d = abs(here - bubble - 0.5);
                    if (all(lessThan(d, vec2(2.0))) && !all(lessThan(d, vec2(1.0))) && !all(greaterThan(d, vec2(1.0)))) {
                        lit = max(lit, shine);
                    }
                } else if (big && depth < 22.0) {
                    if (all(greaterThanEqual(here, bubble)) && all(lessThanEqual(here, bubble + 1.0))) {
                        lit = max(lit, shine);
                    }
                } else if (all(equal(here, bubble))) {
                    lit = max(lit, shine);
                } else if (all(equal(here, bubble + vec2(0.0, 1.0)))) {
                    lit = max(lit, shine * 0.35);
                }
            }
            float burp_lane = floor(at.x / BURP_LANE);
            for (int k = -1; k <= 1; k++) {
                float depth, x, from, size;
                if (burp_at(burp_lane + float(k), level, time, depth, x, from, size) && depth > size) {
                    float wobble = floor(sin(time * 4.0 + burp_lane + float(k)) * 1.2 + 0.5);
                    float d = length(here + 0.5 - vec2(x + wobble + 0.5, level + depth));
                    if (d <= size + 0.5 && d > size - 0.5) {
                        lit = max(lit, 0.9);
                    }
                }
            }
            return max(lit, vent(at, below, time));
        }
        // A bubble's pop over the surface, for a tenth of a second: a pixel spat up two or three pixels, a big bubble's two, aside; and
        // one pop in three hisses, spitting a pixel each way along the surface. Only a bubble that met no rock on its way up pops. A
        // burp's burst too. Whether one is here.
        float pop(vec2 at, float level, float time) {
            float lane0 = floor(at.x / FIZZ_LANE);
            vec2 here = floor(at);
            for (int k = -2; k <= 2; k++) {
                float lane = lane0 + float(k);
                float speed = 38.0 + 34.0 * hash1(lane + 31.0);
                // The bubble that last reached the surface: the one nearest a tenth of a second's rise above it.
                float depth, x;
                bool big;
                if (!fizz_at(lane, -0.06 * speed, level + 1.0, level, time, depth, x, big)) {
                    continue;
                }
                float popped = -depth / speed;
                if (popped < 0.0 || popped > 0.12) {
                    continue;
                }
                float up = level - 1.0 - floor(popped * 25.0);
                bool hisses = hash1(lane + 89.0 + floor(time * 2.0)) < 0.33;
                float aside = floor(popped * 40.0) + 1.0;
                if (hisses ? here.y == level - 1.0 && abs(here.x - x) == aside
                        : big ? here.y == up && (here.x == x - 1.0 || here.x == x + 2.0) : here == vec2(x, up)) {
                    return 1.0;
                }
            }
            // A burp's burst: four pixels flung up and out, falling back, for a quarter second.
            float burp_lane = floor(at.x / BURP_LANE);
            for (int k = -1; k <= 1; k++) {
                float depth, x, from, size;
                if (!burp_at(burp_lane + float(k), level, time, depth, x, from, size)) {
                    continue;
                }
                float since = -depth / 24.0;
                if (since < 0.0 || since > 0.25) {
                    continue;
                }
                for (int i = 0; i < 4; i++) {
                    float out_x = x + floor((float(i) - 1.5) * (2.0 + since * 36.0));
                    float out_y = level - 1.0 - floor(since * 60.0 * (1.0 - since * 3.0) * (i == 1 || i == 2 ? 1.0 : 0.6));
                    if (here == vec2(out_x, out_y)) {
                        return 1.0;
                    }
                }
            }
            return 0.0;
        }
        // A wisp of vapour, born over x at the height y, age from nought to one through its life, each its own by its
        // seed: a curl of single pixels, some two high and some five, curling tight or loose, some starting
        // thicker than others. It leaves the surface quick and slows as it rises twelve to twenty-eight pixels; the room's air carries
        // every wisp the same way at once, a slow drift easing left and right; and it loosens as it goes, its pixels drawing apart and
        // the odd one gone, before it fades in flat steps. How thick it is at here.
        float wisp(vec2 here, float x, float y, float age, float seed, float wide, float time) {
            if (age < 0.0 || age > 1.0) {
                return 0.0;
            }
            float h1 = hash1(seed + 131.0);
            float h2 = hash1(seed + 137.0);
            float h3 = hash1(seed + 139.0);
            float risen = 1.0 - (1.0 - age) * (1.0 - age);
            float drift = sin(time * 0.31 + 1.7) * 4.0 + sin(time * 0.13) * 2.0;
            float rise = 12.0 + 16.0 * h1;
            float lean = floor((h2 - 0.5) * 3.0);
            float tall = 2.0 + floor(4.0 * h3);
            float wind = 0.8 + 1.4 * h2;
            x += floor((drift + lean) * risen + sin(age * (3.0 + 3.0 * h3) + seed) * (1.0 + h1) + 0.5);
            y -= floor(risen * rise);
            float apart = 1.0 + floor(age * 2.2);
            float loose = 1.3 * (1.0 + age * 1.5);
            float high = min(tall, age < 0.2 ? 2.0 : age < 0.7 ? tall : tall - 1.0);
            float start = 0.34 + 0.2 * h3;
            float thick = age < 0.45 ? start : age < 0.75 ? start * 0.66 : start * 0.36;
            for (int i = 0; i < 5; i++) {
                if (float(i) >= high) {
                    break;
                }
                if (hash1(seed * 1.9 + float(i) * 0.43 + 143.0) < age - 0.45) {
                    continue;
                }
                float curl = floor(sin(float(i) * wind + age * 6.0 + seed) * loose + 0.5);
                if (here.y == y - float(i) * apart && here.x >= x + curl && here.x < x + curl + wide) {
                    return thick;
                }
            }
            return 0.0;
        }
        // Acid's fumes: some of its bubbles' pops (two big ones in five, a small one in twenty) give off a wisp where it broke, and
        // every burp's burst a wisp two pixels across. How thick they are here, nought where none is. Measured from its level at rest
        // (rest), so the wisps do not jump with the wave.
        const float WISP_LIFE = 1.6;
        float fumes(vec2 at, float rest, float time) {
            vec2 here = floor(at);
            float lane0 = floor(at.x / FIZZ_LANE);
            float thick = 0.0;
            // Wide enough to take in a wisp carried a dozen pixels from where it was born.
            for (int k = -4; k <= 4; k++) {
                float lane = lane0 + float(k);
                float speed = 38.0 + 34.0 * hash1(lane + 31.0);
                // The bubble that broke the surface nearest half its longest wisp's life ago.
                float depth, x;
                bool big;
                if (!fizz_at(lane, -0.56 * WISP_LIFE * speed, rest + 1.0, rest, time, depth, x, big)) {
                    continue;
                }
                float popped = -depth / speed;
                float which = lane * 1.3 + floor(time - popped) * 0.7;
                if (hash1(which + 121.0) < (big ? 0.4 : 0.05)) {
                    // Each lasts its own while, two thirds to over one of a wisp's life.
                    float life = WISP_LIFE * (0.65 + 0.5 * hash1(which + 127.0));
                    thick = max(thick, wisp(here, x, rest - 3.0, popped / life, which, 1.0, time));
                }
            }
            float burp_lane = floor(at.x / BURP_LANE);
            for (int k = -1; k <= 1; k++) {
                float depth, x, from, size;
                if (burp_at(burp_lane + float(k), rest, time, depth, x, from, size)) {
                    thick = max(thick, wisp(here, x, rest - 4.0, -depth / 24.0 / (WISP_LIFE * 1.3), burp_lane + float(k), 2.0, time));
                }
            }
            return thick;
        }
        // How far the air just over acid wavers, in whole pixels across: a pixel at most, in slow bands rising off it, only its lowest
        // eight pixels.
        float acid_shimmer(vec2 at, float over, float time) {
            if (over > 8.0) {
                return 0.0;
            }
            float n = whole_noise(vec2(at.x * 0.04, at.y * 0.25 + time * 2.0)) - 0.5;
            return round(n * 2.4 * (1.0 - over / 9.0));
        }
        // How bright what lies behind is, for finding a bright thing's edge.
        float bright_of(vec3 c) {
            return dot(c, vec3(0.3, 0.55, 0.15));
        }
        // Lava at a point of the room (place), read from the screen at screen_uv, on the canvas at canvas_at, which moves by per for a
        // pixel of the game; its surface standing raised whole pixels over where it lies there. Clear where nothing of it is.
        vec4 lava_at(vec2 place, vec2 screen_uv, vec2 canvas_at, vec2 per, float raised) {
            float time = game_time;
            vec3 seen;
            // Worked out once a pixel of the game, at its middle, so the melt is drawn in the room's own pixels.
            vec2 at = floor(place) + 0.5;
            // A nearly still surface, a whole pixel high at each column: lava is thick, and only stirs in a small, slow
            // swell; its bubbles break it.
            float swell = floor(sin(at.x * 0.05 + time * 0.8) * 0.6 + sin(at.x * 0.13 - time * 1.1) * 0.35 + 0.5);
            float level = surfaced > 0.5 ? floor(surface) + swell - raised : -100000.0;
            float top = level - floor(dome(at.x, time) + 0.5);
            float below = floor(place.y) - top;
            if (below < 0.0) {
                float drop = droplets(at, level, time);
                // What the player throws up going in or out: a low heavy crown and a few big blobs, glowing as they
                // leave it and darkening to a crust as they fall back.
                float thrown = surfaced > 0.5 ? splash_at(at, level - floor(place.y) - 1.0) : 0.0;
                if (drop <= 0.0 && thrown <= 0.0) {
                    return vec4(0.0);
                }
                seen = drop > 0.0 ? vec3(1.0, 0.68, 0.25) : mix(vec3(0.3, 0.06, 0.03), vec3(1.0, 0.74, 0.3), thrown);
            } else {
                // The melt: its own colour, added over what lies behind it, so what is under its surface shows through it
                // (the player wading in it); at eight tenths, so over bright rock it reads a deep red-orange and the
                // player under it keeps their colours; bent by the liquid's moving as water bends it, less so right at
                // the surface.
                vec2 bend = liquid_bend(at, time, below);
                vec3 molten = texture(look_beneath, pixel_read(screen_uv, canvas_at, per, bend)).rgb + body.rgb * 0.8;
                // Its top glows hottest, in four bands down to the plain melt some sixteen pixels under, dithered between
                // them over the game's pixels; the bands' heat stepping round slowly, every eight updates. The step
                // moves only the glowing top: added deeper down, the dither
                // lit a pixel in sixteen all through the melt, a grid flickering with the cycle.
                float cycle = steady > 0.5 ? 1.0 : float(int(floor(time * 7.5)) % 4);
                float heat = below < 16.0 ? 1.0 - below / 16.0 + (cycle == 2.0 ? 0.08 : cycle == 0.0 ? -0.04 : 0.02) : 0.0;
                float band = floor(clamp(heat, 0.0, 1.0) * 4.0 + bayer4(at)) / 4.0;
                molten = mix(molten, mix(hot.rgb, vec3(1.0, 0.75, 0.32), 0.5), band * 0.55);
                // Bubbles rising through the top of it, hot and bright.
                molten = mix(molten, vec3(1.0, 0.8, 0.35), rising(at, level, time) * 0.8);
                // A dome is the hottest of all, thin-skinned and bright.
                float domed = level - top >= 2.0 && below < 3.0 ? 1.0 : 0.0;
                molten = mix(molten, vec3(1.0, 0.72, 0.3), domed * 0.75);
                // The surface itself: a hot seam a pixel of the game deep.
                molten = mix(molten, vec3(1.0, 0.75, 0.32), below < 1.0 ? 0.7 : 0.0);
                // Where the player broke it, its skin glows, torn open, and closes over.
                molten = mix(molten, vec3(1.0, 0.82, 0.42), foam_at(at, below) * 0.6);
                seen = molten;
            }
            return vec4(seen, 1.0);
        }
        // Acid there, as lava_at has lava; its fumes are see-through.
        vec4 acid_at(vec2 place, vec2 screen_uv, vec2 canvas_at, vec2 per, float raised) {
            float time = game_time;
            vec3 seen;
            float alpha = 1.0;
            // Acid, drawn once a pixel of the game as lava is: its own colours drawn toward a sulphur yellow, where
            // they are added on bright.
            vec2 at = floor(place) + 0.5;
            vec3 sharp = mix(hot.rgb, vec3(1.0, 0.88, 0.18), 0.65);
            vec3 white = vec3(1.0, 0.97, 0.7);
            // A sickly green it turns on one step of its colours' cycle, and that its depths are.
            vec3 sick = vec3(0.62, 0.78, 0.16);
            // Its colours step round every four updates, twice lava's pace; held still with REDUCED MOTION.
            float cycle = steady > 0.5 ? 1.0 : float(int(floor(time * 15.0)) % 4);
            vec3 glow = cycle == 3.0 ? mix(sharp, sick, 0.45) : sharp;
            // Thin and restless: a small quick wave, a whole pixel high at each column. With REDUCED MOTION its surface, the air
            // over it and what is seen through it hold still; its pops and fumes rise on.
            float swell = steady > 0.5 ? 0.0 : time;
            float wave = floor(sin(at.x * 0.16 + swell * 3.1) * 0.8 + sin(at.x * 0.05 - swell * 1.7) * 0.7 + 0.5);
            float level = surfaced > 0.5 ? floor(surface) + wave - raised : -100000.0;
            float below = floor(place.y) - level;
            if (below < 0.0) {
                // Over it: its bubbles' pops, the fumes off it, and the air wavering just over it, what lies behind read a
                // pixel aside. The player and what stands over it are drawn after it, and do not waver.
                float over = -below;
                float fume = fumes(at, floor(surface), time);
                float thrown = surfaced > 0.5 ? splash_at(at, -below - 1.0) : 0.0;
                if (thrown > 0.0) {
                    // What the player throws up going in or out, in its glow.
                    seen = mix(glow, white, thrown * 0.6);
                } else if (pop(at, level, time) > 0.0) {
                    seen = mix(sharp, white, 0.5);
                } else if (over <= 14.0) {
                    seen = texture(look_beneath, pixel_read(screen_uv, canvas_at, per, vec2(acid_shimmer(at, over, swell), 0.0))).rgb;
                    seen = mix(seen, mix(mix(sharp, sick, 0.4), white, 0.2), fume);
                } else if (fume > 0.0) {
                    seen = mix(mix(sharp, sick, 0.4), white, 0.2);
                    alpha = fume;
                } else {
                    return vec4(0.0);
                }
            } else {
                // What lies behind, seen through it, wavering a little and quickly.
                vec2 bend = liquid_bend(at, swell * 1.6, below) * 0.6;
                vec3 behind = texture(look_beneath, pixel_read(screen_uv, canvas_at, per, bend)).rgb;
                // Clear for its top eight pixels, so the player wading in it reads, and thickening below in dithered
                // steps to a murk half hiding what lies some ninety pixels down: a pool, not a tint, and the player
                // still seen at its bottom.
                float murk = floor(clamp((below - 8.0) / 80.0, 0.0, 1.0) * 4.0 + bayer4(at)) / 4.0;
                // Seen through it, turned a fluorescent green as through something caustic, the more so deeper: the green
                // comes of multiplying what lies behind, little laid flat over it. A bright thing in it (the player, an
                // enemy) is turned the less, so they keep their colours deep down.
                float kept = smoothstep(0.25, 0.6, bright_of(behind));
                float turn = murk * (1.0 - 0.8 * kept);
                seen = behind * mix(vec3(0.82, 1.08, 0.55), vec3(0.66, 1.02, 0.4), turn) + mix(sharp, sick, 0.65) * 0.1;
                seen = mix(seen, sick * 0.6, turn * 0.25);
                // What it eats: off the top of a bright thing in it, a sparse fizz of single pixels streams up a pixel at a
                // time, up to seven pixels before it fades, each column on its own beat. Off the player while it hurts
                // them, it pours: twice as far, in most columns, and quicker.
                if (below > 2.0) {
                    bool eating = burning > 0.5 && at.x >= player.x - 1.0 && at.x <= player.z + 1.0 && at.y >= player.y - 14.0
                        && at.y <= player.w;
                    float reach = eating ? 14.0 : 7.0;
                    float beat = time * (eating ? 4.0 : 2.5) + hash1(at.x * 1.3);
                    float r = 1.0 + floor(fract(beat) * reach);
                    float on = bright_of(texture(look_beneath, pixel_read(screen_uv, canvas_at, per, bend + vec2(0.0, r))).rgb);
                    float off = bright_of(texture(look_beneath, pixel_read(screen_uv, canvas_at, per, bend + vec2(0.0, r - 1.0))).rgb);
                    bool edge = eating ? on - off > 0.15 : on > 0.5 && off < 0.22 && on - off > 0.35;
                    if (edge && hash1(at.x * 0.7 + floor(beat) * 3.3) < (eating ? 0.7 : 0.25)) {
                        seen = mix(seen, mix(glow, white, 0.4), 0.85 * (1.0 - r / (reach + 2.0)));
                    }
                }
                // Its bubbles rising through it, its vents and its burps.
                seen = mix(seen, mix(glow, white, 0.5), fizz(at, below, time) * 0.85);
                // Where the player broke it, it hisses: a froth of bright pixels on its top, thinning out.
                seen = mix(seen, mix(glow, white, 0.6), foam_at(at, below) * 0.8);
                // Its top: a faint crest a pixel high in its own glow, and nothing under it, neither band nor fade.
                seen = mix(seen, glow, below < 1.0 ? 0.35 : 0.0);
                // A scum floats on it: ragged patches of a sickly skin, up to three pixels thick, drifting along it, gaps
                // between them; too thin to hide what is in it.
                float scum = floor(clamp((whole_noise(vec2(at.x * 0.07 - time * 0.5, 3.0)) - 0.42) * 9.0, 0.0, 3.0));
                if (below < scum) {
                    seen = mix(seen, mix(sick, sharp, 0.35) * (below < 1.0 ? 1.0 : 0.82), 0.75);
                }
            }
            return vec4(seen, alpha);
        }

        """;

    /// <summary>The shader's text.</summary>
    private const string Code = """
        shader_type canvas_item;
        // It draws again what lies behind it, which was lit already, and shines of itself: neither the room's lights nor its
        // dark fall on it.
        render_mode unshaded;

        """ + LookPieces.Time + "\n" + LookPieces.Beneath + "\n" + LookPieces.TileSize + """

        // Where the room is solid (LookSolid), a texel a tile, past the room's edges solid.
        uniform sampler2D look_solid : filter_nearest, repeat_disable;
        bool solid_tile_at(vec2 at) {
            ivec2 tiles = textureSize(look_solid, 0);
            ivec2 tile = ivec2(floor(at / look_tile_size));
            if (tile.x < 0 || tile.y < 0 || tile.x >= tiles.x || tile.y >= tiles.y) {
                return true;
            }
            return texelFetch(look_solid, tile, 0).r > 0.5;
        }

        """ + EffectNoise.WholeNoiseCode + LiquidCode.Code + LiquidStir.Code + Body + """
        // Whether it is lava, or acid.
        uniform bool lava = true;
        // Where it lies in the room, and on the canvas, in the game's pixels: the canvas is what the screen is read by.
        varying vec2 world;
        varying vec2 canvas;
        void vertex() {
            world = VERTEX;
            canvas = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }
        void fragment() {
            // How far the screen's reading moves for a pixel of the game.
            vec2 per = vec2(dFdx(SCREEN_UV.x) / dFdx(canvas.x), dFdy(SCREEN_UV.y) / dFdy(canvas.y));
            // Its surface lies as the room's liquid does.
            vec4 drawn;
            if (lava) {
                drawn = lava_at(world, SCREEN_UV, canvas, per, 0.0);
            } else {
                drawn = acid_at(world, SCREEN_UV, canvas, per, 0.0);
            }
            if (drawn.a <= 0.0) {
                discard;
            }
            COLOR = drawn;
        }
        """;

    /// <summary>The look, compiled once for every hot liquid.</summary>
    public static readonly Shader Look = KeptShaders.Of(Code);
}
