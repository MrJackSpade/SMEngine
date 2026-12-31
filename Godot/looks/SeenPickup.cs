using Engine.Actors;
using Engine.Mods;

namespace Engine.Looks;

/// <summary>
/// A drop lying in the room as a look sees it (#5311), as one a look draws in place of (<c>draw_pickup</c>): what of the room
/// it takes up, the picture it shows now and where, whether that picture is its flash, and how long it has left, and
/// nothing to change.
/// </summary>
/// <param name="pickup">The drop seen, lying in the room.</param>
[ModKind("seen_pickup", ForLooks = true)]
public sealed partial class SeenPickup(Pickup pickup) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => pickup;

    /// <summary>Its id (#5936): the same in every game played with the same mods, so that one game can name it to another; -1 for one in no world's room.</summary>
    [ForMods]
    private long Id => pickup.Id;

    /// <summary>The rectangle of the room the drop takes up, as a look is told it as the drop is taken or runs out (<see cref="ThingFacts.Body"/>).</summary>
    [ForMods]
    private LookRect Body => LookRect.Of(pickup.Area);

    /// <summary>The picture the drop shows now, by its path, which a pen draws as it is (<c>pen:picture</c>); empty while it shows none.</summary>
    [ForMods]
    private string Picture => pickup.ShownPicture;

    /// <summary>
    /// The picture the drop shows now as a picture a look is handed (<c>seen_picture</c>), fixed as it is now, which a pen draws as
    /// the game shows it and which says the colour of each of its pixels as shown, both worked out on the computer from the
    /// picture's file; nil while it shows none.
    /// </summary>
    [ForMods]
    private SeenPicture? PictureSeen => pickup.ShownSeen;

    /// <summary>Where the picture the drop shows now lies in the room, in whole pixels, and its size; nil while it shows none.</summary>
    [ForMods]
    private LookRect? PictureRect => pickup.ShownPictureRect is { } shown ? LookRect.Of(shown) : null;

    /// <summary>Whether the picture the drop shows now is its flash: a picture with a map to flash by.</summary>
    [ForMods]
    private bool Flashes => pickup.ShowsFlash;

    /// <summary>How many more updates the drop lies before it is gone, untaken.</summary>
    [ForMods]
    private int UpdatesLeft => pickup.UpdatesLeft;
}
