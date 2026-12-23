using Engine.Mods;

namespace Engine.Looks;

/// <summary>A colour as a look is given it and gives it (#5311): red, green and blue, each from 0 to 1.</summary>
/// <param name="Red">How much red it has.</param>
/// <param name="Green">How much green it has.</param>
/// <param name="Blue">How much blue it has.</param>
[ModRecord("colour")]
public sealed record LookColour(double Red, double Green, double Blue)
{
    /// <summary>The colour <paramref name="colour"/> is, how much of it is drawn left out.</summary>
    /// <param name="colour">The colour as Godot has it.</param>
    public static LookColour Of(Godot.Color colour) => new(colour.R, colour.G, colour.B);

    /// <summary>The colours of <paramref name="colours"/>, in their order.</summary>
    /// <param name="colours">The colours as Godot has them, how much of each is drawn left out.</param>
    public static IReadOnlyList<LookColour> Of(IReadOnlyList<Godot.Color> colours)
    {
        ArgumentNullException.ThrowIfNull(colours);
        var made = new LookColour[colours.Count];
        for (int at = 0; at < made.Length; at++)
            made[at] = Of(colours[at]);
        return made;
    }

    /// <summary>
    /// The colours <paramref name="visuals"/> are drawn in now, whether or not a flash has one hidden this update: each one's
    /// picture's, the most used first (<see cref="Actors.Components.ActorVisual.ShownColours"/>), one picture after another,
    /// each colour once.
    /// </summary>
    /// <param name="visuals">The pictures a thing is made of, in the order their colours are to come.</param>
    internal static IReadOnlyList<LookColour> OfShown(IEnumerable<Actors.Components.ActorVisual> visuals)
    {
        ArgumentNullException.ThrowIfNull(visuals);
        var colours = new List<Godot.Color>();
        foreach (Actors.Components.ActorVisual visual in visuals)
        {
            foreach (Godot.Color colour in visual.ShownColours)
            {
                if (!colours.Contains(colour))
                    colours.Add(colour);
            }
        }

        return Of(colours);
    }
}
