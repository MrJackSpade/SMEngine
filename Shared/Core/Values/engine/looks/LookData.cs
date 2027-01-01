namespace Engine.Values;

/// <summary>
/// A look (#5311): a folder of a mod, <c>looks/&lt;name&gt;/</c>, whose <c>look.json</c> this is. It says what the look is a
/// look of, the pens it draws with, each at a depth and with a shader of its own, and the file of its code, where it has
/// any. A look sees the game and never changes it, so it stays on while play is held to the game's own.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class LookData
{
    /// <summary>What it is a look of.</summary>
    public LookOf Of { get; set; }

    /// <summary>For a look of the HUD, what it is as a style of the HUD; none for a look of anything else.</summary>
    public LookHudData? Hud { get; set; }

    /// <summary>The rooms it is a look of, each by its file's path; none for every room of the areas it names, or every room.</summary>
    public List<string>? Rooms { get; set; }

    /// <summary>The areas of whose rooms it is a look, each by its name; none for every area.</summary>
    public List<string>? Areas { get; set; }

    /// <summary>
    /// What the display must be for it to be shown: each of [the display's conditions](names.md#display-conditions) by its
    /// name, with whether it must be so or must not. None for whatever the display is.
    /// </summary>
    public Dictionary<string, bool>? Display { get; set; }

    /// <summary>The pens it draws with, each by a name of its own, which its code asks for it by.</summary>
    public Dictionary<string, LookPenData> Pens { get; set; } = [];

    /// <summary>
    /// Its passes, each by a name of its own: pictures of its own that a shader draws anew from what it drew the frame
    /// before, as a surface's waves or a trail are worked out, which its pens' shaders read. None for a look with none.
    /// </summary>
    public Dictionary<string, LookPassData>? Passes { get; set; }

    /// <summary>The file of its code, by its path: one in its own folder, under <c>looks/</c>. None for a look that is data and shaders alone.</summary>
    public string? Code { get; set; }
}

/// <summary>What a look is a look of.</summary>
public enum LookOf
{
    /// <summary>Rooms: it is shown in each room it names, as the room is entered, and goes as the room is left.</summary>
    Rooms,

    /// <summary>
    /// The HUD: it is a style of the HUD the player chooses in the menu beside the game's own, shown while it is the one chosen, in
    /// whatever room play is in. Its pens draw at [the HUD's depths](names.md#hud-depths), in the HUD's pixels.
    /// </summary>
    Hud,

    /// <summary>
    /// A message: it is shown with each message shown on the band of MODERN BANNERS, whatever the HUD, made as the message is and
    /// gone with it. Its pens draw [in the band's words](names.md#message-depths), in the pixels of the standard screen.
    /// </summary>
    Message,
}

/// <summary>
/// A pen of a look's: what it draws with at one depth among the room's pictures. It draws with its shader, where it has one,
/// what it covers, and whatever the look's code draws with it.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class LookPenData
{
    /// <summary>Where it draws among the room's pictures: one of [the depths a look draws at](names.md#look-depths), just in front of what lies there; or, for a look of the HUD, one of [the HUD's](names.md#hud-depths), and for a look of a message [a message's](names.md#message-depths).</summary>
    public string Depth { get; set; } = "";

    /// <summary>The shader it draws with, by its file's path: a shader in Godot's shading language in the look's own folder, a <c>.gdshader</c>. None to draw as it is told.</summary>
    public string? Shader { get; set; }

    /// <summary>
    /// The kinds of light that fall on what it draws, each one of [the kinds there are](names.md#look-light-kinds): the room's own
    /// alone where it is left out, and none for an empty list, as none falls on the picture far behind the room.
    /// </summary>
    public List<string>? LitBy { get; set; }

    /// <summary>What it covers with its shader each frame without being told to; none for a pen that draws only what the look's code draws with it.</summary>
    public PenCovers? Covers { get; set; }

    /// <summary>
    /// Whether its shader reads the picture beneath it at its depth (<c>hint_screen_texture</c>), which is copied for it; not where it
    /// is left out. Of a look of the HUD one pen may, at <c>under_hud</c>: what is beneath it is the room as it is drawn, with what the
    /// look's pens before it drew there, and none of the HUD, which is drawn in a picture of its own.
    /// </summary>
    public bool? ReadsBeneath { get; set; }

    /// <summary>
    /// In place of reading the picture beneath it at its own depth, the depth whose picture its shader reads
    /// (<c>hint_screen_texture</c>): one of [the depths a look draws at](names.md#look-depths) drawn before its own, at which the
    /// picture is copied for it, as a pen there that reads beneath would have it copied; the copy is shared by the pens of its look
    /// that read the same depth. The copy is kept, and put back just before the pen is drawn, so what copies the picture beneath
    /// between, another look's pen or the game's own, does not change what it reads. None for a pen that reads no other depth's
    /// picture.
    /// </summary>
    public string? ReadsBeneathAt { get; set; }

    /// <summary>
    /// Whether its shader is given where the room is solid, a texel a tile (<c>look:solid</c>), made for the room once and shared
    /// by every pen and pass that asks; not where it is left out.
    /// </summary>
    public bool? ReadsSolid { get; set; }

    /// <summary>
    /// For a look of the HUD, whether its shader is given the HUD as the game draws it, with what the look draws on it, as the
    /// picture <c>hud_picture</c>, as large as the display: the HUD is then drawn in that picture alone, for the pen to show. Not
    /// where it is left out.
    /// </summary>
    public bool? ReadsHud { get; set; }

    /// <summary>
    /// What its shader is given at first, each by the name of its uniform: one number for a <c>float</c>, or two, three or four
    /// for a <c>vec2</c>, a <c>vec3</c> or a <c>vec4</c>, always as a list.
    /// </summary>
    public Dictionary<string, List<double>>? Values { get; set; }
}

/// <summary>
/// A pass of a look's: a picture of its own, so many cells across and down, that its shader draws anew each frame in which
/// play has moved on, from what it drew before (<c>last</c>), as a simulation steps. It lies over a part of the room, which
/// its shader and every pen of the look are told, and every pen's shader reads it as <c>pass_&lt;name&gt;</c>.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class LookPassData
{
    /// <summary>The shader that draws it, by its file's path: a canvas shader in the look's own folder, a <c>.gdshader</c>.</summary>
    public string Shader { get; set; } = "";

    /// <summary>How many cells across it is.</summary>
    public int Width { get; set; }

    /// <summary>How many cells down it is.</summary>
    public int Height { get; set; }

    /// <summary>The part of the room it lies over: what the display shows, which moves with the view, or the whole room.</summary>
    public PenCovers Covers { get; set; }

    /// <summary>
    /// The rooms of its look's it is made in, each by its file's path, as the look's own are named: none for every room the look is
    /// shown in. In any other it is not made, drawn or handed to a shader, and its look's code asks for it there in vain.
    /// </summary>
    public List<string>? Rooms { get; set; }

    /// <summary>Whether each cell holds more than 8 bits a colour, as a simulation needs that adds small amounts up; not where it is left out.</summary>
    public bool? Precise { get; set; }

    /// <summary>Whether its shader is given where the room is solid, a texel a tile (<c>look:solid</c>), as a pen's is; not where it is left out.</summary>
    public bool? ReadsSolid { get; set; }

    /// <summary>
    /// Whether its shader is given the room's tiles and the picture laid behind it as the game draws them (<c>look:tiles</c>),
    /// made for the room once and shared by every pass that asks; not where it is left out.
    /// </summary>
    public bool? ReadsTiles { get; set; }

    /// <summary>What its shader is given at first, each by the name of its uniform, as a pen's are.</summary>
    public Dictionary<string, List<double>>? Values { get; set; }

    /// <summary>
    /// How many rounds it is drawn for each update of the look clock, each round from the picture the round before drew, its
    /// shader told which round of the frame it is (<c>pass_round</c>, from nought) and how many the frame draws
    /// (<c>pass_rounds</c>): as a simulation that settles a field takes several steps a frame. Where it is left out it is
    /// drawn once a frame, however many updates the frame played (<c>steps</c>).
    /// </summary>
    public int? Rounds { get; set; }

    /// <summary>
    /// Whether it rests until its look's code has it drawn (<c>pass:set_resting</c>): its pictures are not made as the room is entered,
    /// and it is not drawn. Where it is left out it is drawn from the first.
    /// </summary>
    public bool? AtRest { get; set; }

    /// <summary>
    /// The other passes of its look whose pictures its shader reads, each by its name, as <c>pass_&lt;name&gt;</c> and the part
    /// of the room it lies over as <c>pass_&lt;name&gt;_area</c>, as a pen's does: one before it in the look's data as drawn this
    /// frame, one after it as drawn the frame before. None where it reads none.
    /// </summary>
    public List<string>? Reads { get; set; }
}

/// <summary>What a pen covers with its shader each frame without being told to.</summary>
public enum PenCovers
{
    /// <summary>All of the room the display shows.</summary>
    View,

    /// <summary>The whole room.</summary>
    Room,
}
