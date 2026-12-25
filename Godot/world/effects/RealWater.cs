using Engine.Configuration;
using Engine.Content;
using Engine.Core;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The look of a room's water (the experiment of #3999, in place of its tiled pictures): what lies
/// behind the water seen through it by whole pixels of the game, bent by its moving and by the water the player stirs
/// as they swim, losing the colours the water has not more the deeper it lies, with two nets of light gathered by the
/// surface playing on it near the top, what lies above mirrored faintly just under the surface, and the bubbles they
/// leave along their way (<see cref="WaterBody"/>); and a surface that swells in slow waves, drawn as a fine bright
/// line with glints running along it. Over it stand the splashes the player and the enemies throw going through it,
/// each a crown, a jet and drops of the game's own pixels, or a little spray, and foam where they broke it (<see
/// cref="LiquidStir"/>), in place of the game's plain splash, and under it rise the bubbles of the player's breaths
/// (<see cref="BreathBubbles"/>), in place of the plain ones; with REDUCED MOTION the plain splash and bubbles show,
/// and the water below its surface holds still. It takes no light itself: it draws again all that lies behind it, the
/// player and what stands in front of them too, and a light on it would fall on all of that alike; a lamp's beam shows
/// in the water as it does in air (<see cref="AirLight"/>), at the depth it is thrown at, which the water shows
/// through. It is not darkened twice by the world's dark. It takes its colours from the water's own picture and draws
/// from the water's surface to the bottom of the display. The water itself (the liquid placed beside it with its own
/// number), its level and its rising and falling, stays the room's liquid's, which it draws in place of
/// (<c>draw_liquid</c>) and follows. Presentation alone: nothing of play reads it.
/// </summary>
/// <remarks>
/// It is one of the game's own looks (#5311), driven by the room's looks as a mod's is: drawn once for each frame shown, as
/// 3D EFFECTS has it, and by the look clock. A room places it by its liquid, and a mod's look takes its place by
/// <c>load_real_water</c>, or draws the liquid in its place by <c>draw_liquid</c>, calling <c>draw_base()</c> to have it drawn
/// too. Where it draws the liquid it draws its own splash in place of the game's as the player's feet cross the
/// surface, which a mod's look takes the place of alone by <c>draw_diving_splash</c>; and their breath's bubbles in
/// place of the game's, whatever draws the liquid, which one takes the place of by <c>draw_bubbles</c>.
/// </remarks>
public partial class RealWater : Node2D, IPlaced, Engine.Looks.IOnlyLook, Engine.Looks.IDrawnLook, Engine.Looks.ISteppedLook, Engine.Looks.IToldLook
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName DarkensUniform = "darkens";

    /// <summary>The uniform of how brightly light plays in the water, by how much of its light the world's dark leaves.</summary>
    private static readonly StringName DaylightUniform = "daylight";

    /// <summary>The uniform of the water's colour far below its surface.</summary>
    private static readonly StringName DeepUniform = "deep";

    /// <summary>The uniform of its colour at its surface.</summary>
    private static readonly StringName ShallowUniform = "shallow";

    /// <summary>The uniform of how far down the room its surface is, in pixels.</summary>
    private static readonly StringName SurfaceUniform = "surface";

    /// <summary>The uniform of whether it has a surface within the room, or fills the room to its top.</summary>
    private static readonly StringName SurfacedUniform = "surfaced";
    private static readonly StringName PlayerUniform = "player";

    /// <summary>The look's shader: what the screen shows behind the water, bent, tinted and lit by it, and its surface.</summary>
    private const string Code = """
        shader_type canvas_item;

        """ + Engine.Looks.LookPieces.Time + "\n" + Engine.Looks.LookPieces.Beneath + "\n" + EffectNoise.WholeNoiseCode + LiquidCode.Code + LiquidStir.Code + WaterBody.Code + """
        uniform float daylight = 1.0;
        // Where it lies in the room, and on the canvas, in the game's pixels: the canvas is what the screen is read by.
        varying vec2 world;
        varying vec2 canvas;
        void vertex() {
            world = VERTEX;
            canvas = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }
        float lattice(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }
        float surface_noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(lattice(i), lattice(i + vec2(1.0, 0.0)), u.x), mix(lattice(i + vec2(0.0, 1.0)), lattice(i + vec2(1.0, 1.0)), u.x), u.y);
        }
        // The surface swells in a few long, slow waves and a little ripple.
        float swell(float x) {
            return sin(x * 0.045 + game_time * 1.3) * 0.9 + sin(x * 0.11 - game_time * 1.9) * 0.4
                + (surface_noise(vec2(x * 0.09, game_time * 0.7)) - 0.5) * 0.7;
        }
        void fragment() {
            float below = surfaced > 0.5 ? world.y - surface - swell(world.x) : 1000.0;
            // The pixel of the game it lies in, by its middle, and how many whole rows of them it lies under the surface's row:
            // the water below its surface and what splashes throw up over it are drawn in the game's pixels.
            vec2 px = floor(world) + 0.5;
            float row = surfaced > 0.5 ? floor(world.y) - floor(surface + 0.5) - round(swell(px.x)) : 1000.0;
            if (below < 0.0) {
                // Above the surface only what a splash throws up shows.
                float thrown = splash_at(px, max(-row - 1.0, 0.0));
                if (thrown <= 0.0) {
                    discard;
                }
                COLOR = vec4(water_thrown(thrown, daylight), 1.0) * COLOR;
            } else {
                row = max(row, 0.0);
                // How far the screen's reading moves for a pixel of the game.
                vec2 per = vec2(dFdx(SCREEN_UV.x) / dFdx(canvas.x), dFdy(SCREEN_UV.y) / dFdy(canvas.y));
                // What lies behind, bent by the water's moving, less so right at the surface, and by the water the
                // player stirs.
                vec2 bend = liquid_bend(px, water_time(), row) + wake_bend(px);
                vec3 seen = water_body(px, row, bend, SCREEN_UV, canvas, per, daylight);
                // The surface itself: a fine bright line, as thin as the display draws, with glints running along it
                // where the ripples catch the light; how many of the room's pixels one of the display's spans, to measure on the
                // display.
                float pixel = max(abs(dFdy(world.y)), 0.0001);
                float line = 1.0 - smoothstep(0.0, pixel * 1.5, below);
                float glint = pow(max(0.0, sin(world.x * 0.55 + game_time * 2.6 + surface_noise(vec2(world.x * 0.2, game_time)) * 4.0)), 24.0);
                seen = mix(seen, mix(water_tint(row), vec3(1.0), 0.65) * max(daylight, 0.5), line * (0.45 + 0.55 * glint));
                seen = water_stirred(seen, px, row, daylight);
                // The world's dark is drawn over the water as over everything, but what it shows was darkened already:
                // its own modulate (the dark undone) keeps it from being darkened twice.
                COLOR = vec4(seen, 1.0) * COLOR;
            }
        }
        """;

    /// <summary>The look, compiled once for every water.</summary>
    private static readonly Shader Look = KeptShaders.Of(Code);

    /// <inheritdoc/>
    [Export]
    public Condition? PresentWhen { get; set; }

    /// <summary>The liquid it is the look of; null until it is ready.</summary>
    private Liquid? _water;

    /// <summary>The room it is in; null until it is ready.</summary>
    private Room? _room;

    /// <summary>What the water is drawn with; null until it is ready, and with no colours until it first draws its liquid.</summary>
    private ShaderMaterial? _look;

    /// <summary>What it gives in the liquid's place, and in the place of the game's splash of it and of the bubbles of
    /// the player's breath, each made once.</summary>
    private Engine.Looks.LookFunction? _drawsLiquid, _drawsSplash, _drawsBreath;

    /// <summary>The water being stirred: the splashes thrown up of it, and the player's way through it.</summary>
    private readonly LiquidStir _stir = new(LiquidStir.Water, new SwimTrail());

    /// <summary>A mod's look takes its place by <c>load_real_water</c>.</summary>
    public string LookName => "real_water";

    /// <inheritdoc/>
    public int Rank => Engine.Looks.ILook.GamesOwn;

    /// <summary>It is shown while the effects are drawn in depth (3D EFFECTS); with them off, the liquid draws itself
    /// by its own pictures.</summary>
    public bool IsShown => _room is { } room && room.Session.Light.Shows(Engine.World.Look.InDepth);

    /// <summary>
    /// It gives <c>draw_liquid</c>, drawing its water in the place of the liquid it is the look of; <c>draw_diving_splash</c>, its own
    /// splash in the place of the game's; and <c>draw_bubbles</c>, its own bubbles in the place of the game's of the
    /// player's breath.
    /// </summary>
    /// <param name="name">The function's name, as a mod's look would give it.</param>
    public Engine.Looks.LookFunction? Gives(string name) => name switch
    {
        "draw_liquid" => _drawsLiquid ??= Engine.Looks.LookFunction.Of(DrawLiquid, DrawsLiquid),
        "draw_diving_splash" => _drawsSplash ??= Engine.Looks.LookFunction.Of(DrawSplash, _ => DrawsSplash),
        "draw_bubbles" => _drawsBreath ??= Engine.Looks.LookFunction.Of(DrawBreath, _ => DrawsBreath),
        _ => null,
    };

    /// <summary>Whether REDUCED MOTION is on: it throws no splash of its own, and the game's shows.</summary>
    private bool IsSteady => _room is not null && ReducedMotion;

    /// <summary>What its settings are read from: the configuration of the game whose room it is in.</summary>
    private IConfiguration Configuration => (_room ?? throw new InvalidOperationException($"{Name} is not in a room.")).Session.Configuration;

    /// <summary>REDUCED MOTION: what shakes, flickers or slides for show alone holds steady or fades in its place. Off by default.</summary>
    [Configuration("Graphics:ReducedMotion")]
    private partial bool ReducedMotion { get; }

    /// <summary>Whether it draws the splashes of the water: where it drew the water in this frame, but with REDUCED MOTION.</summary>
    private bool DrawsSplash => _drewLiquid && !IsSteady;

    /// <summary>Whether it was asked to draw the game's splash, and has its own in its place, in the frame being settled.</summary>
    private bool _drewSplash;

    /// <summary>The game's splash as the player's feet cross the surface: its own is drawn in its place where it draws
    /// the water.</summary>
    private void DrawSplash(in Engine.Looks.LookCall call)
    {
        if (DrawsSplash)
            _drewSplash = true;
        else
            call.Base();
    }

    /// <summary>Whether it draws the bubbles of the player's breath: in the water it is the look of, whatever draws
    /// that, but with REDUCED MOTION.</summary>
    private bool DrawsBreath => _water is { LiesBelowRoom: false } water && _room is { } room && ReferenceEquals(room.Liquid, water) && !IsSteady;

    /// <summary>The bubbles of the player's breaths, in the room beside the water, which another look may draw; made
    /// with their first breath, and gone with the water.</summary>
    private BreathBubbles? _bubbles;

    /// <summary>The game's bubbles it has been asked to draw in this frame, and in the frame before: each is a breath
    /// of the player's the first time it is asked.</summary>
    private HashSet<Engine.Looks.IDrawnByLook> _breathsNow = [], _breathsBefore = [];

    /// <summary>The game's bubbles of the player's breath: the first time it is asked to draw them they are a breath,
    /// there, the way they face, whose bubbles are its own.</summary>
    private void DrawBreath(in Engine.Looks.LookCall call)
    {
        if (!DrawsBreath || call.Thing is not Engine.Actors.Effect breath || _room is not { } room)
        {
            call.Base();
            return;
        }

        if (_breathsNow.Add(breath) && !_breathsBefore.Contains(breath))
        {
            if (_bubbles is null)
                room.AddChild(_bubbles = new BreathBubbles());
            (double x, double y) = breath.ShownMiddle;
            _bubbles.Breathe(new Vector2((float)x, (float)y), room.Session.PlaySeconds, room.Player.Facing == Engine.Shared.Facing.Left);
        }
    }

    /// <summary>Shows the bubbles of the player's breaths where they have come to, in the water's colours.</summary>
    private void ShowBreaths(bool shown)
    {
        if (_bubbles is not { } bubbles || _water is not { } water || _room is not { } room)
            return;
        (Color shallow, Color deep) = ColoursOf(water, room);
        bubbles.Show(room.Session.PlaySeconds, shown && DrawsBreath, new BreathBubbles.InWater(FillsRoom(water, room) ? null : water.Surface.Whole, shallow, deep, Daylight(room)));
    }

    /// <summary>The bubbles beside it go with it.</summary>
    public override void _ExitTree()
    {
        _bubbles?.QueueFree();
        _bubbles = null;
    }

    /// <summary>The water's colours just under its surface and deep down, once worked out.</summary>
    private (Color Shallow, Color Deep)? _colours;

    /// <summary>The water's colours just under its surface and deep down: its picture's own, lightened and darkened.</summary>
    private (Color Shallow, Color Deep) ColoursOf(Liquid water, Room room)
    {
        if (_colours is { } known)
            return known;
        FrameTimeline body = water.Type.Body ?? throw new InvalidOperationException($"The water \"{water.Name}\" has no picture of its body to take its colours from.");
        Color own = OwnColour(room.Session.Content.DrawnWith(room.Terrain.Graphics).LoadTexture(body.Steps[0].Picture));
        (Color, Color) made = (own.Lightened(0.25f), own.Darkened(0.55f));
        _colours = made;
        return made;
    }

    /// <summary>How bright the water is lit, by how much of the light the world's dark leaves.</summary>
    private static float Daylight(Room room) => room.Session.Light.Left * 2.2f;

    /// <summary>
    /// An update of the look clock: the player and the enemies are watched going through the water, and the player
    /// along their way under it, whoever draws it, as a mod's look that does is told of it too; but with REDUCED MOTION
    /// none is.
    /// </summary>
    public void Step(Terrain terrain)
    {
        if (!IsSteady && _water is { LiesBelowRoom: false } water && _room is { } room)
            _stir.Watch(water, room);
        else
            _stir.Forget();
    }

    /// <summary>It is told as the player's feet cross the surface.</summary>
    public bool Listens => true;

    /// <summary>What it is told has happened: the player's feet crossing the surface of the water it is the look
    /// of.</summary>
    public void Tell(Engine.Looks.LookSignal signal)
    {
        if (_room is { } room && ReferenceEquals(room.Liquid, _water)
            && signal is { IsCue: false, Name: Engine.Looks.LookSignals.PlayerEnteredLiquid or Engine.Looks.LookSignals.PlayerLeftLiquid })
        {
            _stir.Crossed(signal.Name == Engine.Looks.LookSignals.PlayerEnteredLiquid, room.Session.PlaySeconds);
        }
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        // It is the look of the liquid placed beside it with its own number: "WaterLook2" of "Liquid2".
        string number = Name.ToString()["WaterLook".Length..];
        _water = GetParent().GetNode<Liquid>($"Liquid{number}");
        _room = GetParent() as Room;
        _look = new ShaderMaterial { Shader = Look };
        _stir.Begin(_look);
        ((Engine.Looks.SeenLiquid)_water.Seen).Stirred = _stir;
        Material = _look;
        ZIndex = RoomDepth.Liquid;
        ZAsRelative = false;
        LightMask = 0;
    }

    /// <summary>Whether it drew its liquid in the frame being settled.</summary>
    private bool _drewLiquid;

    /// <summary>A frame is about to be shown: it draws only where it is asked to draw its liquid, which is settled after.</summary>
    /// <param name="frame">The frame about to be shown, not used.</param>
    public void DrawLook(in Engine.Looks.LookFrame frame)
    {
        (_drewLiquid, _drewSplash) = (false, false);
        (_breathsNow, _breathsBefore) = (_breathsBefore, _breathsNow);
        _breathsNow.Clear();
    }

    /// <summary>It is shown where it drew its liquid this frame, its splashes with it, and hidden otherwise: written only as that changes.</summary>
    /// <param name="shown">Whether it is shown, no other look having its place.</param>
    public void SettleLook(bool shown)
    {
        bool drawn = shown && _drewLiquid;
        _stir.Settle(_drewSplash);
        if (!shown)
            _stir.Forget();
        if (drawn && _look is { } look)
            _stir.Hand(look, IsSteady, _room!.Session.PlaySeconds);
        ShowBreaths(shown);
        if (Visible != drawn)
            Visible = drawn;
    }

    /// <summary>Whether it draws <paramref name="thing"/>: the liquid it is the look of, once it is set up.</summary>
    /// <param name="thing">What is being drawn; null for nothing in particular.</param>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_water), nameof(_room), nameof(_look))]
    private bool DrawsLiquid(Engine.Looks.IDrawnByLook? thing) => _water is not null && _room is not null && _look is not null && ReferenceEquals(thing, _water);

    /// <summary>Draws its water in the place of the liquid it is the look of; any other liquid is drawn by the next one down.</summary>
    /// <param name="call">What is to be drawn, and the next one down to hand it to.</param>
    private void DrawLiquid(in Engine.Looks.LookCall call)
    {
        if (!DrawsLiquid(call.Thing))
        {
            call.Base();
            return;
        }

        (Liquid water, Room room, ShaderMaterial look) = (_water, _room, _look);
        _drewLiquid = true;
        look.SetShaderParameter(DarkensUniform, room.Session.Light.Shows(Engine.World.Look.Lighting) ? 1f : 0f);
        PixelRect body = room.Player.BodyRect;
        look.SetShaderParameter(PlayerUniform, new Vector4(body.Left, body.Top, body.Right, body.Bottom));

        // The liquid draws itself no more; its colours, once it is set up, are this one's.
        if (look.GetShaderParameter(ShallowUniform).VariantType == Variant.Type.Nil && water.Type.Body is not null)
        {
            (Color shallow, Color deep) = ColoursOf(water, room);
            look.SetShaderParameter(ShallowUniform, shallow);
            look.SetShaderParameter(DeepUniform, deep);
        }

        look.SetShaderParameter(SurfaceUniform, water.Surface.Whole);
        // A surface resting within the room's top row of tiles is water filling the room to its top: it
        // goes on up past it, with no surface anywhere, and all of the room lies as deep as can be. Its resting level
        // decides, not its tide: a tide lifting and dropping it across that row drew a surface, and lightened the water
        // below it, on every swell.
        look.SetShaderParameter(SurfacedUniform, FillsRoom(water, room) ? 0f : 1f);
        SelfModulate = room.Session.Light.Shining;
        look.SetShaderParameter(DaylightUniform, Daylight(room));
        QueueRedraw();
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_water is not { } water || _room is not { } room || water.LiesBelowRoom)
            return;
        // Across all the display shows, as the liquid is (Room.LiquidArea), from high enough above the surface for its splashes
        // down; from the top, where it fills the room.
        PixelRect shown = room.LiquidArea;
        var area = new Rect2(shown.Left, shown.Top, shown.Width, shown.Height);
        float top = FillsRoom(water, room) ? area.Position.Y : Math.Max(area.Position.Y, water.Surface.Whole - LiquidStir.SplashRoom);
        float bottom = area.End.Y;
        if (top < bottom && area.Size.X > 0)
            DrawRect(new Rect2(area.Position.X - Position.X, top - Position.Y, area.Size.X, bottom - top), Colors.White);
    }

    /// <summary>Whether <paramref name="water"/> fills <paramref name="room"/> to its top: its surface rests within the room's top row of tiles.</summary>
    /// <param name="water">The liquid, whose resting level is gone by and not its tide.</param>
    /// <param name="room">The room it is in.</param>
    private static bool FillsRoom(Liquid water, Room room) => water.Level.Whole <= room.Terrain.TileSize;

    /// <summary>A picture's own colour: the average of its opaque pixels, brightened to its brightest part.</summary>
    /// <param name="picture">The first picture of the water's body.</param>
    /// <returns>The colour; a plain blue where nothing of the picture is seen.</returns>
    private static Color OwnColour(Texture2D picture)
    {
        Texture2D own = picture is CanvasTexture { DiffuseTexture: { } diffuse } ? diffuse : picture;
        Image image = ContentLibrary.PixelsOf(own);
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        byte[] pixels = image.GetData();
        float red = 0, green = 0, blue = 0, count = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            float a = pixels[i + 3] / 255f;
            (red, green, blue, count) = (red + pixels[i] * a, green + pixels[i + 1] * a, blue + pixels[i + 2] * a, count + a);
        }

        if (count == 0)
            return new Color(0.3f, 0.5f, 0.9f);
        var colour = new Color(red / count / 255f, green / count / 255f, blue / count / 255f);
        float brightest = Math.Max(colour.R, Math.Max(colour.G, colour.B));
        return brightest > 0 ? new Color(colour.R / brightest, colour.G / brightest, colour.B / brightest) * 0.8f : colour;
    }
}
