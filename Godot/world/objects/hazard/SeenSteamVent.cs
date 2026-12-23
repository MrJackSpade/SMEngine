using Engine.Looks;
using Engine.Mods;
using Engine.Shared;

namespace Engine.World.Objects;

/// <summary>
/// A steam vent as a look that draws in its place sees it (#5311, <c>draw_ceres_steam_up</c> and the rest): where it is, what it
/// is, whether it jets now and which way, as the vent knows it (<see cref="SteamVent"/>), and nothing to change.
/// </summary>
/// <param name="vent">The vent seen, asked anew each time the look asks.</param>
[ModKind("seen_steam_vent", ForLooks = true)]
public sealed partial class SeenSteamVent(SteamVent vent) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => vent;

    /// <summary>Where the vent is in the room: the middle of its mouth, where its jet leaves from.</summary>
    [ForMods]
    private PixelPosition Position => vent.Position;

    /// <summary>The vent's definition, by its file's path, as <c>objects/ceres_steam_up.json</c>.</summary>
    [ForMods]
    private string Definition => vent.DataFile;

    /// <summary>Whether it jets now: its timeline shows its jet, bursting, lengthening or full, and not its plume drifting off or its rest.</summary>
    [ForMods]
    private bool Jets => vent.Jetting;

    /// <summary>How far across a step its jet points: -1 left, 1 right, nought up or down; nil while it shows nothing.</summary>
    [ForMods]
    private double? WayX => vent.Way?.X;

    /// <summary>How far down a step its jet points: -1 up, 1 down, nought left or right; nil while it shows nothing.</summary>
    [ForMods]
    private double? WayY => vent.Way?.Y;
}
