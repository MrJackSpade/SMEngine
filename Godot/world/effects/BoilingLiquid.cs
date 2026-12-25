using Engine.Actors.Components;
using Engine.Configuration;
using Engine.Content;
using Engine.Core;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The look of a room's lava or acid (the experiment of #3999, in place of its tiled pictures), a hot
/// liquid that boils, in the colours of its own pictures (<see cref="Liquid"/>, which it draws in place of and follows: the liquid,
/// its level and its moving stay the room's).
/// <list type="bullet">
/// <item>Lava is thick molten rock: its own colour added over what lies behind it, so what is under its surface (the
/// player wading in it) shows through, its top glowing in dithered bands of heat. Its surface lies
/// nearly still, too thick to wave, stirring only in a small, slow swell: its bubbles break it, each rising bright through its top, swelling
/// into a dome and bursting, flinging glowing droplets up that arc and fall back.</item>
/// <item>Acid is a thin, restless, caustic liquid: what lies behind it seen through it, clear at its top and thickening to a dithered
/// green murk, small bubbles rising fast through it until they meet the room's rock or the surface, where they pop, hiss and give off
/// wisps of fume, and a fizz pouring off the player while it hurts them.</item>
/// </list>
/// Both are drawn on the game's own pixels (<see cref="HotLiquidLook"/>), and over them stand the splashes the player
/// and the enemies throw going through them (<see cref="LiquidStir"/>), in place of the game's plain spray. With
/// REDUCED MOTION their colours hold still, and acid's surface, and the plain spray shows.
/// Both shine of themselves whatever the world's dark, and give off light from the surface: lamps just over it, spread
/// along each stretch of it open to the air (each pool its own, one at the least), each casting the terrain's shadows
/// as every light does, so the rock about it is lit on the faces turned to it, along their edges, and the player with
/// it, and shown in the room's air: lava's in its brightest colour, and acid's in its own turned halfway toward a
/// sickly green. With effects in depth switched off (<see cref="Engine.World.Look.InDepth"/>) the liquid shows its own
/// pictures, and only the lights stand over it. Presentation alone: nothing of play reads it.
/// </summary>
/// <remarks>
/// It is one of the game's own looks (#5311), driven by the room's looks as a mod's is: drawn once for each frame shown, by
/// the look clock. A room places it by its liquid, and a mod's look takes its place by <c>load_boiling_liquid</c>, or draws
/// the liquid in its place by <c>draw_liquid</c>, calling <c>draw_base()</c> to have it drawn too. Where it draws the liquid it draws its own splash in place of the
/// game's spray as the player's feet cross the surface, which a mod's look takes the place of alone by
/// <c>draw_lava_spray</c>. Its lamps are made through the room's looks the first frame they would shine, and kept
/// settled as the looks are shown (<see cref="Room.HoldLook"/>): a mod's look takes the place of the lamps alone by
/// <c>load_liquid_lamps</c>, handed the liquid as a look sees it, and the game's lamps are then not made while it is
/// shown, and are made should it stop being shown; a look that calls <c>draw_base()</c> has them made. With no look
/// giving it they are made as before.
/// </remarks>
public partial class BoilingLiquid : Node2D, IPlaced, Engine.Looks.IOnlyLook, Engine.Looks.IDrawnLook, Engine.Looks.ISteppedLook, Engine.Looks.IToldLook
{
    /// <summary>
    /// Its looks' uniforms, each named once: a name given as text is made a new name each time it is set, an
    /// object the collector must finalize.
    /// </summary>
    private static readonly StringName BodyUniform = "body";

    /// <summary>The uniform of the liquid's brightest colour.</summary>
    private static readonly StringName HotUniform = "hot";

    /// <summary>The uniform of whether it is lava, or acid.</summary>
    private static readonly StringName LavaUniform = "lava";

    /// <summary>The uniform of how far down the room its surface is, in pixels.</summary>
    private static readonly StringName SurfaceUniform = "surface";

    /// <summary>The uniform of whether it has a surface to show: with none it fills all it is drawn over.</summary>
    private static readonly StringName SurfacedUniform = "surfaced";
    private static readonly StringName PlayerUniform = "player";
    private static readonly StringName BurningUniform = "burning";

    /// <summary>How far apart the lamps along its surface stand, in the room's pixels: about half how far each reaches, so their light meets, and few enough that a long lake of lava does not cast a dozen lamps' shadows every frame.</summary>
    private const int LampsApart = 128;

    /// <summary>How far each lamp's light reaches, as a share of its picture: some two hundred pixels about it.</summary>
    private const float LampReach = 1.7f;

    /// <summary>How high over the surface its lamps stand, in pixels: over it, so the rock at its banks casts their shadows.</summary>
    private const int LampsOver = 5;

    /// <summary>The liquid whose look it is.</summary>
    [Export]
    public NodePath Liquid { get; set; } = "";

    /// <inheritdoc/>
    [Export]
    public Condition? PresentWhen { get; set; }

    /// <summary>The liquid it is the look of; null until it is ready.</summary>
    private Liquid? _liquid;

    /// <summary>The room it is in; null until it is ready.</summary>
    private Room? _room;

    /// <summary>What the liquid is drawn with; null until it is ready, and with no colours until a frame is first drawn.</summary>
    private ShaderMaterial? _look;

    /// <summary>Whether the liquid is lava, or acid; known once its colours are taken.</summary>
    private bool _isLava;

    /// <summary>The lamps along its surface, standing where the room's own pixels put them, so they do not slide with the view.</summary>
    private readonly List<PointLight2D> _lamps = [];

    /// <summary>Where along the surface its lamps stand, worked out for the surface's height (<see cref="_placedFor"/>).</summary>
    private List<(float X, bool Shadows)> _lampsAt = [];

    /// <summary>
    /// The narrowest stretch of open surface whose lamp casts the rock's shadows, in pixels. Every lamp casting shadows
    /// is drawn again for each occluder about it; over lava broken into many short stretches (one such
    /// room's, thirty lamps on screen) the frame took a twentieth of a second. A lamp over a narrower stretch lights
    /// all about it evenly.
    /// </summary>
    private const int NarrowestShadowed = 48;

    /// <summary>The narrowest gap between platforms, or stretch of open surface, that has a lamp, in pixels.</summary>
    private const int NarrowestGap = 4;

    /// <summary>
    /// The resting level its lamps were placed for, its tide left out; none yet. Placed again at every height of its
    /// surface, the tide rising and falling across a floor of pillars it lies just under opened and shut the gaps the
    /// lamps stand over, and its lamps, and the light on the pillars, went on and off with every swell.
    /// </summary>
    private int? _placedFor;

    /// <summary>The colour of its light: its brightest colour, acid's turned halfway toward <see cref="AcidGreen"/>.</summary>
    private Color _lightColour;

    /// <summary>The sickly green acid's light is turned toward.</summary>
    private static readonly Color AcidGreen = new(0.62f, 0.78f, 0.16f);

    /// <summary>How strong a lamp over lava is, and one over acid.</summary>
    private const float LavaLamp = 0.62f, AcidLamp = 0.5f;

    /// <summary>The name a look takes the place of its lamps by, after <c>load_</c>.</summary>
    public const string LampsLookName = "liquid_lamps";

    /// <summary>Whether its lamps have been made through the room's looks: asked once, the first frame they would shine, and kept settled by them from then.</summary>
    private bool _lampsLoaded;

    /// <summary>Whether its lamps are the game's own: no look shown has their place.</summary>
    private bool _ownLamps;

    /// <summary>What it draws, after the screen is read afresh for it: something behind the room may have read it before.</summary>
    private readonly Node2D _drawn = new() { Name = "Drawn", ZIndex = RoomDepth.Liquid, ZAsRelative = false, LightMask = 0 };

    /// <summary>The screen read afresh for what it draws.</summary>
    private readonly BackBufferCopy _readScreen = new() { Name = "ReadScreen", CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZIndex = RoomDepth.Liquid, ZAsRelative = false };

    /// <summary>
    /// A look with its two nodes beneath it from the first, so that they go with it whenever it is freed, set up or not:
    /// a look made and never put in a room left them behind. Both show what lies behind them, read from the screen as it
    /// stands at the liquid's depth.
    /// </summary>
    public BoilingLiquid()
    {
        // Its own, made by it: not things of the room, which a room's file would be asked to hold.
        AddChild(_readScreen, @internal: InternalMode.Front);
        AddChild(_drawn, @internal: InternalMode.Front);
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        if (Liquid.IsEmpty)
            throw new InvalidOperationException($"The hot liquid's look \"{Name}\" names no liquid.");
        _liquid = GetNode<Liquid>(Liquid);
        _room = GetParent<Room>();
        _look = new ShaderMaterial { Shader = HotLiquidLook.Look };
        _drawn.Material = _look;
        _drawn.Draw += DrawBody;
    }

    /// <summary>What it gives in the liquid's place, and in the place of the game's spray of it, each made once.</summary>
    private Engine.Looks.LookFunction? _drawsLiquid, _drawsSpray;

    /// <summary>Whether it drew its liquid, and its own splash in place of the game's spray, in the frame being settled.</summary>
    private bool _drewLiquid, _drewSplash;

    /// <summary>The liquid being stirred, and the splashes thrown up of it; none before its colours are known, and with them which it is.</summary>
    private LiquidStir? _stir;

    /// <summary>Where the room is solid, for acid's bubbles to meet its rock, made as acid is first drawn; and the picture of it the shader was last given.</summary>
    private Engine.Looks.LookSolid? _solid;
    private Texture2D? _solidGiven;

    /// <summary>The update of the look clock acid last hurt the player on; none while it has not.</summary>
    private long? _burnedAt;

    /// <summary>A mod's look takes its place by <c>load_boiling_liquid</c>.</summary>
    public string LookName => "boiling_liquid";

    /// <inheritdoc/>
    public int Rank => Engine.Looks.ILook.GamesOwn;

    /// <summary>
    /// It is shown in its room whatever the display: its lamps give off the liquid's light with effects in depth switched off
    /// too, when only its drawing of the liquid (<c>draw_liquid</c>) is left to the liquid's own pictures.
    /// </summary>
    public bool IsShown => _room is not null;

    /// <summary>
    /// It gives <c>draw_liquid</c>, drawing its hot liquid in the place of the liquid it is the look of, and <c>draw_lava_spray</c>, its own
    /// splash in the place of the game's spray.
    /// </summary>
    /// <param name="name">The function's name, as a mod's look would give it.</param>
    public Engine.Looks.LookFunction? Gives(string name) => name switch
    {
        "draw_liquid" => _drawsLiquid ??= Engine.Looks.LookFunction.Of(DrawLiquid, DrawsLiquid),
        "draw_lava_spray" => _drawsSpray ??= Engine.Looks.LookFunction.Of(DrawSpray, _ => DrawsSpray),
        _ => null,
    };

    /// <summary>Whether REDUCED MOTION is on: it throws no splash of its own, and the game's spray shows.</summary>
    private bool IsSteady => _room is not null && ReducedMotion;

    /// <summary>What its settings are read from: the configuration of the game whose room it is in.</summary>
    private IConfiguration Configuration => (_room ?? throw new InvalidOperationException($"{Name} is not in a room.")).Session.Configuration;

    /// <summary>REDUCED MOTION: what shakes, flickers or slides for show alone holds steady or fades in its place. Off by default.</summary>
    [Configuration("Graphics:ReducedMotion", Key = "DisplaySettings:ReducedMotion")]
    private partial bool ReducedMotion { get; }

    /// <summary>Whether it draws the splashes of the liquid: where it drew the liquid in this frame, but with REDUCED MOTION.</summary>
    private bool DrawsSpray => _drewLiquid && !IsSteady;

    /// <summary>The game's spray as the player's feet cross the surface: its own splash is drawn in its place where it
    /// draws the liquid.</summary>
    private void DrawSpray(in Engine.Looks.LookCall call)
    {
        if (DrawsSpray)
            _drewSplash = true;
        else
            call.Base();
    }

    /// <summary>Whether the effects are drawn in depth (3D EFFECTS), as the liquid then is, by it or by a mod's look.</summary>
    private bool InDepth => _room is { } room && room.Session.Light.Shows(Engine.World.Look.InDepth);

    /// <summary>
    /// An update of the look clock: the player and the enemies are watched going through the liquid, whoever draws it,
    /// as a mod's look that does is told of it too, while the effects are drawn in depth; but with REDUCED MOTION none
    /// is.
    /// </summary>
    public void Step(Terrain terrain)
    {
        if (InDepth && !IsSteady && _liquid is { LiesBelowRoom: false } liquid && _room is { } room)
            _stir?.Watch(liquid, room);
        else
            _stir?.Forget();
    }

    /// <summary>It is told as the player's feet cross the surface, and what hurts them, as acid fizzes off them on each
    /// update it does.</summary>
    public bool Listens => InDepth;

    /// <summary>What it is told has happened: the player's feet crossing the surface of the liquid it is the look of,
    /// and acid hurting them.</summary>
    public void Tell(Engine.Looks.LookSignal signal)
    {
        if (_room is not { } room || signal.IsCue)
            return;
        if (signal is { Name: Engine.Looks.LookSignals.PlayerBurned, Facts: Engine.Looks.BurnFacts { Source: "acid" } })
            _burnedAt = room.Session.PlayedUpdates;
        else if (signal.Name is Engine.Looks.LookSignals.PlayerEnteredLiquid or Engine.Looks.LookSignals.PlayerLeftLiquid && ReferenceEquals(room.Liquid, _liquid))
            _stir?.Crossed(signal.Name == Engine.Looks.LookSignals.PlayerEnteredLiquid, room.Session.PlaySeconds);
    }

    /// <summary>Whether it draws <paramref name="thing"/>: the liquid it is the look of, once it is set up, with effects in depth switched on.</summary>
    /// <param name="thing">What is being drawn; null for nothing in particular.</param>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_liquid), nameof(_room), nameof(_look))]
    private bool DrawsLiquid(Engine.Looks.IDrawnByLook? thing) =>
        _liquid is not null && _room is not null && _look is not null && ReferenceEquals(thing, _liquid) && _room.Session.Light.Shows(Engine.World.Look.InDepth);

    /// <summary>
    /// Draws the liquid in place of the liquid it is the look of, with effects in depth switched on (#4630, #4640); any other
    /// liquid, or this one with them off, when the liquid shows its own pictures, is drawn by the next one down.
    /// </summary>
    /// <param name="call">What is to be drawn, and the next one down to hand it to.</param>
    private void DrawLiquid(in Engine.Looks.LookCall call)
    {
        if (!DrawsLiquid(call.Thing))
        {
            call.Base();
            return;
        }

        (Liquid liquid, Room room, ShaderMaterial look) = (_liquid, _room, _look);
        _drewLiquid = true;
        look.SetShaderParameter(SurfaceUniform, liquid.Surface.Whole);
        look.SetShaderParameter(SurfacedUniform, liquid.Surface.Whole > room.Terrain.TileSize ? 1f : 0f);
        if (!_isLava)
        {
            PixelRect body = room.Player.BodyRect;
            look.SetShaderParameter(PlayerUniform, new Vector4(body.Left, body.Top, body.Right, body.Bottom));
            look.SetShaderParameter(BurningUniform, _burnedAt == room.Session.PlayedUpdates ? 1f : 0f);
            if (_solid is null)
                AddChild(_solid = new Engine.Looks.LookSolid(room));
            _solid.GiveTo(look, ref _solidGiven);
        }

        _drawn.QueueRedraw();
    }

    /// <summary>Its drawing of the liquid, its splashes with it, and the screen read for it, are shown where it drew its liquid this frame; it is hidden all but where it is shown. Each written only as it changes.</summary>
    /// <param name="shown">Whether it is shown, no other look having its place.</param>
    public void SettleLook(bool shown)
    {
        bool drawn = shown && _drewLiquid;
        _stir?.Settle(_drewSplash);
        if (drawn && _look is { } look && _room is { } room)
            _stir?.Hand(look, IsSteady, room.Session.PlaySeconds);
        if (Visible != shown)
            Visible = shown;
        if (_drawn.Visible != drawn)
            _drawn.Visible = _readScreen.Visible = drawn;
    }

    /// <summary>A frame is about to be shown: its lamps stand over the surface, and its liquid is drawn only where it is asked to draw it, which is settled after.</summary>
    /// <param name="frame">The frame about to be shown, not used.</param>
    public void DrawLook(in Engine.Looks.LookFrame frame)
    {
        (_drewLiquid, _drewSplash) = (false, false);
        if (_liquid is not { } liquid || _room is not { } room || _look is not { } look)
            return;

        // Its colours, once the liquid is set up, are this one's.
        if (look.GetShaderParameter(BodyUniform).VariantType == Variant.Type.Nil)
        {
            _isLava = liquid.Type.Name switch
            {
                "lava" => true,
                "acid" => false,
                _ => throw new InvalidOperationException($"The hot liquid's look \"{Name}\" is laid over the liquid \"{liquid.Type.Name}\", neither lava nor acid."),
            };
            FrameTimeline own = liquid.Type.Body ?? throw new InvalidOperationException($"The liquid \"{liquid.Type.Name}\" has no picture of its body to take its colours from.");
            (Color body, Color hot) = ColoursOf(room.Session.Content.DrawnWith(room.Terrain.Graphics).LoadTexture(own.Steps[0].Picture));
            look.SetShaderParameter(BodyUniform, body);
            look.SetShaderParameter(HotUniform, hot);
            look.SetShaderParameter(LavaUniform, _isLava);
            _stir = new LiquidStir(_isLava ? LiquidStir.Lava : LiquidStir.Acid, way: null);
            ((Engine.Looks.SeenLiquid)liquid.Seen).Stirred = _stir;
            _stir.Begin(look);
            _lightColour = _isLava ? hot : hot.Lerp(AcidGreen, 0.5f);
        }

        // Its lamps stand over each stretch of its surface open to the air, a lamp's reach past what the display shows.
        PixelRect shown = room.Session.Shown.RectOf(room.Session.Camera);
        bool lit = !liquid.LiesBelowRoom && liquid.Surface.Whole > room.Terrain.TileSize && room.Terrain.HasShadows;
        // They are made through the room's looks the first frame they would shine, and kept settled as the looks are shown
        // from then: a look may take their place, handed the liquid, and the game's are then not made while it is shown.
        if (lit && !_lampsLoaded)
        {
            _lampsLoaded = true;
            room.HoldLook(this, LampsLookName, (Hot: this, Liquid: liquid), static of => of.Liquid.Seen,
                static of => of.Hot._ownLamps = true, static of => of.Hot._ownLamps = false);
        }

        lit &= _ownLamps;
        int surfaceY = liquid.Surface.Whole;
        int restsAt = liquid.Level.Whole;
        if (lit && _placedFor != restsAt)
        {
            _lampsAt = LampsAlong(room.Terrain, restsAt);
            _placedFor = restsAt;
        }

        float reach = LightPictures.Round.GetWidth() / 2f * LampReach;
        // They flicker by the look clock, holding as play holds.
        float time = room.Session.PlaySeconds;
        int used = 0;
        for (int at = 0; lit && at < _lampsAt.Count; at++)
        {
            (float x, bool shadows) = _lampsAt[at];
            if (x < shown.Left - reach || x > shown.Left + shown.Width + reach)
                continue;
            if (used == _lamps.Count)
            {
                var made = new PointLight2D
                {
                    Name = $"Lamp{_lamps.Count}", Texture = LightPictures.Round, TextureScale = LampReach, Height = 40,
                    ShadowEnabled = true, ShadowFilter = Light2D.ShadowFilterEnum.Pcf5, ShadowItemCullMask = 1 | BlocksLight.Mask,
                };
                AirLight.ShowIn(made);
                AddChild(made);
                _lamps.Add(made);
            }

            PointLight2D lamp = _lamps[used++];
            lamp.Enabled = true;
            lamp.ShadowEnabled = shadows;
            // It rises and falls with the surface, over the same place along it.
            lamp.Position = new Vector2(x, surfaceY - LampsOver) - Position;
            lamp.Color = _lightColour;
            // Each flickers a little on its own, as the surface it stands over burns.
            float flicker = 1 + 0.08f * MathF.Sin(time * 3.1f + at * 1.7f) + 0.05f * MathF.Sin(time * 7.3f + at * 0.9f);
            // At the share every light is given (#4673).
            lamp.Energy = (_isLava ? LavaLamp : AcidLamp) * flicker * room.Session.Light.Given;
        }

        for (int unused = used; unused < _lamps.Count; unused++)
            _lamps[unused].Enabled = false;
    }

    /// <summary>Draws the liquid on its drawn part.</summary>
    private void DrawBody()
    {
        if (_liquid is not { } liquid || _room is not { } room || liquid.LiesBelowRoom)
            return;
        // Across all the display shows, as the liquid is (Room.LiquidArea), from high enough above the surface for what is thrown
        // up of it, its bubbles' droplets and fumes among it, down.
        PixelRect shown = room.LiquidArea;
        var area = new Rect2(shown.Left, shown.Top, shown.Width, shown.Height);
        float top = Math.Max(area.Position.Y, liquid.Surface.Whole - LiquidStir.SplashRoom);
        float bottom = area.End.Y;
        if (top < bottom && area.Size.X > 0)
            _drawn.DrawRect(new Rect2(area.Position.X - Position.X, top - Position.Y, area.Size.X, bottom - top), Colors.White);
    }

    /// <summary>
    /// Where along its resting surface <paramref name="restsAt"/> its lamps stand: a light between each pair of
    /// platforms, and along a long open stretch spaced evenly (the owner's, 2026-12-03, #4399). The surface is broken
    /// where a lamp could not stand, at <see cref="LampsOver"/> over it and open above it as deep as light goes into
    /// rock (<see cref="OpenAbove"/>): rock standing in the liquid, a platform's foot or a post, parts one stretch from
    /// the next, and rock lying on it with only a slit of air between (a bridge over acid two
    /// pixels below it) has none, as a lamp under it lit the rock through, and the rock shone as if it gave off light of
    /// its own (#4270). Every stretch at least <see cref="NarrowestGap"/> across has its lamp, and as many more as its
    /// length asks, spread evenly over it about <see cref="LampsApart"/> apart. Rock is told as light meets it
    /// (<see cref="Terrain.StopsLightAt"/>): counting the tiles drawn took the scenery between a room's
    /// posts, which stops no light, for posts, and stood its lamps inside them; and telling the gaps by rock hanging
    /// over them stood a room's lamps on its mounds' slopes. Each lamp casts shadows when its stretch is at
    /// least <see cref="NarrowestShadowed"/> wide: the lamps over narrow gaps, casting none, cost little, as the many
    /// short stretches of broken lava need.
    /// </summary>
    /// <param name="terrain">The room's terrain.</param>
    /// <param name="restsAt">How far down the room the surface rests, its tide left out, in pixels.</param>
    /// <returns>How far across the room each lamp stands, in pixels, and whether it casts shadows.</returns>
    private static List<(float X, bool Shadows)> LampsAlong(Terrain terrain, int restsAt)
    {
        Transform2D canvas = terrain.GetGlobalTransform();
        int y = restsAt - LampsOver;
        var at = new List<(float X, bool Shadows)>();
        int? from = null;
        for (int x = 0; x <= terrain.WidthInPixels; x++)
        {
            bool open = x < terrain.WidthInPixels && OpenAbove(terrain, canvas, x, y);
            if (open && from is null)
                from = x;
            if (open || from is not { } start)
                continue;
            from = null;
            float length = x - start;
            if (length < NarrowestGap)
                continue;
            bool wide = length >= NarrowestShadowed;
            int lamps = Math.Max(1, (int)Math.Round(length / LampsApart));
            for (int i = 0; i < lamps; i++)
                at.Add((start + (i + 0.5f) * length / lamps, wide));
        }

        return at;
    }

    /// <summary>
    /// Whether the room is open to light at column <paramref name="x"/> from height <paramref name="y"/> up through
    /// <see cref="TerrainShadows.Reach"/> pixels above it: a lamp standing there lies no nearer rock over it than light
    /// goes into rock.
    /// </summary>
    /// <param name="terrain">The room's terrain.</param>
    /// <param name="canvas">What takes a place in the room's pixels to the canvas, as the terrain is asked by.</param>
    /// <param name="x">The column, in the room's pixels.</param>
    /// <param name="y">The height a lamp would stand at, in the room's pixels.</param>
    private static bool OpenAbove(Terrain terrain, Transform2D canvas, int x, int y)
    {
        for (int up = 0; up <= TerrainShadows.Reach; up++)
        {
            if (terrain.StopsLightAt(canvas * new Vector2(x + 0.5f, y - up + 0.5f)))
                return false;
        }

        return true;
    }

    /// <summary>A liquid's colours from its picture: the colour most of it is, and its brightest.</summary>
    /// <param name="picture">The first picture of the liquid's body, which must have a pixel that is not see-through.</param>
    private static (Color Body, Color Hot) ColoursOf(Texture2D picture)
    {
        Texture2D own = picture is CanvasTexture { DiffuseTexture: { } diffuse } ? diffuse : picture;
        Image image = ContentLibrary.PixelsOf(own);
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        byte[] pixels = image.GetData();
        var counts = new Dictionary<int, int>();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 128)
                continue;
            int colour = (pixels[i] << 16) | (pixels[i + 1] << 8) | pixels[i + 2];
            counts[colour] = counts.GetValueOrDefault(colour) + 1;
        }

        if (counts.Count == 0)
            throw new InvalidOperationException("A hot liquid's picture has no pixel to take its colours from.");
        static Color Of(int colour) => Color.Color8((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour);
        Color body = Of(counts.MaxBy(pair => pair.Value).Key);
        Color hot = counts.Keys.Select(Of).MaxBy(colour => colour.Luminance);
        return (body, hot);
    }
}
