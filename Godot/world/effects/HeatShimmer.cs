using Engine.Core;
using Engine.Shared;
using Godot;

namespace Engine.World.Effects;

/// <summary>
/// The shimmer of the air in a hot room (the experiment of #3999, in place of the plain swaying of what lies
/// behind the room), in two layers. Everything the room has drawn is seen through rising, wavering heat: it reads back
/// what is already on the screen and draws it again a little bent, the bending drifting upward and stronger toward the
/// display's bottom; what is laid over play (the HUD) is not bent. Behind the room, what lies behind it (its backdrop)
/// wavers again, tighter and quicker, as the far air does through more of the heat, before the room's tiles are drawn
/// over it. Each reads the screen as it stands at its own depth, the screen read again for the nearer layer.
/// Presentation alone: nothing of play reads it.
/// </summary>
/// <remarks>
/// It is one of the game's own looks (#5311), driven by the room's looks as a mod's is: drawn once for each frame shown, as
/// 3D EFFECTS has it, and by the look clock. A room places it by kind, and a mod's look takes its place, the plain
/// swaying with it, by <c>load_heat_shimmer</c>, calling <c>draw_base()</c> to have it made too.
/// </remarks>
public partial class HeatShimmer : BackdropWaveEffect, Engine.Looks.IOnlyLook, Engine.Looks.IDrawnLook
{
    /// <summary>The near layer's shader: the screen bent a little by noise drifting upward, more toward the display's bottom.</summary>
    private const string Near = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
        uniform float strength = 0.0032;
        global uniform highp float game_time;
        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }
        float noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
        }
        void fragment() {
            vec2 p = SCREEN_UV * vec2(22.0, 12.0);
            vec2 rising = vec2(0.0, game_time * 1.6);
            float a = noise(p + rising) - 0.5;
            float b = noise(p * 1.9 + rising * 1.4 + vec2(3.7, 1.3)) - 0.5;
            vec2 bend = vec2(a + b * 0.6, (a - b) * 0.35) * strength * mix(0.45, 1.25, SCREEN_UV.y);
            COLOR = texture(screen, SCREEN_UV + bend);
        }
        """;

    // The far layer: the same rising heat, its ripples some three times as close together and quicker, bending less.
    /// <summary>The far layer's shader, for what lies behind the room, bending it alike all down the display.</summary>
    private const string Far = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
        uniform float strength = 0.0022;
        global uniform highp float game_time;
        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }
        float noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
        }
        void fragment() {
            vec2 p = SCREEN_UV * vec2(68.0, 38.0);
            vec2 rising = vec2(0.0, game_time * 3.4);
            float a = noise(p + rising) - 0.5;
            float b = noise(p * 2.3 + rising * 1.7 + vec2(5.1, 2.9)) - 0.5;
            vec2 bend = vec2(a + b * 0.7, (a - b) * 0.4) * strength;
            COLOR = texture(screen, SCREEN_UV + bend);
        }
        """;

    /// <summary>The room it is in; null until it is set up.</summary>
    private Room? _room;

    /// <summary>The layer over all the room has drawn, and the one behind its tiles; null until it is set up.</summary>
    private Layer? _near, _far;

    /// <inheritdoc/>
    protected override void OnSetup(Room room)
    {
        // The plain swaying of what lies behind the room, which shows with the shimmer switched off.
        base.OnSetup(room);
        _room = room;
        // The near layer over all the room has drawn, the screen read afresh for it: the far layer read it first,
        // when only what lies behind the room was drawn.
        AddChild(new BackBufferCopy { Name = "ReadAgain", CopyMode = BackBufferCopy.CopyModeEnum.Viewport, ZIndex = RoomDepth.Fog - 2, ZAsRelative = false });
        _near = new Layer(this, "Near", Near, RoomDepth.Fog - 2);
        // Just in front of what lies behind the room, behind its tiles.
        _far = new Layer(this, "Far", Far, RoomDepth.Backdrop + 1);
    }

    /// <summary>A mod's look takes its place by <c>load_heat_shimmer</c>.</summary>
    public string LookName => "heat_shimmer";

    /// <inheritdoc/>
    public int Rank => Engine.Looks.ILook.GamesOwn;

    /// <summary>It is shown while the effects are drawn in depth (3D EFFECTS); with them off, what lies behind the room
    /// sways plainly.</summary>
    public bool IsShown => Shimmers;

    /// <summary>It gives no function in the place of another's.</summary>
    /// <param name="name">The function's name, as a mod's look would give it.</param>
    public Engine.Looks.LookFunction? Gives(string name) => null;

    /// <summary>A frame is about to be shown: its layers are drawn again over the screen as it is now.</summary>
    /// <param name="frame">The frame about to be shown, not used.</param>
    public void DrawLook(in Engine.Looks.LookFrame frame)
    {
        _near?.QueueRedraw();
        _far?.QueueRedraw();
    }

    /// <summary>Its layers, and the screen read again for them, are shown while it is, and hidden otherwise: written only as that changes.</summary>
    /// <param name="shown">Whether it is shown, no other look having its place.</param>
    public void SettleLook(bool shown)
    {
        if (Visible != shown)
            Visible = shown;
    }

    /// <summary>Whether the shimmer shows now, in place of the plain swaying of what lies behind the room.</summary>
    private bool Shimmers => _room?.Session.Light.Shows(Look.InDepth) == true;

    /// <summary>What lies behind the room sways plainly while the shimmer is switched off; not while it
    /// shows.</summary>
    /// <param name="room">The room the backdrop lies behind.</param>
    /// <param name="viewTop">How far down the room the top of the view is, in pixels.</param>
    /// <param name="backdropTop">How far down the room the backdrop's first row lies, in pixels.</param>
    internal override Engine.Ui.RowWave? WaveOver(Room room, int viewTop, int backdropTop) => Shimmers ? null : base.WaveOver(room, viewTop, backdropTop);

    /// <summary>The part of the room the display shows, where a layer is drawn; none while the effect is not on.</summary>
    private Rect2? Shown()
    {
        if (_room is not { } room || !IsActive || !Shimmers)
            return null;
        PixelRect shown = room.Session.Shown.RectOf(room.Session.Camera);
        return new Rect2(shown.Left - Position.X, shown.Top - Position.Y, shown.Width, shown.Height);
    }

    /// <summary>One layer of the shimmer: the part of the room on the display, drawn again through its own bending, at its own depth.</summary>
    private sealed partial class Layer : Node2D
    {
        /// <summary>The shimmer it is a layer of, which says what part of the room it is drawn over.</summary>
        private readonly HeatShimmer _of;

        /// <summary>A layer, put into the shimmer it is of.</summary>
        /// <param name="of">The shimmer it becomes a child of, and asks what to draw over.</param>
        /// <param name="name">What the node is named.</param>
        /// <param name="code">Its shader, <see cref="Near"/> or <see cref="Far"/>.</param>
        /// <param name="depth">The depth it is drawn at in the room, whatever its shimmer's own.</param>
        public Layer(HeatShimmer of, string name, string code, int depth)
        {
            _of = of;
            Name = name;
            Material = new ShaderMaterial { Shader = KeptShaders.Of(code) };
            ZIndex = depth;
            ZAsRelative = false;
            of.AddChild(this);
        }

        /// <summary>Draws the part of the room the display shows through its bending; nothing while the shimmer does not show.</summary>
        public override void _Draw()
        {
            if (_of.Shown() is { } shown)
                DrawRect(shown, Colors.White);
        }
    }
}
