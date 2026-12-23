using Engine.Actors;
using Engine.Mods;
using Engine.Shared;

namespace Engine.Looks;

/// <summary>An effect as a look sees it (#5311), as a dust cloud a look draws in place of: where its picture is, the picture itself, what colours it is drawn in and which step of its timeline it shows, and nothing to change.</summary>
/// <param name="effect">The effect seen, in the room.</param>
[ModKind("seen_effect", ForLooks = true)]
public sealed partial class SeenEffect(Effect effect) : IViewOf
{
    /// <inheritdoc/>
    public Godot.GodotObject Seen => effect;

    /// <summary>Where the middle of the picture the effect shows now is in the room, mirrored as the picture is.</summary>
    [ForMods]
    private PixelPosition Middle => new(Pixels.FromNumber(effect.ShownMiddle.X), Pixels.FromNumber(effect.ShownMiddle.Y));

    /// <summary>The colours of the picture the effect shows now, the most used first; none where it shows none.</summary>
    [ForMods]
    private IReadOnlyList<LookColour> Colours => effect.ShownColours;

    /// <summary>
    /// The picture the effect shows now as a picture a look is handed (<c>seen_picture</c>), fixed as it is now, which a pen draws
    /// as the game shows it and which says the colour of each of its pixels as shown, both worked out on the computer from the
    /// picture's file; nil while it shows none.
    /// </summary>
    [ForMods]
    private SeenPicture? PictureSeen => effect.ShownSeen;

    /// <summary>Which step of its timeline the effect shows now, counted from nought, as its data file lists them.</summary>
    [ForMods]
    private int Step => effect.ShownStep;
}
