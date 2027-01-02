namespace Engine.Values;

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
