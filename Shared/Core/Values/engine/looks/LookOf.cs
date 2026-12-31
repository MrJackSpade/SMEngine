namespace Engine.Values;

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

    /// <summary>
    /// The screen over play (#5930): it is shown with whatever HUD is shown, in whatever room play is in, and is no style of it, as
    /// what a mod's online code receives is drawn over everything, a chat among it. Its pens draw at [the HUD's depths](names.md#hud-depths),
    /// in the HUD's pixels.
    /// </summary>
    Screen,

    /// <summary>
    /// The pause screen's map page (#5932): it is shown over the map while the page is, and its code is asked to <c>draw_map</c>
    /// each frame, given where the map lies, so that it may mark places on it. Its pens draw in the page's pixels.
    /// </summary>
    PauseMap,
}
