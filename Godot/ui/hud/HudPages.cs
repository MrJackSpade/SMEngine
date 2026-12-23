using Engine.Mods;

namespace Engine.Ui;

/// <summary>The pages of words shown in the style of the HUD, by the name a look of the HUD is told each by (#5311).</summary>
[ModNames("Pages in the HUD's style")]
public static class HudPages
{
    /// <summary>The game over page: its title, its picture, its lines, and each answer with the cursor's place beside
    /// it.</summary>
    public const string GameOver = "game_over";

    /// <summary>The warning as an escape begins: its heading, and then the words that are typed under it.</summary>
    public const string EscapeWarning = "ceres_warning";

    /// <summary>The map of a saved game as it is loaded: the planet, the map of the area saved in, the time played and
    /// the player's energy, and the answers.</summary>
    public const string SaveMap = "save_map";
}
