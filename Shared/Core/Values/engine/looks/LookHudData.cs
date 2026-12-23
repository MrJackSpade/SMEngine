namespace Engine.Values;

/// <summary>
/// What a look of the HUD is as a style of it: the name the player chooses it by, and how the game lays out its own HUD for it.
/// The game draws the energy, what is carried, the map and the countdown as with its own style over the room, and the look's
/// pens draw under it, with it and over it.
/// </summary>
[Engine.Json.JsonSerializable]
public sealed partial class LookHudData
{
    /// <summary>What the player knows the style by, in the menu: the name of some of the game's words or of the mod's own, from its <c>languages</c> folder, or the words themselves.</summary>
    public string Name { get; set; } = "";

    /// <summary>How much further in from the display's edges the HUD is laid than with the game's own styles, in pixels, each way.</summary>
    public int Inset { get; set; }

    /// <summary>Whether the energy and what is carried are drawn with a faint glow of their own about them; not where it is left out.</summary>
    public bool? Glows { get; set; }

    /// <summary>Where an escape's countdown stands; where it is left out, it comes to rest as with the game's own styles.</summary>
    public LookHudCountdownData? Countdown { get; set; }

    /// <summary>Whether the band MODERN BANNERS shows messages on is curved, as glass seen from within; flat where it is left out.</summary>
    public bool? CurvesBanners { get; set; }

    /// <summary>Whether that band darkens the corners of the display while it shows, as with the game's own styles; so where it is left out.</summary>
    public bool? DarkensBanners { get; set; }

    /// <summary>
    /// The messages that a station's work is done, each by its name, that the look tells of itself. The game leaves such a message
    /// out only where a mod answers the decision <c>hud_tells_work_done</c> yes too, since play goes on without waiting for it.
    /// </summary>
    public List<string>? TellsDone { get; set; }
}

/// <summary>Where an escape's countdown stands with a mod's style of the HUD.</summary>
[Engine.Json.JsonSerializable]
public sealed partial class LookHudCountdownData
{
    /// <summary>How far down it lies at the top of the display's middle.</summary>
    public int Top { get; set; }

    /// <summary>How far down it lies under the map, where the icons of what is carried have the middle.</summary>
    public int UnderMap { get; set; }
}
