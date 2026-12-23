namespace Engine.World.Effects;

/// <summary>
/// What the shaders of the game's liquids drawn in depth share (<see cref="WaterBody"/>, <see cref="HotLiquidLook"/>): where the surface
/// lies and whether it holds still, where the player's body is, and how what lies behind a liquid is read by whole
/// pixels of the game and bent by the liquid's moving.
/// </summary>
internal static class LiquidCode
{
    /// <summary>The shared shader code, the part <c>look:liquid</c> a mod's shader may take in (<see cref="LiquidParts"/>). It needs the whole-number noise (<see cref="EffectNoise.WholeNoiseCode"/>) declared before it.</summary>
    internal const string Code = """
        // How far down the room its surface lies, in whole pixels, and 1 where it lies within the room, below its top row; 0 where
        // it fills the room to its top.
        uniform float surface;
        uniform float surfaced = 1.0;
        // 1 with REDUCED MOTION: what moves of the liquid by itself holds still, and nothing thrown up or stirred is drawn.
        uniform float steady = 0.0;
        // The player's body, in the room's pixels (left, top, right, bottom).
        uniform vec4 player;
        // Where to read the screen for the point at, in the canvas's pixels, moved by of the game's pixels, per how far the screen's
        // reading moves for a pixel of the game: the middle of a whole pixel of the game, moved a whole number of them, so what is
        // drawn again stays as sharp as the pixel art it shows.
        vec2 pixel_read(vec2 screen_uv, vec2 at, vec2 per, vec2 by) {
            return screen_uv + (floor(at) + 0.5 + round(by) - at) * per;
        }
        // How far the liquid's moving bends where what lies behind it is read, in the game's pixels, for a point at in the room,
        // below pixels under its surface: some three and a half of them at the most, less so right at the surface.
        vec2 liquid_bend(vec2 at, float time, float below) {
            float t = time * 3.0;
            vec2 drift = vec2(whole_noise(at * 0.07 + vec2(t * 0.35, t * 0.2)),
                whole_noise(at * 0.07 + vec2(17.0 - t * 0.25, t * 0.4))) - 0.5;
            return drift * 3.5 * smoothstep(0.0, 4.0, below);
        }

        """;
}
