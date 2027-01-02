using Engine.Content;
using Engine.Mods;
using Engine.Ui;
using Godot;
using Engine.Values;

namespace Engine.Looks;

/// <summary>
/// A pen of a look's (#5311): what it draws with at one depth among the room's pictures, in the room's pixels. It covers
/// what its data says with its shader each frame, and draws what the look's code tells it to as the look draws, all of it
/// again each time: rectangles, pictures, whole or cut and tinted, words, and characters of a font file; and it makes lights, which have no depth, each
/// frame they are to shine. Its shader is given what every look's is (<see cref="Inputs"/>) and what the look sets, and a
/// drawing may carry values of its own to it, for that drawing alone (<c>carry</c>).
/// </summary>
/// <remarks>
/// A drawing that carries values is drawn by a part of the pen's own, a canvas item beside it drawn with the pen's shader, which
/// the values are given to as its instance uniforms; the drawings after it that carry none are drawn by another part, given
/// none, so that the drawings are drawn in the order they were asked for. The parts are made as a frame first asks for so many,
/// kept and used again frame after frame, each value written only where it changed, and one that carried other values the frame
/// before is made anew, so that none keeps a value it is not given; a pen none of whose drawings carries a value has no part.
/// </remarks>
[ModKind("pen", ForLooks = true)]
public sealed partial class LookPen : Node2D
{
    /// <summary>One thing the look's code had drawn with the pen this frame, and the values it carries to the pen's shader; none for one that carries none.</summary>
    private abstract record Drawn
    {
        /// <summary>The values it carries, each by the name of the shader's instance uniform; null for one that carries none.</summary>
        public IReadOnlyList<(StringName Name, Variant Value)>? Carried { get; init; }
    }

    /// <summary>A rectangle drawn in one colour.</summary>
    /// <param name="Rect">The rectangle, in the room's pixels.</param>
    /// <param name="Colour">Its colour, and how much of it is drawn.</param>
    private sealed record DrawnRect(Rect2 Rect, Color Colour) : Drawn;

    /// <summary>A picture drawn, or a part of one.</summary>
    /// <param name="Picture">The whole picture, of which a part may be drawn.</param>
    /// <param name="To">Where it is drawn, in the room's pixels.</param>
    /// <param name="From">The part of the picture drawn, in its own pixels.</param>
    /// <param name="Tint">The tint it is drawn in; white for as it is.</param>
    private sealed record DrawnPicture(Texture2D Picture, Rect2 To, Rect2 From, Color Tint) : Drawn;

    private sealed record DrawnGlyph(Font Font, string Character, Vector2 Baseline, int Size, float Scale, Color Tint) : Drawn;

    /// <summary>What has been drawn with the pen this frame, in order.</summary>
    private readonly List<Drawn> _drawn = [];

    /// <summary>The values the next drawing carries to the pen's shader, as they were given (<c>carry</c>).</summary>
    private readonly List<(StringName Name, Variant Value)> _carrying = [];

    /// <summary>The parts that draw what of the frame its own drawing does not, in order, kept from the first frame that asked for them.</summary>
    private readonly List<Part> _parts = [];

    /// <summary>What the look's data gives of it.</summary>
    private readonly LookPenData _data;

    /// <summary>The library the pictures it draws are read through.</summary>
    private readonly ContentLibrary _content;

    /// <summary>The font the game's words are drawn in; none for a game that has none.</summary>
    private readonly LetterFont? _font;

    /// <summary>Gives another of the game's letterings, by its data file's path.</summary>
    private readonly Func<string, LetterFont> _letterings;

    /// <summary>What it is drawn with; none for a pen with no shader, whose drawings are drawn as they are.</summary>
    private readonly ShaderMaterial? _shader;

    /// <summary>The world's light, which its lights are lights of.</summary>
    private readonly World.WorldLight _world;

    /// <summary>The tint pictures and words are drawn in from here on this frame: white, as each begins.</summary>
    private Color _tint = Colors.White;

    /// <summary>The lights it has been asked for, kept from the first; none for a pen that has been asked for none.</summary>
    private LookLights? _lights;

    /// <summary>The update of the look clock the frame being drawn was drawn at.</summary>
    private long _update;

    /// <summary>The picture of where the room is solid its shader was last handed; none before it is, or for a pen that does not read it.</summary>
    private Texture2D? _solidGiven;

    /// <summary>
    /// A pen <paramref name="data"/> gives, which reads what it draws through <paramref name="content"/>, writes in
    /// <paramref name="font"/> or in one of <paramref name="letterings"/>, each by its data file, and makes its lights in <paramref name="world"/>'s light, its shader taking in what it does of <paramref name="pieces"/>; of a look of the HUD's, shown on
    /// <paramref name="stage"/>; <paramref name="ofMessage"/> for one of a look of a message's.
    /// </summary>
    /// <param name="data">Its depth, its shader and what its shader reads, as the look's data gives them.</param>
    /// <param name="content">The library its shader and pictures are read through.</param>
    /// <param name="font">The font the game's words are drawn in; null for a game that has none.</param>
    /// <param name="letterings">Gives a lettering, by its data file's path.</param>
    /// <param name="world">The world's light.</param>
    /// <param name="pieces">The parts of shaders its own may take in, each by its name.</param>
    /// <param name="stage">Where the look of the HUD is shown; null for a look of rooms.</param>
    /// <param name="ofMessage">Whether the look is one of a message's.</param>
    /// <exception cref="ContentException">Its shader cannot be read or does not compile.</exception>
    public LookPen(LookPenData data, ContentLibrary content, LetterFont? font, Func<string, LetterFont> letterings, World.WorldLight world, IReadOnlyDictionary<string, string> pieces, HudStage? stage = null, bool ofMessage = false)
    {
        // Godot has made its node by now: one refused here, whatever refuses it, is freed and not left unparented for good.
        try
        {
            _letterings = letterings;
            ArgumentNullException.ThrowIfNull(data);
            ArgumentNullException.ThrowIfNull(content);
            ArgumentNullException.ThrowIfNull(world);
            _data = data;
            _content = content;
            _font = font;
            _world = world;
            ZIndex = ofMessage ? MessageDepths.Of(data.Depth) : stage is null ? LookDepths.Of(data.Depth) : HudDepths.Of(data.Depth);
            LightMask = LookLightKinds.MaskOf(data.LitBy);
            if (ofMessage && (data.ReadsBeneath == true || data.ReadsBeneathAt is not null || data.ReadsSolid == true))
                throw new ArgumentException("It reads what a look of a room or of the HUD alone may: a message's words are drawn in a picture of their own, with nothing of the room beneath them.");
            if (stage is null ? data.ReadsHud == true : data.ReadsBeneathAt is not null || data.ReadsSolid == true)
                throw new ArgumentException(stage is null ? "It reads the HUD's picture, which a look of the HUD alone may." : "It reads what a look of a room alone may: the picture at a depth of the room, or where the room is solid.");
            if (stage is not null && data.ReadsBeneath == true && data.Depth != HudDepths.UnderHud)
                throw new ArgumentException($"It reads the picture beneath it at \"{data.Depth}\", which a pen of a look of the HUD does at \"{HudDepths.UnderHud}\" alone, where the room lies beneath it.");
            if (data.ReadsBeneathAt is { } at)
            {
                if (data.ReadsBeneath == true)
                    throw new ArgumentException($"It reads the picture beneath it at its own depth and at \"{at}\": it reads one of them.");
                if (LookDepths.Of(at) >= ZIndex)
                    throw new ArgumentException($"It reads the picture beneath it at \"{at}\", which is not drawn before its own depth, \"{data.Depth}\".");
            }

            if (data.Shader is not { } shader)
                    return;
            _shader = new ShaderMaterial { Shader = LookShaders.Kept(content, shader, pieces) };
            Material = _shader;
            foreach ((string name, List<double> values) in data.Values ?? [])
                SetValue(name, values);
            if (data.ReadsHud == true)
                _shader.SetShaderParameter("hud_picture", stage!.Picture);
        }
        catch
        {
            Free();
            throw;
        }
    }

    /// <summary>What it covers with its shader each frame without being told to.</summary>
    internal PenCovers? Covers => _data.Covers;

    /// <summary>Whether its shader reads the picture beneath it.</summary>
    internal bool ReadsBeneath => _data.ReadsBeneath == true;

    /// <summary>The depth whose copy of the picture beneath its shader reads in place of its own, by its name; none for a pen that reads no other depth's.</summary>
    internal string? ReadsBeneathAt => _data.ReadsBeneathAt;

    /// <summary>The name of the depth it draws at.</summary>
    internal string Depth => _data.Depth;

    /// <summary>The rectangle it covers this frame, in the room's pixels; none for a pen that covers nothing.</summary>
    private Rect2? _covered;

    /// <summary>Whether it draws anything this frame, once its look's code has drawn: a pen that is hidden, or covers nothing and was asked for nothing, does not.</summary>
    internal bool Draws => Visible && (_covered is not null || _drawn.Count > 0);

    /// <summary>
    /// Begins a frame, drawn at update <paramref name="update"/> of the look clock: what it drew last is gone, no light has been
    /// asked for, and it covers <paramref name="covered"/>, and is given <paramref name="inputs"/> and the look's
    /// <paramref name="passes"/>, each as <c>pass_&lt;name&gt;</c> and the part of the room it lies over as <c>pass_&lt;name&gt;_area</c>,
    /// and where its data says it reads it, where the room is solid (<paramref name="solid"/>).
    /// </summary>
    /// <param name="covered">The rectangle it covers, in the room's pixels; null for a pen that covers nothing.</param>
    /// <param name="inputs">What every look's shader is given.</param>
    /// <param name="passes">The look's passes, by name, already drawn anew for the frame.</param>
    /// <param name="update">The updates of the look clock so far.</param>
    /// <param name="solid">Where the room is solid; null where no look of the room reads it.</param>
    internal void Begin(Rect2? covered, Inputs inputs, IReadOnlyDictionary<string, LookPass> passes, long update, LookSolid? solid)
    {
        _drawn.Clear();
        _carrying.Clear();
        _tint = Colors.White;
        _covered = covered;
        _update = update;
        _lights?.Begin(update);
        if (_shader is null)
            return;
        inputs.GiveTo(_shader);
        if (_data.ReadsSolid == true)
            (solid ?? throw new InvalidOperationException("A pen reads where the room is solid, and the room's looks hold none.")).GiveTo(_shader, ref _solidGiven);
        foreach ((string name, LookPass pass) in passes)
        {
            _shader.SetShaderParameter("pass_" + name, pass.Picture);
            _shader.SetShaderParameter("pass_" + name + "_area", pass.Area);
        }
    }

    /// <summary>Ends what its look's code draws of a frame: what was drawn with it is shown.</summary>
    internal void End() => QueueRedraw();

    /// <summary>
    /// The frame has been settled, the functions its look gives in the game's place called too, which may draw with it: each
    /// light not asked for in it fades or goes out (<see cref="LookLights.Settle"/>); and what was drawn is shared out, the pen
    /// drawing what was asked for before the first drawing that carries values, and its parts the rest, a part for each drawing
    /// that carries values and one for each run of drawings after them that carry none.
    /// </summary>
    internal void Settle()
    {
        _lights?.Settle();
        _carrying.Clear();
        int own = _drawn.FindIndex(drawn => drawn.Carried is not null);
        if (own < 0 && _parts.Count == 0)
            return;
        int used = 0;
        for (int from = own < 0 ? _drawn.Count : own; from < _drawn.Count; used++)
        {
            int to = from + 1;
            if (_drawn[from].Carried is null)
            {
                while (to < _drawn.Count && _drawn[to].Carried is null)
                    to++;
            }

            PartFor(used, _drawn[from].Carried ?? []).Show(_drawn, from, to);
            from = to;
        }

        for (int at = used; at < _parts.Count; at++)
            _parts[at].Show(_drawn, 0, 0);
    }

    /// <summary>
    /// The part at <paramref name="at"/> in order, given <paramref name="carried"/>: made where the frame asks for more parts than
    /// were kept, and made anew where it carried other values before; each value written only where it changed.
    /// </summary>
    /// <param name="at">Its place among the parts, no more than one past the last.</param>
    /// <param name="carried">The values, by the names of the shader's instance uniforms; empty for a part that carries none.</param>
    private Part PartFor(int at, IReadOnlyList<(StringName Name, Variant Value)> carried)
    {
        string names = string.Join(" ", carried.Select(value => value.Name.ToString()));
        if (at < _parts.Count && _parts[at].Names != names)
        {
            Part gone = _parts[at];
            _parts[at] = Made(names);
            gone.AddSibling(_parts[at]);
            gone.QueueFree();
        }
        else if (at == _parts.Count)
        {
            _parts.Add(Made(names));
            AddChild(_parts[at]);
        }

        Part part = _parts[at];
        for (int value = 0; value < carried.Count; value++)
        {
            if (!Equals(part.Given[value].Obj, carried[value].Value.Obj))
            {
                part.Given[value] = carried[value].Value;
                part.SetInstanceShaderParameter(carried[value].Name, carried[value].Value);
            }
        }

        return part;
    }

    /// <summary>A part that carries the values named <paramref name="names"/>, drawn with the pen's shader and lit as the pen is.</summary>
    /// <param name="names">The names, in order, parted by spaces; empty for none.</param>
    private Part Made(string names) => new()
    {
        Name = $"Part{_parts.Count}", Material = _shader, LightMask = LightMask, Names = names,
        Given = [.. Enumerable.Repeat(new Variant(), names.Length == 0 ? 0 : names.Split(' ').Length)],
    };

    /// <summary>A part of the pen: what it draws of the frame, drawn with the pen's shader, and the values it carries to it.</summary>
    private sealed partial class Part : Node2D
    {
        /// <summary>What it draws of the frame, in order; nothing for a part the frame does not need.</summary>
        private readonly List<Drawn> _run = [];

        /// <summary>The names of the values it carries, in the order they are given.</summary>
        public required string Names { get; init; }

        /// <summary>The values it was last given, in that order.</summary>
        public required Variant[] Given { get; init; }

        /// <summary>Draws <paramref name="drawn"/> from <paramref name="from"/> to before <paramref name="to"/>; drawn again only where it drew or draws something.</summary>
        /// <param name="drawn">All that was drawn with the pen this frame.</param>
        /// <param name="from">The place in it of the first it draws.</param>
        /// <param name="to">The place after the last it draws; <paramref name="from"/> for nothing.</param>
        public void Show(List<Drawn> drawn, int from, int to)
        {
            if (_run.Count == 0 && to == from)
                return;
            _run.Clear();
            for (int at = from; at < to; at++)
                _run.Add(drawn[at]);
            QueueRedraw();
        }

        /// <inheritdoc/>
        public override void _Draw() => DrawEach(this, _run);
    }


    /// <summary>
    /// What every look's shader is given each frame, each a uniform of its name where the shader has one: <c>view</c>, the
    /// part of the room the display shows (x, y, width, height, in the room's pixels); <c>room_size</c>;
    /// <c>player_body</c>, the player's body as a rectangle, and <c>player_speed</c>, in pixels an update;
    /// <c>liquid_surface</c>, how far down the room its liquid's surface lies, -1 where there is none;
    /// <c>light_left</c>, how much of the light the world's darkness leaves, and <c>light_shining</c>, the colour that
    /// undoes it, for what gives off light of its own. The look clock is the global uniform <c>game_time</c>.
    /// </summary>
    /// <param name="View">The part of the room the display shows (x, y, width, height), in the room's pixels.</param>
    /// <param name="RoomSize">How wide and how high the room is, in pixels.</param>
    /// <param name="PlayerBody">The player's body in the room (x, y, width, height), in its pixels.</param>
    /// <param name="PlayerSpeed">How fast the player moves across and down, in pixels an update.</param>
    /// <param name="LiquidSurface">How far down the room its liquid's surface lies; -1 where there is none.</param>
    /// <param name="LightLeft">How much of the light the world's darkness leaves, from 0 to 1.</param>
    /// <param name="LightShining">The colour that undoes that darkness.</param>
    public readonly record struct Inputs(Vector4 View, Vector2 RoomSize, Vector4 PlayerBody, Vector2 PlayerSpeed, float LiquidSurface, float LightLeft, Color LightShining)
    {
        /// <summary>Gives them to <paramref name="shader"/>, each as the uniform of its name.</summary>
        /// <param name="shader">The material of a pen or a pass; a uniform its shader has not is passed over.</param>
        public void GiveTo(ShaderMaterial shader)
        {
            shader.SetShaderParameter("view", View);
            shader.SetShaderParameter("room_size", RoomSize);
            shader.SetShaderParameter("player_body", PlayerBody);
            shader.SetShaderParameter("player_speed", PlayerSpeed);
            shader.SetShaderParameter("liquid_surface", LiquidSurface);
            shader.SetShaderParameter("light_left", LightLeft);
            shader.SetShaderParameter("light_shining", LightShining);
        }
    }

    /// <inheritdoc/>
    public override void _Draw()
    {
        if (_covered is { } covered)
            DrawRect(covered, Colors.White);
        int own = _drawn.FindIndex(drawn => drawn.Carried is not null);
        DrawEach(this, own < 0 ? _drawn : _drawn.GetRange(0, own));
    }

    /// <summary>Draws <paramref name="drawings"/> on <paramref name="on"/>, in order.</summary>
    /// <param name="on">The pen or a part of it, being drawn.</param>
    /// <param name="drawings">What is drawn.</param>
    private static void DrawEach(CanvasItem on, IEnumerable<Drawn> drawings)
    {
        foreach (Drawn drawn in drawings)
        {
            switch (drawn)
            {
                case DrawnRect rect:
                    on.DrawRect(rect.Rect, rect.Colour);
                    break;
                case DrawnPicture picture:
                    on.DrawTextureRectRegion(picture.Picture, picture.To, picture.From, picture.Tint);
                    break;
                case DrawnGlyph glyph:
                    on.DrawSetTransform(glyph.Baseline, 0, new Vector2(glyph.Scale, glyph.Scale));
                    on.DrawString(glyph.Font, Vector2.Zero, glyph.Character, HorizontalAlignment.Left, -1, glyph.Size, glyph.Tint);
                    on.DrawSetTransformMatrix(Transform2D.Identity);
                    break;
                default:
                    throw new InvalidOperationException($"A pen draws nothing as {drawn.GetType().Name}.");
            }
        }
    }

    /// <summary>The values the next drawing carries, taken for it; none where none were given.</summary>
    private IReadOnlyList<(StringName Name, Variant Value)>? TakeCarried()
    {
        if (_carrying.Count == 0)
            return null;
        (StringName Name, Variant Value)[] carried = [.. _carrying];
        _carrying.Clear();
        return carried;
    }

    /// <summary>Gives the pen's shader the uniform <paramref name="name"/>; an error for a pen with no shader.</summary>
    /// <param name="name">The uniform's name.</param>
    /// <param name="values">Its numbers, one to four.</param>
    private void SetValue(string name, IReadOnlyList<double> values) =>
        (_shader ?? throw new InvalidOperationException($"The pen has no shader to give \"{name}\" to.")).SetShaderParameter(name, ValueOf(name, values));

    /// <summary>What a shader is given for the uniform <paramref name="name"/> as <paramref name="values"/>: a <c>float</c>, or a <c>vec2</c>, <c>vec3</c> or <c>vec4</c>.</summary>
    /// <param name="name">The uniform's name, for what is said where the numbers are wrong.</param>
    /// <param name="values">Its numbers, one to four.</param>
    /// <exception cref="ArgumentException">There are none of them, or more than four.</exception>
    internal static Variant ValueOf(string name, IReadOnlyList<double> values) => values.Count switch
    {
        1 => (float)values[0],
        2 => new Vector2((float)values[0], (float)values[1]),
        3 => new Vector3((float)values[0], (float)values[1], (float)values[2]),
        4 => new Vector4((float)values[0], (float)values[1], (float)values[2], (float)values[3]),
        _ => throw new ArgumentException($"\"{name}\" is given {values.Count} numbers, and a shader's value is one, two, three or four."),
    };

    /// <summary>The numbers code gave a value as: the first, and each of the others it gave.</summary>
    /// <param name="first">The first number.</param>
    /// <param name="second">The second; null for none, and then none after it is taken.</param>
    /// <param name="third">The third; null for none, and then none after it is taken.</param>
    /// <param name="fourth">The fourth; null for none.</param>
    internal static double[] Numbers(double first, double? second, double? third, double? fourth) =>
        [first, .. new[] { second, third, fourth }.TakeWhile(number => number is not null).Select(number => number!.Value)];

    /// <summary>Draws a rectangle in one colour, this frame.</summary>
    /// <param name="x">How far across the room its left edge is.</param>
    /// <param name="y">How far down the room its top edge is.</param>
    /// <param name="width">How wide it is.</param>
    /// <param name="height">How high it is.</param>
    /// <param name="red">Its red, from 0 to 1.</param>
    /// <param name="green">Its green, from 0 to 1.</param>
    /// <param name="blue">Its blue, from 0 to 1.</param>
    /// <param name="alpha">How much of it is drawn over what lies beneath, from 0 to 1.</param>
    [ForMods]
    private void Rect(double x, double y, double width, double height, double red = 1, double green = 1, double blue = 1, double alpha = 1) =>
        _drawn.Add(new DrawnRect(new Rect2((float)x, (float)y, (float)width, (float)height), new Color((float)red, (float)green, (float)blue, (float)alpha)) { Carried = TakeCarried() });

    /// <summary>Draws a picture whole, in the tint set (<c>tint</c>), this frame.</summary>
    /// <param name="path">The picture, by its path: one of the game's, or of the mod's.</param>
    /// <param name="x">How far across the room its left edge is.</param>
    /// <param name="y">How far down the room its top edge is.</param>
    [ForMods]
    private void Picture(string path, double x, double y)
    {
        Texture2D picture = _content.LoadTexture(path);
        Vector2 size = picture.GetSize();
        _drawn.Add(new DrawnPicture(picture, new Rect2((float)x, (float)y, size), new Rect2(Vector2.Zero, size), _tint) { Carried = TakeCarried() });
    }

    /// <summary>Draws a part of a picture, in the tint set (<c>tint</c>), this frame.</summary>
    /// <param name="path">The picture, by its path: one of the game's, or of the mod's.</param>
    /// <param name="x">How far across the room the part's left edge is drawn.</param>
    /// <param name="y">How far down the room its top edge is drawn.</param>
    /// <param name="fromX">How far across the picture the part begins.</param>
    /// <param name="fromY">How far down the picture it begins.</param>
    /// <param name="width">How wide it is.</param>
    /// <param name="height">How high it is.</param>
    [ForMods]
    private void PicturePart(string path, double x, double y, double fromX, double fromY, double width, double height) =>
        _drawn.Add(new DrawnPicture(_content.LoadTexture(path), new Rect2((float)x, (float)y, (float)width, (float)height),
            new Rect2((float)fromX, (float)fromY, (float)width, (float)height), _tint) { Carried = TakeCarried() });

    /// <summary>
    /// Draws a picture a thing of the game showed where it was drawn, as the game showed it: its colours changed as the game
    /// changed them and mirrored as it was, in the tint set (<c>tint</c>), this frame.
    /// </summary>
    /// <param name="picture">The picture, as a look is handed it, as one of an enemy's as it died.</param>
    [ForMods]
    private void PictureSeen(SeenPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Rect2 place = picture.Place;
        _drawn.Add(new DrawnPicture(picture.Shown.Texture, place, new Rect2(Vector2.Zero, place.Size), _tint) { Carried = TakeCarried() });
    }

    /// <summary>
    /// Draws a part of a picture a thing of the game showed where that part was drawn, as the game showed it (<c>picture_seen</c>),
    /// in the tint set (<c>tint</c>), this frame.
    /// </summary>
    /// <param name="picture">The picture, as a look is handed it.</param>
    /// <param name="fromX">How far across the picture, as it was drawn, the part begins.</param>
    /// <param name="fromY">How far down it the part begins.</param>
    /// <param name="width">How wide the part is.</param>
    /// <param name="height">How high it is.</param>
    [ForMods]
    private void PictureSeenPart(SeenPicture picture, double fromX, double fromY, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var part = new Rect2((float)fromX, (float)fromY, (float)width, (float)height);
        _drawn.Add(new DrawnPicture(picture.Shown.Texture, new Rect2(picture.Place.Position + part.Position, part.Size), part, _tint) { Carried = TakeCarried() });
    }

    /// <summary>
    /// Draws a picture the look made of its own (<c>self:make_picture</c>) whole, in the tint set (<c>tint</c>), this frame: its
    /// shader reads it as it reads any picture it draws, a texel a pixel, and may stretch it over as much of the room as it needs.
    /// </summary>
    /// <param name="picture">The picture, as the look made it.</param>
    /// <param name="x">How far across the room its left edge is.</param>
    /// <param name="y">How far down the room its top edge is.</param>
    [ForMods]
    private void PictureMade(LookPicture picture, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Vector2 size = picture.Texture.GetSize();
        _drawn.Add(new DrawnPicture(picture.Texture, new Rect2((float)x, (float)y, size), new Rect2(Vector2.Zero, size), _tint) { Carried = TakeCarried() });
    }

    /// <summary>Draws words in the game's font, or another of its letterings, in the tint set (<c>tint</c>), this frame.</summary>
    /// <param name="text">The words, as they are to be written.</param>
    /// <param name="x">How far across the room they begin.</param>
    /// <param name="y">How far down the room their top lies.</param>
    /// <param name="lettering">The lettering they are written in, by its data file, as <c>messages/lettering/text_font.json</c>; nil for the game's font.</param>
    [ForMods]
    private void Words(string text, double x, double y, string? lettering = null)
    {
        LetterFont font = lettering is not null ? _letterings(lettering) : _font ?? throw new InvalidOperationException("The game has no font to write in.");
        float across = (float)x;
        IReadOnlyList<(StringName Name, Variant Value)>? carried = TakeCarried();
        for (int at = 0; at < text.Length; at++)
        {
            char character = text[at];
            if (at > 0)
                across += font.Kerned(text[at - 1], character);
            // Each colour of the letter is the lettering's font's drawing of it.
            if (character != ' ' && font.Has(character))
            {
                foreach (LabelSettings layer in font.Layers)
                {
                    _drawn.Add(new DrawnGlyph(layer.Font, character.ToString(), new Vector2(across, (float)y + layer.Font.GetAscent(layer.FontSize)), layer.FontSize, 1,
                        layer.FontColor * _tint) { Carried = carried });
                }
            }

            across += font.Advance(character);
        }
    }

    /// <summary>
    /// Draws one character in a font file, in the tint set (<c>tint</c>), this frame, so that a line can be written in part in a
    /// lettering of the mod's own, letter by letter. It is drawn with hard edges, so a font drawn on a grid of pixels stays on it at the size
    /// that makes a pixel of the grid one.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="font">The font, by its path: a TrueType or OpenType file of the mod's, a <c>.ttf</c> or an <c>.otf</c>.</param>
    /// <param name="x">How far across it begins.</param>
    /// <param name="y">How far down the line it stands on lies.</param>
    /// <param name="size">The size the font is drawn at.</param>
    /// <param name="scale">How many times as large what is drawn at that size is then shown.</param>
    /// <returns>Whether the font has the character: where it has not, nothing is drawn.</returns>
    /// <exception cref="ArgumentException">It is not one character.</exception>
    [ForMods]
    private bool Glyph(string character, string font, double x, double y, int size, double scale = 1)
    {
        if (FontWith(character, font) is not { } letters)
            return false;
        _drawn.Add(new DrawnGlyph(letters, character, new Vector2((float)x, (float)y), size, (float)scale, _tint) { Carried = TakeCarried() });
        return true;
    }

    /// <summary>
    /// How wide one character of a font file stands, drawn at a size (<c>glyph</c>): how far on the font has the next begin, so that a
    /// line can be laid as the font lays it, a space among it.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="font">The font, by its path, as <c>glyph</c> takes it.</param>
    /// <param name="size">The size the font is drawn at.</param>
    /// <returns>Its width; nil where the font has not the character.</returns>
    /// <exception cref="ArgumentException">It is not one character.</exception>
    [ForMods]
    private double? GlyphWidth(string character, string font, int size) =>
        FontWith(character, font)?.GetCharSize(System.Text.Rune.GetRuneAt(character, 0).Value, size).X;

    /// <summary>The font file at <paramref name="font"/>, where it has <paramref name="character"/>; none where it has not.</summary>
    /// <exception cref="ArgumentException">It is not one character.</exception>
    private FontFile? FontWith(string character, string font)
    {
        FontFile letters = _content.LoadFont(font);
        System.Text.Rune[] runes = [.. character.EnumerateRunes()];
        if (runes.Length != 1)
            throw new ArgumentException($"\"{character}\" is {runes.Length} characters, and a glyph is of one.");
        return letters.HasChar(runes[0].Value) ? letters : null;
    }

    /// <summary>
    /// Has a light shine this frame, lighting the room as the game's own lamps do, at the share every light is given and only
    /// while LIGHTING is on; it has no depth among the room's pictures. With SOFT FLASHES on it moves by a fifth of its
    /// strongest an update, the first light asked for in a frame being the first of the frame before, and one no longer asked
    /// for fades out.
    /// </summary>
    /// <param name="x">How far across the room its middle is.</param>
    /// <param name="y">How far down the room its middle is.</param>
    /// <param name="reach">How far it reaches from its middle, in pixels: across, for a flat oval.</param>
    /// <param name="strength">How strong it is, as the game's own lights are: the player's body glowing is 1.5, a lamp
    /// over lava 0.62.</param>
    /// <param name="red">Its red, from 0 to 1.</param>
    /// <param name="green">Its green, from 0 to 1.</param>
    /// <param name="blue">Its blue, from 0 to 1.</param>
    /// <param name="options">Whether it is a flat oval, how far it reaches down, whether the room casts shadows in it and whether it shows in the room's air; nil for a round light with none of these.</param>
    [ForMods]
    private void Light(double x, double y, double reach, double strength, double red = 1, double green = 1, double blue = 1, LightOptions? options = null)
    {
        if (_lights is null)
        {
            _lights = new LookLights(this, _world);
            _lights.Begin(_update);
        }

        _lights.Light(new Vector2((float)x, (float)y), new Color((float)red, (float)green, (float)blue), (float)strength, (float)reach, options);
    }

    /// <summary>Sets the tint pictures and words are drawn in from here on this frame; white, which leaves them as they are, as each frame begins.</summary>
    /// <param name="red">How much of their red is drawn, from 0 to 1.</param>
    /// <param name="green">How much of their green, from 0 to 1.</param>
    /// <param name="blue">How much of their blue, from 0 to 1.</param>
    /// <param name="alpha">How much of them is drawn over what lies beneath, from 0 to 1.</param>
    [ForMods]
    private void Tint(double red, double green, double blue, double alpha = 1) => _tint = new Color((float)red, (float)green, (float)blue, (float)alpha);

    /// <summary>
    /// Gives the next thing drawn with the pen a value of its own for its shader, for that drawing alone: the shader's
    /// <c>instance uniform</c> of the name. Each value given before the next drawing is carried by it; a drawing given none is
    /// drawn with every instance uniform as the shader sets it.
    /// </summary>
    /// <param name="name">The name of the shader's instance uniform.</param>
    /// <param name="first">The value, or its first number.</param>
    /// <param name="second">Its second number, for a <c>vec2</c>, <c>vec3</c> or <c>vec4</c>.</param>
    /// <param name="third">Its third number, for a <c>vec3</c> or <c>vec4</c>.</param>
    /// <param name="fourth">Its fourth number, for a <c>vec4</c>.</param>
    /// <exception cref="InvalidOperationException">The pen has no shader to carry values to.</exception>
    [ForMods]
    private void Carry(string name, double first, double? second = null, double? third = null, double? fourth = null)
    {
        if (_shader is null)
            throw new InvalidOperationException($"The pen has no shader to carry \"{name}\" to.");
        _carrying.RemoveAll(value => value.Name == name);
        _carrying.Add((name, ValueOf(name, Numbers(first, second, third, fourth))));
    }

    /// <summary>Gives the pen's shader a value, until it is given another.</summary>
    /// <param name="name">The name of the shader's uniform.</param>
    /// <param name="first">The value, or its first number.</param>
    /// <param name="second">Its second number, for a <c>vec2</c>, <c>vec3</c> or <c>vec4</c>.</param>
    /// <param name="third">Its third number, for a <c>vec3</c> or <c>vec4</c>.</param>
    /// <param name="fourth">Its fourth number, for a <c>vec4</c>.</param>
    [ForMods]
    private void Set(string name, double first, double? second = null, double? third = null, double? fourth = null) =>
        SetValue(name, Numbers(first, second, third, fourth));

    /// <summary>
    /// A number the pen's shader has now: as the look's data gives it, what an option of the mod's lays over that among it, until it is
    /// given another (<c>set</c>). So an option that gives a pen a value says it to the look's code too.
    /// </summary>
    /// <param name="name">The name of the shader's uniform.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ArgumentException">The shader has been given no such value, or one of more than one number.</exception>
    [ForMods]
    private double Value(string name) =>
        (_shader ?? throw new InvalidOperationException($"The pen has no shader to have a \"{name}\".")).GetShaderParameter(name) is { VariantType: Variant.Type.Float } value
            ? value.AsDouble() : throw new ArgumentException($"The pen's shader has been given no \"{name}\" of one number.");

    /// <summary>Whether it is shown: what it draws is not while it is not.</summary>
    [ForMods(Settable = true)]
    private bool Shown
    {
        get => Visible;
        set => Visible = value;
    }
}
