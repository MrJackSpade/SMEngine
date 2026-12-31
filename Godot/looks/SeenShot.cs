using Engine.Actors;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Looks;

/// <summary>
/// A shot as a look sees it (#5311), as a beam's shot a look loads in place of the game's look of, or a shot a look draws in
/// place of: where it is, where its picture is, the picture itself, and which of its timelines it plays and which step of that it
/// shows, and nothing to change.
/// </summary>
/// <param name="shot">The shot seen, in the room.</param>
[ModKind("seen_shot", ForLooks = true)]
public sealed partial class SeenShot(Projectile shot) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => shot;

    /// <summary>Its id (#5936): the same in every game played with the same mods, so that one game can name it to another; -1 for one in no world's room.</summary>
    [ForMods]
    private long Id => shot.Id;

    /// <summary>Where the shot is in the room.</summary>
    [ForMods]
    private PixelPosition Position => shot.Position;

    /// <summary>Where the middle of the picture the shot shows now is in the room, mirrored as the picture is.</summary>
    [ForMods]
    private PixelPosition Middle => new(Pixels.FromNumber(shot.ShownMiddle.X), Pixels.FromNumber(shot.ShownMiddle.Y));

    /// <summary>Which step of its timeline the shot shows now, counted from nought, as its data file lists them; nil for one that plays no timeline.</summary>
    [ForMods]
    private int? Step => shot.ShownStep;

    /// <summary>
    /// The timeline the shot plays now, by its data file's path, as <c>enemies/plant_spit/burst.json</c>: a shot goes
    /// from one to another as it bursts or is shot down. Empty for one that plays none.
    /// </summary>
    [ForMods]
    private string Timeline => shot.ShownTimeline;

    /// <summary>
    /// The picture the shot shows now as a picture a look is handed (<c>seen_picture</c>), fixed as it is now, which a pen draws as
    /// the game shows it and which says the colour of each of its pixels as shown, both worked out on the computer from the
    /// picture's file; nil while it shows none.
    /// </summary>
    [ForMods]
    private SeenPicture? PictureSeen => shot.ShownSeen;
}
