using Godot;

namespace Engine.World;

/// <summary>
/// How lit the world is while play is on screen: a canvas modulate over everything drawn on the main canvas, the rooms
/// and all that stands in them, so that only what gives off light shows bright (the experiment of #3999). The world
/// is always somewhat dark (<see cref="WorldDark"/>), and a room may darken it further (<see cref="RoomDark"/>), as a
/// room lit only by what glows in it does. A canvas takes one modulate only, so this is the one, kept by the session,
/// and drawn only while play is on screen or kept beneath the mode in control. What is laid over play on a layer of its
/// own (the HUD, the menus) is not darkened. It holds too which of the experiment's looks are shown (<see
/// cref="Shows"/>): each can be switched off on its own, and every effect of a kind reads its switch where it decides
/// whether to show. The lights cast onto the room and what casts their shadows are every light and every occluder in
/// the game, so it switches those itself, as each comes into the game and whenever their look is switched; and keeps
/// them, for its fields (<see cref="Fields"/>, #4892), where the lights are added up once a frame for the room's rock
/// and its air to read: every light in the game (<see cref="Lights"/>), and the outlines of everything that casts
/// shadows (<see cref="Casting"/>), told by what makes each occluder. It holds whether flashes are softened (<see
/// cref="SoftensFlashes"/>), which every light that flashes reads. Presentation alone: nothing of play reads it.
/// </summary>
public sealed class WorldLight
{
    /// <summary>How dark the world always is, as a share taken from every colour, as the game says (<see cref="Core.GameDefinition.WorldDark"/>).</summary>
    public float WorldDark { get; init; }

    /// <summary>
    /// How dark a lit room still is, as a share taken from every colour, as the game says
    /// (<see cref="Core.GameDefinition.LitRoomDark"/>): slightly, so that what gives off light still stands out a little in it.
    /// </summary>
    public float LitRoomDark { get; init; }

    /// <summary>What darkens everything on the main canvas: the one modulate a canvas takes, coloured as much light as is left.</summary>
    private readonly CanvasModulate _cover = new() { Name = "WorldLight", Visible = false };

    /// <summary>The looks switched off; every other is on.</summary>
    private readonly HashSet<Look> _off = [];

    /// <summary>Every light in the game while its host is in it (<see cref="Lights"/>).</summary>
    private readonly List<Light2D> _lights = [];

    /// <summary>The outlines of everything that casts shadows, in the order each was told (<see cref="Casting"/>).</summary>
    private readonly List<ShadowOutlines> _casting = [];

    /// <summary>What the world is drawn under, whose tree is watched for lights and occluders.</summary>
    private readonly Node _host;

    /// <summary>Whether the host's tree is being watched, so that it is not watched twice over.</summary>
    private bool _watching;

    /// <summary>Whether play is on screen or kept beneath the mode in control, so that the dark is drawn (<see cref="DrawWhile"/>).</summary>
    private bool _drawn;

    /// <summary>The share of what light is left that the room itself takes, 0 to 1 (<see cref="RoomDark"/>).</summary>
    private float _roomDark;

    /// <summary>Whether the room in play is lit (<see cref="RoomLit"/>).</summary>
    private bool _roomLit;

    /// <summary>The world's light, drawn under <paramref name="host"/>.</summary>
    /// <param name="host">The session's node on the main canvas, which its cover and its fields are put in; it may not be in the game yet.</param>
    public WorldLight(Node host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        host.AddChild(_cover);
        Fields = new LightFields(this);
        host.AddChild(Fields);
        if (host.IsInsideTree())
            Watch();
        else
            host.TreeEntered += Watch;
        Show();
    }

    /// <summary>
    /// From when its host is in the game: every light and occluder that comes into it takes its look's switch, and
    /// every light in the game is kept, those already in it too.
    /// </summary>
    private void Watch()
    {
        if (_watching)
            return;
        _watching = true;
        SceneTree tree = _host.GetTree();
        Keep(tree.Root);
        tree.NodeAdded += Joined;
        tree.NodeRemoved += Gone;
        // A session ended takes its switches with it, and keeps no light.
        _host.TreeExiting += () =>
        {
            tree.NodeAdded -= Joined;
            tree.NodeRemoved -= Gone;
            _lights.Clear();
            _watching = false;
        };
    }

    /// <summary>Its lights added up once a frame, for what of a room is lit over the whole display to read.</summary>
    internal LightFields Fields { get; }

    /// <summary>Every light in the game, in the order each came into it.</summary>
    internal IReadOnlyList<Light2D> Lights => _lights;

    /// <summary>
    /// The outlines of everything that casts shadows in the game, each told by what makes its occluders
    /// (<see cref="Cast"/>): its fields make their lights' shadows from them.
    /// </summary>
    internal IReadOnlyList<ShadowOutlines> Casting => _casting;

    /// <summary>Raised with a light as it leaves the game.</summary>
    internal event Action<Light2D>? LightLeft;

    /// <summary>Raised with an area of the canvas when what casts shadows there may have changed.</summary>
    internal event Action<Rect2>? ShadowsChanged;

    /// <summary>Takes <paramref name="outlines"/> among what casts shadows in the game, from now until it is taken out.</summary>
    /// <param name="outlines">What one thing casts from, listened to for its changes; where it casts now, shadows are made again.</param>
    internal void Cast(ShadowOutlines outlines)
    {
        _casting.Add(outlines);
        outlines.Changed += TellShadowsChanged;
        if (outlines.Casts is { } area)
            TellShadowsChanged(area);
    }

    /// <summary>Takes <paramref name="outlines"/> out of what casts shadows in the game.</summary>
    /// <param name="outlines">Outlines told before (<see cref="Cast"/>), listened to no more.</param>
    /// <exception cref="InvalidOperationException">They were not among what casts.</exception>
    internal void CastNoMore(ShadowOutlines outlines)
    {
        if (!_casting.Remove(outlines))
            throw new InvalidOperationException("Outlines that were never among what casts shadows are taken out of it.");
        outlines.Changed -= TellShadowsChanged;
        if (outlines.Casts is { } area)
            TellShadowsChanged(area);
    }

    /// <summary>Tells whoever follows the shadows that those in <paramref name="area"/> may have changed.</summary>
    /// <param name="area">Where something casts, or cast until now, on the main canvas.</param>
    private void TellShadowsChanged(Rect2 area) => ShadowsChanged?.Invoke(area);

    /// <summary>
    /// Keeps every light at or under <paramref name="node"/> that is in the game already. One still coming in, as the
    /// host's own room is while the host is, is kept as it comes (<see cref="Joined"/>): kept here as well, it was kept
    /// twice, and one of the two outlived it (#5194).
    /// </summary>
    /// <param name="node">Where the search goes down from, the tree's root first.</param>
    private void Keep(Node node)
    {
        if (node is Light2D light && light.IsInsideTree())
            _lights.Add(light);
        foreach (Node child in node.GetChildren(includeInternal: true))
            Keep(child);
    }

    /// <summary>
    /// A node that has come into the game: a light is kept and takes its look's switch, as an occluder does. An
    /// occluder must be one whose maker tells its outlines (the terrain's, or a thing's <see cref="Actors.Components.BlocksLight"/>):
    /// nothing would tell its fields when another changed, so another throws.
    /// </summary>
    /// <param name="node">Anything added to the tree; what is neither a light nor an occluder is passed over.</param>
    private void Joined(Node node)
    {
        if (node is Light2D light)
            _lights.Add(light);
        else if (node is LightOccluder2D and not Actors.Components.BlocksLight && node.GetParent() is not TerrainShadows)
            throw new InvalidOperationException($"{node.GetPath()} casts shadows and is neither the terrain's occluder nor a BlocksLight: nothing tells the light's fields its outline.");
        Switched(node);
    }

    /// <summary>A light that has left the game is kept no longer.</summary>
    /// <param name="node">Anything taken out of the tree; what is no light is passed over.</param>
    private void Gone(Node node)
    {
        if (node is Light2D light && _lights.Remove(light))
            LightLeft?.Invoke(light);
    }

    /// <summary>
    /// A light cast onto the room is shown while thrown light is; an occluder casts shadows while shadows are shown. What
    /// blocks light as a thing does (<see cref="Actors.Components.BlocksLight"/>) reads the switch itself, as it shows
    /// and hides itself.
    /// </summary>
    /// <param name="node">Anything in the tree, shown or hidden here where it is a point light or an occluder that does not see to it itself.</param>
    private void Switched(Node node)
    {
        if (node is PointLight2D light)
            light.Visible = Shows(Look.Lighting);
        else if (node is LightOccluder2D occluder and not Actors.Components.BlocksLight)
            occluder.Visible = Shows(Look.Lighting);
    }

    /// <summary>Every light and occluder in the game, switched as their looks are now.</summary>
    /// <param name="node">Where the switching goes down from, the tree's root first.</param>
    private void SwitchAll(Node node)
    {
        Switched(node);
        foreach (Node child in node.GetChildren(includeInternal: true))
            SwitchAll(child);
    }

    /// <summary>
    /// How much darker a room makes it beyond the world's own dark, as a share taken from what light is left: none, the
    /// usual, to one, black. It is the room's own dark, part of how it plays: it is taken whatever the lighting is set
    /// to, switched off or at no darkness (#4513).
    /// </summary>
    public float RoomDark
    {
        get => _roomDark;
        set
        {
            _roomDark = Math.Clamp(value, 0f, 1f);
            Show();
        }
    }

    /// <summary>
    /// Whether the room in play is lit, so that only a slight dark lies over it (<see cref="LitRoomDark"/>), in place of
    /// the world's own and any of the room's: as in a place whose power is back (<see cref="RoomVersion.Lit"/>).
    /// </summary>
    public bool RoomLit
    {
        get => _roomLit;
        set
        {
            _roomLit = value;
            Show();
        }
    }

    /// <summary>
    /// How much light is left on the world, as a share of every colour: the light every light is measured against. What
    /// the lighting leaves, and of that what the room's own dark leaves, which a lit room has none of.
    /// </summary>
    public float Left => LightingLeft * (_roomLit ? 1 : 1 - _roomDark);

    /// <summary>
    /// The light the lighting leaves: all of it while the lighting is switched off; otherwise the world's own dark, or a
    /// lit room's slight one, at the share of it the darkness is set to, up to the usual; and past it, the usual dark
    /// laid over the world again as many times as the share is (#4565): twice, at a share of two, leaves the share of
    /// the light the usual leaves of what it left.
    /// </summary>
    private float LightingLeft
    {
        get
        {
            if (!Shows(Look.Lighting))
                return 1;
            float dark = _roomLit ? LitRoomDark : WorldDark;
            return _darkness <= 1 ? 1 - _darkness * dark : MathF.Pow(1 - dark, _darkness);
        }
    }

    /// <summary>The most the darkness is laid over the world, as a share of the usual: twice it (#4565).</summary>
    public const float MostDarkness = 2;

    /// <summary>How much of the darkness the player has set, from 0 to <see cref="MostDarkness"/> (<see cref="Darkness"/>).</summary>
    private float _darkness = 1;

    /// <summary>
    /// How much of the darkness is laid over the world, as a share of the usual: none, the world as its pictures show
    /// it, through one, the usual, to <see cref="MostDarkness"/>, the usual laid twice.
    /// </summary>
    public float Darkness
    {
        get => _darkness;
        set
        {
            _darkness = Math.Clamp(value, 0f, MostDarkness);
            Show();
        }
    }

    /// <summary>
    /// How much of its strength every light and glow gives off: as much as the darkness is set to, none at none and all
    /// of it at the usual and past it (#4673). The darkness works as a contrast: a room made lighter than the usual takes
    /// light and glow off everything that shines in it alike, so that no hall or doorway shows brighter than the room
    /// around it. Every light cast onto the room and every glow laid over a picture is given at this share.
    /// </summary>
    public float Given => Math.Min(_darkness, 1);

    /// <summary>
    /// Whether flashes are softened (SOFT FLASHES): every light that flashes, flickers or pulses, and every colour a room's
    /// effect changes, moves by a fifth of its peak an update at most (<see cref="SoftFlashes"/>, <see cref="SteadyLight"/>,
    /// <see cref="ColourEffect"/>). Off until set.
    /// </summary>
    public bool SoftensFlashes { get; set; }

    /// <summary>
    /// The global uniform the looks that a light falls on read <see cref="Given"/> from: the rock, its edges and the
    /// room's air, whose shaders take a light's colour alone, tuned as they are without its energy (project.godot's
    /// shader globals declare it).
    /// </summary>
    private static readonly StringName GivenUniform = "light_given";

    /// <summary>
    /// What a glow added over the world (a tile's, a picture's) is modulated by: the dark undone, as <see
    /// cref="Shining"/>, and of that as much as is given (<see cref="Given"/>).
    /// </summary>
    public Color Glowing
    {
        get
        {
            Color shining = Shining;
            float given = Given;
            return new Color(shining.R * given, shining.G * given, shining.B * given);
        }
    }

    /// <summary>
    /// Whether the look <paramref name="look"/> is shown: every look is, until it is switched off, and none is while the
    /// looks are held off (<see cref="HoldsLooksOff"/>).
    /// </summary>
    public bool Shows(Look look) => !_looksHeldOff && !_off.Contains(look);

    /// <summary>Switches the look <paramref name="look"/> on or off, from the next frame drawn.</summary>
    /// <param name="look">The kind of effect switched; the lighting's lights and occluders are switched here and now, the rest read it.</param>
    /// <param name="on">Whether it is to be shown; one already so is left as it is.</param>
    public void Switch(Look look, bool on)
    {
        if (_off.Contains(look) != on)
            return;
        if (on)
            _off.Remove(look);
        else
            _off.Add(look);
        if (look == Look.Lighting && _host.IsInsideTree())
            SwitchAll(_host.GetTree().Root);
        Show();
    }

    private bool _looksHeldOff;

    /// <summary>
    /// Whether every look is held off whatever its switch says, the pictures shown as they are drawn: for a scene
    /// shown without them, as a flashback may be (#4545). The switches are kept, and show
    /// again as they say once it is let go.
    /// </summary>
    public bool HoldsLooksOff
    {
        get => _looksHeldOff;
        set
        {
            if (_looksHeldOff == value)
                return;
            _looksHeldOff = value;
            if (_host.IsInsideTree())
                SwitchAll(_host.GetTree().Root);
            Show();
        }
    }

    /// <summary>
    /// What something that gives off its own light (a shot, a flare) is modulated by so that it shows as bright as it
    /// is through the dark: the dark undone. White while the dark is not drawn, and while it leaves no light at all,
    /// when nothing can show through it.
    /// </summary>
    public Color Shining => _drawn && Left > 0 ? new Color(1 / Left, 1 / Left, 1 / Left) : Colors.White;

    /// <summary>
    /// What the world is modulated by now: the light left while the dark is drawn, white while it is not. For what is
    /// drawn of the world on a layer of its own, which the dark does not reach, to be as dark as the rest of it.
    /// </summary>
    public Color Dimming => _drawn ? new Color(Left, Left, Left) : Colors.White;

    /// <summary>Draws the dark only while <paramref name="drawn"/>: while play is on screen or kept beneath the mode in control.</summary>
    /// <param name="drawn">Whether the dark lies over the main canvas from now on.</param>
    public void DrawWhile(bool drawn)
    {
        _drawn = drawn;
        Show();
    }

    /// <summary>
    /// Shows the dark as it is now: the cover's colour, what every light's shader is told it gives (<see cref="Given"/>), and
    /// whether the cover is drawn at all, which with the lighting off it is only for a room's own dark.
    /// </summary>
    private void Show()
    {
        float left = Left;
        _cover.Color = new Color(left, left, left);
        RenderingServer.GlobalShaderParameterSet(GivenUniform, Given);
        _cover.Visible = _drawn && (Shows(Look.Lighting) || left < 1);
    }
}
