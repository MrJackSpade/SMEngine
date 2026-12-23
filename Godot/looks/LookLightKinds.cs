using Engine.Mods;
using Engine.World;

namespace Engine.Looks;

/// <summary>
/// The kinds of light of the game's that may fall on what a look draws (#5311), by name: which of them its pen or its kind of bit
/// takes is said in its data (<c>lit_by</c>). One that says nothing takes the room's own light alone, and one that names none
/// takes no light, as the picture far behind the room takes none.
/// </summary>
[ModNames("Look light kinds")]
public static class LookLightKinds
{
    /// <summary>The room's own light: its lamps, a shot's or a blast's, a light a look makes, and every other that is neither of those below.</summary>
    public const string Room = "room";

    /// <summary>The light a glowing thing throws about it, as a ship's windows or a lamp set in the room's tiles.</summary>
    public const string Glows = "glows";

    /// <summary>The light thrown from among the room's things, behind the tiles drawn in front of them: the player's own, as a lamp in a helmet.</summary>
    public const string BehindFront = "behind_front";

    /// <summary>The light mask of what takes the kinds named <paramref name="names"/>: the room's own alone where none are given.</summary>
    /// <param name="names">The kinds, as a look's data gives them; null for none said, empty for no light at all.</param>
    /// <exception cref="ArgumentException">There is no such kind of light.</exception>
    internal static int MaskOf(IReadOnlyList<string>? names) => names switch
    {
        null => 1,
        [] => Backdrop.FarLightMask,
        _ => names.Aggregate(0, static (mask, name) => mask | name switch
        {
            Room => 1,
            Glows => GlowLight.Mask,
            BehindFront => World.BehindFront.Mask,
            _ => throw new ArgumentException($"\"{name}\" is no kind of light that falls on what a look draws: {Room}, {Glows} and {BehindFront} are."),
        }),
    };
}
