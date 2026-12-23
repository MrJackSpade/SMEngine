using Engine.Looks;
using Engine.Mods;

namespace Engine.Ui;

/// <summary>A countdown over play as a look of the HUD sees it that draws in its place (#5311): what is left of it, and nothing to change.</summary>
/// <param name="hud">The HUD that shows it, with which this view of it goes.</param>
/// <param name="countdown">The countdown, whose time left is read each time the look asks.</param>
[ModKind("seen_countdown", ForLooks = true)]
public sealed partial class SeenCountdown(GameHud hud, Engine.Core.PlayCountdown countdown) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => hud;

    /// <summary>What is left of it, in hundredths of a second.</summary>
    [ForMods]
    private int Left => countdown.Remaining;
}
