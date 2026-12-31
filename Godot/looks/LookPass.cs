using Engine.Content;
using Engine.Mods;
using Godot;
using Engine.Values;

namespace Engine.Looks;

/// <summary>
/// A pass of a look's (#5311): a picture of its own, so many cells across and down, that its shader draws anew from what it
/// drew before, each frame in which play has moved on, as a surface's waves or a trail are worked out. It is two pictures
/// taken in turn, the one drawn last read as <c>last</c> while the other is drawn; nothing of it is read back from the
/// graphics card. Its shader is given what every look's is (<see cref="LookPen.Inputs"/>), <c>steps</c>, the updates of the
/// look clock since it was last drawn, <c>pass_area</c>, the part of the room it lies over now (x, y, width, height), and
/// <c>last_area</c>, the part it lay over as it was last drawn, so that what moves with the view is carried with it; and the
/// pictures of the other passes of its look its data says it reads, as a pen's shader is.
/// </summary>
/// <remarks>
/// A pass whose data gives it rounds is drawn that many times for each update since it was last drawn, all in the frame, each
/// round drawing a picture of its own from the one the round before drew: Godot draws a frame's pictures of its own in the
/// order they came into the tree, so the pass holds a picture for each round of a frame and one more, drawn first to last, the
/// first round reading the last picture of the frame before, which is never drawn before it. One more update in a frame than
/// it has pictures for makes the pictures it lacks, kept from then on; its look then has its passes come into the tree again in
/// its data's order (<see cref="Grew"/>), so that a pass that reads another still finds it drawn before it.
/// A pass at rest (<see cref="Resting"/>) is not drawn: one that begins so has no pictures until it is first drawn.
/// What reads it meanwhile, and its own first round after, reads a clear picture.
/// </remarks>
[ModKind("pass", ForLooks = true)]
public sealed partial class LookPass : Node
{
    /// <summary>The clear pictures passes at rest are read as, by their size, each made once.</summary>
    private static readonly Dictionary<Vector2I, Texture2D> Clear = [];

    /// <summary>The pictures it is drawn into, one from another: two, or with rounds, one more than the most rounds a frame has asked for; none for one at rest from the first.</summary>
    private readonly List<SubViewport> _pictures = [];

    /// <summary>The material each picture is drawn with, in the same order, each given its own values.</summary>
    private readonly List<ShaderMaterial> _shaders = [];

    /// <summary>What the look's data gives of it.</summary>
    private readonly LookPassData _data;

    /// <summary>Its shader, which every picture's material shares.</summary>
    private readonly Shader _shader;

    /// <summary>The place in <see cref="_pictures"/> of the picture drawn last.</summary>
    private int _drawnLast;

    /// <summary>The values its code gave its shader, by name, to give a picture made after them too.</summary>
    private readonly Dictionary<string, Variant> _given = new(StringComparer.Ordinal);

    /// <summary>The picture of where the room is solid each of its shaders was last handed; none before it is, or for a pass that does not read it.</summary>
    private readonly List<Texture2D?> _solidGiven = [];

    /// <summary>What of the room's tiles each of its shaders was last handed; none for a pass that does not read them.</summary>
    private readonly List<LookTiles.Handed> _tilesGiven = [];

    /// <summary>What <see cref="Area"/> gives; nothing until it is first drawn.</summary>
    private Vector4 _lastArea;

    /// <summary>Whether it has been drawn, so that there is a part of the room it lay over last.</summary>
    private bool _drawnOnce;

    /// <summary>Whether it has rested since it was last drawn, so that it is read as clear until it is drawn again, and begins from that.</summary>
    private bool _rested;

    /// <summary>The pass <paramref name="data"/> gives, its shader read through <paramref name="content"/>, taking in what it does of <paramref name="pieces"/>.</summary>
    /// <param name="data">Its size, its shader and what its shader reads, as the look's data gives them.</param>
    /// <param name="content">The library the shader is read through.</param>
    /// <param name="pieces">The parts of shaders its own may take in, each by its name.</param>
    /// <exception cref="ArgumentException">It is no size, a value is given no number or more than four, or it is drawn fewer than one round an update.</exception>
    /// <exception cref="ContentException">Its shader cannot be read or does not compile.</exception>
    public LookPass(LookPassData data, ContentLibrary content, IReadOnlyDictionary<string, string> pieces)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(content);
        if (data.Width <= 0 || data.Height <= 0)
            throw new ArgumentException($"A pass is {data.Width} cells across and {data.Height} down, and is at least one each way.");
        if (data.Rounds is < 1)
            throw new ArgumentException($"A pass is drawn {data.Rounds} rounds an update, and is drawn at least one.");
        _data = data;
        _shader = LookShaders.Kept(content, data.Shader, pieces);
        Resting = _rested = data.AtRest == true;
        if (Resting)
            return;
        // Two pictures taken in turn; with rounds, one for each round of an update and one more.
        for (int at = 0; at < (data.Rounds ?? 1) + 1; at++)
            AddPicture();
    }

    /// <summary>The names of the other passes of its look whose pictures its shader reads.</summary>
    internal IReadOnlyList<string> Reads => _data.Reads ?? [];

    /// <summary>What it covers of the room.</summary>
    internal PenCovers Covers => _data.Covers;

    /// <summary>The picture it drew last, which a pen's shader reads; a clear one while it rests or before it is first drawn.</summary>
    internal Texture2D Picture => _rested || !_drawnOnce ? ClearOf(new Vector2I(_data.Width, _data.Height)) : _pictures[_drawnLast].GetTexture();

    /// <summary>The clear picture of <paramref name="cells"/>.</summary>
    /// <param name="cells">How many cells across and down it is.</param>
    private static Texture2D ClearOf(Vector2I cells)
    {
        if (!Clear.TryGetValue(cells, out Texture2D? clear))
            Clear[cells] = clear = ImageTexture.CreateFromImage(Image.CreateEmpty(cells.X, cells.Y, false, Image.Format.Rgba8));
        return clear;
    }

    /// <summary>The part of the room it lies over as it was drawn last (x, y, width, height).</summary>
    internal Vector4 Area => _lastArea;

    /// <summary>Whether it made pictures as it was last drawn, which come into the tree after every picture of the passes after it.</summary>
    internal bool Grew { get; private set; }

    /// <summary>Makes one more picture, its shader given what each is given from the first.</summary>
    private void AddPicture()
    {
        var shader = new ShaderMaterial { Shader = _shader };
        var cells = new Vector2I(_data.Width, _data.Height);
        var picture = new SubViewport
        {
            Name = $"Picture{_pictures.Count}", Size = cells, TransparentBg = true, Disable3D = true, UseHdr2D = _data.Precise == true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        picture.AddChild(new ColorRect { Name = "Cells", Size = cells, Material = shader });
        AddChild(picture);
        foreach ((string name, List<double> values) in _data.Values ?? [])
            shader.SetShaderParameter(name, LookPen.ValueOf(name, values));
        foreach ((string name, Variant value) in _given)
            shader.SetShaderParameter(name, value);
        _pictures.Add(picture);
        _shaders.Add(shader);
        _solidGiven.Add(null);
        _tilesGiven.Add(new LookTiles.Handed());
    }

    /// <summary>
    /// Draws it anew this frame, from what it drew last, for <paramref name="steps"/> updates of the look clock, lying over
    /// <paramref name="area"/> of the room, its shader given <paramref name="inputs"/>, where its data says it reads them, where the
    /// room is solid (<paramref name="solid"/>) and the room's tiles as they are drawn (<paramref name="tiles"/>), and the pictures
    /// of the passes of its look it reads, of <paramref name="passes"/>:
    /// once, or with rounds, that many for each update. One at rest is not drawn.
    /// </summary>
    /// <param name="steps">How many updates have passed since it was last drawn, one or more.</param>
    /// <param name="area">The part of the room, in the room's pixels.</param>
    /// <param name="inputs">What every look's shader is given.</param>
    /// <param name="solid">Where the room is solid; null where no look of the room reads it.</param>
    /// <param name="tiles">The room's tiles; null where no look of the room reads them.</param>
    /// <param name="passes">The look's passes, by name, those before it in the look's data drawn already this frame.</param>
    internal void Advance(int steps, Rect2 area, LookPen.Inputs inputs, LookSolid? solid, LookTiles? tiles, IReadOnlyDictionary<string, LookPass> passes)
    {
        var now = new Vector4(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y);
        Grew = false;
        if (Resting)
        {
            (_rested, _drawnOnce) = (true, false);
            return;
        }

        Texture2D last = Picture;
        _rested = false;
        if (_data.Rounds is not { } rounds)
        {
            HavePictures(2);
            int next = 1 - _drawnLast;
            Draw(next, last, steps, now, _drawnOnce ? _lastArea : now, inputs, solid, tiles, passes);
            (_drawnLast, _lastArea, _drawnOnce) = (next, now, true);
            return;
        }

        // Drawn into pictures one after another from the first, or from the second where the first holds the last drawn.
        int draws = rounds * steps, first = _drawnLast == 0 ? 1 : 0;
        HavePictures(first + draws);
        Vector4 lastArea = _drawnOnce ? _lastArea : now;
        for (int round = 0; round < draws; round++)
        {
            int at = first + round;
            ShaderMaterial shader = _shaders[at];
            shader.SetShaderParameter("pass_round", round);
            shader.SetShaderParameter("pass_rounds", draws);
            Draw(at, last, steps, now, round == 0 ? lastArea : now, inputs, solid, tiles, passes);
            last = _pictures[at].GetTexture();
        }

        (_drawnLast, _lastArea, _drawnOnce) = (first + draws - 1, now, true);
    }

    /// <summary>Makes the pictures it lacks of <paramref name="count"/>.</summary>
    /// <param name="count">How many it needs.</param>
    private void HavePictures(int count)
    {
        while (_pictures.Count < count)
        {
            AddPicture();
            Grew = true;
        }
    }

    /// <summary>Has the picture <paramref name="at"/> drawn this frame from <paramref name="last"/>, its shader given what a drawing of the pass is.</summary>
    /// <param name="at">The picture's place in <see cref="_pictures"/>.</param>
    /// <param name="last">The picture the pass drew before it, which its shader reads as <c>last</c>.</param>
    /// <param name="steps">How many updates have passed since the pass was last drawn.</param>
    /// <param name="now">The part of the room it lies over now (x, y, width, height).</param>
    /// <param name="lastArea">The part of the room <paramref name="last"/> lay over.</param>
    /// <param name="inputs">What every look's shader is given.</param>
    /// <param name="solid">Where the room is solid; null where no look of the room reads it.</param>
    /// <param name="tiles">The room's tiles; null where no look of the room reads them.</param>
    /// <param name="passes">The look's passes, by name.</param>
    private void Draw(int at, Texture2D last, int steps, Vector4 now, Vector4 lastArea, LookPen.Inputs inputs, LookSolid? solid, LookTiles? tiles, IReadOnlyDictionary<string, LookPass> passes)
    {
        ShaderMaterial shader = _shaders[at];
        shader.SetShaderParameter("last", last);
        shader.SetShaderParameter("steps", steps);
        shader.SetShaderParameter("pass_area", now);
        shader.SetShaderParameter("last_area", lastArea);
        inputs.GiveTo(shader);
        if (_data.ReadsSolid == true)
        {
            Texture2D? given = _solidGiven[at];
            (solid ?? throw new InvalidOperationException("A pass reads where the room is solid, and the room's looks hold none.")).GiveTo(shader, ref given);
            _solidGiven[at] = given;
        }

        if (_data.ReadsTiles == true)
            (tiles ?? throw new InvalidOperationException("A pass reads the room's tiles, and the room's looks hold none.")).GiveTo(shader, _tilesGiven[at]);

        foreach (string name in _data.Reads ?? [])
        {
            LookPass read = passes[name];
            shader.SetShaderParameter("pass_" + name, read.Picture);
            shader.SetShaderParameter("pass_" + name + "_area", read.Area);
        }

        _pictures[at].RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    /// <summary>
    /// Whether it rests: it is not drawn, and what reads it reads a clear picture, from the next frame in which play has moved on. Set
    /// to false it is drawn again from then on, beginning from a clear picture. A pass whose work shows only at times, as a blast's
    /// gas, rests between them, as a pass is otherwise drawn all the while its room is in play. As the room is entered it is what the
    /// look's data says (<c>at_rest</c>).
    /// </summary>
    [ForMods(Settable = true)]
    private bool Resting { get; set; }

    /// <summary>Gives the pass's shader a value, until it is given another.</summary>
    /// <param name="name">The name of the shader's uniform.</param>
    /// <param name="first">The value, or its first number.</param>
    /// <param name="second">Its second number, for a <c>vec2</c>, <c>vec3</c> or <c>vec4</c>.</param>
    /// <param name="third">Its third number, for a <c>vec3</c> or <c>vec4</c>.</param>
    /// <param name="fourth">Its fourth number, for a <c>vec4</c>.</param>
    [ForMods]
    private void Set(string name, double first, double? second = null, double? third = null, double? fourth = null)
    {
        Variant value = LookPen.ValueOf(name, LookPen.Numbers(first, second, third, fourth));
        _given[name] = value;
        foreach (ShaderMaterial shader in _shaders)
            shader.SetShaderParameter(name, value);
    }

    /// <summary>
    /// Gives the pass's shader a picture the look made of its own (<c>self:make_picture</c>) to read, until it is given another:
    /// so many numbers worked out once on the computer that it works from, read a texel a pixel.
    /// </summary>
    /// <param name="name">The name of the shader's <c>sampler2D</c> uniform.</param>
    /// <param name="picture">The picture, as the look made it.</param>
    [ForMods]
    private void SetPicture(string name, LookPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        _given[name] = picture.Texture;
        foreach (ShaderMaterial shader in _shaders)
            shader.SetShaderParameter(name, picture.Texture);
    }
}
