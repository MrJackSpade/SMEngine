namespace Engine.World.Effects;

/// <summary>
/// How water is drawn below its surface (<see cref="RealWater"/>), worked out once a pixel of the game: what lies behind it seen through
/// it by whole pixels, so that it stays as sharp as the pixel art it shows, bent by the water's moving and by the water
/// the player stirs along their way, losing the colours the water has not more the deeper it lies, two nets of light
/// gathered by the surface playing on it near the top, and what lies above mirrored faintly just under the surface; the
/// foam where a splash broke it; and the bubbles they leave along their way (<see cref="SwimTrail"/>).
/// </summary>
internal static class WaterBody
{
    /// <summary>
    /// The shader code, the part <c>look:water_body</c> a mod's shader may take in (<see cref="LiquidParts"/>). It needs the picture beneath (<see cref="Engine.Looks.LookPieces.Beneath"/>), what the liquids share
    /// (<see cref="LiquidCode.Code"/>) and the splashes' (<see cref="LiquidStir.Code"/>) declared before it.
    /// </summary>
    internal const string Code = """
        // The water's colours just under its surface and deep down.
        uniform vec4 shallow : source_color;
        uniform vec4 deep : source_color;
        // 1 while what lies in the water darkens the deeper it lies (LIGHTING), 0 while that is switched off.
        uniform float darkens = 1.0;
        // The player's way through the water: for each point of it, where their middle was (x, y), when (by the look
        // clock), and how fast they went there, in the game's pixels an update (0 for none); and the time of play the
        // last of them is over by.
        uniform vec4 trail0;
        uniform vec4 trail1;
        uniform vec4 trail2;
        uniform vec4 trail3;
        uniform vec4 trail4;
        uniform vec4 trail5;
        uniform vec4 trail6;
        uniform vec4 trail7;
        uniform vec4 trail8;
        uniform vec4 trail9;
        uniform vec4 trail10;
        uniform vec4 trail11;
        uniform vec4 trail12;
        uniform vec4 trail13;
        uniform vec4 trail14;
        uniform vec4 trail15;
        uniform vec4 trail16;
        uniform vec4 trail17;
        uniform vec4 trail18;
        uniform vec4 trail19;
        uniform vec4 trail20;
        uniform vec4 trail21;
        uniform vec4 trail22;
        uniform vec4 trail23;
        uniform vec4 trail24;
        uniform vec4 trail25;
        uniform vec4 trail26;
        uniform vec4 trail27;
        uniform vec4 trail28;
        uniform vec4 trail29;
        uniform vec4 trail30;
        uniform vec4 trail31;
        uniform float trail_until = -1.0;
        // Light gathered by the rippling surface onto what lies below: a net of thin bright lines, wandering.
        float caustics(vec2 at, float time) {
            vec2 p = mod(at * 6.28318, 6.28318) - 250.0;
            vec2 i = p;
            float c = 1.0;
            for (int n = 0; n < 4; n++) {
                float t = time * (1.0 - 3.5 / float(n + 1));
                i = p + vec2(cos(t - i.x) + sin(t + i.y), sin(t - i.y) + cos(t + i.x));
                c += 1.0 / length(vec2(p.x / (sin(i.x + t) / 0.005), p.y / (cos(i.y + t) / 0.005)));
            }
            c = 1.17 - pow(c / 4.0, 1.4);
            return pow(abs(c), 8.0);
        }
        // How long, in updates, the water the player stirs keeps swirling, and the bubbles they leave keep rising.
        const float STIRRED = 54.0;
        const float BUBBLING = 110.0;
        // The water the player stirs as they go: behind them along their way, rings of it swirl out from each point
        // they passed, as hard as they went, bending what is seen through it, settling within a second. Not over their
        // own body.
        vec2 wake_bend(vec2 p) {
            vec2 off = vec2(0.0);
            if (steady > 0.5 || game_time > trail_until || (p.x >= player.x && p.x < player.z && p.y >= player.y && p.y < player.w)) {
                return off;
            }
            vec4 way[32] = vec4[32](trail0, trail1, trail2, trail3, trail4, trail5, trail6, trail7, trail8, trail9, trail10, trail11, trail12, trail13, trail14, trail15, trail16, trail17, trail18, trail19, trail20, trail21, trail22, trail23, trail24, trail25, trail26, trail27, trail28, trail29, trail30, trail31);
            for (int n = 0; n < 32; n++) {
                vec4 w = way[n];
                float u = (game_time - w.z) * 60.0;
                if (w.w <= 0.0 || u < 0.0 || u > STIRRED) {
                    continue;
                }
                vec2 d = p - w.xy;
                float far = length(d);
                float reach = 4.0 + u * 0.3;
                if (far < reach) {
                    float fade = (1.0 - u / STIRRED) * (1.0 - far / reach);
                    off += d / max(far, 0.5) * sin(far * 0.8 - u * 0.25) * min(w.w, 4.0) * 0.6 * fade;
                }
            }
            return off;
        }
        // The bubbles the player leaves along their way: one or two from each point they passed, more the faster they
        // went, each a pixel or two, wobbling as it rises, quicker as it goes, gone at the surface. How bright one is
        // at p.
        float bubbles_at(vec2 p) {
            float lit = 0.0;
            if (steady > 0.5 || game_time > trail_until) {
                return lit;
            }
            vec4 way[32] = vec4[32](trail0, trail1, trail2, trail3, trail4, trail5, trail6, trail7, trail8, trail9, trail10, trail11, trail12, trail13, trail14, trail15, trail16, trail17, trail18, trail19, trail20, trail21, trail22, trail23, trail24, trail25, trail26, trail27, trail28, trail29, trail30, trail31);
            for (int n = 0; n < 32; n++) {
                vec4 w = way[n];
                float u = (game_time - w.z) * 60.0;
                if (w.w <= 0.0 || u < 0.0 || u > BUBBLING || abs(p.x - w.x) > 8.0 || p.y > w.y + 2.0) {
                    continue;
                }
                for (int k = 0; k < 2; k++) {
                    float h = whole_hash(vec2(floor(w.z * 60.0 + 0.5) + float(k) * 17.0, w.x + w.y));
                    // Not from every point: more of them the faster the player went, so a slow swim leaves a loose few.
                    float some = whole_hash(vec2(w.y, floor(w.z * 60.0 + 0.5) + float(k) * 5.0));
                    if (some > (k == 0 ? 0.45 + w.w * 0.2 : w.w * 0.15)) {
                        continue;
                    }
                    float t = u - h * 8.0;
                    if (t < 0.0) {
                        continue;
                    }
                    vec2 b = floor(w.xy + vec2((some * 2.0 - 1.0) * 5.0 + sin(t * 0.15 + h * 6.28) * (1.0 + t * 0.02),
                        -(0.3 + 0.25 * h) * t - 0.003 * t * t));
                    if (surfaced > 0.5 && b.y < surface + 2.0) {
                        continue;
                    }
                    if (h > 0.55) {
                        if (p.x >= b.x && p.x < b.x + 2.0 && p.y >= b.y && p.y < b.y + 2.0) {
                            lit = max(lit, p.x == b.x + 0.5 && p.y == b.y + 0.5 ? 1.0 : 0.55);
                        }
                    } else if (p.x == b.x + 0.5 && p.y == b.y + 0.5) {
                        lit = max(lit, 0.9);
                    }
                }
            }
            return lit;
        }
        // The time the water moves by: held still with REDUCED MOTION.
        float water_time() {
            return steady > 0.5 ? 0.0 : game_time;
        }
        // The water's own colour so far below its surface: deeper down to a display's height, past which it is no darker.
        vec3 water_tint(float below) {
            return mix(shallow.rgb, deep.rgb, min(below, 240.0) / 240.0);
        }
        // The water at the pixel of the game px, below whole rows under its surface, what lies behind it read bent by bend: from
        // where the screen is read (screen_uv, on the canvas at canvas) by how far that moves for a pixel of the game (per); as
        // light as daylight.
        vec3 water_body(vec2 px, float below, vec2 bend, vec2 screen_uv, vec2 canvas_at, vec2 per, float daylight) {
            float time = water_time();
            vec3 behind = texture(look_beneath, pixel_read(screen_uv, canvas_at, per, bend)).rgb;
            // Water takes the colours it does not have out of the light through it, more the deeper it is, and scatters a
            // little of its own colour back. Darker the deeper it lies, down to a display's height below the surface, past
            // which it is no darker; at its deepest it takes about a third of the light.
            float soaked = min(below, 240.0);
            vec3 tint = water_tint(below);
            vec3 seen = behind * exp(-(vec3(1.0) - tint) * soaked * 0.0022 * darkens);
            seen += tint * daylight * 0.1 * (1.0 - exp(-soaked * 0.02)) * darkens;
            // Light gathered by the surface plays on what lies below it, fading with depth: two nets of it of unlike sizes laid
            // together, so their pattern does not come round again across a room.
            float play = (caustics(px / 150.0, time * 0.45) + caustics(px / 233.0 + 0.37, time * 0.37)) * 0.6;
            seen += mix(tint, vec3(1.0), 0.4) * play * 0.22 * daylight * exp(-below / 70.0);
            // Just under the surface, what lies above shows in it, mirrored, and soon gone.
            vec2 above = pixel_read(screen_uv, canvas_at, per, vec2(0.0, -2.0 * below) + bend * 0.5);
            seen = mix(seen, texture(look_beneath, above).rgb, 0.3 * exp(-below / 5.0));
            // Light caught just under the surface: a faint brighter band.
            return seen + mix(tint, vec3(1.0), 0.5) * 0.06 * max(daylight, 0.5) * exp(-below / 2.5);
        }
        // The water seen, with the foam where a splash went in and the bubbles the player left along their way laid
        // over it.
        vec3 water_stirred(vec3 seen, vec2 px, float below, float daylight) {
            vec3 tint = water_tint(below);
            seen = mix(seen, mix(tint, vec3(1.0), 0.5) * clamp(daylight, 0.6, 1.0), foam_at(px, below) * 0.6);
            return mix(seen, mix(tint, vec3(1.0), 0.75) * max(daylight, 0.6), bubbles_at(px) * 0.8);
        }
        // What a splash throws up over the water, as bright as thrown: the water's own colour, paler the brighter, only the
        // brightest near white.
        vec3 water_thrown(float thrown, float daylight) {
            return mix(shallow.rgb, vec3(1.0), 0.25 + 0.6 * thrown) * clamp(daylight, 0.6, 1.0);
        }

        """;
}
