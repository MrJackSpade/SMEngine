using Engine.Mods;
using Engine.Shared;
using Engine.World;

namespace Engine.Looks;

/// <summary>A thing a room places as a look sees it (#5311), as a vent a look draws in place of: where it is and what it is, and nothing to change.</summary>
/// <param name="thing">The thing seen, as the room placed it.</param>
[ModKind("seen_object", ForLooks = true)]
public sealed partial class SeenObject(RoomObject thing) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => thing;

    /// <summary>Its id (#5936): the same in every game played with the same mods, so that one game can name it to another; -1 for one in no world's room.</summary>
    [ForMods]
    private long Id => thing.Id;

    /// <summary>Where the thing is in the room.</summary>
    [ForMods]
    private PixelPosition Position => thing.Position;

    /// <summary>The thing's definition, by its file's path, as <c>objects/ceres_steam_up.json</c>.</summary>
    [ForMods]
    private string Definition => thing.DataFile;
}
