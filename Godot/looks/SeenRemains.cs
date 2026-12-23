using Engine.Actors;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Looks;

/// <summary>
/// What an enemy left where it died as a look sees it (#5311), as remains a look draws in place of (<c>draw_</c> and the name of
/// its death's file): where they lie, where the middle of the picture they show is, and whether something of the game's shows
/// the death another way, and nothing to change.
/// </summary>
/// <param name="remains">The remains seen, lying in the room.</param>
[ModKind("seen_remains", ForLooks = true)]
public sealed partial class SeenRemains(Remains remains) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => remains;

    /// <summary>Where the remains lie in the room: where the enemy stood as it died, as its death is told.</summary>
    [ForMods]
    private PixelPosition Position => remains.Position;

    /// <summary>Where the middle of the picture the remains show now is in the room; where they lie while they show none.</summary>
    [ForMods]
    private PixelPosition Middle => new(Pixels.FromNumber(remains.ShownMiddle.X), Pixels.FromNumber(remains.ShownMiddle.Y));

    /// <summary>
    /// Whether the death is shown crumbling to dust in place of the remains' pictures, as the game shows the death of an enemy a
    /// great blast kills while its effects in depth are shown: settled within the update the enemy died in, before a
    /// look draws.
    /// </summary>
    [ForMods]
    private bool Crumbles => remains.Crumbles;
}
